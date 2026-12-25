using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Threading;
using Jarvis.App.Platform;
using Jarvis.Core;
using Microsoft.Win32;

namespace Jarvis.App;

/// <summary>Owns every service and the microphone rules: hold to talk, wake phrase, mute and echo prevention.</summary>
public sealed class Session : IDisposable
{
    readonly string _settingsPath; readonly Dispatcher _ui; readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(20) }; readonly Timer _tick; readonly object _mic = new();
    public Settings Settings { get; private set; } public string DataDir { get; } public string AppDir { get; } = AppContext.BaseDirectory;
    public Store Store { get; } public TimerService Timers { get; } public ApprovalGate Gate { get; } public SpeechQueue Speech { get; } public Assistant Assistant { get; } public Desktop Pc { get; } = new(); public WindowsVoices Voices { get; } = new(); public Whisper Whisper { get; } public NaturalVoice Natural { get; } public Brain Brain { get; } public LevelMeter Meter { get; } = new(); public IAi Ai { get; } public CueLibrary Cues { get; }
    public double RamGb { get; } = Desktop.RamGb(); public int GpuTier { get; } = RenderCapability.Tier >> 16;
    public bool Muted { get; private set; } public string? MicProblem { get; private set; } public bool MicProblemIsPermission { get; private set; } public double? Downloading { get; private set; } public bool Talking { get; private set; } public bool WakeActive => _wake != null;
    public event Action? Changed; public event Action<string>? TranscriptToEdit; public event Action<string>? Notice; public event Action? Second;
    Microphone? _talk, _wake; readonly List<short> _rec = []; EndpointDetector _ends = new(Microphone.Rate); DateTime _followUntil; int _wakeBusy; CancellationTokenSource _stt = new();

    public Session(string data, Dispatcher ui)
    {
        DataDir = data; _ui = ui; _settingsPath = Path.Combine(data, "settings.json"); Settings = Settings.Load(_settingsPath);
        Store = new(Path.Combine(data, "jarvis.db")); Timers = new(Store, TimeProvider.System); Gate = new(TimeProvider.System);
        Cues = new(Path.Combine(data, "voices"), Path.Combine(AppDir, "voices"));
        Natural = new(AppDir, data); Speech = new(new Synth(Voices, Natural, () => Settings, _http), new Speaker(Meter), Cues, () => Settings);
        Brain = new(AppDir, data, _http); Ai = new AiRouter(Brain, new ChatCompletions(_http, () => Settings, () => Secrets.Read("ai")), () => Settings); Whisper = new(AppDir, data, _http);
        Assistant = new(Store, Timers, Gate, Speech, Pc, Ai, () => Settings, Save, TimeProvider.System);
        int n = 0; _tick = new(_ => { try { Timers.Tick(); Gate.Tick(); if (++n % 4 == 0) { Pc.SampleCpu(); Second?.Invoke(); } } catch (ObjectDisposedException) { } });
    }
    public Quality PickQuality() => Quality.Pick(Settings.Quality, Environment.ProcessorCount, RamGb, GpuTier, Desktop.OnBattery());
    public SpeechModels.Model Model => SpeechModels.Pick(Settings.SpeechModel, Environment.ProcessorCount, RamGb);
    public bool VoiceReady => Whisper.Ready(Model);
    void Raise() => _ui.BeginInvoke(() => Changed?.Invoke());

    public void Start()
    {
        _tick.Change(0, 250); Timers.Restore();
        if (Settings.StartupSpeech) Speech.SayCue("ready");
        if (!Settings.AskFirst) { if (OfferNatural) _ = DownloadNatural(); else Warm(); if (OfferBrain) _ = DownloadBrain(); } else Warm(); RefreshWake();
    }
    void Warm() { var v = Settings.Voices[Settings.ActiveRole]; if (Settings.VoiceReplies && v.Provider == "natural") _ = Natural.Warm(NaturalVoices.All[NaturalVoices.IndexOf(v.VoiceId, Settings.ActiveRole)].British); }
    public void Save() => Settings.Save(_settingsPath);
    public void Apply(Settings s)
    {
        bool login = s.StartWithWindows != Settings.StartWithWindows; Settings = s; Save(); if (login) SetStartup(s.StartWithWindows);
        MicProblem = null; RefreshWake(); Raise();
    }
    static void SetStartup(bool on) { using var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"); if (on) k.SetValue("JARVIS", $"\"{Environment.ProcessPath}\" --tray"); else k.DeleteValue("JARVIS", false); }

    public void SetMuted(bool m) { Muted = m; if (m) { StopTalk(false); } RefreshWake(); Raise(); }

    // ---- hold to talk ----
    public void BeginTalk()
    {
        if (Talking) return;
        if (Muted) { Notice?.Invoke("The microphone is muted. Unmute it to talk."); return; }
        if (!Settings.MicEnabled && !Settings.AskFirst) { Settings.MicEnabled = true; Save(); }
        if (!Settings.MicEnabled)
        {
            Gate.Request("Turn on voice?", Microphone.Devices().FirstOrDefault() ?? "Default microphone", "Jarvis opens the microphone only while you hold the talk button. " + (VoiceReady ? "Speech is recognised on this PC." : $"Speech is recognised on this PC, using a one-time {Model.Megabytes} MB download from huggingface.co."), "Turn on", () => "mic", () => { Settings.MicEnabled = true; Save(); if (!VoiceReady) _ = DownloadModel(); Raise(); return Task.FromResult(VoiceReady ? "Voice is on. Hold the key and speak." : "Voice is on. I’m downloading speech recognition now."); });
            return;
        }
        if (!Whisper.EngineReady) { Notice?.Invoke("The speech engine is missing from this copy of JARVIS. Typing still works."); return; }
        if (!VoiceReady) { if (Downloading is null) _ = DownloadModel(); Notice?.Invoke("Speech recognition is still downloading. Typing works meanwhile."); return; }
        Assistant.BeginListening(); CloseWake();
        lock (_mic)
        {
            _rec.Clear();
            try { _talk = new(Settings.MicDevice, b => { lock (_rec) { if (_rec.Count < Microphone.Rate * 60) _rec.AddRange(b); } Meter.Push(b, Microphone.Rate); }); Talking = true; MicProblem = null; }
            catch (MicException e) { MicProblem = e.Message; MicProblemIsPermission = e.Permission; Assistant.EndListening(); Notice?.Invoke(e.Message); }
        }
        Raise();
    }
    public void EndTalk() => StopTalk(true);
    void StopTalk(bool use)
    {
        if (!Talking) return; Talking = false; lock (_mic) { _talk?.Dispose(); _talk = null; } Meter.Clear(); Raise();
        short[] s; lock (_rec) s = [.. _rec];
        if (!use || s.Length < Microphone.Rate / 4) { Assistant.EndListening(); RefreshWake(); return; }
        _ = Recognise(s);
    }
    public void CancelRecognition() { _stt.Cancel(); _stt = new(); }
    async Task Recognise(short[] s)
    {
        var ct = _stt.Token; Notice?.Invoke("Transcribing…");
        try
        {
            var text = await Whisper.Transcribe(s, Model, ct); Assistant.EndListening();
            if (!text.Any(char.IsLetterOrDigit)) Assistant.NotHeard(); else if (Settings.EditTranscript) { _ = _ui.BeginInvoke(() => TranscriptToEdit?.Invoke(text)); Notice?.Invoke("Check the text, then press Enter."); } else await Assistant.Submit(text);
        }
        catch (OperationCanceledException) { Assistant.EndListening(); }
        catch (Exception e) { Assistant.EndListening(); Notice?.Invoke(e.Message); }
        RefreshWake();
    }

    // ---- wake phrase ----
    void CloseWake() { lock (_mic) { _wake?.Dispose(); _wake = null; } }
    public void RefreshWake()
    {
        bool want = Settings.WakeWord && Settings.MicEnabled && !Muted && !Talking && VoiceReady;
        lock (_mic)
        {
            if (!want) CloseWake();
            else if (_wake is null)
                try { _ends = new(Microphone.Rate); _wake = new(Settings.MicDevice, OnWakeBlock); MicProblem = null; }
                catch (MicException e) { MicProblem = e.Message; MicProblemIsPermission = e.Permission; }
        }
        Raise();
    }
    void OnWakeBlock(short[] b)
    {
        // While Jarvis is speaking, what the microphone hears is Jarvis.
        if (Speech.Speaking) { _ends.Reset(); return; }
        if (_ends.Push(b) is not { } u || Interlocked.Exchange(ref _wakeBusy, 1) == 1) return;
        _ = Task.Run(async () =>
        {
            try
            {
                var text = await Whisper.Transcribe(u, Model, _stt.Token); if (Talking || Speech.Speaking) return;
                bool follow = DateTime.UtcNow < _followUntil, woke = Router.HasWake(text); if (!woke && !follow || !text.Any(char.IsLetterOrDigit)) return;
                _followUntil = default; if (woke && Router.Parse(text, DateTimeOffset.Now) is Greeting) { Assistant.Interrupt(); Assistant.Say("Yes?"); await Speech.Idle(); _followUntil = DateTime.UtcNow.AddSeconds(8); }
                else await Assistant.Submit(text);
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { Notice?.Invoke(e.Message); }
            finally { Interlocked.Exchange(ref _wakeBusy, 0); }
        });
    }

    public async Task DownloadModel(IProgress<double>? extra = null, CancellationToken ct = default)
    {
        if (Downloading != null) return; Downloading = 0; Raise(); int last = -1;
        try { await Whisper.Download(Model, new Report(p => { Downloading = p; extra?.Report(p); int pc = (int)(p * 100); if (pc != last) { last = pc; Raise(); } }), ct); Downloading = null; Notice?.Invoke($"Speech recognition is ready. Hold {Settings.Hotkey} and speak."); }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidDataException or OperationCanceledException or UnauthorizedAccessException) { Downloading = null; Notice?.Invoke("The speech download didn’t finish. " + e.Message); }
        RefreshWake();
    }
    public double? NaturalDownloading { get; private set; } CancellationTokenSource _voiceDl = new();
    /// <summary>True while the main voice is set to natural but its model is not on this PC yet.</summary>
    public bool OfferNatural => NaturalDownloading != null || Natural.EngineReady && !Natural.Ready && !Settings.NaturalVoiceDeclined && Settings.VoiceReplies && Settings.Voices[Settings.ActiveRole].Provider == "natural";
    public async Task DownloadNatural()
    {
        if (NaturalDownloading != null || Natural.Ready) return; NaturalDownloading = 0; _voiceDl = new(); Settings.NaturalVoiceDeclined = false; Save(); Raise(); int last = -1;
        try
        {
            await Downloader.Get(_http, NaturalVoices.ModelUrl, NaturalVoices.ModelSha256, NaturalVoices.ModelMegabytes, Natural.ModelPath, NaturalVoices.ModelMetadata(), new Report(p => { NaturalDownloading = p; int pc = (int)(p * 100); if (pc != last) { last = pc; Raise(); } }), _voiceDl.Token);
            NaturalDownloading = null; Raise(); Assistant.Say("The new voice is ready. This is how I sound now.");
        }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidDataException or OperationCanceledException or UnauthorizedAccessException) { NaturalDownloading = null; Notice?.Invoke(e is OperationCanceledException ? "Voice download cancelled." : "The voice download didn’t finish. " + e.Message); Raise(); }
    }
    public double? BrainDownloading { get; private set; } CancellationTokenSource _brainDl = new();
    public bool OfferBrain => BrainDownloading != null || Settings.AiProvider == "builtin" && Brain.EngineReady && !Brain.Ready && !Settings.BuiltInAiDeclined;
    public async Task DownloadBrain()
    {
        if (BrainDownloading != null || Brain.Ready) return; BrainDownloading = 0; _brainDl = new(); Settings.BuiltInAiDeclined = false; Settings.AiProvider = "builtin"; Save(); Raise(); int last = -1;
        try { await Downloader.Get(_http, Brain.Url, Brain.Sha256, Brain.Megabytes, Brain.ModelPath, null, new Report(p => { BrainDownloading = p; int pc = (int)(p * 100); if (pc != last) { last = pc; Raise(); } }), _brainDl.Token); BrainDownloading = null; Raise(); Assistant.Say("My AI is ready. Ask me anything."); }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidDataException or OperationCanceledException or UnauthorizedAccessException) { BrainDownloading = null; Notice?.Invoke(e is OperationCanceledException ? "AI download paused. It continues from there next time." : "The AI download stopped. " + e.Message); Raise(); }
    }
    public void DeclineBrain() { if (BrainDownloading != null) _brainDl.Cancel(); Settings.BuiltInAiDeclined = true; Save(); Raise(); }
    public void DeclineNatural() { if (NaturalDownloading != null) _voiceDl.Cancel(); Settings.NaturalVoiceDeclined = true; Save(); Raise(); }
    sealed class Report(Action<double> f) : IProgress<double> { void IProgress<double>.Report(double v) => f(v); }

    public Settings CloneSettings() { var s = JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(Settings, Settings.Json), Settings.Json)!; s.Apps = new(s.Apps, StringComparer.OrdinalIgnoreCase); return s; }
    public ISynth PreviewSynth(Func<Settings> s) => new Synth(Voices, Natural, s, _http);
    public void Dispose() { _tick.Dispose(); Speech.Cancel(); lock (_mic) { _talk?.Dispose(); } CloseWake(); _stt.Cancel(); _brainDl.Cancel(); _voiceDl.Cancel(); Voices.Dispose(); Natural.Dispose(); Brain.Dispose(); Store.Dispose(); }
}
