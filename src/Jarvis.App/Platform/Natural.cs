using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Jarvis.Core;

namespace Jarvis.App.Platform;

public static class Downloader
{
    /// <summary>Downloads to a .part file, continuing an earlier attempt, checks the published SHA-256, then puts it in place.</summary>
    public static async Task Get(HttpClient http, string url, string sha256, int megabytes, string path, byte[]? append, IProgress<double> progress, CancellationToken ct)
    {
        var part = path + ".part"; Directory.CreateDirectory(Path.GetDirectoryName(path)!); var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))!);
        if (drive.AvailableFreeSpace < (megabytes + 500L) * 1000000) throw new IOException($"Drive {drive.Name} needs about {(megabytes + 500) / 1000.0:0.0} GB free.");
        for (int attempt = 0; ; attempt++)
        {
            try { await Once().ConfigureAwait(false); break; }
            catch (Exception e) when (attempt < 5 && !ct.IsCancellationRequested && (e is HttpRequestException { StatusCode: null } or HttpIOException || e is IOException { InnerException: System.Net.Sockets.SocketException })) { await Task.Delay(2000 * (attempt + 1), ct).ConfigureAwait(false); }
        }
        async Task Once()
        {
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); var buf = new byte[1 << 18]; int n; long got = 0;
            using (var f = new FileStream(part, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
            {
                while ((n = await f.ReadAsync(buf, ct).ConfigureAwait(false)) > 0) { sha.AppendData(buf, 0, n); got += n; }
                using var req = new HttpRequestMessage(HttpMethod.Get, url); if (got > 0) req.Headers.Range = new(got, null);
                using var res = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                if (res.StatusCode != System.Net.HttpStatusCode.RequestedRangeNotSatisfiable)
                {
                    res.EnsureSuccessStatusCode(); if (got > 0 && res.StatusCode != System.Net.HttpStatusCode.PartialContent) { f.SetLength(0); got = 0; sha.GetHashAndReset(); }
                    long total = got + (res.Content.Headers.ContentLength ?? megabytes * 1000000L - got); using var net = await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                    while ((n = await net.ReadAsync(buf, ct).ConfigureAwait(false)) > 0) { sha.AppendData(buf, 0, n); await f.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false); got += n; progress.Report(Math.Min(1, (double)got / total)); }
                }
                bool good = Convert.ToHexString(sha.GetHashAndReset()).Equals(sha256, StringComparison.OrdinalIgnoreCase);
                if (good) { if (append != null) await f.WriteAsync(append, ct).ConfigureAwait(false); } else { f.SetLength(0); throw new InvalidDataException("The download was damaged, so it was discarded. Please try again."); }
            }
            File.Move(part, path, true);
        }
    }
}

/// <summary>Kokoro speech through the sherpa-onnx library. Loaded on first use and released after five quiet minutes.</summary>
public sealed class NaturalVoice : IDisposable
{
    [StructLayout(LayoutKind.Sequential)] struct Vits { public nint Model, Lexicon, Tokens, DataDir; public float Noise, NoiseW, Length; public nint Dict; }
    [StructLayout(LayoutKind.Sequential)] struct Matcha { public nint Acoustic, Vocoder, Lexicon, Tokens, DataDir; public float Noise, Length; public nint Dict; }
    [StructLayout(LayoutKind.Sequential)] struct Kokoro { public nint Model, Voices, Tokens, DataDir; public float Length; public nint Dict, Lexicon, Lang; }
    [StructLayout(LayoutKind.Sequential)] struct Kitten { public nint Model, Voices, Tokens, DataDir; public float Length; }
    [StructLayout(LayoutKind.Sequential)] struct Zip { public nint Tokens, Encoder, Decoder, Vocoder, DataDir, Lexicon; public float A, B, C, D; }
    [StructLayout(LayoutKind.Sequential)] struct Pocket { public nint A, B, C, D, E, F, G; public int Cache; }
    [StructLayout(LayoutKind.Sequential)] struct Supertonic { public nint A, B, C, D, E, F, G; }
    [StructLayout(LayoutKind.Sequential)] struct Model { public Vits Vits; public int Threads, Debug; public nint Provider; public Matcha Matcha; public Kokoro Kokoro; public Kitten Kitten; public Zip Zip; public Pocket Pocket; public Supertonic Supertonic; }
    [StructLayout(LayoutKind.Sequential)] struct Config { public Model Model; public nint RuleFsts; public int MaxSentences; public nint RuleFars; public float Silence; }
    [StructLayout(LayoutKind.Sequential)] unsafe struct Audio { public float* Samples; public int N, Rate; }

    readonly string _dir, _model; readonly SemaphoreSlim _one = new(1); readonly Timer _idle;
    nint _lib, _tts; bool _british; unsafe delegate* unmanaged[Cdecl]<Config*, nint> _create; unsafe delegate* unmanaged[Cdecl]<nint, void> _destroy, _free; unsafe delegate* unmanaged[Cdecl]<nint, byte*, int, float, Audio*> _generate;
    static readonly string[] Libraries = ["vcruntime140.dll", "vcruntime140_1.dll", "msvcp140.dll", "msvcp140_1.dll", "onnxruntime.dll"];

    public NaturalVoice(string appDir, string dataDir) { _dir = Path.Combine(appDir, "natural"); _model = Path.Combine(dataDir, "models", "kokoro-v1.0.onnx"); _idle = new(_ => { if (_one.Wait(0)) try { Unload(); } finally { _one.Release(); } }); }
    public string ModelPath => _model; public string? LastError { get; set; }
    public bool EngineReady => File.Exists(Path.Combine(_dir, "sherpa-onnx-c-api.dll")) && File.Exists(Path.Combine(_dir, "voices.bin"));
    public bool Ready => EngineReady && File.Exists(_model);

    unsafe void Load(bool british)
    {
        if (_lib == 0)
        {   // Load by full path: Windows ships its own, older onnxruntime.dll in System32.
            foreach (var d in Libraries) if (File.Exists(Path.Combine(_dir, d))) NativeLibrary.Load(Path.Combine(_dir, d));
            var h = NativeLibrary.Load(Path.Combine(_dir, "sherpa-onnx-c-api.dll"));
            _create = (delegate* unmanaged[Cdecl]<Config*, nint>)NativeLibrary.GetExport(h, "SherpaOnnxCreateOfflineTts"); _destroy = (delegate* unmanaged[Cdecl]<nint, void>)NativeLibrary.GetExport(h, "SherpaOnnxDestroyOfflineTts");
            _generate = (delegate* unmanaged[Cdecl]<nint, byte*, int, float, Audio*>)NativeLibrary.GetExport(h, "SherpaOnnxOfflineTtsGenerate"); _free = (delegate* unmanaged[Cdecl]<nint, void>)NativeLibrary.GetExport(h, "SherpaOnnxDestroyOfflineTtsGeneratedAudio"); _lib = h;
        }
        if (_tts != 0 && _british == british) return;
        Unload(); var strings = new List<nint>(); nint S(string s) { var p = Marshal.StringToCoTaskMemUTF8(s); strings.Add(p); return p; }
        try
        {
            var c = new Config { MaxSentences = 1, Silence = 0.2f }; c.Model.Threads = Math.Clamp(Environment.ProcessorCount / 2, 1, 4); c.Model.Provider = S("cpu");
            c.Model.Kokoro = new() { Model = S(_model), Voices = S(Path.Combine(_dir, "voices.bin")), Tokens = S(Path.Combine(_dir, "tokens.txt")), DataDir = S(Path.Combine(_dir, "espeak-ng-data")), Length = 1, Lang = S(british ? "" : "en-us") };
            _tts = _create(&c); _british = british; if (_tts == 0) throw new InvalidOperationException("The natural voice could not start.");
        }
        finally { foreach (var p in strings) Marshal.FreeCoTaskMem(p); }
    }
    unsafe void Unload() { if (_tts != 0) { _destroy(_tts); _tts = 0; } }

    public async Task<PcmClip> Synth(string text, int voice, float speed, CancellationToken ct)
    {
        await _one.WaitAsync(ct).ConfigureAwait(false);
        try { return await Task.Run(() => { ct.ThrowIfCancellationRequested(); return Make(text, voice, speed); }, ct).ConfigureAwait(false); }
        finally { _one.Release(); _idle.Change(TimeSpan.FromMinutes(5), Timeout.InfiniteTimeSpan); }
    }
    unsafe PcmClip Make(string text, int voice, float speed)
    {
        Load(NaturalVoices.All[voice].British); var t = Marshal.StringToCoTaskMemUTF8(text); Audio* a = null;
        try
        {
            a = _generate(_tts, (byte*)t, voice, speed); if (a == null || a->N <= 0) throw new InvalidOperationException("The natural voice returned no sound.");
            // Even loudness between voices, with headroom so nothing clips.
            float peak = 0.01f; for (int i = 0; i < a->N; i++) peak = MathF.Max(peak, MathF.Abs(a->Samples[i])); float g = MathF.Min(1.6f, 0.86f / peak) * 32767;
            var s = new short[a->N]; for (int i = 0; i < s.Length; i++) s[i] = (short)(a->Samples[i] * g); return new(s, a->Rate);
        }
        finally { if (a != null) _free((nint)a); Marshal.FreeCoTaskMem(t); }
    }
    /// <summary>Loads the model ahead of the first reply.</summary>
    public async Task Warm(bool british) { if (!Ready) return; await _one.WaitAsync().ConfigureAwait(false); try { await Task.Run(() => Load(british)).ConfigureAwait(false); } catch (Exception e) when (e is InvalidOperationException or DllNotFoundException) { } finally { _one.Release(); _idle.Change(TimeSpan.FromMinutes(5), Timeout.InfiniteTimeSpan); } }
    public void Dispose() { _idle.Dispose(); if (_one.Wait(3000)) Unload(); }
}
