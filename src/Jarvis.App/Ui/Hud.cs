using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Jarvis.App.Platform;
using Jarvis.Core;

namespace Jarvis.App.Ui;

/// <summary>Rings, orbits, waveform and orb. Rings are cached bitmaps that the GPU rotates; only the waveform is redrawn.</summary>
public sealed class Hud : FrameworkElement
{
    static readonly Color Cyan = Color.FromRgb(0x23, 0xD9, 0xFF), Ice = Color.FromRgb(0xE6, 0xFA, 0xFF), Amber = Color.FromRgb(0xFF, 0xB4, 0x53);
    static Color A(Color c, double a) => Color.FromArgb((byte)(255 * a), c.R, c.G, c.B);
    static Brush B(Color c, double a = 1) { var b = new SolidColorBrush(A(c, a)); b.Freeze(); return b; }
    static Pen P(Color c, double a, double w, bool round = false) { var p = new Pen(B(c, a), w); if (round) p.StartLineCap = p.EndLineCap = PenLineCap.Round; p.Freeze(); return p; }

    readonly VisualCollection _kids; readonly DrawingVisual _static = new(), _r1 = new(), _r2 = new(), _r3 = new(), _think = new(), _amber = new(), _orb = new(), _orbit = new(), _dots = new(), _wave = new();
    readonly RotateTransform _a1 = new(), _a2 = new(), _a3 = new(), _at = new();
    readonly float[] _lv = new float[LevelMeter.N]; Point _c; double _R, _S; double _t1, _t2, _t3, _tt, _to, _outer = .6; WriteableBitmap? _bmp; bool _flat = true;
    public bool Compact { get; set; }
    public double SphereRadius => _S;

    public Hud()
    {
        _kids = new(this) { _static, _r1, _r2, _r3, _think, _amber, _orb, _orbit, _dots, _wave };
        IsHitTestVisible = false; ClipToBounds = true;
        SizeChanged += (_, _) => Layout();
        RenderOptions.SetBitmapScalingMode(_orb, BitmapScalingMode.Linear);
    }
    protected override int VisualChildrenCount => _kids.Count;
    protected override Visual GetVisualChild(int i) => _kids[i];

    static Point At(Point c, double r, double deg) { var a = deg * Math.PI / 180; return new(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a)); }
    static Geometry Arc(Point c, double r, double from, double sweep)
    {
        var g = new StreamGeometry(); using (var x = g.Open()) { x.BeginFigure(At(c, r, from), false, false); x.ArcTo(At(c, r, from + sweep), new Size(r, r), 0, Math.Abs(sweep) > 180, sweep > 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true, false); }
        g.Freeze(); return g;
    }
    static Geometry Band(Point c, double r0, double r1, double from, double sweep)
    {
        var g = new StreamGeometry(); using (var x = g.Open()) { x.BeginFigure(At(c, r0, from), true, true); x.LineTo(At(c, r1, from), true, false); x.ArcTo(At(c, r1, from + sweep), new Size(r1, r1), 0, sweep > 180, SweepDirection.Clockwise, true, false); x.LineTo(At(c, r0, from + sweep), true, false); x.ArcTo(At(c, r0, from), new Size(r0, r0), 0, sweep > 180, SweepDirection.Counterclockwise, true, false); }
        g.Freeze(); return g;
    }

    public void Layout()
    {
        double w = ActualWidth, h = ActualHeight; if (w < 20 || h < 20) return;
        if (Compact) { _c = new(w / 2, h / 2); _R = Math.Min(w, h) / 2 - 3; _S = _R * .72; }
        else { _R = Math.Max(60, Math.Min(Math.Min(h * .37, (h - 196) / 2), w * .29)); _c = new(w / 2, Math.Min(h * .45, 34 + _R)); if (_c.Y < _R + 26) _c.Y = _R + 26; _S = _R * .655; }
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX, k = _R / 300;
        foreach (var (v, a) in new[] { (_r1, _a1), (_r2, _a2), (_r3, _a3), (_think, _at) }) { a.CenterX = _c.X; a.CenterY = _c.Y; v.Transform = a; v.CacheMode = new BitmapCache(dpi) { EnableClearType = false }; }

        using (var d = _static.RenderOpen())
        {
            var glow = new RadialGradientBrush { GradientOrigin = new(.5, .5), Center = new(.5, .5), GradientStops = { new(A(Cyan, .07), 0), new(A(Cyan, .03), .55), new(A(Cyan, 0), 1) } }; glow.Freeze();
            d.DrawEllipse(glow, null, _c, _R * 1.5, _R * 1.5);
            d.DrawEllipse(null, P(Cyan, .42, 1), _c, _R * .955, _R * .955); d.DrawEllipse(null, P(Cyan, .2, 1), _c, _R * .74, _R * .74);
            if (!Compact)
            {
                var fade = new LinearGradientBrush(A(Cyan, .5), A(Cyan, .5), 90); fade.GradientStops.Insert(0, new(A(Cyan, 0), 0)); fade.GradientStops.Add(new(A(Cyan, 0), 1)); fade.GradientStops[1].Offset = .15; fade.GradientStops[2].Offset = .85; fade.Freeze();
                d.DrawRectangle(fade, null, new Rect(_c.X - .5, _c.Y - _R * 1.02, 1, _R * 2.04));
                foreach (var a in new[] { 0, 90, 180, 270 }) { var p = At(_c, _R * .775, a); d.DrawRectangle(B(Cyan, .9), null, new Rect(p.X - 4 * k, p.Y - 3 * k, 8 * k, 6 * k)); }
            }
        }
        using (var d = _r1.RenderOpen())   // outer plates
            foreach (var (f, s, thick) in new[] { (196.0, 32.0, .075), (234, 30, .075), (302, 26, .07), (14, 30, .075), (48, 24, .06), (118, 30, .07), (150, 22, .06) })
            {
                var g = Band(_c, _R * (1 - thick), _R, f, s); d.DrawGeometry(B(Cyan, .17), P(Cyan, .75, 1), g);
                d.DrawGeometry(null, P(Cyan, .13, 5 * k), g); d.DrawGeometry(B(Cyan, .22), null, Band(_c, _R * (1 - thick * .55), _R * .995, f + s * .15, s * .4));
            }
        using (var d = _r2.RenderOpen())   // tick ring with amber markers
        {
            for (int i = 0; i < 180; i++) { bool major = i % 15 == 0; d.DrawLine(P(Cyan, major ? .95 : .5, 1), At(_c, _R * (major ? .875 : .885), i * 2), At(_c, _R * .91, i * 2)); }
            foreach (var (f, s) in new[] { (212.0, 26.0), (24, 14), (116, 13), (298, 9) }) { d.DrawGeometry(null, P(Amber, .18, 9 * k), Arc(_c, _R * .845, f, s)); d.DrawGeometry(null, P(Amber, 1, 3.4 * k), Arc(_c, _R * .845, f, s)); }
        }
        using (var d = _r3.RenderOpen())   // inner arcs
        {
            foreach (var (f, s, a) in new[] { (10.0, 60.0, .35), (95, 110, .3), (225, 90, .35), (330, 25, .3) }) d.DrawGeometry(null, P(Cyan, a, 6 * k), Arc(_c, _R * .775, f, s));
            foreach (var (f, s) in new[] { (20.0, 16.0), (62, 14), (196, 18), (238, 20), (290, 14) }) { d.DrawGeometry(null, P(Cyan, .25, 9 * k, true), Arc(_c, _R * .775, f, s)); d.DrawGeometry(null, P(Ice, .95, 2.6 * k, true), Arc(_c, _R * .775, f, s)); }
            for (int i = 0; i < 120; i++) d.DrawEllipse(B(Cyan, .45), null, At(_c, _R * .715, i * 3), .7, .7);
        }
        using (var d = _think.RenderOpen()) { d.DrawGeometry(null, P(Ice, .16, 12 * k, true), Arc(_c, _R * .93, 0, 80)); d.DrawGeometry(null, P(Ice, 1, 3 * k, true), Arc(_c, _R * .93, 0, 80)); }
        using (var d = _amber.RenderOpen()) { d.DrawEllipse(null, P(Amber, .18, 13 * k), _c, _R * .955, _R * .955); d.DrawEllipse(null, P(Amber, 1, 3 * k), _c, _R * .955, _R * .955); }
        using (var d = _orbit.RenderOpen())
            if (!Compact) foreach (var (tilt, rx, ry, a) in Orbits)
            {
                d.PushTransform(new RotateTransform(tilt, _c.X, _c.Y));
                var g = new LinearGradientBrush(A(Amber, a), A(Amber, a), 0); g.GradientStops.Insert(1, new(A(Cyan, a * .7), .5)); g.Freeze();
                var pen = new Pen(g, 1.2); pen.Freeze(); d.DrawEllipse(null, pen, _c, _R * rx, _R * ry); d.Pop();
            }
        DrawOrb(); Frame(0, AssistantState.Idle, false, true, null);
    }
    static readonly (double Tilt, double Rx, double Ry, double A)[] Orbits = [(-21, 1.13, .27, .85), (-12, 1.19, .36, .42)];

    void DrawOrb()
    {
        using var d = _orb.RenderOpen(); if (_bmp is null) return;
        double s = _S / OrbRenderer.RadiusFraction; d.DrawImage(_bmp, new Rect(_c.X - s / 2, _c.Y - s / 2, s, s));
    }
    /// <summary>Copies a finished frame to the screen. UI thread only.</summary>
    public void Present(byte[] px, int size)
    {
        if (_bmp?.PixelWidth != size) { _bmp = new(size, size, 96, 96, PixelFormats.Pbgra32, null); DrawOrb(); }
        _bmp!.WritePixels(new Int32Rect(0, 0, size, size), px, size * 4, 0);
    }

    public void Frame(double dt, AssistantState st, bool muted, bool still, LevelMeter? meter)
    {
        bool hold = still || st == AssistantState.Approval; double sp = st == AssistantState.Idle ? 1 : 1.8;
        if (!hold) { _t1 += dt * 3 * sp; _t2 -= dt * 2 * sp; _t3 += dt * 7 * sp; _to += dt * .35; }
        _a1.Angle = _t1 % 360; _a2.Angle = _t2 % 360; _a3.Angle = _t3 % 360;
        double want = st == AssistantState.Listening ? 1 : muted ? .4 : .85; _outer = dt == 0 ? want : _outer + (want - _outer) * Math.Min(1, dt * 8); _r1.Opacity = _outer;
        _think.Opacity = st == AssistantState.Thinking ? 1 : 0; if (st == AssistantState.Thinking && !still) { _tt += dt * 200; _at.Angle = _tt % 360; }
        _amber.Opacity = st == AssistantState.Approval ? 1 : 0;
        if (!Compact && _R > 0)
        {
            using (var d = _dots.RenderOpen())
                for (int i = 0; i < 2; i++)
                {
                    var (tilt, rx, ry, a) = Orbits[i]; double u = _to * (i == 0 ? 1 : -.7) + i * 3.6 + .4, x = Math.Cos(u) * _R * rx, y = Math.Sin(u) * _R * ry, r = tilt * Math.PI / 180;
                    var p = new Point(_c.X + x * Math.Cos(r) - y * Math.Sin(r), _c.Y + x * Math.Sin(r) + y * Math.Cos(r)); d.DrawEllipse(B(Amber, .22), null, p, 7, 7); d.DrawEllipse(B(Ice), null, p, 2.4, 2.4);
                }
            DrawWave(meter);
        }
    }
    static readonly Pen WaveLine = P(Cyan, .55, 1), WaveBar = P(Cyan, .95, 1.6, true), WaveGlow = P(Cyan, .2, 5, true);
    void DrawWave(LevelMeter? m)
    {
        if (m is null) Array.Clear(_lv); else m.Copy(_lv);
        bool flat = true; foreach (var v in _lv) if (v > .02f) { flat = false; break; }
        if (flat && _flat && m != null) return; _flat = flat && m != null;
        double x0 = _R * 1.04, x1 = ActualWidth / 2 - 22; if (x1 < x0 + 30) { using var _ = _wave.RenderOpen(); return; }
        using var d = _wave.RenderOpen();
        foreach (var s in new[] { -1, 1 }) { d.DrawLine(WaveLine, new(_c.X + s * x0, _c.Y), new(_c.X + s * x1, _c.Y)); d.DrawRectangle(B(Amber), null, new Rect(_c.X + s * x1 - 2.5, _c.Y - 2.5, 5, 5)); }
        if (flat) return;
        var g = new StreamGeometry(); double step = Math.Max(4, (x1 - x0) / LevelMeter.N); int n = Math.Min(LevelMeter.N, (int)((x1 - x0) / step));
        using (var c = g.Open()) for (int i = 0; i < n; i++)
            {
                double e = Math.Sin(Math.PI * Math.Min(1, (i + 2.0) / n * 1.05)), hh = _lv[i] * _R * .24 * Math.Max(.08, e); if (hh < .8) continue; double x = x0 + (i + .5) * step;
                foreach (var s in new[] { -1, 1 }) { c.BeginFigure(new(_c.X + s * x, _c.Y - hh), false, false); c.LineTo(new(_c.X + s * x, _c.Y + hh), true, false); }
            }
        g.Freeze(); d.DrawGeometry(null, WaveGlow, g); d.DrawGeometry(null, WaveBar, g);
    }
}

/// <summary>Runs the orb on its own low-priority thread and stops completely when nothing is visible.</summary>
public sealed class OrbLoop : IDisposable
{
    readonly Thread _t; readonly AutoResetEvent _wake = new(false); volatile bool _run = true, _visible; volatile Quality _q; volatile int _pending; readonly System.Windows.Threading.Dispatcher _ui; readonly LevelMeter _meter;
    public Func<Hud?> Target = () => null; public volatile AssistantState State; public volatile bool Muted, Still; public volatile int PixelCap = int.MaxValue; public event Action<Quality>? Lowered;
    public OrbLoop(System.Windows.Threading.Dispatcher ui, LevelMeter meter, Quality q) { _ui = ui; _meter = meter; _q = q; _t = new Thread(Loop) { IsBackground = true, Name = "Orb", Priority = ThreadPriority.BelowNormal }; _t.Start(); }
    public Quality Quality { get => _q; set { _q = value; _wake.Set(); } }
    public bool Visible { get => _visible; set { _visible = value; if (value) _wake.Set(); } }
    public void Nudge() => _wake.Set();
    void Loop()
    {
        OrbRenderer? r = null; Quality? made = null; int cap = 0; var gov = new FrameGovernor(); var sw = System.Diagnostics.Stopwatch.StartNew(); double last = 0, anim = 0; float core = 0, energy = 1;
        while (_run)
        {
            if (!_visible) { _wake.WaitOne(); last = sw.Elapsed.TotalSeconds; continue; }
            double now = sw.Elapsed.TotalSeconds, dt = Math.Min(.1, now - last); last = now; var st = State; bool still = Still; var q = _q;
            if (r is null || made != q || cap != PixelCap) { cap = PixelCap; r = new OrbRenderer(Math.Min(q.Pixels, cap), cap < 400 ? Math.Min(q.Points, 260) : q.Points); made = q; }
            if (!still) anim += dt * (st == AssistantState.Approval ? .3 : 1);
            float want = st is AssistantState.Speaking or AssistantState.Listening ? Math.Min(1, _meter.Now * (still ? .5f : 1f)) : still ? 0 : .06f + .06f * MathF.Sin((float)now * 1.1f); core += (want - core) * (float)Math.Min(1, dt * 14);
            energy += ((Muted ? .72f : st == AssistantState.Idle ? .95f : 1.12f) - energy) * (float)Math.Min(1, dt * 5);
            double t0 = sw.Elapsed.TotalMilliseconds; var px = _pending == 0 ? r.Render(still ? 6 : anim + 6, core, energy) : null; double ms = sw.Elapsed.TotalMilliseconds - t0;
            int fps = st == AssistantState.Idle ? q.IdleFps : q.Fps; if (still) fps = 12;
            if (px != null)
            {
                _pending = 1; int size = r.Size; var m = Muted;
                _ui.BeginInvoke(System.Windows.Threading.DispatcherPriority.Render, () => { try { if (Target() is { } h) { h.Present(px, size); h.Frame(dt, st, m, still, _meter); } } finally { _pending = 0; } });
                if (gov.Report(ms, fps) && q.Lower() is { } lower) { _q = lower; Lowered?.Invoke(lower); }
            }
            double rest = 1000.0 / fps - (sw.Elapsed.TotalMilliseconds - now * 1000); if (rest > 1) _wake.WaitOne((int)rest);
        }
    }
    public void Dispose() { _run = false; _visible = false; _wake.Set(); _t.Join(500); }
}
