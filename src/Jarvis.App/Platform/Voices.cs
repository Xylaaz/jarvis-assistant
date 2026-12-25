using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security;
using Jarvis.Core;

namespace Jarvis.App.Platform;

/// <summary>Windows voices through the SAPI COM interface: both classic voices and the newer ones from Settings › Speech.</summary>
public sealed class WindowsVoices : IDisposable
{
    readonly BlockingCollection<Action> _jobs = []; readonly Thread _t; dynamic? _voice; readonly Dictionary<string, object> _tokens = [];
    public IReadOnlyList<InstalledVoice> Installed { get; private set; } = [];
    public WindowsVoices() { _t = new Thread(() => { foreach (var j in _jobs.GetConsumingEnumerable()) j(); }) { IsBackground = true, Name = "Voices" }; _t.SetApartmentState(ApartmentState.STA); _t.Start(); }
    Task<T> Run<T>(Func<T> f) { var c = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously); _jobs.Add(() => { try { c.SetResult(f()); } catch (Exception e) { c.SetException(e); } }); return c.Task; }

    public Task<IReadOnlyList<InstalledVoice>> Refresh() => Run(() =>
    {
        var l = new List<InstalledVoice>(); _tokens.Clear();
        foreach (var cat in new[] { @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Speech_OneCore\Voices", @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Speech\Voices", @"HKEY_CURRENT_USER\SOFTWARE\Microsoft\Speech\Voices" })
            try
            {
                dynamic c = Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpObjectTokenCategory", true)!)!; c.SetId(cat, false);
                dynamic toks = c.EnumerateTokens();
                for (int i = 0; i < (int)toks.Count; i++)
                {
                    dynamic t = toks.Item(i); string id = t.Id, name = t.GetDescription(0); string A(string k) { try { return (string)t.GetAttribute(k); } catch { return ""; } }
                    var locale = ""; try { locale = CultureInfo.GetCultureInfo(int.Parse(A("Language").Split(';')[0], NumberStyles.HexNumber)).Name; } catch (Exception) { }
                    if (_tokens.TryAdd(id, t)) l.Add(new(id, name, locale, A("Gender")));
                }
            }
            catch (Exception) { /* this voice family is not present on the PC */ }
        // The same voice can be registered in both families; keep the first (newer) one.
        Installed = [.. l.GroupBy(v => v.Name.Replace(" Desktop", "").Split(" - ")[0]).Select(g => g.First()).OrderBy(v => v.Name)];
        return Installed;
    });

    public Task<PcmClip?> Synth(string text, InstalledVoice voice, RoleVoice cfg, CancellationToken ct) => Run<PcmClip?>(() =>
    {
        ct.ThrowIfCancellationRequested();
        _voice ??= Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpVoice", true)!)!;
        dynamic ms = Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpMemoryStream", true)!)!;
        const int rate = 22050; ms.Format.Type = 22;                 // 22.05 kHz, 16-bit, mono
        _voice.AllowAudioOutputFormatChangesOnNextSet = false;
        _voice.AudioOutputStream = ms; _voice.Voice = (dynamic)_tokens[voice.Id];
        _voice.Rate = Math.Clamp((int)Math.Round(10 * Math.Log(cfg.WordsPerMinute / 165.0, 3)), -10, 10);
        _voice.Speak($"<pitch absmiddle=\"{Math.Clamp(cfg.Pitch, -10, 10)}\">{SecurityElement.Escape(text)}</pitch>", 8);   // 8 = the text is SAPI XML
        var b = (byte[])ms.GetData(); var s = new short[b.Length / 2]; Buffer.BlockCopy(b, 0, s, 0, s.Length * 2);
        return new(s, rate);
    });
    public void Dispose() => _jobs.CompleteAdding();
}

/// <summary>Chooses the provider for each role. Falls back to a Windows voice if the hosted one is not usable.</summary>
public sealed class Synth(WindowsVoices windows, NaturalVoice natural, Func<Settings> settings, HttpClient http) : ISynth
{
    public const string KeyName = "elevenlabs";
    readonly Dictionary<string, PcmClip> _said = []; readonly Queue<string> _order = new();
    /// <summary>Short phrases are remembered, so repeated replies start instantly.</summary>
    public async Task<PcmClip?> SynthAsync(string text, Role role, CancellationToken ct)
    {
        var c = settings().Voices[role]; var key = $"{c.Provider}|{natural.Ready}|{c.VoiceId}|{c.WordsPerMinute}|{c.Pitch}|{role}|{text}"; if (text.Length > 90) return await Make(text, role, ct).ConfigureAwait(false);
        lock (_said) if (_said.TryGetValue(key, out var hit)) return hit;
        var clip = await Make(text, role, ct).ConfigureAwait(false);
        if (clip != null) lock (_said) if (_said.TryAdd(key, clip)) { _order.Enqueue(key); if (_order.Count > 60) _said.Remove(_order.Dequeue()); }
        return clip;
    }
    async Task<PcmClip?> Make(string text, Role role, CancellationToken ct)
    {
        var s = settings(); var cfg = s.Voices[role];
        if (cfg.Provider == "elevenlabs" && s.AllowRemote && cfg.VoiceId.Length > 0 && Secrets.Read(KeyName) is { } key)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, $"https://api.elevenlabs.io/v1/text-to-speech/{Uri.EscapeDataString(cfg.VoiceId)}/stream?output_format=pcm_22050") { Content = JsonContent.Create(new { text, model_id = "eleven_flash_v2_5" }) };
            req.Headers.Add("xi-api-key", key);
            using var res = await http.SendAsync(req, ct).ConfigureAwait(false);
            if (!res.IsSuccessStatusCode) throw new HttpRequestException($"The voice service answered with error {(int)res.StatusCode}.");
            var b = await res.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false); var pcm = new short[b.Length / 2]; Buffer.BlockCopy(b, 0, pcm, 0, pcm.Length * 2); return new(pcm, 22050);
        }
        if (cfg.Provider == "natural" && natural.Ready)
            try { return await natural.Synth(text, NaturalVoices.IndexOf(cfg.VoiceId, role), NaturalVoices.Speed(cfg.WordsPerMinute), ct).ConfigureAwait(false); }
            catch (Exception e) when (e is InvalidOperationException or DllNotFoundException or BadImageFormatException or EntryPointNotFoundException) { natural.LastError = e.Message; }
        if (cfg.Provider != "windows") cfg = new RoleVoice { Provider = "windows", Language = cfg.Language, WordsPerMinute = cfg.WordsPerMinute, Pitch = cfg.Pitch, Volume = cfg.Volume };
        if (windows.Installed.Count == 0) await windows.Refresh().ConfigureAwait(false);
        var v = VoiceCast.Resolve(role, cfg, windows.Installed, out _);
        if (v is null) return null;
        try { return await windows.Synth(text, v, cfg, ct).ConfigureAwait(false); }
        catch (Exception e) when (e is not OperationCanceledException && windows.Installed.FirstOrDefault(x => x.Id != v.Id && x.Id.Contains(@"\Speech\Voices")) is { } other)
        { return await windows.Synth(text, other, cfg, ct).ConfigureAwait(false); }   // a damaged voice should not silence Jarvis
    }
}
