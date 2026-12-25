using System.IO;
using System.Windows;

namespace Jarvis.App;

public partial class App : Application
{
    Mutex? _one; EventWaitHandle? _show;
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var data = Environment.GetEnvironmentVariable("JARVIS_DATA") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JARVIS");
        Directory.CreateDirectory(data);
        if (e.Args is ["--render-voice", var wav, var voice, var line])   // developer check: write one spoken line to a WAV file
        {
            var clip = Task.Run(() => new Platform.NaturalVoice(AppContext.BaseDirectory, data).Synth(line, Core.NaturalVoices.IndexOf(voice, Core.Role.Ellis), 0.95f, default)).GetAwaiter().GetResult();
            File.WriteAllBytes(wav, clip.ToWav()); Shutdown(); return;
        }
        _show = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\JARVIS-show"); _one = new Mutex(true, "Local\\JARVIS-one", out bool first);
        if (!first) { _show.Set(); Shutdown(); return; }
        var log = Path.Combine(data, "errors.log");
        void Log(Exception x) { try { if (File.Exists(log) && new FileInfo(log).Length > 500_000) File.Delete(log); File.AppendAllText(log, $"{DateTime.Now:s} {Core.Redactor.Clean(x.ToString())}\n\n"); } catch (IOException) { } }
        DispatcherUnhandledException += (_, a) => { Log(a.Exception); a.Handled = MainWindow?.IsLoaded == true; if (!a.Handled) MessageBox.Show("JARVIS could not start.\n\n" + a.Exception.Message + "\n\nDetails: " + log, "JARVIS"); };
        TaskScheduler.UnobservedTaskException += (_, a) => { Log(a.Exception); a.SetObserved(); };
        Session session;
        try { session = new Session(data, Dispatcher); }
        catch (Exception x) { Log(x); MessageBox.Show("JARVIS could not start.\n\n" + x.Message + "\n\nDetails: " + log, "JARVIS"); Shutdown(1); return; }
        var w = new Ui.MainWindow(session); MainWindow = w;
        if (!e.Args.Contains("--tray")) w.Show(); else new System.Windows.Interop.WindowInteropHelper(w).EnsureHandle();
        var t = new Thread(() => { while (_show.WaitOne()) Dispatcher.BeginInvoke(w.Reveal); }) { IsBackground = true }; t.Start();
        Exit += (_, _) => session.Dispose();
        session.Start();
    }
}
