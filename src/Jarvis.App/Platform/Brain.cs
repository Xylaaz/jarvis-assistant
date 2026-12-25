using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Jarvis.Core;

namespace Jarvis.App.Platform;

/// <summary>The built-in AI: llama.cpp running Qwen3.5 2B as a private helper process on this PC. It stops itself when idle.</summary>
public sealed class Brain : IDisposable
{
    public const string Url = "https://huggingface.co/unsloth/Qwen3.5-2B-GGUF/resolve/main/Qwen3.5-2B-Q4_K_M.gguf", Sha256 = "aaf42c8b7c3cab2bf3d69c355048d4a0ee9973d48f16c731c0520ee914699223", Name = "Qwen3.5 2B"; public const int Megabytes = 1280;
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern nint CreateJobObjectW(nint a, string? n);
    [DllImport("kernel32")] static extern bool AssignProcessToJobObject(nint j, nint p);
    [DllImport("kernel32")] static extern unsafe bool SetInformationJobObject(nint j, int c, void* p, int n);
    readonly string _exe; readonly HttpClient _http; readonly SemaphoreSlim _one = new(1); readonly Timer _idle; readonly nint _job; Process? _p; string _base = "", _key = ""; int _busy;
    public string ModelPath { get; }
    public Brain(string appDir, string dataDir, HttpClient http)
    {
        _exe = Path.Combine(appDir, "brain", "llama-server.exe"); ModelPath = Path.Combine(dataDir, "models", "qwen3.5-2b-q4_k_m.gguf"); _http = http; _idle = new(_ => { if (Volatile.Read(ref _busy) == 0) Stop(); });
        _job = CreateJobObjectW(0, null);   // Windows ends the helper if JARVIS ever stops unexpectedly.
        unsafe { var info = stackalloc byte[144]; new Span<byte>(info, 144).Clear(); *(uint*)(info + 16) = 0x2000; SetInformationJobObject(_job, 9, info, 144); }
    }
    public bool EngineReady => File.Exists(_exe) && System.Runtime.Intrinsics.X86.Avx2.IsSupported && System.Runtime.Intrinsics.X86.Fma.IsSupported;
    public bool Ready => EngineReady && File.Exists(ModelPath);
    bool Alive => _p is { HasExited: false };

    /// <summary>Starts the helper if needed and waits until the model is loaded.</summary>
    public async Task Start(CancellationToken ct)
    {
        await _one.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (Alive && _base.Length > 0) return; Stop();
            int port; using (var l = new TcpListener(IPAddress.Loopback, 0)) { l.Start(); port = ((IPEndPoint)l.LocalEndpoint).Port; }
            _key = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)); var url = $"http://127.0.0.1:{port}";
            var psi = new ProcessStartInfo(_exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true }; psi.Environment["LLAMA_API_KEY"] = _key;
            foreach (var a in new[] { "-m", ModelPath, "--host", "127.0.0.1", "--port", port.ToString(), "-c", "4096", "--parallel", "1", "-t", Math.Clamp(Environment.ProcessorCount / 2, 1, 8).ToString(), "--jinja", "--reasoning-budget", "0" }) psi.ArgumentList.Add(a);
            var p = Process.Start(psi)!; _p = p; AssignProcessToJobObject(_job, p.Handle); string last = ""; p.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) last = e.Data; }; p.OutputDataReceived += (_, _) => { }; p.BeginErrorReadLine(); p.BeginOutputReadLine();
            for (var t = Stopwatch.StartNew(); ;)
            {
                ct.ThrowIfCancellationRequested(); if (p.HasExited) throw new InvalidOperationException("The built-in AI stopped while starting. " + last); if (t.Elapsed > TimeSpan.FromSeconds(90)) { Stop(); throw new InvalidOperationException("The built-in AI took too long to start."); }
                try { using var r = await _http.GetAsync(url + "/health", ct).ConfigureAwait(false); if (r.IsSuccessStatusCode) break; } catch (HttpRequestException) { }
                await Task.Delay(150, ct).ConfigureAwait(false);
            }
            _base = url;
        }
        catch { if (_base.Length == 0) Stop(); throw; }
        finally { _one.Release(); _idle.Change(TimeSpan.FromMinutes(10), Timeout.InfiniteTimeSpan); }
    }
    public async IAsyncEnumerable<string> Stream(IReadOnlyList<(string Role, string Text)> messages, [EnumeratorCancellation] CancellationToken ct)
    {
        Interlocked.Increment(ref _busy);
        try { await Start(ct).ConfigureAwait(false); await foreach (var x in ChatCompletions.Stream(_http, _base + "/v1", _key, null, messages, false, ct).ConfigureAwait(false)) yield return x; }
        finally { Interlocked.Decrement(ref _busy); _idle.Change(TimeSpan.FromMinutes(10), Timeout.InfiniteTimeSpan); }
    }
    public void Stop() { var p = _p; _p = null; _base = ""; if (p != null) { try { if (!p.HasExited) p.Kill(); } catch (InvalidOperationException) { } p.Dispose(); } }
    public void Dispose() { _idle.Dispose(); Stop(); }
}

/// <summary>Uses the built-in AI, or the one the user connected.</summary>
public sealed class AiRouter(Brain brain, ChatCompletions external, Func<Settings> settings) : IAi
{
    // A half-finished connection to another AI should not leave the user without answers.
    bool BuiltIn(Settings s) => s.AiProvider == "builtin" || s.AiProvider != "off" && brain.Ready && ChatCompletions.Problem(s) != null;
    public string? Problem() { var s = settings(); return !BuiltIn(s) ? ChatCompletions.Problem(s) : brain.Ready ? null : !brain.EngineReady ? "This PC’s processor can’t run the built-in AI." : "My AI isn’t downloaded yet."; }
    public string? Describe() => !BuiltIn(settings()) ? external.Describe() : brain.Ready ? Brain.Name + " · on this PC" : null;
    public IAsyncEnumerable<string> StreamAsync(IReadOnlyList<(string Role, string Text)> m, CancellationToken ct) => BuiltIn(settings()) ? brain.Stream(m, ct) : external.StreamAsync(m, ct);
}
