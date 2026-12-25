using System.Globalization;
using System.Text.RegularExpressions;

namespace Jarvis.Core;

public static partial class Durations
{
    static readonly string[] Units = "zero one two three four five six seven eight nine ten eleven twelve thirteen fourteen fifteen sixteen seventeen eighteen nineteen".Split(' ');
    static readonly string[] Tens = "_ _ twenty thirty forty fifty sixty seventy eighty ninety".Split(' ');

    /// <summary>"twenty five" → "25", "two hundred and ten" → "210".</summary>
    public static string WordsToDigits(string text)
    {
        var outp = new List<string>(); int? acc = null; bool lastTen = false;
        void Flush() { if (acc is int v) outp.Add(v.ToString()); acc = null; lastTen = false; }
        text = Regex.Replace(text, @"\ba hundred\b", "one hundred", RegexOptions.IgnoreCase);
        var words = Regex.Replace(text, @"(?<=[a-z])-(?=[a-z])", " ", RegexOptions.IgnoreCase).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < words.Length; i++)
        {
            var w = words[i].TrimEnd(',', '.', '!', '?').ToLowerInvariant();
            int u = Array.IndexOf(Units, w), t = Array.IndexOf(Tens, w);
            if (t > 1) { if (acc is int a && a % 100 != 0) Flush(); acc = (acc ?? 0) + t * 10; lastTen = true; }
            else if (u >= 0) { if (acc is int a && !(a % 100 == 0 || lastTen && u is > 0 and < 10)) Flush(); acc = (acc ?? 0) + u; lastTen = false; }
            else if (w == "hundred" && acc is int h and > 0 and < 10) { acc = h * 100; lastTen = false; }
            else if (w == "and" && acc is int c && c >= 100 && c % 100 == 0 && i + 1 < words.Length && (Array.IndexOf(Units, words[i + 1].ToLowerInvariant()) > 0 || Array.IndexOf(Tens, words[i + 1].ToLowerInvariant()) > 1)) { }
            else { Flush(); outp.Add(words[i]); }
        }
        Flush();
        return string.Join(' ', outp);
    }

    [GeneratedRegex(@"(?<![\w.])(\d+(?:\.\d+)?)\s*-?\s*(days?|hours?|hrs?|hr|h|minutes?|mins?|min|m|seconds?|secs?|sec|s)\b(?:\s*,?\s*(?:and\s+)?(?=\d))?", RegexOptions.IgnoreCase)]
    private static partial Regex Part();

    /// <summary>Finds a duration in free text. <paramref name="rest"/> has it replaced by '#'.</summary>
    public static bool TryFind(string text, out TimeSpan span, out string rest)
    {
        var t = WordsToDigits(text);
        const RegexOptions I = RegexOptions.IgnoreCase;
        t = Regex.Replace(t, @"\b(?:a\s+)?half\s+(?:an?\s+)?(hour|minute)\b", m => m.Groups[1].Value.ToLower() == "hour" ? "30 minutes" : "30 seconds", I);
        t = Regex.Replace(t, @"\b(?:a\s+)?quarter\s+of\s+an\s+hour\b", "15 minutes", I);
        t = Regex.Replace(t, @"\b(\d+|an?)\s+(hour|minute)s?\s+and\s+a\s+half\b", m => (int.TryParse(m.Groups[1].Value, out var n) ? n : 1) + ".5 " + m.Groups[2].Value, I);
        t = Regex.Replace(t, @"\b(\d+)\s+and\s+a\s+half\b", "$1.5", I);
        t = Regex.Replace(t, @"\ba\s+couple\s+(?:of\s+)?(?=hour|minute|second)", "2 ", I);
        t = Regex.Replace(t, @"\ban?\s+(hour|minute|second|day)\b", "1 $1", I);
        double secs = 0; bool any = false;
        foreach (Match m in Part().Matches(t))
        {
            any = true;
            double v = double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            secs += v * (char.ToLower(m.Groups[2].Value[0]) switch { 'd' => 86400, 'h' => 3600, 'm' => 60, _ => 1 });
        }
        rest = Regex.Replace(Part().Replace(t, "# "), @"(#\s*)+", "# ").Trim();
        span = secs > 366 * 86400.0 ? TimeSpan.MaxValue : TimeSpan.FromSeconds(secs);
        return any;
    }

    public static string Say(TimeSpan t)
    {
        t = TimeSpan.FromSeconds(Math.Max(0, Math.Round(t.TotalSeconds)));
        var parts = new List<string>();
        void P(int n, string u) { if (n > 0) parts.Add($"{n} {u}{(n == 1 ? "" : "s")}"); }
        P(t.Days, "day"); P(t.Hours, "hour"); P(t.Minutes, "minute"); P(t.Seconds, "second");
        return parts.Count switch { 0 => "0 seconds", 1 => parts[0], _ => string.Join(", ", parts[..^1]) + " and " + parts[^1] };
    }
    /// <summary>"10-minute", "1-hour 30-minute".</summary>
    public static string Adjective(TimeSpan t) => Regex.Replace(Say(t), @"(\d+) (day|hour|minute|second)s?(?:,? and |, )?", "$1-$2 ").Trim();
    /// <summary>Local clock time with ordinary spaces; some cultures use a narrow space that voices and older fonts mishandle.</summary>
    public static string At(DateTime t, string format = "t") => t.ToString(format, CultureInfo.CurrentCulture).Replace('\u202F', ' ').Replace('\u00A0', ' ');
    public static string Clock(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        t = TimeSpan.FromSeconds(Math.Ceiling(t.TotalSeconds));
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes:00}:{t.Seconds:00}";
    }

    /// <summary>"at 5pm", "at 17:30", "tomorrow at 9" → the next matching moment.</summary>
    public static bool TryFindClock(string text, DateTimeOffset now, out DateTimeOffset due, out string rest)
    {
        due = default; rest = text;
        var t = WordsToDigits(text);
        var m = Regex.Match(t, @"\b(tomorrow\s+)?at\s+(noon|midnight|(\d{1,2})(?:[:.](\d{2}))?\s*([ap])?\.?\s?(?:m\b\.?)?(?:\s*o'?clock)?)(\s+tomorrow)?", RegexOptions.IgnoreCase);
        if (!m.Success) return false;
        int h, min = 0; bool explicitHalf = true;
        if (m.Groups[3].Success)
        {
            h = int.Parse(m.Groups[3].Value); if (m.Groups[4].Success) min = int.Parse(m.Groups[4].Value);
            var ap = m.Groups[5].Value.ToLower();
            if (ap == "p" && h < 12) h += 12; else if (ap == "a" && h == 12) h = 0; else if (ap == "") explicitHalf = h > 12 || h == 0;
        }
        else h = m.Groups[2].Value.StartsWith("n", StringComparison.OrdinalIgnoreCase) ? 12 : 0;
        if (h > 23 || min > 59) return false;
        bool tomorrow = m.Groups[1].Success || m.Groups[6].Success;
        var local = now.LocalDateTime.Date.AddHours(h).AddMinutes(min);
        if (tomorrow) local = local.AddDays(1);
        else if (local <= now.LocalDateTime) local = !explicitHalf && local.AddHours(12) > now.LocalDateTime ? local.AddHours(12) : local.AddDays(1);
        due = new DateTimeOffset(local);
        rest = Regex.Replace(t.Remove(m.Index, m.Length), @"\s+", " ").Trim();
        return true;
    }
}

public abstract record Intent;
public sealed record SetTimer(TimeSpan Length, string Label) : Intent;
public sealed record CancelTimers(string? Label, bool All, bool Last) : Intent;
public sealed record TimerStatus : Intent;
public sealed record SetReminder(DateTimeOffset Due, string Text) : Intent;
public sealed record TellTime : Intent;
public sealed record TellDate : Intent;
public sealed record AddNote(string Text) : Intent;
public sealed record ShowSaved(bool Memory) : Intent;
public sealed record Remember(string Text) : Intent;
public sealed record Forget(string Text) : Intent;
public sealed record OpenTarget(string Name) : Intent;
public sealed record CloseApp(string Name) : Intent;
public sealed record OpenPlugins : Intent;
public sealed record SummarizeLog : Intent;
public enum VolumeOp { Set, Change, Mute, Unmute, Read }
public sealed record Volume(VolumeOp Op, int Value = 0) : Intent;
public sealed record Stats(string What) : Intent;
public sealed record FindFiles(string Query) : Intent;
public sealed record WebSearch(string Query) : Intent;
public sealed record MoveFile(string Source, string Destination) : Intent;
public enum PowerOp { Shutdown, Restart, Sleep, Lock }
public sealed record Power(PowerOp Op) : Intent;
public enum MediaOp { PlayPause, Next, Previous }
public sealed record Media(MediaOp Op) : Intent;
public sealed record StartChess(bool? White, ChessLevel? Level, bool OnSite) : Intent;
public sealed record Sum(string Answer) : Intent;
public sealed record Stop : Intent;
public sealed record Repeat : Intent;
public sealed record Help : Intent;
public sealed record Greeting : Intent;
public sealed record Yes : Intent;
public sealed record No : Intent;
public sealed record NeedsDetail(string Question) : Intent;
public sealed record Chat(string Text) : Intent;

/// <summary>Deterministic, offline command understanding. Anything it does not recognise becomes <see cref="Chat"/>.</summary>
public static partial class Router
{
    const RegexOptions I = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    [GeneratedRegex(@"^\W*(?:(?:hey|ok|okay|hi|hello|yo)\W+)?(?:j\.?\s?a\.?\s?r\.?\s?v\.?\s?i\.?\s?s\b\.?|jervis|jarvis's)[\s,.!:;-]*", I)]
    private static partial Regex Wake();
    public static string StripWake(string text) => Wake().Replace(text, "", 1);
    public static bool HasWake(string text) => Wake().IsMatch(text);

    static bool M(string t, string p, out Match m) => (m = Regex.Match(t, p, I)).Success;
    static bool M(string t, string p) => Regex.IsMatch(t, p, I);
    static string Clean(string s) => s.Trim(' ', '.', ',', '!', '?', '"', '\'', '“', '”');

    public static Intent Parse(string raw, DateTimeOffset now)
    {
        bool woke = HasWake(raw);
        var full = Wake().Replace(raw, "", 1).Trim();
        var t = Regex.Replace(full, @"^(?:(?:please|could you|can you|would you|will you|i want you to|i need you to)\s+)+", "", I);
        t = Regex.Replace(t, @"[\s,]*(?:please|for me|thanks|thank you)?[\s.!?]*$", "", I).Trim();
        if (t.Length == 0) return woke ? new Greeting() : new Chat("");
        if (M(t, @"^(hi|hello|hey|good (morning|afternoon|evening))$")) return new Greeting();

        if (M(t, @"^(stop|quiet|be quiet|shush|silence|shut up|enough|stop (talking|speaking))$")) return new Stop();
        if (M(t, @"^(no|nope|cancel|cancel (it|that|this|the (move|action|request))|never ?mind|don'?t|don'?t do (it|that))$")) return new No();
        if (M(t, @"^(yes|yeah|yep|confirm|approve|do it|go ahead|proceed)$")) return new Yes();
        if (M(t, @"^(repeat( that)?|say (that|it) again|what did you say)$")) return new Repeat();
        if (M(t, @"^(help|what can (you|i) (do|say)|commands)$")) return new Help();

        if (Calculator.TryAnswer(t) is { } sum) return new Sum(sum);
        if (M(t, @"\bchess\b") && M(t, @"\b(play|start|open|new|game|begin|match|let'?s)\b") && !M(t, @"^(what|who|how|why|when)\b"))
            return new StartChess(M(t, @"\b(?:as|i'?m|i am|i'?ll be|with|play) (?:the )?black\b") ? false : M(t, @"\b(?:as|i'?m|i am|i'?ll be|with|play) (?:the )?white\b") ? true : null, M(t, @"\b(easy|beginner)\b") ? ChessLevel.Easy : M(t, @"\b(hard|difficult|expert|strong)\b") ? ChessLevel.Hard : M(t, @"\b(medium|normal)\b") ? ChessLevel.Medium : null, M(t, @"chess\.?\s?com|lichess|\bonline\b"));

        // Free-text capture first, so that a note about a timer stays a note.
        if (M(t, @"^(?:take|make|add|write|create|save)?\s*(?:a |me a )?note(?: down)?(?: that| to self)?\s*[:,-]?\s*(.*)$", out var m) && !M(t, @"^notes?\b.*\b(show|list)"))
            return Clean(m.Groups[1].Value) is { Length: > 0 } n ? new AddNote(n) : new NeedsDetail("What should the note say?");
        if (M(t, @"^(?:show|list|read|open|what are)(?: me)?(?: all)?(?: my| the)? notes?$")) return new ShowSaved(false);
        if (M(t, @"^(?:what do you remember|show (?:my |your )?memories|what do you know about me)")) return new ShowSaved(true);
        if (M(t, @"^remember(?: that)?\s+(.+)$", out m)) return new Remember(Clean(m.Groups[1].Value));
        if (M(t, @"^forget(?: that| about)?\s+(.+)$", out m)) return new Forget(Clean(m.Groups[1].Value));

        if (M(t, @"^(?:set (?:a |me a )?)?remind(?:er)?\b(.*)$", out m)) return ParseReminder(m.Groups[1].Value, now);

        if (M(t, @"\btimers?\b|\bcountdown\b|\balarms?\b|\breminders?\b"))
        {
            if (M(t, @"^(?:cancel|stop|kill|clear|delete|remove|end|dismiss|turn off)\b(.*)$", out m))
            {
                var r = m.Groups[1].Value;
                bool all = M(r, @"\ball\b|\bevery\b|\b(?:timers|reminders|alarms)\b"), last = M(r, @"\b(that|this|last|latest)\b");
                var label = Clean(Regex.Replace(r, @"\b(all|every|of|my|the|that|this|last|latest|a|timers?|countdowns?|alarms?|reminders?|for|to|called|named)\b", " ", I));
                label = Regex.Replace(label, @"\s+", " ");
                return new CancelTimers(label.Length > 0 ? label : null, all, last);
            }
            if (M(t, @"\b(how (long|much)|left|remaining|status)\b|^(?:show|list|check)\b|^(?:what|which) (?:timers?|reminders?|alarms?|(?:are|is) (?:my|the|on my))\b") && !M(t, @"\b(interrupt|embedded|code)\b") && !Durations.TryFind(t, out _, out _)) return new TimerStatus();
            if (Durations.TryFind(t, out var span, out var rest))
            {
                if (span < TimeSpan.FromSeconds(1)) return new NeedsDetail("How long should the timer run?");
                if (span > TimeSpan.FromDays(30)) return new NeedsDetail("Timers can run for up to 30 days. How long would you like?");
                return new SetTimer(span, TimerLabel(rest));
            }
            if (M(t, @"\balarm\b") && Durations.TryFindClock(t.Replace(" for ", " at "), now, out var due, out _)) return new SetReminder(due, "Alarm");
            if (M(t, @"\b(set|start|create|make|begin|new)\b") || M(t, @"^timer$")) return new NeedsDetail("How long should the timer run?");
        }
        if (M(t, @"^how (long|much time)( is| do i have)? (left|remaining)")) return new TimerStatus();

        if (M(t, @"^(?:what(?:'s| is)?|tell me|give me)?\s*(?:the )?(?:current )?time(?: is it| now)?(?: right now| now)?$|^what time is it")) return new TellTime();
        if (M(t, @"^(?:what(?:'s| is)?|tell me)?\s*(?:the |today'?s )?(?:current )?date(?: today)?$|^what day is (?:it|today)|^what(?:'s| is) today")) return new TellDate();

        if (M(t, @"\bvolume\b|\blouder\b|\bquieter\b|\bsound\b|^(?:un)?mute(?: (?:the )?(?:pc|computer|speakers?|audio))?$"))
        {
            var d = Durations.WordsToDigits(t);
            if (M(d, @"\bunmute\b|\bsound on\b")) return new Volume(VolumeOp.Unmute);
            if (M(d, @"\bmute\b|\bsound off\b")) return new Volume(VolumeOp.Mute);
            bool hasNum = M(d, @"\b(\d{1,3})\s*(?:%|percent)?", out m); int v = hasNum ? Math.Clamp(int.Parse(m.Groups[1].Value), 0, 100) : 10;
            if (M(d, @"\b(up|raise|increase|louder)\b")) return hasNum && M(d, @"\bto\b") ? new Volume(VolumeOp.Set, v) : new Volume(VolumeOp.Change, v);
            if (M(d, @"\b(down|lower|decrease|reduce|quieter)\b")) return hasNum && M(d, @"\bto\b") ? new Volume(VolumeOp.Set, v) : new Volume(VolumeOp.Change, -v);
            if (M(d, @"\b(max|maximum|full)\b")) return new Volume(VolumeOp.Set, 100);
            if (hasNum) return new Volume(VolumeOp.Set, v);
            if (M(d, @"\bvolume\b")) return new Volume(VolumeOp.Read);
        }
        if (M(t, @"^(?:play|pause|resume|unpause)(?: (?:the )?(?:music|song|video|media|playback|it))?$")) return new Media(MediaOp.PlayPause);
        if (M(t, @"^(?:next|skip)(?: (?:the |this )?(?:song|track|video|one))?$")) return new Media(MediaOp.Next);
        if (M(t, @"^(?:previous|last|go back a)(?: (?:song|track|video))$")) return new Media(MediaOp.Previous);

        if (M(t, @"^lock(?: (?:my |the )?(?:pc|computer|screen|laptop|workstation))?$")) return new Power(PowerOp.Lock);
        if (M(t, @"^(?:shut ?down|power off|turn off)(?: (?:my |the )?(?:pc|computer|laptop|system|machine))?$")) return new Power(PowerOp.Shutdown);
        if (M(t, @"^(?:restart|reboot)(?: (?:my |the )?(?:pc|computer|laptop|system|machine))?$")) return new Power(PowerOp.Restart);
        if (M(t, @"^(?:sleep|go to sleep|put (?:my |the )?(?:pc|computer|laptop) to sleep)$")) return new Power(PowerOp.Sleep);

        if (M(t, @"\bplugins? folder\b")) return new OpenPlugins();
        if (M(t, @"\b(server|minecraft) log\b")) return new SummarizeLog();

        if (M(t, @"^(?:how(?:'s| is| much| are)|what(?:'s| is)|show|check|system|cpu|ram|memory|battery|disk|storage)\b") &&
            M(t, @"\b(cpu|processor|ram|memory usage|memory (?:is|do|left|free)|free memory|battery|disk|storage|free space|system (?:stats|status|statistics|info)|(?:my )?(?:pc|computer) (?:doing|running|status|performance))\b", out m))
        {
            var w = m.Value.ToLowerInvariant();
            return new Stats(w.Contains("cpu") || w.Contains("processor") ? "cpu" : w.Contains("ram") || w.Contains("memory") ? "ram" : w.Contains("battery") ? "battery" : w.Contains("disk") || w.Contains("storage") || w.Contains("space") ? "disk" : "all");
        }

        if (M(t, "^(?:move|archive)\\s+(?:the file\\s+)?(?:\"([^\"]+)\"|(.+?))\\s+(?:to|into)\\s+(?:\"([^\"]+)\"|(.+))$", out m))
            return new MoveFile(m.Groups[1].Success ? m.Groups[1].Value : Clean(m.Groups[2].Value), m.Groups[3].Success ? m.Groups[3].Value : Clean(m.Groups[4].Value));
        if (M(t, @"^(?:find|search|look)(?: for)? (?:my |the |a )?files?(?: called| named| about| with| for)?\s+(.+)$", out m) ||
            M(t, @"^(?:find|search for|look for)\s+(.+?)\s+(?:in|on) my (?:files|folders|documents|pc|computer)$", out m) ||
            M(t, @"^search my (?:files|folders|documents|pc|computer) for\s+(.+)$", out m)) return new FindFiles(Clean(m.Groups[1].Value));
        if (M(t, @"^(?:search|google|look up|search up|browse)(?: (?:the )?(?:web|internet|google|online))?(?: for)?\s+(.+)$", out m)) return new WebSearch(Clean(m.Groups[1].Value));
        if (M(t, @"^(?:open|launch|start|run|go to)(?: up)?\s+(?:the |my )?(.+?)(?: app| application| program)?$", out m)) return new OpenTarget(Clean(m.Groups[1].Value));
        if (M(t, @"^(?:close|quit|exit)\s+(?:the |my )?(.+?)(?: app| application| program)?$", out m)) return new CloseApp(Clean(m.Groups[1].Value));
        return new Chat(full);
    }

    static string TimerLabel(string rest)
    {
        Match m;
        if ((m = Regex.Match(rest, @"\b(?:called|named|labell?ed)\s+(.+)$", I)).Success) return Label(m.Groups[1].Value);
        if ((m = Regex.Match(rest, @"#\s*(?:timer\s*)?for\s+(?:the |my |a )?(.+)$", I)).Success) return Label(m.Groups[1].Value);
        if ((m = Regex.Match(rest, @"^(?:set|start|create|make|begin|new|add)?\s*(?:me )?(?:up )?(?:a |an |the |another )?(.*?)\s*(?:timer|countdown)\b", I)).Success) return Label(m.Groups[1].Value);
        return "";
        static string Label(string s) { s = Clean(Regex.Replace(s, @"[#]|\btimer\b|\bnew\b|\banother\b", "", I)); return s.Length > 40 ? s[..40] : s; }
    }

    static Intent ParseReminder(string body, DateTimeOffset now)
    {
        DateTimeOffset due; string rest;
        // "in <duration>" keeps the reminder text free to mention numbers.
        if (Regex.IsMatch(body, @"\bin\b", I) && Durations.TryFind(body, out var span, out rest) && Regex.IsMatch(rest, @"\bin\s+#", I) && span < TimeSpan.FromDays(366))
        { due = now + span; rest = Regex.Replace(rest, @"\bin\s+#", " ", I).Replace("#", " "); }
        else if (!Durations.TryFindClock(body, now, out due, out rest)) return new NeedsDetail("When should I remind you?");
        rest = Clean(Regex.Replace(Regex.Replace(rest, @"\s+", " ").Trim(), @"^(?:me\s+)?(?:(?:to|that|about)\s+)?|\s+(?:to|me)$", "", I));
        return rest.Length == 0 ? new NeedsDetail("What should I remind you about?") : new SetReminder(due, rest);
    }
}
