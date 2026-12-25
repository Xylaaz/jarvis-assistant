using System.Runtime.InteropServices;
using Jarvis.Core;
using Microsoft.Win32;

namespace Jarvis.App.Platform;

/// <summary>Recent loudness, taken from the samples actually being recorded or played.</summary>
public sealed class LevelMeter
{
    public const int N = 72; readonly float[] _v = new float[N]; int _i;
    public void Push(ReadOnlySpan<short> s, int rate)
    {
        int win = Math.Max(1, rate / 90);
        for (int p = 0; p < s.Length; p += win)
        {
            var w = s.Slice(p, Math.Min(win, s.Length - p)); int peak = 0; foreach (var x in w) peak = Math.Max(peak, Math.Abs((int)x));
            lock (_v) _v[_i++ % N] = MathF.Min(1, MathF.Pow(peak / 22000f, 0.75f));
        }
    }
    public void Clear() { lock (_v) Array.Clear(_v); }
    /// <summary>Newest first.</summary>
    public void Copy(float[] to) { lock (_v) for (int k = 0; k < N; k++) to[k] = _v[((_i - 1 - k) % N + N) % N]; }
    public float Now { get { lock (_v) { float m = 0; for (int k = 0; k < 8; k++) m = Math.Max(m, _v[((_i - 1 - k) % N + N) % N]); return m; } } }
}

static unsafe class WinMm
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct Format { public ushort Tag, Channels; public uint Rate, Bytes; public ushort Align, Bits, Extra; }
    [StructLayout(LayoutKind.Sequential)] public struct Header { public nint Data; public uint Length, Recorded; public nint User; public uint Flags, Loops; public nint Next, Reserved; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] public struct InCaps { public ushort Mid, Pid; public uint Ver; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; public uint Formats; public ushort Channels, Reserved; }
    [DllImport("winmm")] public static extern int waveOutOpen(out nint h, uint dev, ref Format f, nint cb, nint inst, uint flags);
    [DllImport("winmm")] public static extern int waveOutPrepareHeader(nint h, Header* hdr, int n);
    [DllImport("winmm")] public static extern int waveOutUnprepareHeader(nint h, Header* hdr, int n);
    [DllImport("winmm")] public static extern int waveOutWrite(nint h, Header* hdr, int n);
    [DllImport("winmm")] public static extern int waveOutReset(nint h);
    [DllImport("winmm")] public static extern int waveOutClose(nint h);
    [DllImport("winmm")] public static extern int waveInOpen(out nint h, uint dev, ref Format f, nint cb, nint inst, uint flags);
    [DllImport("winmm")] public static extern int waveInPrepareHeader(nint h, Header* hdr, int n);
    [DllImport("winmm")] public static extern int waveInUnprepareHeader(nint h, Header* hdr, int n);
    [DllImport("winmm")] public static extern int waveInAddBuffer(nint h, Header* hdr, int n);
    [DllImport("winmm")] public static extern int waveInStart(nint h);
    [DllImport("winmm")] public static extern int waveInReset(nint h);
    [DllImport("winmm")] public static extern int waveInClose(nint h);
    [DllImport("winmm")] public static extern uint waveInGetNumDevs();
    [DllImport("winmm", CharSet = CharSet.Unicode)] public static extern int waveInGetDevCapsW(nuint id, out InCaps c, int n);
    public const uint Mapper = 0xFFFFFFFF, CallbackEvent = 0x50000, Done = 1;
    public static Format Pcm(int rate) => new() { Tag = 1, Channels = 1, Rate = (uint)rate, Bytes = (uint)rate * 2, Align = 2, Bits = 16 };
}

/// <summary>Plays clips through the default output in short blocks, so a cancel is heard at once.</summary>
public sealed unsafe class Speaker(LevelMeter meter) : IAudioSink
{
    public Task PlayAsync(PcmClip clip, int volume, CancellationToken ct) => Task.Factory.StartNew(() => Play(clip, volume / 100f, ct), ct, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    void Play(PcmClip clip, float gain, CancellationToken ct)
    {
        const int B = 4; int block = clip.Rate / 25, hs = sizeof(WinMm.Header);
        using var ev = new AutoResetEvent(false); var f = WinMm.Pcm(clip.Rate);
        if (WinMm.waveOutOpen(out var h, WinMm.Mapper, ref f, ev.SafeWaitHandle.DangerousGetHandle(), 0, WinMm.CallbackEvent) != 0) throw new InvalidOperationException("No speaker or headphones are available.");
        var hdr = (WinMm.Header*)NativeMemory.AllocZeroed((nuint)(hs * B)); var data = (short*)NativeMemory.Alloc((nuint)(block * 2 * B)); var used = new bool[B];
        try
        {
            using var reg = ct.Register(() => ev.Set());
            for (int i = 0; i < B; i++) { hdr[i].Data = (nint)(data + i * block); hdr[i].Length = (uint)block * 2; WinMm.waveOutPrepareHeader(h, hdr + i, hs); }
            int pos = 0; bool busy = true;
            while (busy && !ct.IsCancellationRequested)
            {
                busy = false;
                for (int i = 0; i < B; i++)
                {
                    if (used[i] && (hdr[i].Flags & WinMm.Done) == 0) { busy = true; continue; }
                    used[i] = false; if (pos >= clip.Samples.Length) continue;
                    int n = Math.Min(block, clip.Samples.Length - pos); var dst = new Span<short>(data + i * block, block); dst.Clear();
                    for (int k = 0; k < n; k++) dst[k] = (short)(clip.Samples[pos + k] * gain);
                    pos += n; meter.Push(dst, clip.Rate); WinMm.waveOutWrite(h, hdr + i, hs); used[i] = true; busy = true;
                }
                if (busy) ev.WaitOne(200);
            }
        }
        finally
        {
            WinMm.waveOutReset(h); for (int i = 0; i < B; i++) WinMm.waveOutUnprepareHeader(h, hdr + i, hs);
            WinMm.waveOutClose(h); NativeMemory.Free(hdr); NativeMemory.Free(data); meter.Clear();
        }
        ct.ThrowIfCancellationRequested();
    }
}

public sealed class MicException(string message, bool permission) : Exception(message) { public bool Permission => permission; }

/// <summary>16 kHz mono capture. The device is open only between Start and Dispose.</summary>
public sealed unsafe class Microphone : IDisposable
{
    public const int Rate = 16000;
    readonly Thread _t; volatile bool _stop; readonly AutoResetEvent _ev = new(false); nint _h;
    public string Device { get; }

    public static List<string> Devices()
    {
        var l = new List<string>(); uint n = WinMm.waveInGetNumDevs();
        for (uint i = 0; i < n; i++) if (WinMm.waveInGetDevCapsW(i, out var c, Marshal.SizeOf<WinMm.InCaps>()) == 0) l.Add(c.Name);
        return l;
    }
    /// <summary>True when Windows privacy settings block desktop apps from the microphone.</summary>
    public static bool Blocked()
    {
        const string k = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone";
        static bool Deny(RegistryKey root, string p) { using var r = root.OpenSubKey(p); return r?.GetValue("Value") as string == "Deny"; }
        return Deny(Registry.LocalMachine, k) || Deny(Registry.CurrentUser, k) || Deny(Registry.CurrentUser, k + @"\NonPackaged");
    }
    public Microphone(string device, Action<short[]> onBlock)
    {
        if (Blocked()) throw new MicException("Windows is blocking the microphone. Turn on “Let desktop apps access your microphone”, then try again. You can keep typing meanwhile.", true);
        var all = Devices(); if (all.Count == 0) throw new MicException("No microphone is connected. You can keep typing.", false);
        int i = all.IndexOf(device); Device = i >= 0 ? device : all[0] + " (default)";
        var f = WinMm.Pcm(Rate);
        if (WinMm.waveInOpen(out _h, i >= 0 ? (uint)i : WinMm.Mapper, ref f, _ev.SafeWaitHandle.DangerousGetHandle(), 0, WinMm.CallbackEvent) is not 0 and var rc)
            throw new MicException(rc == 4 ? "Another app is using the microphone." : "Windows would not open the microphone. Check that it’s connected and allowed in Privacy settings. You can keep typing.", rc != 4);
        _t = new Thread(() => Loop(onBlock)) { IsBackground = true, Name = "Microphone", Priority = ThreadPriority.AboveNormal }; _t.Start();
    }
    void Loop(Action<short[]> onBlock)
    {
        const int B = 6, block = Rate * 30 / 1000; int hs = sizeof(WinMm.Header);
        var hdr = (WinMm.Header*)NativeMemory.AllocZeroed((nuint)(hs * B)); var data = (short*)NativeMemory.AllocZeroed((nuint)(block * 2 * B));
        for (int i = 0; i < B; i++) { hdr[i].Data = (nint)(data + i * block); hdr[i].Length = block * 2; WinMm.waveInPrepareHeader(_h, hdr + i, hs); WinMm.waveInAddBuffer(_h, hdr + i, hs); }
        WinMm.waveInStart(_h); int next = 0;
        while (!_stop)
        {
            _ev.WaitOne(100);
            while (!_stop && (hdr[next].Flags & WinMm.Done) != 0)
            {
                var s = new Span<short>(data + next * block, (int)hdr[next].Recorded / 2).ToArray(); hdr[next].Flags &= ~WinMm.Done; hdr[next].Recorded = 0;
                WinMm.waveInAddBuffer(_h, hdr + next, hs); next = (next + 1) % B;
                try { if (s.Length > 0) onBlock(s); } catch (ObjectDisposedException) { }
            }
        }
        WinMm.waveInReset(_h); for (int i = 0; i < B; i++) WinMm.waveInUnprepareHeader(_h, hdr + i, hs);
        WinMm.waveInClose(_h); NativeMemory.Free(hdr); NativeMemory.Free(data);
    }
    public void Dispose() { if (_stop) return; _stop = true; _ev.Set(); if (Thread.CurrentThread != _t) _t.Join(1500); }
}
