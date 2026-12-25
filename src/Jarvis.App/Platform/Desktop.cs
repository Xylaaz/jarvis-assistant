using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using Jarvis.Core;

namespace Jarvis.App.Platform;

/// <summary>Windows Credential Manager. Keys never reach settings files, history or logs.</summary>
public static class Secrets
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Cred { public uint Flags, Type; public string Target; public string? Comment; public long Written; public uint Size; public nint Blob; public uint Persist, AttrCount; public nint Attr; public string? Alias; public string User; }
    [DllImport("advapi32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CredWriteW(ref Cred c, uint f);
    [DllImport("advapi32", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CredReadW(string t, uint type, uint f, out nint c);
    [DllImport("advapi32", CharSet = CharSet.Unicode)] static extern bool CredDeleteW(string t, uint type, uint f);
    [DllImport("advapi32")] static extern void CredFree(nint p);
    static string T(string n) => "JARVIS/" + n;
    public static string? Read(string name)
    {
        if (!CredReadW(T(name), 1, 0, out var p)) return null;
        try { var c = Marshal.PtrToStructure<Cred>(p); return c.Size == 0 ? null : Marshal.PtrToStringUni(c.Blob, (int)c.Size / 2); } finally { CredFree(p); }
    }
    public static void Write(string name, string? value)
    {
        if (string.IsNullOrEmpty(value)) { CredDeleteW(T(name), 1, 0); return; }
        var b = Marshal.StringToCoTaskMemUni(value);
        try { var c = new Cred { Type = 1, Target = T(name), Size = (uint)value.Length * 2, Blob = b, Persist = 2, User = "JARVIS" }; if (!CredWriteW(ref c, 0)) throw new InvalidOperationException("Windows Credential Manager refused to save the key."); }
        finally { Marshal.ZeroFreeCoTaskMemUnicode(b); }
    }
}

public sealed class Desktop : IDesktop
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class DeviceEnumerator;
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IEnumerator { void EnumAudioEndpoints(int f, int s, out nint c); void GetDefaultAudioEndpoint(int flow, int role, out IDevice d); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface IDevice { void Activate(ref Guid iid, int ctx, nint p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEndpointVolume { void _1(nint a); void _2(nint a); void _3(out uint c); void _4(float v, ref Guid g); void SetScalar(float v, ref Guid g); void _5(out float v); void GetScalar(out float v); void _6(uint c, float v, ref Guid g); void _7(uint c, float v, ref Guid g); void _8(uint c, out float v); void _9(uint c, out float v); void SetMute([MarshalAs(UnmanagedType.Bool)] bool m, ref Guid g); void GetMute([MarshalAs(UnmanagedType.Bool)] out bool m); }
    static IEndpointVolume Endpoint()
    {
        try { ((IEnumerator)new DeviceEnumerator()).GetDefaultAudioEndpoint(0, 1, out var d); var id = typeof(IEndpointVolume).GUID; d.Activate(ref id, 23, 0, out var o); return (IEndpointVolume)o; }
        catch (COMException) { throw new InvalidOperationException("No speaker or headphones are available."); }
    }
    static Guid _ctx = Guid.NewGuid();
    public int Volume { get { Endpoint().GetScalar(out var v); return (int)Math.Round(v * 100); } set { var e = Endpoint(); e.SetScalar(Math.Clamp(value, 0, 100) / 100f, ref _ctx); if (value > 0) e.SetMute(false, ref _ctx); } }
    public bool Muted { get { Endpoint().GetMute(out var m); return m; } set => Endpoint().SetMute(value, ref _ctx); }

    // ---- apps ----
    List<AppMatch>? _apps; DateTime _appsAt;
    static T Sta<T>(Func<T> f) { T r = default!; Exception? x = null; var t = new Thread(() => { try { r = f(); } catch (Exception e) { x = e; } }) { IsBackground = true }; t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join(); return x is null ? r : throw x; }
    /// <summary>Every app in the Start menu, including Store apps.</summary>
    public List<AppMatch> Apps()
    {
        if (_apps != null && DateTime.UtcNow - _appsAt < TimeSpan.FromMinutes(5)) return _apps;
        var l = new List<AppMatch>();
        try { l = Sta(() => { var r = new List<AppMatch>(); dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", true)!)!; dynamic items = sh.NameSpace("shell:AppsFolder").Items(); for (int i = 0; i < (int)items.Count; i++) { dynamic it = items.Item(i); r.Add(new((string)it.Name, "app:" + (string)it.Path)); } return r; }); }
        catch (Exception) { }
        if (l.Count == 0)
            foreach (var root in new[] { Environment.SpecialFolder.CommonStartMenu, Environment.SpecialFolder.StartMenu })
                if (Directory.Exists(Environment.GetFolderPath(root))) foreach (var f in Directory.EnumerateFiles(Environment.GetFolderPath(root), "*.lnk", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })) l.Add(new(Path.GetFileNameWithoutExtension(f), f));
        _apps = l; _appsAt = DateTime.UtcNow; return l;
    }
    static readonly Dictionary<string, string> Alias = new(StringComparer.OrdinalIgnoreCase) { ["vs code"] = "Visual Studio Code", ["vscode"] = "Visual Studio Code", ["code"] = "Visual Studio Code", ["chrome"] = "Google Chrome", ["edge"] = "Microsoft Edge", ["explorer"] = "File Explorer", ["cmd"] = "Command Prompt", ["command prompt"] = "Command Prompt", ["terminal"] = "Terminal", ["calc"] = "Calculator" };
    static string Norm(string s) => new([.. s.ToLowerInvariant().Where(char.IsLetterOrDigit)]);
    public AppMatch? FindApp(string name)
    {
        var apps = Apps(); var want = Norm(Alias.GetValueOrDefault(name.Trim(), name)); if (want.Length < 2) return null;
        AppMatch? Best(Func<string, bool> p) => apps.Where(a => p(Norm(a.Name)) && !Norm(a.Name).Contains("uninstall")).OrderBy(a => a.Name.Length).FirstOrDefault();
        return Best(n => n == want) ?? Best(n => n.StartsWith(want)) ?? (want.Length >= 4 ? Best(n => n.Contains(want)) : null);
    }
    static void Shell(string file, params string[] args) { var p = new ProcessStartInfo(file) { UseShellExecute = args.Length == 0 }; foreach (var a in args) p.ArgumentList.Add(a); Process.Start(p)?.Dispose(); }
    public void Launch(AppMatch a) { if (a.Target.StartsWith("app:")) Shell("explorer.exe", @"shell:AppsFolder\" + a.Target[4..]); else if (File.Exists(a.Target)) Shell(a.Target); else throw new FileNotFoundException($"{a.Name} is no longer installed."); }

    [DllImport("user32")] static extern bool PostMessageW(nint h, uint m, nint w, nint l);
    public IReadOnlyList<OpenWindow> FindWindows(string name)
    {
        var want = Norm(Alias.GetValueOrDefault(name.Trim(), name)); var r = new List<OpenWindow>(); if (want.Length < 2) return r;
        foreach (var p in Process.GetProcesses())
            using (p)
                try
                {
                    if (p.Id == Environment.ProcessId || p.MainWindowHandle == 0 || p.MainWindowTitle.Length == 0) continue;
                    var d = ""; try { d = p.MainModule?.FileVersionInfo.FileDescription ?? ""; } catch (Exception) { }
                    if (Norm(p.ProcessName) == Norm(name) || Norm(d) == want || Norm(d).StartsWith(want) || Norm(p.MainWindowTitle).EndsWith(want)) r.Add(new(p.Id, p.ProcessName, p.MainWindowTitle));
                }
                catch (InvalidOperationException) { }
        return r;
    }
    public void RequestClose(OpenWindow w) { try { using var p = Process.GetProcessById(w.ProcessId); if (p.ProcessName == w.Name && p.MainWindowHandle != 0) PostMessageW(p.MainWindowHandle, 0x10, 0, 0); } catch (ArgumentException) { } }

    [DllImport("shell32", CharSet = CharSet.Unicode)] static extern int SHGetKnownFolderPath(in Guid id, uint f, nint t, out nint p);
    public string? KnownFolder(string name)
    {
        var n = System.Text.RegularExpressions.Regex.Replace(name.Trim().ToLowerInvariant(), @"\s+(folder|directory)$", "");
        Environment.SpecialFolder? s = n switch { "documents" or "document" => Environment.SpecialFolder.MyDocuments, "desktop" => Environment.SpecialFolder.DesktopDirectory, "pictures" or "photos" => Environment.SpecialFolder.MyPictures, "music" => Environment.SpecialFolder.MyMusic, "videos" => Environment.SpecialFolder.MyVideos, "home" => Environment.SpecialFolder.UserProfile, _ => null };
        if (s is { } f) return name.Contains("photos") && !name.Contains("folder") ? null : Environment.GetFolderPath(f);
        if (n is "downloads" or "download" && SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, 0, out var p) == 0) { var r = Marshal.PtrToStringUni(p); Marshal.FreeCoTaskMem(p); return r; }
        return null;
    }
    static readonly HashSet<string> Runs = new(".exe .com .bat .cmd .ps1 .psm1 .vbs .vbe .js .jse .wsf .wsh .hta .msi .msp .scr .pif .lnk .url .reg .jar .cpl .msc .appref-ms .chm .py .pyw".Split(' '), StringComparer.OrdinalIgnoreCase);
    /// <summary>Opens folders and documents. Anything that could run code is shown in Explorer instead of started.</summary>
    public void OpenPath(string path)
    {
        if (Directory.Exists(path)) Shell("explorer.exe", path);
        else if (!File.Exists(path)) throw new FileNotFoundException("That file is no longer there.");
        else if (Runs.Contains(Path.GetExtension(path))) Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\""))?.Dispose();
        else Shell(path);
    }
    public void OpenUrl(string url) { if (Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme is "https" or "http" || url is "ms-settings:privacy-microphone" or "ms-settings:speech")) Shell(u.AbsoluteUri); else throw new InvalidOperationException("That link isn’t a web address."); }

    public void OpenInChrome(string url)
    {
        foreach (var root in new[] { Microsoft.Win32.Registry.CurrentUser, Microsoft.Win32.Registry.LocalMachine })
        { using var k = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe"); if (k?.GetValue("") is string exe && File.Exists(exe)) { Shell(exe, url); return; } }
        OpenUrl(url);
    }
    [DllImport("user32")] static extern void keybd_event(byte k, byte s, uint f, nint x);
    public void Media(MediaOp op) { byte k = op switch { MediaOp.Next => 0xB0, MediaOp.Previous => 0xB1, _ => 0xB3 }; keybd_event(k, 0, 1, 0); keybd_event(k, 0, 3, 0); }
    [DllImport("user32", SetLastError = true)] static extern bool LockWorkStation();
    [DllImport("powrprof", SetLastError = true)] static extern bool SetSuspendState(bool hib, bool force, bool noWake);
    public void Power(PowerOp op)
    {
        var exe = Path.Combine(Environment.SystemDirectory, "shutdown.exe");
        switch (op) { case PowerOp.Lock: LockWorkStation(); break; case PowerOp.Sleep: Task.Delay(1500).ContinueWith(_ => SetSuspendState(false, false, false)); break; case PowerOp.Shutdown: Shell(exe, "/s", "/t", "5"); break; case PowerOp.Restart: Shell(exe, "/r", "/t", "5"); break; }
    }

    // ---- stats ----
    [StructLayout(LayoutKind.Sequential)] struct Mem { public uint Len, Load; public ulong Total, Avail, a, b, c, d, e; }
    [StructLayout(LayoutKind.Sequential)] struct Batt { public byte Ac, Flag, Percent, Saver; public uint Life, Full; }
    [DllImport("kernel32")] static extern bool GlobalMemoryStatusEx(ref Mem m);
    [DllImport("kernel32")] static extern bool GetSystemPowerStatus(out Batt b);
    [DllImport("kernel32")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    long _idle, _total; double? _cpu; readonly object _cpuGate = new();
    /// <summary>Call about once a second; CPU use is measured between calls.</summary>
    public double? SampleCpu()
    {
        lock (_cpuGate)
        {
            if (!GetSystemTimes(out var i, out var k, out var u)) return _cpu = null;
            long t = k + u, dt = t - _total, di = i - _idle; bool first = _total == 0; _total = t; _idle = i;
            return _cpu = first || dt <= 0 ? _cpu : Math.Clamp(100.0 * (dt - di) / dt, 0, 100);
        }
    }
    public static double RamGb() { var m = new Mem { Len = (uint)Marshal.SizeOf<Mem>() }; return GlobalMemoryStatusEx(ref m) ? m.Total / 1073741824.0 : 8; }
    public static bool OnBattery() => GetSystemPowerStatus(out var b) && b.Ac == 0;
    public Snapshot Stats()
    {
        var m = new Mem { Len = (uint)Marshal.SizeOf<Mem>() }; GlobalMemoryStatusEx(ref m); GetSystemPowerStatus(out var b); const double G = 1073741824.0;
        var d = DriveInfo.GetDrives().Where(x => x.DriveType == DriveType.Fixed && x.IsReady).Select(x => (x.Name.TrimEnd('\\', ':'), x.AvailableFreeSpace / G, x.TotalSize / G)).ToList();
        return new(_cpu, (m.Total - m.Avail) / G, m.Total / G, (b.Flag & 128) != 0 || b.Percent > 100 ? null : b.Percent, b.Ac == 1, d);
    }

    public Task<string?> PickFolder(string title) => Application.Current.Dispatcher.InvokeAsync(() => { var d = new Microsoft.Win32.OpenFolderDialog { Title = title }; return d.ShowDialog() == true ? d.FolderName : null; }).Task;
    public Task<string?> PickFile(string title, string filter) => Application.Current.Dispatcher.InvokeAsync(() => { var d = new Microsoft.Win32.OpenFileDialog { Title = title, Filter = filter + "|All files|*.*" }; return d.ShowDialog() == true ? d.FileName : null; }).Task;
}

/// <summary>A system-wide hold-to-talk key. Uses RegisterHotKey, so Jarvis never sees other keystrokes.</summary>
public sealed class Hotkey : IDisposable
{
    [DllImport("user32", SetLastError = true)] static extern bool RegisterHotKey(nint h, int id, uint mod, uint vk);
    [DllImport("user32")] static extern bool UnregisterHotKey(nint h, int id);
    [DllImport("user32")] static extern short GetAsyncKeyState(int vk);
    public static readonly Dictionary<string, (uint Mod, uint Key)> Choices = new() { ["Ctrl+Alt+Space"] = (3, 0x20), ["Ctrl+Shift+Space"] = (6, 0x20), ["Ctrl+Alt+J"] = (3, 0x4A), ["Alt+`"] = (1, 0xC0), ["F8"] = (0, 0x77), ["F9"] = (0, 0x78) };
    readonly nint _h; int _key; public event Action? Down, Up; public bool Active { get; private set; }
    readonly System.Windows.Threading.DispatcherTimer _poll = new() { Interval = TimeSpan.FromMilliseconds(25) };
    public Hotkey(nint hwnd) { _h = hwnd; _poll.Tick += (_, _) => { if ((GetAsyncKeyState(_key) & 0x8000) == 0) { _poll.Stop(); Up?.Invoke(); } }; }
    public bool Set(string name) { UnregisterHotKey(_h, 1); var (m, k) = Choices.GetValueOrDefault(name, (3u, 0x20u)); _key = (int)k; return Active = RegisterHotKey(_h, 1, m | 0x4000, k); }
    public void OnMessage() { if (_poll.IsEnabled) return; Down?.Invoke(); _poll.Start(); }
    public void Dispose() { _poll.Stop(); UnregisterHotKey(_h, 1); }
}
