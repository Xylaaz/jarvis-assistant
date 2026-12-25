using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Threading;
using Jarvis.Core;

namespace Jarvis.App.Ui;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Set<T>(ref T f, T v, [CallerMemberName] string? n = null) { if (EqualityComparer<T>.Default.Equals(f, v)) return; f = v; PropertyChanged?.Invoke(this, new(n)); }
}
public sealed record AlertItem(string Title, string Text);

public sealed class MainViewModel : Observable
{
    readonly Session _s; readonly Dispatcher _ui; DateTime _noticeUntil; string _status = "";
    string _clock = "", _date = "", _mic = "", _micSub = "", _cpu = "", _ram = "", _timer = "", _timerSub = "", _caption = "", _state = ""; double _cpuV; bool _hasCpu, _hasTimer, _muted, _drawer, _permission; PendingAction? _pending; string _left = "";
    public string Clock { get => _clock; set => Set(ref _clock, value); } public string Date { get => _date; set => Set(ref _date, value); }
    public string Mic { get => _mic; set => Set(ref _mic, value); } public string MicSub { get => _micSub; set => Set(ref _micSub, value); }
    public string Cpu { get => _cpu; set => Set(ref _cpu, value); } public double CpuValue { get => _cpuV; set => Set(ref _cpuV, value); } public string Ram { get => _ram; set => Set(ref _ram, value); } public bool HasCpu { get => _hasCpu; set => Set(ref _hasCpu, value); }
    public string TimerText { get => _timer; set => Set(ref _timer, value); } public string TimerSub { get => _timerSub; set => Set(ref _timerSub, value); } public bool HasTimer { get => _hasTimer; set => Set(ref _hasTimer, value); }
    public string Caption { get => _caption; set => Set(ref _caption, value); } public string StateText { get => _state; set => Set(ref _state, value); }
    public bool Muted { get => _muted; set => Set(ref _muted, value); } public bool DrawerOpen { get => _drawer; set => Set(ref _drawer, value); } public bool NeedsPermission { get => _permission; set => Set(ref _permission, value); }
    public PendingAction? Pending { get => _pending; set => Set(ref _pending, value); } public string SecondsLeft { get => _left; set => Set(ref _left, value); }
    bool _offerAi; string _aiText = ""; public bool OfferAi { get => _offerAi; set => Set(ref _offerAi, value); } public string OfferAiText { get => _aiText; set => Set(ref _aiText, value); }
    bool _offer; string _offerText = "", _offerBtn = ""; public bool OfferVoice { get => _offer; set => Set(ref _offer, value); } public string OfferText { get => _offerText; set => Set(ref _offerText, value); } public string OfferButton { get => _offerBtn; set => Set(ref _offerBtn, value); }
    public ObservableCollection<Entry> Entries { get; } = []; public ObservableCollection<AlertItem> Alerts { get; } = [];

    public MainViewModel(Session s, Dispatcher ui)
    {
        _s = s; _ui = ui;
        if (s.Settings.KeepHistory) foreach (var h in s.Store.History(60)) Entries.Add(new(h.Who, h.Text, h.At, []));
        s.Assistant.EntryAdded += e => On(() => { Entries.Add(e); if (Entries.Count > 300) Entries.RemoveAt(0); });
        s.Assistant.Caption += t => On(() => { _status = t; _noticeUntil = default; Caption = Tail(t); });
        s.Assistant.StateChanged += _ => On(Refresh); s.Changed += Refresh; s.Second += () => On(Refresh);
        s.Assistant.Alert += (a, b) => On(() => Alerts.Insert(0, new(a, b)));
        s.Gate.Changed += p => On(() => { Pending = p; Refresh(); });
        s.Notice += t => On(() => { Caption = t; _noticeUntil = DateTime.UtcNow.AddSeconds(8); });
        Refresh();
    }
    void On(Action a) => _ui.BeginInvoke(a);
    /// <summary>The caption shows the newest part of a long streaming reply; the drawer keeps all of it.</summary>
    static string Tail(string t) { t = t.ReplaceLineEndings("  "); return t.Length <= 210 ? t : "…" + t[(t.IndexOf(' ', t.Length - 200) + 1)..]; }

    public void Refresh()
    {
        var now = DateTime.Now; Clock = Durations.At(now, "T"); Date = now.ToString("ddd d MMM", CultureInfo.CurrentCulture);
        var set = _s.Settings; Muted = _s.Muted; NeedsPermission = _s.MicProblem != null && _s.MicProblemIsPermission;
        (Mic, MicSub) = _s.Muted ? ("Muted", "Microphone released") : _s.MicProblem != null ? ("Unavailable", "Typing still works") : _s.Downloading is { } d ? ($"{d * 100:0}%", "Downloading speech recognition") : !set.MicEnabled ? ("Off", "Hold the talk button to set up")
            : _s.Talking ? ("Listening", "Release to send") : _s.WakeActive ? ("Say “Hey Jarvis”", "Or hold " + set.Hotkey) : ("Ready", "Hold " + set.Hotkey);
        OfferAi = _s.OfferBrain; OfferAiText = _s.BrainDownloading is { } b ? $"Downloading… {b * 100:0}%. You can keep using JARVIS." : "Lets me answer any question, free and on this PC. It’s a one-time 1.3 GB download from huggingface.co.";
        OfferVoice = _s.OfferNatural; OfferText = _s.NaturalDownloading is { } v ? $"Downloading… {v * 100:0}%. You can keep using JARVIS." : $"A clear, human-sounding voice that runs on this PC. It’s a one-time {NaturalVoices.ModelMegabytes} MB download from huggingface.co. Until then I use a Windows voice.";
        OfferButton = _s.NaturalDownloading is null ? "Download" : "Downloading"; 
        var st = _s.Pc.Stats(); HasCpu = st.Cpu != null; if (st.Cpu is { } c) { Cpu = $"{c:0}%"; CpuValue = c; } Ram = $"{st.RamUsedGb:0.0} of {st.RamTotalGb:0} GB memory";
        var t = _s.Timers.Items; HasTimer = t.Count > 0; if (t.Count > 0) { var f = t[0]; TimerText = Durations.Clock(f.Due - DateTimeOffset.UtcNow); TimerSub = (f.Label.Length > 0 ? f.Label : "Timer") + (t.Count > 1 ? $"  +{t.Count - 1} more" : ""); }
        if (Pending is { } p) SecondsLeft = $"Expires in {Math.Max(0, (int)Math.Ceiling((p.Expires - DateTimeOffset.UtcNow).TotalSeconds))} s";
        if (_noticeUntil != default && DateTime.UtcNow > _noticeUntil) { _noticeUntil = default; Caption = ""; }
        StateText = Pending != null ? "Waiting for your approval" : _s.Assistant.State switch { AssistantState.Listening => "Listening", AssistantState.Thinking => "Thinking", AssistantState.Speaking => "Speaking", _ => _s.Muted ? "Microphone muted" : _s.Ai.Describe() is { } ai ? "Ready  ·  " + ai : "Ready  ·  local commands" };
    }
}
