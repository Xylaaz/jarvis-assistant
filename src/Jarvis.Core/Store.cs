using System.Text.Json;
using System.Text.Json.Serialization;

namespace Jarvis.Core;

public enum Role { Ellis, Mira, Rowan }
public enum TimerKind { Timer, Reminder }
public sealed record TimerItem(long Id, string Label, TimerKind Kind, DateTimeOffset Due, DateTimeOffset Created);
public sealed record Saved(long Id, string Text, DateTimeOffset At);
public sealed record HistoryLine(string Who, string Text, DateTimeOffset At);

/// <summary>Timers, notes, approved memories and history. Everything stays in one local file.</summary>
public sealed class Store : IDisposable
{
    readonly Sqlite _db;
    public Store(string path)
    {
        _db = new Sqlite(path);
        _db.Exec("CREATE TABLE IF NOT EXISTS timers(id INTEGER PRIMARY KEY AUTOINCREMENT,label TEXT,kind INTEGER,due INTEGER,created INTEGER)");
        _db.Exec("CREATE TABLE IF NOT EXISTS notes(id INTEGER PRIMARY KEY,text TEXT,at INTEGER)");
        _db.Exec("CREATE TABLE IF NOT EXISTS memories(id INTEGER PRIMARY KEY,text TEXT,at INTEGER)");
        _db.Exec("CREATE TABLE IF NOT EXISTS history(id INTEGER PRIMARY KEY,who TEXT,text TEXT,at INTEGER)");
    }
    static DateTimeOffset T(object? ms) => DateTimeOffset.FromUnixTimeMilliseconds((long)ms!);
    static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    public TimerItem AddTimer(string label, TimerKind kind, DateTimeOffset due, DateTimeOffset now)
    {
        long id = _db.Exec("INSERT INTO timers(label,kind,due,created) VALUES(?,?,?,?)", label, (int)kind, due.ToUnixTimeMilliseconds(), now.ToUnixTimeMilliseconds());
        return new(id, label, kind, due, now);
    }
    public List<TimerItem> Timers() => _db.Query("SELECT id,label,kind,due,created FROM timers ORDER BY due")
        .ConvertAll(r => new TimerItem((long)r[0]!, (string)r[1]!, (TimerKind)(long)r[2]!, T(r[3]), T(r[4])));
    public void RemoveTimer(long id) => _db.Exec("DELETE FROM timers WHERE id=?", id);

    static string Table(bool memory) => memory ? "memories" : "notes";
    public void Add(bool memory, string text) => _db.Exec($"INSERT INTO {Table(memory)}(text,at) VALUES(?,?)", text, Now);
    public List<Saved> List(bool memory) => _db.Query($"SELECT id,text,at FROM {Table(memory)} ORDER BY id DESC").ConvertAll(r => new Saved((long)r[0]!, (string)r[1]!, T(r[2])));
    public void Remove(bool memory, long id) => _db.Exec($"DELETE FROM {Table(memory)} WHERE id=?", id);
    public void Clear(bool memory) => _db.Exec($"DELETE FROM {Table(memory)}");

    public void AddHistory(string who, string text) => _db.Exec("INSERT INTO history(who,text,at) VALUES(?,?,?)", who, text, Now);
    public List<HistoryLine> History(int max = 200)
    {
        var l = _db.Query("SELECT who,text,at FROM history ORDER BY id DESC LIMIT ?", max).ConvertAll(r => new HistoryLine((string)r[0]!, (string)r[1]!, T(r[2])));
        l.Reverse(); return l;
    }
    public void ClearHistory() => _db.Exec("DELETE FROM history");
    public string Export() => JsonSerializer.Serialize(new { exported = DateTimeOffset.Now, history = History(int.MaxValue), notes = List(false), memories = List(true), timers = Timers() }, Settings.Json);
    public void Dispose() => _db.Dispose();
}

public sealed class RoleVoice
{
    public string Provider { get; set; } = "natural";     // natural | windows | elevenlabs
    public string VoiceId { get; set; } = "";
    public string Language { get; set; } = "en-GB";
    public int WordsPerMinute { get; set; } = 145;
    public int Pitch { get; set; }                         // -10..10, Windows voices only
    public int Volume { get; set; } = 100;
}

/// <summary>User settings. Never holds secrets: keys live in Windows Credential Manager.</summary>
public sealed class Settings
{
    public const string AppVersion = "0.4";
    public string UserName { get; set; } = "";
    public bool VoiceReplies { get; set; } = true;
    /// <summary>False: Jarvis acts straight away, without approval cards.</summary>
    public bool AskFirst { get; set; }
    public ChessLevel ChessLevel { get; set; } = ChessLevel.Medium;
    public bool StartupSpeech { get; set; }
    public bool PrivacyMode { get; set; }
    public bool ReducedMotion { get; set; }
    public bool KeepHistory { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public bool CloseToTray { get; set; } = true;
    public string Quality { get; set; } = "auto";          // auto | low | balanced | high

    public bool MicEnabled { get; set; }
    public string MicDevice { get; set; } = "";
    public bool WakeWord { get; set; }
    public bool EditTranscript { get; set; }
    public string Hotkey { get; set; } = "Ctrl+Alt+Space";
    public string SpeechModel { get; set; } = "auto";      // auto | tiny.en | base.en

    public int VoiceSet { get; set; }                      // 2 once natural voices are the default
    public bool NaturalVoiceDeclined { get; set; }
    public bool Ensemble { get; set; }
    public Role ActiveRole { get; set; } = Role.Ellis;
    public Dictionary<Role, RoleVoice> Voices { get; set; } = VoiceCast.Defaults();

    public string AiProvider { get; set; } = "builtin";    // builtin | off | local | hosted
    public int AiSet { get; set; } public bool BuiltInAiDeclined { get; set; }
    [JsonIgnore] public bool AiStaysHere => AiProvider == "builtin" || ChatCompletions.IsLocal(AiUrl);
    public string AiUrl { get; set; } = "http://localhost:11434/v1";
    public string AiModel { get; set; } = "";
    public bool AllowRemote { get; set; }
    public bool ShareMemories { get; set; }

    /// <summary>Apps Jarvis may open without asking. Friendly name → launch target.</summary>
    public Dictionary<string, string> Apps { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> SearchFolders { get; set; } = [];
    public string PluginsFolder { get; set; } = "";
    public string ServerLog { get; set; } = "";

    public static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Converters = { new JsonStringEnumConverter() } };

    public static Settings Load(string path)
    {
        Settings s;
        try { s = File.Exists(path) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), Json) ?? new() : new(); }
        catch (JsonException) { File.Copy(path, path + ".damaged", true); s = new(); }
        s.Apps = new(s.Apps, StringComparer.OrdinalIgnoreCase);
        foreach (var (r, v) in VoiceCast.Defaults()) s.Voices.TryAdd(r, v);
        if (s.AiSet < 1)
        {   // Coming from a version without the built-in AI: nobody without a chosen model could get answers.
            if (s.AiModel.Length == 0) s.AiProvider = "builtin"; s.CloseToTray = true; s.AiSet = 1;
        }
        if (s.VoiceSet < 2)
        {   // Move roles that never had a voice chosen by hand to the natural voices.
            foreach (var v in s.Voices.Values) if (v.Provider == "windows" && v.VoiceId.Length == 0) v.Provider = "natural";
            s.VoiceSet = 2;
        }
        return s;
    }
    public void Save(string path)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
        File.Move(tmp, path, true);
    }
}
