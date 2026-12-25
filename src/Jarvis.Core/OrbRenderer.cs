namespace Jarvis.Core;

/// <summary>Draws the rotating constellation into a premultiplied BGRA buffer with additive light, off the UI thread.</summary>
public sealed class OrbRenderer
{
    /// <summary>Sphere radius as a fraction of the bitmap size; the margin holds the glow.</summary>
    public const float RadiusFraction = 0.38f;
    readonly int _n, _q; readonly float[] _acc, _small, _tmp, _glow; readonly byte[] _out;
    readonly float[] _px, _py, _pz, _sx, _sy, _sd, _tw; readonly bool[] _hub; readonly (int A, int B, float W)[] _links; readonly int[] _hubs; readonly (float X, float Y, float L)[] _rays;
    static readonly byte[] Lut = BuildLut(); const int LutN = 2048; const float LutMax = 3.2f;
    public int Size => _n;

    public OrbRenderer(int size, int points, int seed = 7)
    {
        _n = size & ~3; _q = _n / 4; _acc = new float[_n * _n]; _small = new float[_q * _q]; _tmp = new float[_q * _q]; _out = new byte[_n * _n * 4]; _glow = new float[_n * _n];
        var r = new Random(seed); int N = points;
        _px = new float[N]; _py = new float[N]; _pz = new float[N]; _sx = new float[N]; _sy = new float[N]; _sd = new float[N]; _tw = new float[N]; _hub = new bool[N];
        for (int i = 0; i < N; i++)
        {   // Fibonacci sphere with jitter: even cover without a visible pattern
            double y = 1 - 2 * (i + 0.5) / N, a = i * 2.399963 + (r.NextDouble() - .5) * .5; y = Math.Clamp(y + (r.NextDouble() - .5) * 0.06, -1, 1);
            double rr = Math.Sqrt(1 - y * y), k = r.NextDouble() < 0.12 ? 0.55 + 0.4 * r.NextDouble() : 1;
            _px[i] = (float)(rr * Math.Cos(a) * k); _py[i] = (float)(y * k); _pz[i] = (float)(rr * Math.Sin(a) * k); _tw[i] = (float)(r.NextDouble() * 6.28);
        }
        int hubs = Math.Max(18, N / 20); _hubs = new int[hubs];
        for (int h = 0; h < hubs; h++) { int i = (int)((h + 0.5) * N / hubs); _hubs[h] = i; _hub[i] = true; }
        var links = new HashSet<(int, int)>(); var list = new List<(int, int, float)>();
        void Link(int a, int b, float w) { if (a != b && links.Add((Math.Min(a, b), Math.Max(a, b)))) list.Add((a, b, w)); }
        IEnumerable<int> Near(int i, IEnumerable<int> of, int k) => of.Where(j => j != i).OrderBy(j => Sq(_px[i] - _px[j]) + Sq(_py[i] - _py[j]) + Sq(_pz[i] - _pz[j])).Take(k);
        var every = Enumerable.Range(0, N).ToArray();
        for (int i = 0; i < N; i++) foreach (var j in Near(i, every, 4)) Link(i, j, 0.30f);
        foreach (var h in _hubs) { foreach (var j in Near(h, _hubs, 5)) Link(h, j, 0.34f); foreach (var j in Near(h, every, 9)) Link(h, j, 0.3f); for (int k = 0; k < 2; k++) Link(h, r.Next(N), 0.13f); }
        _links = [.. list];
        _rays = new (float, float, float)[70];
        for (int i = 0; i < _rays.Length; i++) { double a = r.NextDouble() * 6.283, l = 0.25 + 0.75 * Math.Pow(r.NextDouble(), 2); _rays[i] = ((float)Math.Cos(a), (float)Math.Sin(a), (float)l); }
        float c = _n / 2f, R = _n * RadiusFraction;
        for (int y = 0; y < _n; y++) for (int x = 0; x < _n; x++)
            {   // soft body light, limb brightening and a halo that reaches zero before the edge
                float d = MathF.Sqrt(Sq(x + .5f - c) + Sq(y + .5f - c)) / R; float edge = Math.Clamp((c / R - d) / (c / R - 1), 0, 1);
                float rim = 0.22f * MathF.Exp(-Sq((d - 0.985f) * R / (1.1f * _n / 640f + 0.5f))); float v = rim + (d < 1 ? 0.045f + 0.10f * MathF.Pow(d, 7) : 0.13f * MathF.Exp(-(d - 1) * 11));
                _glow[y * _n + x] = v * MathF.Min(1, edge * 2);
            }
    }
    static float Sq(float v) => v * v;

    static byte[] BuildLut()
    {   // black → deep blue → #23D9FF → #E6FAFF → white, premultiplied
        var l = new byte[LutN * 4]; (float V, float R, float G, float B)[] k = [(0, 0, 0, 0), (.12f, 1, 22, 34), (.38f, 5, 92, 130), (.85f, 35, 217, 255), (1.7f, 190, 244, 255), (2.6f, 255, 255, 255), (9, 255, 255, 255)];
        for (int i = 0; i < LutN; i++)
        {
            float v = i * LutMax / (LutN - 1); int j = 0; while (v > k[j + 1].V) j++;
            float t = (v - k[j].V) / (k[j + 1].V - k[j].V); float M(float a, float b) => a + (b - a) * t;
            float r = M(k[j].R, k[j + 1].R), g = M(k[j].G, k[j + 1].G), b = M(k[j].B, k[j + 1].B);
            l[i * 4] = (byte)b; l[i * 4 + 1] = (byte)g; l[i * 4 + 2] = (byte)r; l[i * 4 + 3] = (byte)MathF.Max(r, MathF.Max(g, b));
        }
        return l;
    }

    /// <param name="time">Seconds of animation time; hold it still for reduced motion.</param>
    /// <param name="core">0 at rest to 1 at full playback level.</param>
    /// <param name="energy">Overall brightness, about 0.6 (muted) to 1.2 (active).</param>
    public byte[] Render(double time, float core, float energy)
    {
        int n = _n; float c = n / 2f, R = n * RadiusFraction * (1 + 0.012f * MathF.Sin((float)time * 0.9f));
        for (int i = 0; i < _acc.Length; i++) _acc[i] = _glow[i] * energy;
        float a = (float)(time * 0.16 % (2 * Math.PI)), b = 0.38f + 0.10f * MathF.Sin((float)time * 0.11f);
        float ca = MathF.Cos(a), sa = MathF.Sin(a), cb = MathF.Cos(b), sb = MathF.Sin(b);
        for (int i = 0; i < _px.Length; i++)
        {
            float x = _px[i] * ca + _pz[i] * sa, z = -_px[i] * sa + _pz[i] * ca, y = _py[i] * cb - z * sb; z = _py[i] * sb + z * cb;
            float p = 1f / (1 - z * 0.10f); _sx[i] = c + x * R * p * 0.97f; _sy[i] = c + y * R * p * 0.97f; _sd[i] = 0.30f + 0.70f * (z + 1) / 2;
        }
        float scale = n / 640f, lineGain = energy * MathF.Min(1.15f, 0.8f + 0.2f * scale);
        foreach (var (i, j, w) in _links) Line(_sx[i], _sy[i], _sx[j], _sy[j], _sd[i] * w * lineGain, _sd[j] * w * lineGain);
        foreach (var h in _hubs) Line(c, c, _sx[h], _sy[h], (0.42f + core * 0.5f) * lineGain, 0.05f * _sd[h]);
        foreach (var (x, y, l) in _rays) { float len = R * l * (0.72f + 0.5f * core); Line(c + x * 3, c + y * 3, c + x * len, c + y * len, (0.36f + core * .4f) * energy, 0); }
        for (int i = 0; i < _px.Length; i++)
        {
            float tw = 0.82f + 0.18f * MathF.Sin((float)time * 1.3f + _tw[i]), s = _sd[i] * energy * tw;
            if (_hub[i]) { Dot(_sx[i], _sy[i], 4.2f * scale * (0.7f + 0.5f * _sd[i]), 2.6f * s); Dot(_sx[i], _sy[i], 9f * scale, 0.42f * s); }
            else Dot(_sx[i], _sy[i], 1.9f * scale + 0.4f, 1.7f * s);
        }
        float cr = R * (0.092f + 0.05f * core); Dot(c, c, cr, 5.2f * energy); Dot(c, c, cr * 3.4f, (0.72f + 0.5f * core) * energy); Dot(c, c, R * 0.98f, (0.20f + 0.25f * core) * energy);
        Bloom(0.34f + 0.12f * core);
        for (int i = 0, o = 0; i < _acc.Length; i++, o += 4)
        {
            int k = (int)(_acc[i] * ((LutN - 1) / LutMax)); if (k >= LutN) k = LutN - 1; k *= 4;
            _out[o] = Lut[k]; _out[o + 1] = Lut[k + 1]; _out[o + 2] = Lut[k + 2]; _out[o + 3] = Lut[k + 3];
        }
        return _out;
    }

    void Line(float x0, float y0, float x1, float y1, float v0, float v1)
    {
        float dx = x1 - x0, dy = y1 - y0; int steps = (int)MathF.Max(MathF.Abs(dx), MathF.Abs(dy)) + 1; float ix = dx / steps, iy = dy / steps, iv = (v1 - v0) / steps; bool steep = MathF.Abs(dy) > MathF.Abs(dx); int n = _n;
        for (int s = 0; s <= steps; s++, x0 += ix, y0 += iy, v0 += iv)
        {
            if (steep) { int x = (int)x0, y = (int)(y0 + .5f); if (x < 0 || y < 0 || x >= n - 1 || y >= n) continue; float f = x0 - x; int p = y * n + x; _acc[p] += v0 * (1 - f); _acc[p + 1] += v0 * f; }
            else { int x = (int)(x0 + .5f), y = (int)y0; if (x < 0 || y < 0 || x >= n || y >= n - 1) continue; float f = y0 - y; int p = y * n + x; _acc[p] += v0 * (1 - f); _acc[p + n] += v0 * f; }
        }
    }
    void Dot(float cx, float cy, float r, float v)
    {
        int x0 = Math.Max(0, (int)(cx - r)), x1 = Math.Min(_n - 1, (int)(cx + r + 1)), y0 = Math.Max(0, (int)(cy - r)), y1 = Math.Min(_n - 1, (int)(cy + r + 1)); float k = 1 / (r * r);
        for (int y = y0; y <= y1; y++) { float dy = (y - cy) * (y - cy) * k; int row = y * _n; for (int x = x0; x <= x1; x++) { float d = 1 - (x - cx) * (x - cx) * k - dy; if (d > 0) _acc[row + x] += v * d * d * d; } }
    }
    void Bloom(float gain)
    {
        int n = _n, q = _q;
        for (int y = 0; y < q; y++) for (int x = 0; x < q; x++)
            { float s = 0; for (int j = 0; j < 4; j++) { int p = (y * 4 + j) * n + x * 4; s += _acc[p] + _acc[p + 1] + _acc[p + 2] + _acc[p + 3]; } _small[y * q + x] = MathF.Max(0, s / 16 - 0.10f); }
        int r = Math.Max(1, q / 60); for (int i = 0; i < 3; i++) { Blur(_small, _tmp, r); Blur(_tmp, _small, r); }
        for (int y = 0; y < n; y++)
        {
            float fy = MathF.Max(0, (y - 1.5f) / 4); int y0 = Math.Min((int)fy, q - 2); fy -= y0; int a = y0 * q, row = y * n;
            for (int x = 0; x < n; x++)
            { float fx = MathF.Max(0, (x - 1.5f) / 4); int x0 = Math.Min((int)fx, q - 2); fx -= x0; int p = a + x0; _acc[row + x] += gain * ((_small[p] * (1 - fx) + _small[p + 1] * fx) * (1 - fy) + (_small[p + q] * (1 - fx) + _small[p + q + 1] * fx) * fy); }
        }
    }
    /// <summary>Box blur along rows, writing transposed, so two calls blur both axes.</summary>
    void Blur(float[] s, float[] d, int r)
    {
        int q = _q; float k = 1f / (2 * r + 1);
        for (int y = 0; y < q; y++)
        {
            float sum = 0; int row = y * q; for (int x = 0; x <= r; x++) sum += s[row + x];
            for (int x = 0; x < q; x++) { d[x * q + y] = sum * k; if (x + r + 1 < q) sum += s[row + x + r + 1]; if (x - r >= 0) sum -= s[row + x - r]; }
        }
    }
}
