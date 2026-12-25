using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Jarvis.App.Platform;
using Jarvis.Core;
using Forms = System.Windows.Forms;

namespace Jarvis.App.Ui;

public partial class MainWindow : Window
{
    readonly Session _s; readonly MainViewModel _vm; readonly OrbLoop _orb; Hotkey? _hot; Compact? _compact; Forms.NotifyIcon? _tray; bool _quit, _full, _trayHint; WindowState _was; readonly List<string> _typed = []; int _at;

    public MainWindow(Session s)
    {
        InitializeComponent(); _s = s; DataContext = _vm = new(s, Dispatcher);
        _orb = new(Dispatcher, s.Meter, s.PickQuality()) { Target = () => _compact?.IsVisible == true ? _compact.Hud : Hud };
        s.Assistant.StateChanged += st => { _orb.State = st; _orb.Nudge(); }; s.Changed += Sync; Sync();
        s.TranscriptToEdit += t => { Reveal(); Command.Text = t; Command.CaretIndex = t.Length; Command.Focus(); };
        s.Assistant.Alert += (_, _) => Dispatcher.BeginInvoke(() => { System.Media.SystemSounds.Exclamation.Play(); if (!IsActive && WindowState != WindowState.Minimized && IsVisible) return; if (_tray != null && !IsVisible) _tray.ShowBalloonTip(8000, "J.A.R.V.I.S.", _vm.Alerts.FirstOrDefault() is { } a ? a.Title + ": " + a.Text : "Time’s up", Forms.ToolTipIcon.Info); });
        s.Gate.Changed += p => Dispatcher.BeginInvoke(() => { if (p == null) return; Reveal(); CancelBtn.Focus(); });
        s.Assistant.EntryAdded += e => { if (e.Links.Count > 0 || e.Text.Contains('\n') || e.Text.Length > 200) Dispatcher.BeginInvoke(() => _vm.DrawerOpen = true); };
        _vm.Entries.CollectionChanged += (_, _) => Dispatcher.BeginInvoke(Scroll.ScrollToEnd, System.Windows.Threading.DispatcherPriority.Background);

        Command.PreviewKeyDown += OnCommandKey; Send.Click += (_, _) => Submit();
        Talk.PreviewMouseLeftButtonDown += (_, e) => { Talk.CaptureMouse(); _s.BeginTalk(); e.Handled = true; }; Talk.PreviewMouseLeftButtonUp += (_, _) => { Talk.ReleaseMouseCapture(); _s.EndTalk(); }; Talk.LostMouseCapture += (_, _) => _s.EndTalk();
        Talk.PreviewKeyDown += (_, e) => { if (e.Key is Key.Space or Key.Enter) { if (!e.IsRepeat) _s.BeginTalk(); e.Handled = true; } }; Talk.PreviewKeyUp += (_, e) => { if (e.Key is Key.Space or Key.Enter) { _s.EndTalk(); e.Handled = true; } };
        StopBtn.Click += (_, _) => StopAll(); ReplayBtn.Click += (_, _) => _ = _s.Assistant.Submit("repeat that"); MuteBtn.Click += (_, _) => _s.SetMuted(!_s.Muted); HistoryBtn.Click += (_, _) => _vm.DrawerOpen = !_vm.DrawerOpen; DrawerClose.Click += (_, _) => _vm.DrawerOpen = false; SettingsBtn.Click += (_, _) => OpenSettings();
        ApproveBtn.Click += (_, _) => { if (_vm.Pending is { } p) _ = _s.Assistant.ConfirmPending(p.Id); }; CancelBtn.Click += (_, _) => { if (_vm.Pending is { } p) _s.Assistant.CancelPending(p.Id); }; AiGet.Click += (_, _) => _ = _s.DownloadBrain(); AiNo.Click += (_, _) => _s.DeclineBrain(); VoiceGet.Click += (_, _) => _ = _s.DownloadNatural(); VoiceNo.Click += (_, _) => _s.DeclineNatural(); PrivacyBtn.Click += (_, _) => _s.Pc.OpenUrl("ms-settings:privacy-microphone");
        MinBtn.Click += (_, _) => WindowState = WindowState.Minimized; MaxBtn.Click += (_, _) => { if (_full) Fullscreen(); else WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; }; CloseBtn.Click += (_, _) => Close(); CompactBtn.Click += (_, _) => ShowCompact();
        PreviewKeyDown += OnKey; StateChanged += (_, _) => { Root.Margin = new(WindowState == WindowState.Maximized && !_full ? 7 : 0); Sync(); }; IsVisibleChanged += (_, _) => Sync(); SizeChanged += (_, _) => Fit(); _vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MainViewModel.DrawerOpen)) Fit(); }; Loaded += (_, _) => { Fit(); Command.Focus(); };
        // Tell the drawing code when another window fully covers this one or the monitor scale changes.
        DpiChanged += (_, _) => Hud.Layout(); SourceInitialized += (_, _) => Native();
    }
    void Native()
    {
        var h = new WindowInteropHelper(this).Handle; _hot = new(h); HwndSource.FromHwnd(h)!.AddHook((nint _, int m, nint w, nint _, ref bool done) => { if (m == 0x312 && w == 1) { _hot.OnMessage(); done = true; } return 0; });
        _hot.Down += _s.BeginTalk; _hot.Up += _s.EndTalk; BindHotkey();
        _tray = new() { Text = "J.A.R.V.I.S.", Visible = true, Icon = new System.Drawing.Icon(Application.GetResourceStream(new Uri("/Assets/jarvis.ico", UriKind.Relative)).Stream, 32, 32) }; _tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) Reveal(); };
        var m = new Forms.ContextMenuStrip(); m.Items.Add("Open", null, (_, _) => Reveal()); m.Items.Add("Floating orb", null, (_, _) => ShowCompact()); var mute = new Forms.ToolStripMenuItem("Mute microphone", null, (_, _) => _s.SetMuted(!_s.Muted)); m.Items.Add(mute); m.Items.Add("Stop speaking", null, (_, _) => StopAll()); m.Items.Add("Settings", null, (_, _) => { Reveal(); OpenSettings(); }); m.Items.Add(new Forms.ToolStripSeparator()); m.Items.Add("Quit", null, (_, _) => Quit()); m.Opening += (_, _) => mute.Checked = _s.Muted; _tray.ContextMenuStrip = m;
        _tray.BalloonTipClicked += (_, _) => Reveal();
    }
    void BindHotkey()
    {
        if (_hot is { } h && !h.Set(_s.Settings.Hotkey))
        {   // Another app owns this key: move to the first free one and say so.
            var taken = _s.Settings.Hotkey; var free = Hotkey.Choices.Keys.FirstOrDefault(k => k != taken && h.Set(k));
            if (free != null) { _s.Settings.Hotkey = free; _s.Save(); }
            _vm.Caption = free != null ? $"{taken} is used by another app, so the talk key is now {free}." : $"{taken} is taken by another app. Choose a different talk key in Settings.";
        }
        Talk.ToolTip = $"Hold to talk ({_s.Settings.Hotkey})";
    }

    void Sync()
    {
        if (_orb is null) return; bool mini = _compact?.IsVisible == true;
        _orb.Muted = _s.Muted; _orb.Still = _s.Settings.ReducedMotion || !SystemParameters.ClientAreaAnimation; _orb.PixelCap = mini ? 260 : int.MaxValue; _orb.Visible = mini || IsVisible && WindowState != WindowState.Minimized; _orb.Nudge();
    }
    void Fit()
    {
        double w = ActualWidth, free = _vm.DrawerOpen ? w - 2 * 368 : w - 220;   // keep the controls clear of the history drawer
        Corners.Margin = new(26, 44, 26, w < 1060 ? 76 : 26);
        CommandBox.Width = Math.Clamp(free - 258, 200, 430); CaptionText.MaxWidth = _vm.DrawerOpen ? Math.Clamp(free, 300, 720) : Math.Clamp(w - 540, 300, 720); Wordmark.FontSize = ActualHeight < 600 ? 20 : ActualHeight > 950 ? 32 : 25;
    }
    public void Reveal() { _compact?.Hide(); Show(); if (WindowState == WindowState.Minimized) WindowState = _was == WindowState.Minimized ? WindowState.Normal : _was; Activate(); Sync(); }
    void ShowCompact() { if (_compact is null) { _compact = new(_s); _compact.Restore += Reveal; _compact.IsVisibleChanged += (_, _) => Sync(); } _was = WindowState; Hide(); _compact.Show(); Sync(); }
    void Fullscreen() { _full = !_full; if (_full) { _was = WindowState; WindowState = WindowState.Normal; WindowStyle = WindowStyle.None; WindowState = WindowState.Maximized; Root.Margin = new(0); } else { WindowStyle = WindowStyle.SingleBorderWindow; WindowState = _was; } }
    void StopAll() { _s.CancelRecognition(); _s.Assistant.Interrupt(); }

    void Submit() { var t = Command.Text.Trim(); if (t.Length == 0) return; Command.Clear(); if (_typed.LastOrDefault() != t) _typed.Add(t); _at = _typed.Count; _ = _s.Assistant.Submit(t); }
    void OnCommandKey(object o, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { Submit(); e.Handled = true; }
        else if (e.Key is Key.Up or Key.Down && _typed.Count > 0) { _at = Math.Clamp(_at + (e.Key == Key.Up ? -1 : 1), 0, _typed.Count); Command.Text = _at < _typed.Count ? _typed[_at] : ""; Command.CaretIndex = Command.Text.Length; e.Handled = true; }
    }
    void OnKey(object o, KeyEventArgs e)
    {
        bool c = Keyboard.Modifiers == ModifierKeys.Control; e.Handled = true;
        if (e.Key == Key.Escape) { if (_s.Assistant.State is AssistantState.Speaking or AssistantState.Thinking || _s.Speech.Speaking) StopAll(); else if (_vm.Pending is { } p) _s.Assistant.CancelPending(p.Id); else if (_vm.DrawerOpen) _vm.DrawerOpen = false; else if (_full) Fullscreen(); }
        else if (e.Key == Key.F11) Fullscreen(); else if (c && e.Key == Key.M) _s.SetMuted(!_s.Muted); else if (c && e.Key == Key.H) _vm.DrawerOpen = !_vm.DrawerOpen; else if (c && e.Key == Key.OemComma) OpenSettings(); else e.Handled = false;
    }
    void OpenSettings()
    {
        var w = new SettingsWindow(_s, _orb.Quality.Name) { Owner = this };
        if (w.ShowDialog() == true) { _orb.Quality = _s.PickQuality(); BindHotkey(); Sync(); _vm.Refresh(); }
        if (w.HistoryCleared) _vm.Entries.Clear();
    }
    void DismissAlert(object o, RoutedEventArgs e) { if (((FrameworkElement)o).DataContext is AlertItem a) _vm.Alerts.Remove(a); }
    void OpenLink(object o, RoutedEventArgs e)
    {
        if (((FrameworkElement)o).DataContext is not Link l) return;
        try { if (l.Target == "jarvis:settings") OpenSettings(); else if (l.Target == "jarvis:brain") _ = _s.DownloadBrain(); else if (l.Target.StartsWith("http")) _s.Pc.OpenUrl(l.Target); else _s.Pc.OpenPath(l.Target); } catch (Exception x) { _vm.Caption = x.Message; }
    }
    void Quit() { _quit = true; Close(); }
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_quit && _s.Settings.CloseToTray) { e.Cancel = true; Hide(); if (!_trayHint) { _trayHint = true; _tray?.ShowBalloonTip(5000, "J.A.R.V.I.S. is still running", "Timers keep going. Right-click the tray icon to quit.", Forms.ToolTipIcon.None); } return; }
        base.OnClosing(e); _tray?.Dispose(); _hot?.Dispose(); _orb.Dispose(); _compact?.Close(); Application.Current.Shutdown();
    }
}

/// <summary>A small always-on-top orb. Drag to move, click to open, hold the right button's menu for more.</summary>
public sealed class Compact : Window
{
    public Hud Hud { get; } = new() { Compact = true }; public event Action? Restore;
    public Compact(Session s)
    {
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ResizeMode = ResizeMode.NoResize; Width = Height = 150; Title = "J.A.R.V.I.S. orb"; Cursor = Cursors.Hand;
        var a = SystemParameters.WorkArea; Left = a.Right - 174; Top = a.Bottom - 174;
        var g = new Grid { ToolTip = $"Click to open · Hold {s.Settings.Hotkey} to talk", Children = { new System.Windows.Shapes.Ellipse { Fill = new SolidColorBrush(Color.FromArgb(0xD8, 2, 5, 9)), Margin = new(4) }, Hud } }; Content = g;
        Point down = default; MouseLeftButtonDown += (_, e) => { down = new(Left, Top); DragMove(); if (Math.Abs(Left - down.X) + Math.Abs(Top - down.Y) < 4) Restore?.Invoke(); }; KeyDown += (_, e) => { if (e.Key is Key.Enter or Key.Space) Restore?.Invoke(); };
        ContextMenu = new(); void Add(string t, Action f) { var i = new MenuItem { Header = t }; i.Click += (_, _) => f(); ContextMenu.Items.Add(i); } Add("Open", () => Restore?.Invoke()); Add("Mute or unmute microphone", () => s.SetMuted(!s.Muted)); Add("Stop speaking", s.Assistant.Interrupt);
    }
}
