using System.Text.RegularExpressions;

namespace Jarvis.Core;

public static class Redactor
{
    static readonly (Regex, string)[] Rules =
    [
        (new(@"-----BEGIN [^-]+-----.*?(-----END [^-]+-----|$)", RegexOptions.Singleline), "[key]"),
        (new(@"\b(?:sk|pk|ghp|gho|xox[abp]|AKIA|glpat|hf)[-_]?[A-Za-z0-9_-]{12,}"), "[token]"),
        (new(@"\beyJ[\w-]+\.[\w-]+\.[\w-]*"), "[token]"),
        (new(@"(?i)\b(password|passwd|secret|token|api[-_ ]?key|authorization|bearer|rcon\.password)(\s*[:=]\s*|\s+)(?:bearer\s+)?\S+"), "$1$2[redacted]"),
        (new(@"\b[\w.+-]+@[\w-]+\.[\w.-]+\b"), "[email]"),
        (new(@"(?<![\d.])(?:\d{1,3}\.){3}\d{1,3}(?::\d+)?(?![\d.])"), "[address]"),
        (new(@"(?<![\w:])(?:[0-9a-fA-F]{1,4}:){4,7}[0-9a-fA-F]{1,4}(?![\w:])"), "[address]"),
        (new(@"\b[A-Fa-f0-9]{32,}\b"), "[token]"),
    ];
    public static string Clean(string s) { foreach (var (r, to) in Rules) s = r.Replace(s, to); return s; }
}

public static class ServerLog
{
    /// <summary>A local, factual summary of a Minecraft server log. Nothing leaves the PC.</summary>
    public static string Summarize(IEnumerable<string> lines)
    {
        int total = 0, warn = 0, err = 0; string? version = null; bool started = false, stopped = false;
        var players = new HashSet<string>(); var errors = new Dictionary<string, int>();
        foreach (var l in lines)
        {
            total++;
            if (Regex.Match(l, @"Starting minecraft server version (\S+)") is { Success: true } v) version = v.Groups[1].Value;
            if (l.Contains("Done (")) started = true;
            if (l.Contains("Stopping server")) stopped = true;
            if (Regex.Match(l, @"\]: (\w{2,16}) joined the game") is { Success: true } j) players.Add(j.Groups[1].Value);
            if (l.Contains("WARN]") || l.Contains("/WARN")) warn++;
            if (l.Contains("ERROR]") || l.Contains("/ERROR"))
            {
                err++;
                var key = Redactor.Clean(Regex.Replace(l, @"^(\[[^\]]*\]\s*)+:?\s*", "")); key = key.Length > 110 ? key[..110] + "…" : key;
                errors[key] = errors.GetValueOrDefault(key) + 1;
            }
        }
        if (total == 0) return "That log is empty.";
        var s = $"{(version is null ? "The log" : $"Minecraft {version}")}: {(stopped ? "the server stopped" : started ? "the server started" : "no completed start found")}. {err} error{(err == 1 ? "" : "s")}, {warn} warning{(warn == 1 ? "" : "s")}, {players.Count} player{(players.Count == 1 ? "" : "s")} joined.";
        foreach (var (k, n) in errors.OrderByDescending(e => e.Value).Take(3)) s += $"\n• {(n > 1 ? $"{n}× " : "")}{k}";
        return s;
    }
}
