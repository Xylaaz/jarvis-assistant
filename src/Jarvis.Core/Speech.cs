using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Jarvis.Core;

public sealed record PcmClip(short[] Samples, int Rate)
{
    public TimeSpan Length => TimeSpan.FromSeconds((double)Samples.Length / Rate);

    /// <summary>Reads PCM WAV (16/24/32-bit integer, any channel count) as 16-bit mono.</summary>
    public static PcmClip FromWav(byte[] b)
    {
        if (b.Length < 44 || Encoding.ASCII.GetString(b, 0, 4) != "RIFF" || Encoding.ASCII.GetString(b, 8, 4) != "WAVE") throw new InvalidDataException("Not a WAV file");
        int p = 12, ch = 0, rate = 0, bits = 0, fmt = 0;
        while (p + 8 <= b.Length)
        {
            var id = Encoding.ASCII.GetString(b, p, 4); int n = BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(p + 4)); p += 8;
            if (id == "data")
            {
                if (ch is 0 or > 8 || bits is not (16 or 24 or 32) || fmt is not (1 or 0xFFFE)) throw new InvalidDataException("Only PCM WAV files are supported");
                n = n < 0 ? b.Length - p : Math.Min(n, b.Length - p); int step = bits / 8, frame = step * ch; var s = new short[n / frame];
                for (int i = 0; i < s.Length; i++)
                {
                    int sum = 0;
                    for (int c = 0; c < ch; c++) sum += BinaryPrimitives.ReadInt16LittleEndian(b.AsSpan(p + i * frame + c * step + step - 2));
                    s[i] = (short)(sum / ch);
                }
                return new(s, rate);
            }
            if (n < 0 || p + n > b.Length) break;
            if (id == "fmt ") { fmt = BitConverter.ToUInt16(b, p); ch = BitConverter.ToUInt16(b, p + 2); rate = BitConverter.ToInt32(b, p + 4); bits = BitConverter.ToUInt16(b, p + 14); }
            p += n + (n & 1);
        }
        throw new InvalidDataException("The WAV file has no audio");
    }
    public byte[] ToWav()
    {
        var ms = new MemoryStream(44 + Samples.Length * 2); var w = new BinaryWriter(ms); int n = Samples.Length * 2;
        w.Write("RIFF"u8); w.Write(36 + n); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(n); foreach (var s in Samples) w.Write(s);
        return ms.ToArray();
    }
    /// <summary>Peak within safe limits and average loudness near −20 dBFS, so recorded actors match each other.</summary>
    public PcmClip Levelled()
    {
        int a = 0, z = Samples.Length - 1; const int gate = 300;
        while (a < z && Math.Abs((int)Samples[a]) < gate) a++;
        while (z > a && Math.Abs((int)Samples[z]) < gate) z--;
        int pad = Rate / 20; a = Math.Max(0, a - pad); z = Math.Min(Samples.Length - 1, z + pad);
        if (z <= a) return this;
        double sq = 0; int peak = 1; for (int i = a; i <= z; i++) { sq += (double)Samples[i] * Samples[i]; peak = Math.Max(peak, Math.Abs((int)Samples[i])); }
        double rms = Math.Sqrt(sq / (z - a + 1)), g = Math.Min(3277 / Math.Max(rms, 1), 29000.0 / peak);
        var o = new short[z - a + 1]; for (int i = 0; i < o.Length; i++) o[i] = (short)(Samples[a + i] * g);
        return new(o, Rate);
    }
}

public sealed record InstalledVoice(string Id, string Name, string Locale, string Gender);
public sealed record CastEntry(Role Role, string Title, string Direction, string Audition);

public static class VoiceCast
{
    public const string Preview = "Your workspace is ready. Would you like to pick up where we left off?";
    public static readonly CastEntry[] Entries =
    [
        new(Role.Ellis, "Primary assistant", "Warm, low-mid, relaxed. British English, masculine.", "Good evening. Your build finished while you were away. All twelve tests passed."),
        new(Role.Mira, "Research and briefings", "Clear, conversational, precise with numbers. Feminine.", "The second build took forty seconds less. Most of the gain came from caching."),
        new(Role.Rowan, "Alerts and operations", "Steady, direct, never alarmist. Androgynous, lower register.", "Three files will move to the archive. Shall I continue?"),
    ];
    public static Dictionary<Role, RoleVoice> Defaults() => new()
    {
        [Role.Ellis] = new() { WordsPerMinute = 145, Pitch = -1 },
        [Role.Mira] = new() { WordsPerMinute = 155, Language = "en-US" },
        [Role.Rowan] = new() { WordsPerMinute = 135, Pitch = -2, Language = "en-US" },
    };

    /// <summary>Picks a real installed voice for a role. Saved choice wins; otherwise best match by locale and gender.</summary>
    public static InstalledVoice? Resolve(Role role, RoleVoice cfg, IReadOnlyList<InstalledVoice> installed, out bool missing)
    {
        missing = false;
        if (installed.Count == 0) { missing = true; return null; }
        if (cfg.VoiceId.Length > 0)
        {
            var hit = installed.FirstOrDefault(v => v.Id == cfg.VoiceId);
            if (hit != null) return hit;
            missing = true;
        }
        string g = role == Role.Mira ? "Female" : "Male";
        int Score(InstalledVoice v) => (v.Locale.Equals(cfg.Language, StringComparison.OrdinalIgnoreCase) ? 4 : 0) + (v.Locale.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? 8 : 0) + (v.Gender == g ? 5 : 0)
            - (role == Role.Rowan && v.Name.Contains("David") ? 1 : 0);
        return installed.OrderByDescending(Score).ThenBy(v => v.Name).First();
    }
    public static Role Route(Role natural, Settings s) => s.Ensemble ? natural : s.ActiveRole;
}

public sealed record Cue(string Id, Role Actor, string Line);
public sealed class CueLibrary(params string[] roots)
{
    public static readonly Cue[] All =
    [
        new("ready", Role.Ellis, "Systems online. What shall we work on?"),
        new("unclear", Role.Ellis, "I missed the last part. Could you repeat it?"),
        new("offline", Role.Ellis, "I’m offline. Local commands still work."),
        new("results", Role.Mira, "I’ve put the sources on screen."),
        new("approval", Role.Rowan, "Please review the action on screen."),
        new("timer", Role.Rowan, "Time’s up."),
        new("cancelled", Role.Rowan, "Cancelled."),
    ];
    public static Cue Get(string id) => All.First(c => c.Id == id);

    /// <summary>A usable recording by this actor, or null so the caller falls back to synthesis.</summary>
    public PcmClip? Recording(string cue, Role actor)
    {
        foreach (var root in roots)
        {
            var f = Path.Combine(root, actor.ToString().ToLowerInvariant(), cue + ".wav");
            try { if (File.Exists(f) && PcmClip.FromWav(File.ReadAllBytes(f)) is { Samples.Length: > 0 } c) return c.Levelled(); }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { }
        }
        return null;
    }
    public static string Manifest() => JsonSerializer.Serialize(new
    {
        format = "Clean mono WAV, 48 kHz, 24-bit PCM. Two takes each. No music or effects. Written consent from the performer is required.",
        path = "voices/<actor>/<cue>.wav",
        cues = All.Select(c => new { cue = c.Id, actor = c.Actor.ToString().ToLowerInvariant(), line = c.Line, file = $"{c.Actor.ToString().ToLowerInvariant()}/{c.Id}.wav" })
    }, Settings.Json);
}

public static partial class SpeechText
{
    static readonly string[] Ones = "zero one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen".Split(' ');
    static readonly string[] Tens = ["", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];
    static string Num(string s) { int n = int.Parse(s); return n < 20 ? Ones[n] : n < 100 ? Tens[n / 10] + (n % 10 > 0 ? "-" + Ones[n % 10] : "") : s; }

    /// <summary>What the voice should say for a given on-screen text.</summary>
    public static string ForSpeech(string t)
    {
        t = Regex.Replace(t, "```.*?(```|$)", " The code is on screen. ", RegexOptions.Singleline);
        t = Regex.Replace(t, @"\[([^\]]+)\]\(https?://[^)]+\)", "$1");
        t = Regex.Replace(t, @"https?://\S+", "the link on screen");
        t = Regex.Replace(t, @"(?:[A-Za-z]:\\|\\\\)[^\s""<>|]+(?:\\[^\s""<>|]*)*", "the path on screen");
        t = Regex.Replace(t, @"J\.\s?A\.\s?R\.\s?V\.\s?I\.\s?S\.?", "Jarvis");
        t = Regex.Replace(t, @"\bBZ\b", "bee zee");
        t = Regex.Replace(t, @"(?<![\d.])1\.(\d{1,2})\.(\d{1,2})(?![\d.]*\d)", m => $"one point {Num(m.Groups[1].Value)} point {Num(m.Groups[2].Value)}");
        t = Regex.Replace(t, @"(?<=\b(?:Minecraft|Paper|Spigot|Purpur|Fabric|Forge|version)\s)1\.(\d{1,2})(?![\d.]*\d)", m => $"one point {Num(m.Groups[1].Value)}", RegexOptions.IgnoreCase);
        t = Regex.Replace(t, @"[*_`#>]+", "");
        return Regex.Replace(t, @"\s+", " ").Trim();
    }
}

/// <summary>Turns a token stream into whole clauses, so speech can begin before the reply is finished.</summary>
public sealed class ClauseSplitter
{
    readonly StringBuilder _buf = new();
    public IEnumerable<string> Push(string piece)
    {
        _buf.Append(piece);
        while (true)
        {
            var s = _buf.ToString();
            if (Regex.Matches(s, "```").Count % 2 == 1) yield break;            // never speak half a code block
            int cut = -1;
            for (int i = 0; i < s.Length - 1; i++)
                if (s[i] == '\n' && i > 0 || char.IsWhiteSpace(s[i + 1]) && (s[i] is '!' or '?' || s[i] == '.' && !Abbrev(s, i) || s[i] is ';' or ':' && i > 40)) { cut = i + 1; break; }
            if (cut < 0) yield break;
            _buf.Remove(0, cut);
            var c = s[..cut].Trim();
            if (c.Length > 0) yield return c;
        }
    }
    static bool Abbrev(string s, int dot)
    {
        int a = dot; while (a > 0 && char.IsLetterOrDigit(s[a - 1])) a--;
        var w = s[a..dot];
        return w.Length == 1 && char.IsLetter(w[0]) && w != "I" || w is "Mr" or "Mrs" or "Ms" or "Dr" or "vs" or "etc" or "eg" or "ie" || w.Length > 0 && w.All(char.IsDigit) && (a == 0 || s[a - 1] == '\n');
    }
    public string? Flush() { var s = _buf.ToString().Trim(); _buf.Clear(); return s.Length > 0 ? s : null; }
}

public interface ISynth { Task<PcmClip?> SynthAsync(string text, Role role, CancellationToken ct); }
public interface IAudioSink { Task PlayAsync(PcmClip clip, int volume, CancellationToken ct); }

/// <summary>Plays one clause at a time. Cancelling drops everything queued, and nothing from before the cancel can play afterwards.</summary>
public sealed class SpeechQueue(ISynth synth, IAudioSink sink, CueLibrary cues, Func<Settings> settings)
{
    sealed record Item(string Text, Task<PcmClip?> Clip, int Volume);
    readonly object _gate = new();
    CancellationTokenSource _cts = new();
    Task _tail = Task.CompletedTask, _lastSynth = Task.CompletedTask;
    int _active;
    public bool Speaking => Volatile.Read(ref _active) > 0;
    public event Action<bool>? SpeakingChanged;
    public event Action<string>? ClauseStarted;
    public event Action<string>? Failed;

    public void Say(string text, Role natural) => Enqueue(text, natural, null);
    public void SayCue(string id) { var c = CueLibrary.Get(id); Enqueue(c.Line, c.Actor, id); }

    void Enqueue(string text, Role natural, string? cue)
    {
        var s = settings();
        if (!s.VoiceReplies) return;
        var role = VoiceCast.Route(natural, s);
        var spoken = SpeechText.ForSpeech(text);
        if (!spoken.Any(char.IsLetterOrDigit)) return;
        lock (_gate)
        {
            var ct = _cts.Token;
            if (Interlocked.Increment(ref _active) == 1) SpeakingChanged?.Invoke(true);
            var clip = MakeClip(_lastSynth, spoken, role, cue, ct);
            _lastSynth = clip;
            _tail = Play(_tail, new Item(text, clip, s.Voices[role].Volume), ct);
        }
    }
    async Task<PcmClip?> MakeClip(Task before, string text, Role role, string? cue, CancellationToken ct)
    {
        await Task.Yield();
        try { await before.ConfigureAwait(false); } catch { }
        ct.ThrowIfCancellationRequested();
        return (cue != null ? cues.Recording(cue, role) : null) ?? await synth.SynthAsync(text, role, ct).ConfigureAwait(false);
    }
    async Task Play(Task before, Item item, CancellationToken ct)
    {
        await Task.Yield();
        try
        {
            await before.ConfigureAwait(false);
            var clip = await item.Clip.WaitAsync(ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (clip is null) Failed?.Invoke("No Windows voice is available, so replies are shown as captions only.");
            else { ClauseStarted?.Invoke(item.Text); await sink.PlayAsync(clip, item.Volume, ct).ConfigureAwait(false); }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { Failed?.Invoke("Speech failed: " + e.Message); }
        finally { if (Interlocked.Decrement(ref _active) == 0) SpeakingChanged?.Invoke(false); }
    }
    public void Cancel()
    {
        CancellationTokenSource old;
        lock (_gate) { old = _cts; _cts = new(); }
        old.Cancel();
    }
    public Task Idle() { lock (_gate) return _tail; }
}

/// <summary>Finds the start and end of an utterance from microphone energy, adapting to room noise.</summary>
public sealed class EndpointDetector(int rate, double silenceSeconds = 0.8, double maxSeconds = 12)
{
    double _noise = 120; int _silence, _voiced; bool _in;
    readonly List<short> _buf = []; readonly Queue<short[]> _pre = new();
    /// <summary>Feed ~20–50 ms blocks. Returns a finished utterance, or null.</summary>
    public short[]? Push(short[] block)
    {
        double e = 0; foreach (var s in block) e += (double)s * s;
        double rms = Math.Sqrt(e / Math.Max(1, block.Length));
        bool voice = rms > Math.Max(260, _noise * 3);
        if (!voice) _noise += (rms - _noise) * 0.05;
        if (!_in)
        {
            _pre.Enqueue(block); while (_pre.Sum(b => b.Length) > rate * 0.4) _pre.Dequeue();
            if (!voice) { _voiced = 0; return null; }
            if ((_voiced += block.Length) < rate * 0.06) return null;
            _in = true; _silence = 0; _buf.Clear(); foreach (var b in _pre) _buf.AddRange(b); _pre.Clear();
            return null;
        }
        _buf.AddRange(block);
        _silence = voice ? 0 : _silence + block.Length;
        if (_silence < rate * silenceSeconds && _buf.Count < rate * maxSeconds) return null;
        _in = false; _voiced = 0; var u = _buf.ToArray(); _buf.Clear();
        return u;
    }
    public void Reset() { _in = false; _voiced = 0; _buf.Clear(); _pre.Clear(); }
}
