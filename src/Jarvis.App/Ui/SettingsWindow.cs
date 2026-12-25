using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Jarvis.App.Platform;
using Jarvis.Core;

namespace Jarvis.App.Ui;

/// <summary>Edits a copy of the settings; nothing changes until Save.</summary>
public sealed class SettingsWindow : Window
{
    readonly Session _s; readonly Settings _e; readonly ContentControl _page = new(); readonly StackPanel _nav = new() { Width = 170, Margin = new(14, 18, 10, 14) }; readonly CancellationTokenSource _life = new(); CancellationTokenSource _preview = new(); Microphone? _test; readonly LevelMeter _meter = new(); readonly PasswordBox _aiKey = new(), _voiceKey = new(); readonly string _quality;
    public bool HistoryCleared { get; private set; }
    Brush R(string k) => (Brush)FindResource(k);

    public SettingsWindow(Session s, string quality)
    {
        _s = s; _quality = quality; _e = s.CloneSettings(); Title = "JARVIS settings"; Width = 820; Height = 620; MinWidth = 640; MinHeight = 420; Background = new SolidColorBrush(Color.FromRgb(6, 13, 19)); Foreground = R("Ice"); FontFamily = (FontFamily)FindResource("Sans"); FontSize = 13; WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false; UseLayoutRounding = true;
        var save = new Button { Content = "Save", Style = (Style)FindResource("Primary"), MinWidth = 96, IsDefault = true }; var cancel = new Button { Content = "Cancel", MinWidth = 96, Margin = new(0, 0, 10, 0), IsCancel = true };
        save.Click += (_, _) => { try { SaveKey("ai", _aiKey); SaveKey(Synth.KeyName, _voiceKey); _s.Apply(_e); DialogResult = true; } catch (Exception x) { MessageBox.Show(this, x.Message, "Couldn’t save"); } };
        var foot = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(20, 12, 20, 16), Children = { cancel, save } }; DockPanel.SetDock(foot, Dock.Bottom); DockPanel.SetDock(_nav, Dock.Left);
        Content = new DockPanel { Children = { foot, _nav, new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = new Border { Padding = new(14, 18, 26, 20), Child = _page } } } };
        foreach (var (n, f) in new (string, Func<UIElement>)[] { ("General", General), ("Voices", VoicesPage), ("Microphone", Mic), ("AI answers", AiPage), ("Apps and folders", Apps), ("Privacy and data", Privacy) })
        { var b = new Button { Content = n, HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new(0, 0, 0, 4), Background = Brushes.Transparent, BorderBrush = Brushes.Transparent }; b.Click += (_, _) => Go(b, f); _nav.Children.Add(b); }
        Go((Button)_nav.Children[0], General);
        Closed += (_, _) => { _life.Cancel(); _preview.Cancel(); StopTest(); };
    }
    static void SaveKey(string n, PasswordBox b) { if (b.Password.Length > 0) Secrets.Write(n, b.Password.Trim()); }
    void Go(Button b, Func<UIElement> f) { StopTest(); foreach (Button x in _nav.Children) { x.Background = x == b ? R("Hover") : Brushes.Transparent; x.FontWeight = x == b ? FontWeights.SemiBold : FontWeights.Normal; } _page.Content = f(); }

    // ---- small builders ----
    static StackPanel Col(params UIElement[] c) { var p = new StackPanel { MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left, Width = 560 }; foreach (var x in c) p.Children.Add(x); return p; }
    TextBlock H(string t) => new() { Text = t, FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new(0, 0, 0, 12) };
    TextBlock Sub(string t) => new() { Text = t, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new(0, 18, 0, 6) };
    TextBlock Note(string t) => new() { Text = t, TextWrapping = TextWrapping.Wrap, Foreground = R("Dim"), Margin = new(0, 2, 0, 8), FontSize = 12.5 };
    CheckBox Toggle(string label, string path) { var c = new CheckBox { Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap } }; c.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(path) { Source = _e, Mode = BindingMode.TwoWay }); System.Windows.Automation.AutomationProperties.SetName(c, label); return c; }
    FrameworkElement Row(string label, FrameworkElement c) { var g = new Grid { Margin = new(0, 5, 0, 5) }; g.ColumnDefinitions.Add(new() { Width = new(170) }); g.ColumnDefinitions.Add(new()); var t = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap }; System.Windows.Automation.AutomationProperties.SetName(c, label); Grid.SetColumn(c, 1); g.Children.Add(t); g.Children.Add(c); return g; }
    TextBox Text(object src, string path) { var t = new TextBox { VerticalAlignment = VerticalAlignment.Center }; t.SetBinding(TextBox.TextProperty, new Binding(path) { Source = src, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged }); return t; }
    ComboBox Pick<T>(IEnumerable<(string Label, T Value)> items, T current, Action<T> set)
    { var c = new ComboBox(); foreach (var (l, v) in items) { var i = new ComboBoxItem { Content = l, Tag = v }; c.Items.Add(i); if (EqualityComparer<T>.Default.Equals(v, current)) c.SelectedItem = i; } c.SelectionChanged += (_, _) => { if (c.SelectedItem is ComboBoxItem i) set((T)i.Tag!); }; return c; }
    FrameworkElement Slide(double min, double max, double v, Func<double, string> show, Action<double> set) { var d = new DockPanel(); var t = new TextBlock { Text = show(v), Width = 86, TextAlignment = TextAlignment.Right, Foreground = R("Dim") }; DockPanel.SetDock(t, Dock.Right); var s = new Slider { Minimum = min, Maximum = max, Value = v, IsSnapToTickEnabled = true, TickFrequency = 1, VerticalAlignment = VerticalAlignment.Center }; s.ValueChanged += (_, _) => { set(s.Value); t.Text = show(s.Value); }; d.Children.Add(t); d.Children.Add(s); return d; }
    Button Btn(string t, Action a) { var b = new Button { Content = t, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(0, 6, 8, 4) }; b.Click += (_, _) => a(); return b; }

    UIElement General() => Col(H("General"), Note("JARVIS version " + Settings.AppVersion),
        Row("What should Jarvis call you?", Text(_e, nameof(Settings.UserName))),
        Row("Hold-to-talk key", Pick(Hotkey.Choices.Keys.Select(k => (k, k)), _e.Hotkey, v => _e.Hotkey = v)),
        Row("Animation quality", Pick([("Automatic", "auto"), ("Low: least CPU", "low"), ("Balanced", "balanced"), ("High", "high")], _e.Quality, v => _e.Quality = v)),
        Note($"This PC: {Environment.ProcessorCount} CPU threads, {_s.RamGb:0} GB memory, {(_s.GpuTier == 2 ? "graphics acceleration on" : "no full graphics acceleration")}. Running at {_quality.ToLowerInvariant()} quality. Automatic also steps down by itself if drawing is slow, and drawing stops when the window is hidden."),
        Toggle("Ask before opening apps, closing windows, moving files or powering down", nameof(Settings.AskFirst)), Note("Off means Jarvis acts straight away. Shut down and restart still wait 10 seconds so you can say “cancel”."),
        Row("Chess level", Pick(Enum.GetValues<ChessLevel>().Select(l => (l.ToString(), l)), _e.ChessLevel, v => _e.ChessLevel = v)), Toggle("Reduce motion: no rotation or flashes", nameof(Settings.ReducedMotion)), Toggle("Speak a greeting at startup", nameof(Settings.StartupSpeech)), Toggle("Keep running in the tray when closed, so timers still ring", nameof(Settings.CloseToTray)), Toggle("Start with Windows", nameof(Settings.StartWithWindows)));

    UIElement VoicesPage()
    {
        var host = new StackPanel(); void Fill()
        {
            host.Children.Clear(); var inst = _s.Voices.Installed; var distinct = new HashSet<string>();
            foreach (var e in VoiceCast.Entries) if (_e.Voices[e.Role].Provider == "windows" && VoiceCast.Resolve(e.Role, _e.Voices[e.Role], inst, out _) is { } v) distinct.Add(v.Id);
            var nat = _s.Natural; if (nat.EngineReady && !nat.Ready) { host.Children.Add(Note(_s.NaturalDownloading is { } nd ? $"Downloading the natural voices: {nd * 100:0}%" : $"The natural voices need a one-time {NaturalVoices.ModelMegabytes} MB download from huggingface.co. Windows voices are used until then.")); if (_s.NaturalDownloading is null) host.Children.Add(Btn("Download natural voices", () => { _ = _s.DownloadNatural(); Fill(); })); }
            else if (nat.Ready) host.Children.Add(Note(nat.LastError is { } le ? "The natural voice had a problem, so a Windows voice was used: " + le : $"{NaturalVoices.All.Length} natural voices are installed and run on this PC."));
            if (_e.Voices.Values.Any(v => v.Provider == "windows")) host.Children.Add(Note(inst.Count == 0 ? "Windows reports no installed voices, so replies appear as captions only. Add one in Windows Settings under Time & language › Speech."
                : distinct.Count == 1 && _e.Voices.Values.All(v => v.Provider == "windows") ? $"All three roles currently share one voice: {inst.First(v => distinct.Contains(v.Id)).Name}. Add more in Windows Settings under Time & language › Speech, then refresh." : $"{inst.Count} Windows voices found. These are the real names of the voices installed on this PC."));
            var bar = new WrapPanel(); bar.Children.Add(Btn("Add Windows voices", () => _s.Pc.OpenUrl("ms-settings:speech"))); bar.Children.Add(Btn("Refresh list", async () => { await _s.Voices.Refresh(); Fill(); })); host.Children.Add(bar);
            foreach (var e in VoiceCast.Entries) host.Children.Add(RoleCard(e, inst, Fill));
        }
        Fill(); _ = Load(); async Task Load() { try { await _s.Voices.Refresh(); if (!_life.IsCancellationRequested) Fill(); } catch (Exception) { } }
        _voiceKey.ToolTip = "Leave empty to keep the saved key"; if (_voiceKey.Parent is Panel old) old.Children.Remove(_voiceKey);
        return Col(H("Voices"), Toggle("Speak replies aloud", nameof(Settings.VoiceReplies)), Toggle("Ensemble: Ellis assists, Mira briefs, Rowan handles alerts", nameof(Settings.Ensemble)),
            Row("When not in ensemble", Pick(VoiceCast.Entries.Select(e => ($"{e.Role} speaks everything", e.Role)), _e.ActiveRole, v => _e.ActiveRole = v)), host,
            Sub("Optional ElevenLabs voices"), Note("Uses your own ElevenLabs account and voice IDs. Every spoken reply for that role is sent to elevenlabs.io, and your plan is charged. Also turn on “Allow sending data off this PC” under AI answers."), Row("ElevenLabs API key", _voiceKey), Note(Secrets.Read(Synth.KeyName) != null ? "A key is saved in Windows Credential Manager." : "No key saved."));
    }
    UIElement RoleCard(CastEntry e, IReadOnlyList<InstalledVoice> inst, Action refill)
    {
        var cfg = _e.Voices[e.Role]; var use = VoiceCast.Resolve(e.Role, cfg, inst, out bool missing); var status = Note("");
        async void Preview(string line)
        {
            _preview.Cancel(); _preview = new(); var ct = _preview.Token; status.Text = "Preparing…";
            try { var c = await _s.PreviewSynth(() => _e).SynthAsync(SpeechText.ForSpeech(line), e.Role, ct); if (c is null) { status.Text = "No voice is available to play."; return; } status.Text = "Playing"; await new Speaker(_meter).PlayAsync(c, cfg.Volume, ct); status.Text = ""; }
            catch (OperationCanceledException) { status.Text = ""; }
            catch (Exception x) { status.Text = x.Message; }
        }
        var p = new StackPanel(); p.Children.Add(new TextBlock { Text = $"{e.Role}: {e.Title.ToLowerInvariant()}", FontSize = 15, FontWeight = FontWeights.SemiBold }); p.Children.Add(Note(e.Direction));
        p.Children.Add(Row("Provider", Pick([("Natural voice (on this PC)", "natural"), ("Windows voice", "windows"), ("ElevenLabs", "elevenlabs")], cfg.Provider, v => { cfg.Provider = v; cfg.VoiceId = ""; refill(); })));
        if (cfg.Provider == "natural") { p.Children.Add(Row("Voice", Pick(NaturalVoices.All.Select(v => (v.Name, v.Id)), NaturalVoices.All[NaturalVoices.IndexOf(cfg.VoiceId, e.Role)].Id, v => cfg.VoiceId = v))); p.Children.Add(Row("Speed", Slide(110, 220, cfg.WordsPerMinute, v => $"~{v:0} wpm", v => cfg.WordsPerMinute = (int)v))); }
        else if (cfg.Provider == "elevenlabs") p.Children.Add(Row("Voice ID from your account", Text(cfg, nameof(RoleVoice.VoiceId))));
        else
        {
            var items = new List<(string, string)> { ("Automatic" + (use != null && cfg.VoiceId == "" ? $": {use.Name}" : ""), "") }; items.AddRange(inst.Select(v => ($"{v.Name}  ·  {v.Locale}", v.Id))); if (missing && cfg.VoiceId != "") items.Add(("Missing voice (no longer installed)", cfg.VoiceId));
            p.Children.Add(Row("Voice", Pick(items, cfg.VoiceId, v => cfg.VoiceId = v))); if (missing && cfg.VoiceId != "") p.Children.Add(new TextBlock { Text = $"The saved voice isn’t installed any more. Using {use?.Name ?? "captions only"} instead.", Foreground = R("Amber"), TextWrapping = TextWrapping.Wrap });
            p.Children.Add(Row("Pitch", Slide(-10, 10, cfg.Pitch, v => v.ToString("+0;-0;0"), v => cfg.Pitch = (int)v)));
            p.Children.Add(Row("Speed", Slide(90, 240, cfg.WordsPerMinute, v => $"~{v:0} wpm", v => cfg.WordsPerMinute = (int)v)));
        }
        p.Children.Add(Row("Volume", Slide(10, 100, cfg.Volume, v => $"{v:0}%", v => cfg.Volume = (int)v)));
        p.Children.Add(new WrapPanel { Children = { Btn("Preview", () => Preview(VoiceCast.Preview)), Btn("Audition line", () => Preview(e.Audition)), Btn("Stop", () => _preview.Cancel()) } }); p.Children.Add(status);
        return new Border { Background = R("Field"), BorderBrush = R("Line"), BorderThickness = new(1), CornerRadius = new(7), Padding = new(16, 12, 16, 8), Margin = new(0, 10, 0, 0), Child = p };
    }

    void StopTest() { _test?.Dispose(); _test = null; _meter.Clear(); }
    UIElement Mic()
    {
        var bar = new ProgressBar { Height = 8, Maximum = 1, Background = R("Line"), Foreground = R("Cyan"), BorderThickness = new(0), Margin = new(0, 8, 0, 4) }; var state = Note("The test shows a live level. Nothing is recorded or saved."); Button test = null!;
        var clock = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) }; clock.Tick += (_, _) => { bar.Value = _test is null ? 0 : _meter.Now; if (_test is null) clock.Stop(); };
        test = Btn("Test microphone", () => { if (_test != null) { StopTest(); test.Content = "Test microphone"; state.Text = "Microphone released."; return; } try { _test = new(_e.MicDevice, b => _meter.Push(b, Microphone.Rate)); state.Text = "Listening on " + _test.Device; test.Content = "Stop test"; clock.Start(); } catch (MicException x) { state.Text = x.Message; } });
        var m = _s.Model; var dl = Note(""); void Say() => dl.Text = !_s.Whisper.EngineReady ? "The speech engine is missing from this copy of JARVIS." : _s.Downloading is { } d ? $"Downloading: {d * 100:0}%" : _s.VoiceReady ? $"Installed: whisper.cpp with the {m.Name} model. Speech never leaves this PC." : $"Not installed yet: a one-time {m.Megabytes} MB download from huggingface.co, checked against its published fingerprint."; Say();
        void Upd() => Say(); _s.Changed += Upd; Closed += (_, _) => _s.Changed -= Upd;
        return Col(H("Microphone"), Toggle("Use the microphone", nameof(Settings.MicEnabled)), Row("Device", Pick(new[] { ("Windows default", "") }.Concat(Microphone.Devices().Select(d => (d, d))), _e.MicDevice, v => { _e.MicDevice = v; StopTest(); test.Content = "Test microphone"; })), test, bar, state,
            Sub("Speech recognition"), dl, _s.VoiceReady ? new Grid() : Btn("Download now", () => { if (_s.Downloading is null) _ = _s.DownloadModel(); }), Row("Model", Pick([("Automatic for this PC", "auto"), ("Tiny: fastest, 78 MB", "tiny.en"), ("Base: more accurate, 148 MB", "base.en")], _e.SpeechModel, v => _e.SpeechModel = v)),
            System.Runtime.Intrinsics.X86.Avx2.IsSupported ? new Grid() : Note("This CPU may be too old for the bundled speech engine (it lacks AVX2)."),
            Toggle("Let me check what was heard before it is sent", nameof(Settings.EditTranscript)), Toggle("Listen for “Hey Jarvis”", nameof(Settings.WakeWord)), Note("This keeps the microphone open. Anything that sounds like speech is recognised on this PC and dropped unless it starts with “Hey Jarvis”. It uses more CPU while people are talking."));
    }

    UIElement AiPage()
    {
        if (_aiKey.Parent is Panel old) old.Children.Remove(_aiKey); _aiKey.ToolTip = "Leave empty to keep the saved key"; var url = Text(_e, nameof(Settings.AiUrl)); var info = Note(""); void Say() => info.Text = _e.AiProvider == "builtin" ? (_s.Brain.Ready ? $"{Brain.Name} is installed. Questions stay on this PC. It uses about 2 GB of memory while answering and frees it after 10 quiet minutes." : _s.Brain.EngineReady ? "Needs a one-time 1.3 GB download. Save, then use the card on the main screen." : "This PC’s processor can’t run the built-in AI.") : _e.AiProvider == "off" ? "Timers, apps, notes and PC controls work without AI." : ChatCompletions.IsLocal(_e.AiUrl) ? "Questions stay on this PC." : $"What leaves this PC: your question, the last few turns, your name and the time{(_e.ShareMemories ? ", plus saved memories" : "")}. It goes to {(Uri.TryCreate(_e.AiUrl, UriKind.Absolute, out var u) ? u.Host : "the address above")}. Tokens, emails and IP addresses are removed first."; url.TextChanged += (_, _) => Say(); Say();
        var share = Toggle("Include my saved memories in remote questions", nameof(Settings.ShareMemories)); share.Click += (_, _) => Say(); var test = Note("");
        return Col(H("AI answers"), Note("The built-in AI needs no setup. It’s small, so it can get facts wrong, and it can’t see today’s news. To use another one, such as Ollama or a hosted service, choose it here and fill in the address and model."),
            Row("Provider", Pick([("Built in (runs on this PC)", "builtin"), ("Off", "off"), ("On this PC (Ollama, LM Studio)", "local"), ("Hosted service", "hosted")], _e.AiProvider, v => { _e.AiProvider = v; if (v == "local" && !ChatCompletions.IsLocal(_e.AiUrl)) url.Text = "http://localhost:11434/v1"; if (v == "hosted" && ChatCompletions.IsLocal(_e.AiUrl)) url.Text = "https://"; Say(); })), Row("Address", url), Row("Model", Text(_e, nameof(Settings.AiModel))), Row("API key (hosted only)", _aiKey), Note(Secrets.Read("ai") != null ? "A key is saved in Windows Credential Manager." : "Keys are stored in Windows Credential Manager, never in files."),
            Toggle("Allow sending data off this PC", nameof(Settings.AllowRemote)), share, info,
            Btn("Test connection", async () => { if (_e.AiProvider == "builtin") { test.Text = "Asking…"; try { using var c = CancellationTokenSource.CreateLinkedTokenSource(_life.Token); c.CancelAfter(100000); if (!_s.Brain.Ready) { test.Text = "The built-in AI isn’t downloaded yet."; return; } var a = ""; await foreach (var x in _s.Brain.Stream([("user", "Reply with one short friendly sentence.")], c.Token)) a += x; test.Text = "It answered: " + a.Trim(); } catch (Exception x) { test.Text = "No answer. " + x.Message; } return; }
            if (ChatCompletions.Problem(_e) is { } p) { test.Text = p; return; } test.Text = "Asking…"; try { using var http = new System.Net.Http.HttpClient(); using var ct = CancellationTokenSource.CreateLinkedTokenSource(_life.Token); ct.CancelAfter(60000); var r = ""; await foreach (var x in new ChatCompletions(http, () => _e, () => _aiKey.Password.Length > 0 ? _aiKey.Password : Secrets.Read("ai")).StreamAsync([("user", "Reply with one short friendly sentence.")], ct.Token)) r += x; test.Text = "It answered: " + r.Trim(); } catch (Exception x) { test.Text = "No answer. " + x.Message; } }), test,
            Btn("Delete saved keys", () => { Secrets.Write("ai", null); Secrets.Write(Synth.KeyName, null); test.Text = "Saved keys deleted."; }));
    }

    UIElement ListOf(IEnumerable<(string Label, Action Remove)> items, string empty, Action refresh)
    { var p = new StackPanel(); int n = 0; foreach (var (l, r) in items) { n++; var d = new DockPanel { Margin = new(0, 3, 0, 3) }; var b = new Button { Content = "Remove", Padding = new(10, 3, 10, 3) }; b.Click += (_, _) => { r(); refresh(); }; DockPanel.SetDock(b, Dock.Right); d.Children.Add(b); d.Children.Add(new TextBlock { Text = l, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, ToolTip = l }); p.Children.Add(d); } if (n == 0) p.Children.Add(Note(empty)); return p; }
    UIElement Apps()
    {
        var a = new ContentControl(); var f = new ContentControl(); var plug = new TextBox { Text = _e.PluginsFolder }; plug.TextChanged += (_, _) => _e.PluginsFolder = plug.Text.Trim(); var log = new TextBox { Text = _e.ServerLog }; log.TextChanged += (_, _) => _e.ServerLog = log.Text.Trim();
        void Fill() { a.Content = ListOf(_e.Apps.OrderBy(x => x.Key).Select(x => (x.Key, (Action)(() => _e.Apps.Remove(x.Key)))), "None yet. The first time you ask for an app, Jarvis shows what it found and asks.", Fill); f.Content = ListOf(_e.SearchFolders.Select(x => (x, (Action)(() => _e.SearchFolders.Remove(x)))), "None yet. File search only looks in folders you add here.", Fill); } Fill();
        return Col(H("Apps and folders"), Sub("Apps Jarvis may open without asking"), a, Sub("Folders Jarvis may search"), f, Btn("Add folder", async () => { if (await _s.Pc.PickFolder("Choose a folder Jarvis may search") is { } p && !_e.SearchFolders.Contains(p)) { _e.SearchFolders.Add(p); Fill(); } }),
            Sub("Minecraft workspace"), Row("Plugins folder", plug), Btn("Choose folder", async () => { if (await _s.Pc.PickFolder("Choose your plugins folder") is { } p) plug.Text = p; }), Row("Server log", log), Btn("Choose log", async () => { if (await _s.Pc.PickFile("Choose a server log", "Logs (*.log;*.txt)|*.log;*.txt") is { } p) log.Text = p; }), Note("Logs are summarised on this PC."));
    }
    UIElement Privacy()
    {
        var done = Note(""); var mem = new ContentControl(); void Fill() => mem.Content = ListOf(_s.Store.List(true).Select(m => (m.Text, (Action)(() => _s.Store.Remove(true, m.Id)))), "Nothing saved. Say “remember that…” to add something.", Fill); Fill();
        bool Sure(string q) => MessageBox.Show(this, q, "JARVIS", MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) == MessageBoxResult.OK;
        return Col(H("Privacy and data"), Toggle("Privacy mode: don’t read private details aloud", nameof(Settings.PrivacyMode)), Toggle("Keep conversation history on this PC", nameof(Settings.KeepHistory)), Note("Microphone audio is never kept. It’s written to a temporary file for recognition and deleted straight away."),
            new WrapPanel { Children = { Btn("Export my data", () => { var d = new Microsoft.Win32.SaveFileDialog { FileName = "jarvis-export.json", Filter = "JSON|*.json" }; if (d.ShowDialog(this) == true) { File.WriteAllText(d.FileName, _s.Store.Export()); done.Text = "Exported."; } }), Btn("Delete history", () => { if (!Sure("Delete all conversation history? This can’t be undone.")) return; _s.Store.ClearHistory(); _s.Assistant.ForgetContext(); HistoryCleared = true; done.Text = "History deleted."; }), Btn("Delete all notes", () => { if (!Sure("Delete every note? This can’t be undone.")) return; _s.Store.Clear(false); done.Text = "Notes deleted."; }), Btn("Open data folder", () => _s.Pc.OpenPath(_s.DataDir)) } }, done, Sub("What Jarvis remembers"), mem);
    }
}
