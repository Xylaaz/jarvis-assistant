using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using Jarvis.Core;

namespace Jarvis.App.Platform;

/// <summary>Local speech recognition with whisper.cpp. Audio is written to a temporary file and deleted right after use.</summary>
public sealed class Whisper(string appDir, string dataDir, HttpClient http)
{
    readonly SemaphoreSlim _one = new(1);
    string Exe => Path.Combine(appDir, "whisper", "whisper-cli.exe");
    public string ModelPath(SpeechModels.Model m) => Path.Combine(dataDir, "models", "ggml-" + m.Name + ".bin");
    public bool EngineReady => File.Exists(Exe);
    public bool Ready(SpeechModels.Model m) => EngineReady && File.Exists(ModelPath(m));

    public Task Download(SpeechModels.Model m, IProgress<double> progress, CancellationToken ct) => Downloader.Get(http, m.Url, m.Sha256, m.Megabytes, ModelPath(m), null, progress, ct);

    public async Task<string> Transcribe(short[] samples, SpeechModels.Model m, CancellationToken ct)
    {
        // Whisper needs a little over a second of audio.
        if (samples.Length < Microphone.Rate * 5 / 4) Array.Resize(ref samples, Microphone.Rate * 5 / 4);
        var wav = Path.Combine(Path.GetTempPath(), $"jarvis-{Guid.NewGuid():N}.wav");
        await _one.WaitAsync(ct);
        try
        {
            await File.WriteAllBytesAsync(wav, new PcmClip(samples, Microphone.Rate).ToWav(), ct);
            var psi = new ProcessStartInfo(Exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 };
            foreach (var a in new[] { "-m", ModelPath(m), "-f", wav, "-l", "en", "-nt", "-np", "-nf", "-bs", "1", "-bo", "1", "-ac", Math.Clamp(samples.Length * 50 / Microphone.Rate + 128, 512, 1500).ToString(), "-t", SpeechModels.Threads(Environment.ProcessorCount).ToString(), "--prompt", "Hey Jarvis, set a timer for ten minutes. Jarvis, open Chrome. Cancel that timer. What's two plus two?" }) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi)!; using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct); limit.CancelAfter(TimeSpan.FromSeconds(45));
            try
            {
                var err = p.StandardError.ReadToEndAsync(limit.Token); var text = await p.StandardOutput.ReadToEndAsync(limit.Token); await p.WaitForExitAsync(limit.Token);
                if (p.ExitCode != 0) throw new InvalidOperationException("Speech recognition stopped unexpectedly (code " + p.ExitCode + "). " + (await err).Split('\n').LastOrDefault(l => l.Trim().Length > 0)?.Trim());
                return Regex.Replace(Regex.Replace(text, @"\[[^\]]*\]|\([^)]*\)|♪", ""), @"\s+", " ").Trim();
            }
            catch (OperationCanceledException) { try { p.Kill(true); } catch (InvalidOperationException) { } throw; }
        }
        finally { _one.Release(); try { File.Delete(wav); } catch (IOException) { } }
    }
}
