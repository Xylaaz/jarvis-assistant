using System.Text;
using System.Text.RegularExpressions;

namespace Jarvis.Core;

public readonly record struct Move(byte From, byte To, char Promo = '\0')
{
    public string Uci => $"{(char)('a' + From % 8)}{From / 8 + 1}{(char)('a' + To % 8)}{To / 8 + 1}{(Promo == '\0' ? "" : char.ToLower(Promo))}";
}

/// <summary>Chess rules. Squares run a1 = 0 to h8 = 63; upper case pieces are White.</summary>
public sealed class ChessBoard
{
    public const string Start = "rnbqkbnr/pppppppp/8/8/8/8/PPPPPPPP/RNBQKBNR w KQkq - 0 1";
    public readonly char[] Sq = new char[64]; public bool White = true; public int Castle, Ep = -1, Half, Full = 1;   // Castle bits: K1 Q2 k4 q8
    static readonly (int, int)[] Kn = [(1, 2), (2, 1), (-1, 2), (-2, 1), (1, -2), (2, -1), (-1, -2), (-2, -1)], Diag = [(1, 1), (1, -1), (-1, 1), (-1, -1)], Line = [(1, 0), (-1, 0), (0, 1), (0, -1)], All = [.. Diag, .. Line];

    public ChessBoard(string fen = Start)
    {
        var p = fen.Split(' '); int r = 7, f = 0;
        foreach (var c in p[0]) if (c == '/') { r--; f = 0; } else if (char.IsDigit(c)) f += c - '0'; else Sq[r * 8 + f++] = c;
        White = p[1] == "w"; foreach (var c in p[2]) Castle |= c switch { 'K' => 1, 'Q' => 2, 'k' => 4, 'q' => 8, _ => 0 };
        if (p[3] != "-") Ep = (p[3][1] - '1') * 8 + p[3][0] - 'a'; if (p.Length > 5) { Half = int.Parse(p[4]); Full = int.Parse(p[5]); }
    }
    ChessBoard(ChessBoard b) { b.Sq.CopyTo(Sq, 0); (White, Castle, Ep, Half, Full) = (b.White, b.Castle, b.Ep, b.Half, b.Full); }

    public string Key()
    {
        var s = new StringBuilder(); for (int r = 7; r >= 0; r--) { int e = 0; for (int f = 0; f < 8; f++) { var c = Sq[r * 8 + f]; if (c == 0) e++; else { if (e > 0) s.Append(e); e = 0; s.Append(c); } } if (e > 0) s.Append(e); if (r > 0) s.Append('/'); }
        s.Append(White ? " w " : " b "); if (Castle == 0) s.Append('-'); else { if ((Castle & 1) != 0) s.Append('K'); if ((Castle & 2) != 0) s.Append('Q'); if ((Castle & 4) != 0) s.Append('k'); if ((Castle & 8) != 0) s.Append('q'); }
        return s.Append(' ').Append(Ep < 0 ? "-" : Name(Ep)).ToString();
    }
    public string Fen => $"{Key()} {Half} {Full}";
    public static string Name(int s) => $"{(char)('a' + s % 8)}{s / 8 + 1}";
    static bool IsW(char c) => c is >= 'A' and <= 'Z';

    public bool Attacked(int s, bool byWhite)
    {
        int f = s % 8, r = s / 8, pr = byWhite ? r - 1 : r + 1;
        if (pr is >= 0 and < 8) { char p = byWhite ? 'P' : 'p'; if (f > 0 && Sq[pr * 8 + f - 1] == p || f < 7 && Sq[pr * 8 + f + 1] == p) return true; }
        foreach (var (a, b) in Kn) if ((uint)(f + a) < 8 && (uint)(r + b) < 8 && Sq[(r + b) * 8 + f + a] == (byWhite ? 'N' : 'n')) return true;
        for (int i = 0; i < 8; i++)
        {
            var (a, b) = All[i]; char slide = i < 4 ? 'B' : 'R';
            for (int n = 1, x = f + a, y = r + b; (uint)x < 8 && (uint)y < 8; n++, x += a, y += b)
            { var c = Sq[y * 8 + x]; if (c == 0) continue; if (IsW(c) == byWhite) { var u = char.ToUpperInvariant(c); if (u == slide || u == 'Q' || u == 'K' && n == 1) return true; } break; }
        }
        return false;
    }
    public bool InCheck(bool white) { int k = Array.IndexOf(Sq, white ? 'K' : 'k'); return k >= 0 && Attacked(k, !white); }

    public void Pseudo(List<Move> l, bool capturesOnly = false)
    {
        l.Clear();
        for (int s = 0; s < 64; s++)
        {
            char c = Sq[s]; if (c == 0 || IsW(c) != White) continue; int f = s % 8, r = s / 8;
            switch (char.ToUpperInvariant(c))
            {
                case 'P':
                    int d = White ? 1 : -1, t = s + 8 * d; bool last = r == (White ? 6 : 1);
                    void Add(int to) { if (last) foreach (var q in "QRBN") { l.Add(new((byte)s, (byte)to, q)); if (capturesOnly) break; } else l.Add(new((byte)s, (byte)to)); }
                    if (Sq[t] == 0 && (!capturesOnly || last)) { Add(t); if (r == (White ? 1 : 6) && Sq[t + 8 * d] == 0 && !capturesOnly) l.Add(new((byte)s, (byte)(t + 8 * d))); }
                    foreach (int a in stackalloc[] { -1, 1 }) if ((uint)(f + a) < 8 && (Sq[t + a] != 0 ? IsW(Sq[t + a]) != White : t + a == Ep)) Add(t + a);
                    break;
                case 'N': foreach (var (a, b) in Kn) if ((uint)(f + a) < 8 && (uint)(r + b) < 8) { int to = (r + b) * 8 + f + a; if (Sq[to] == 0 ? !capturesOnly : IsW(Sq[to]) != White) l.Add(new((byte)s, (byte)to)); } break;
                case 'K':
                    foreach (var (a, b) in All) if ((uint)(f + a) < 8 && (uint)(r + b) < 8) { int to = (r + b) * 8 + f + a; if (Sq[to] == 0 ? !capturesOnly : IsW(Sq[to]) != White) l.Add(new((byte)s, (byte)to)); }
                    if (!capturesOnly && s == (White ? 4 : 60))
                    {
                        int k = White ? 1 : 4, q = White ? 2 : 8;
                        if ((Castle & k) != 0 && Sq[s + 1] == 0 && Sq[s + 2] == 0 && !Attacked(s, !White) && !Attacked(s + 1, !White)) l.Add(new((byte)s, (byte)(s + 2)));
                        if ((Castle & q) != 0 && Sq[s - 1] == 0 && Sq[s - 2] == 0 && Sq[s - 3] == 0 && !Attacked(s, !White) && !Attacked(s - 1, !White)) l.Add(new((byte)s, (byte)(s - 2)));
                    }
                    break;
                default:
                    foreach (var (a, b) in char.ToUpperInvariant(c) switch { 'B' => Diag, 'R' => Line, _ => All })
                        for (int x = f + a, y = r + b; (uint)x < 8 && (uint)y < 8; x += a, y += b) { int to = y * 8 + x; if (Sq[to] == 0) { if (!capturesOnly) l.Add(new((byte)s, (byte)to)); continue; } if (IsW(Sq[to]) != White) l.Add(new((byte)s, (byte)to)); break; }
                    break;
            }
        }
    }
    static int Rights(int s) => s switch { 0 => 2, 7 => 1, 4 => 3, 56 => 8, 63 => 4, 60 => 12, _ => 0 };
    public ChessBoard After(Move m)
    {
        var b = new ChessBoard(this); char c = Sq[m.From]; bool pawn = c is 'P' or 'p'; b.Half = pawn || Sq[m.To] != 0 ? 0 : Half + 1;
        b.Sq[m.From] = '\0'; b.Sq[m.To] = m.Promo == '\0' ? c : White ? m.Promo : char.ToLowerInvariant(m.Promo);
        if (pawn && m.To == Ep) b.Sq[m.To + (White ? -8 : 8)] = '\0';
        if (c is 'K' or 'k' && Math.Abs(m.To - m.From) == 2) { bool k = m.To > m.From; int from = k ? m.To + 1 : m.To - 2, to = k ? m.To - 1 : m.To + 1; b.Sq[to] = b.Sq[from]; b.Sq[from] = '\0'; }
        b.Castle &= ~(Rights(m.From) | Rights(m.To)); b.Ep = pawn && Math.Abs(m.To - m.From) == 16 ? (m.From + m.To) / 2 : -1; b.White = !White; if (!White) b.Full++;
        return b;
    }
    public List<Move> Legal() { var l = new List<Move>(48); Pseudo(l); l.RemoveAll(m => After(m).InCheck(White)); return l; }
    public long Perft(int d) { if (d == 0) return 1; long n = 0; foreach (var m in Legal()) n += After(m).Perft(d - 1); return n; }
    public bool Bare() { int minor = 0; foreach (var c in Sq) switch (char.ToUpperInvariant(c)) { case '\0': case 'K': break; case 'B': case 'N': minor++; break; default: return false; } return minor <= 1; }

    public string San(Move m)
    {
        char c = char.ToUpperInvariant(Sq[m.From]); bool cap = Sq[m.To] != 0 || c == 'P' && m.To == Ep; var next = After(m); string s;
        if (c == 'K' && Math.Abs(m.To - m.From) == 2) s = m.To > m.From ? "O-O" : "O-O-O";
        else if (c == 'P') s = (cap ? (char)('a' + m.From % 8) + "x" : "") + Name(m.To) + (m.Promo == '\0' ? "" : "=" + m.Promo);
        else
        {
            var rivals = Legal().Where(x => x.To == m.To && x.From != m.From && Sq[x.From] == Sq[m.From]).ToList(); var dis = "";
            if (rivals.Count > 0) dis = rivals.All(x => x.From % 8 != m.From % 8) ? Name(m.From)[..1] : rivals.All(x => x.From / 8 != m.From / 8) ? Name(m.From)[1..] : Name(m.From);
            s = c + dis + (cap ? "x" : "") + Name(m.To);
        }
        return s + (next.InCheck(next.White) ? next.Legal().Count == 0 ? "#" : "+" : "");
    }
    static readonly Dictionary<char, string> Names = new() { ['P'] = "pawn", ['N'] = "knight", ['B'] = "bishop", ['R'] = "rook", ['Q'] = "queen", ['K'] = "king" };
    public string Speak(Move m)
    {
        var san = San(m); char c = char.ToUpperInvariant(Sq[m.From]); bool cap = san.Contains('x');
        var s = san.StartsWith("O-O-O") ? "I castle queenside" : san.StartsWith("O-O") ? "I castle kingside" : $"{char.ToUpper(Names[c][0])}{Names[c][1..]} {(cap ? "takes" : "to")} {Name(m.To)}";
        if (m.Promo != '\0') s += ", promoting to a " + Names[m.Promo]; return s + (san.EndsWith('#') ? ". Checkmate." : san.EndsWith('+') ? ", check." : ".");
    }

    /// <summary>Legal moves matching something said or typed: "knight to f3", "e4", "Nf3", "e2 to e4", "castle kingside".</summary>
    public List<Move>? Match(string text)
    {
        var t = " " + text.ToLowerInvariant().Replace("night ", "knight ").Replace("kknight", "knight") + " "; var legal = Legal();
        t = Regex.Replace(t, @"\b(please|jarvis|move|play|my|the|i|a|go|with|from|on|piece|to a)\b|[.,!?]", " ");
        if (Regex.IsMatch(t, @"castl|o-o|0-0")) { bool q = Regex.IsMatch(t, @"queen|long|o-o-o|0-0-0"); var k = legal.FindAll(m => char.ToUpperInvariant(Sq[m.From]) == 'K' && Math.Abs(m.To - m.From) == 2); return k.Count > 1 ? k.FindAll(m => q ? m.To < m.From : m.To > m.From) : k; }
        foreach (var san in legal.Where(m => string.Equals(San(m).TrimEnd('+', '#').Replace("=", ""), text.Trim().TrimEnd('+', '#', '.', '!').Replace("=", ""), StringComparison.Ordinal))) return [san];
        string[] digits = ["one", "two", "three", "four", "five", "six", "seven", "eight"]; for (int i = 0; i < 8; i++) t = Regex.Replace(t, $@"\b([a-h])\s*-?\s*(?:{digits[i]}|{i + 1})\b", m => m.Groups[1].Value + (i + 1)); t = Regex.Replace(t, @"\b([a-h]) for\b", "${1}4");
        char piece = '\0'; char promo = '\0'; var pm = Regex.Match(t, @"(?:=|promot\w*|becom\w*|into|\bfor)\s*(?:to|a|an|=)?\s*(queen|rook|bishop|knight)"); if (pm.Success) { promo = Names.First(n => n.Value == pm.Groups[1].Value).Key; t = t.Remove(pm.Index, pm.Length); }
        var first = Regex.Match(t, @"\b(pawn|knight|bishop|rook|queen|king)\b"); if (first.Success) piece = Names.First(n => n.Value == first.Value).Key;
        var sq = Regex.Matches(t, @"[a-h][1-8]").Select(m => (m.Value[1] - '1') * 8 + m.Value[0] - 'a').ToList();
        if (sq.Count == 0 && Regex.Match(t, @"\b(?:takes?|captures?|x)\s+(pawn|knight|bishop|rook|queen)\b") is { Success: true } tk) { var v = Names.First(n => n.Value == tk.Groups[1].Value).Key; var mover = Regex.Match(t, @"\b(pawn|knight|bishop|rook|queen|king)\s+(?:takes?|captures?|x)"); return legal.FindAll(m => char.ToUpperInvariant(Sq[m.To]) == v && (!mover.Success || char.ToUpperInvariant(Sq[m.From]) == piece) && m.Promo is '\0' or 'Q'); }
        if (sq.Count is 0 or > 2) return null;
        var rest = Regex.Replace(t, @"[a-h][1-8]|\b(pawn|knight|bishop|rook|queen|king|takes?|captures?|x|to|on|check|checkmate|mate|and|en|passant)\b|[\s-]", ""); if (rest.Length > 0 && !Regex.IsMatch(rest, "^[a-h]$")) return null;
        if (piece == '\0' && sq.Count == 1) piece = 'P';
        var r = legal.FindAll(m => m.To == sq[^1] && (sq.Count == 1 || m.From == sq[0]) && (piece == '\0' || char.ToUpperInvariant(Sq[m.From]) == piece) && (m.Promo == '\0' || m.Promo == (promo == '\0' ? 'Q' : promo)));
        if (r.Count > 1 && Regex.Match(t, @"\b([a-h])\b") is { Success: true } file) r = r.FindAll(m => m.From % 8 == file.Value[0] - 'a');
        return r;
    }
}

/// <summary>A small alpha-beta engine with a time limit.</summary>
public sealed class ChessEngine
{
    static readonly int[] Val = new int[128]; static readonly int[][] Pst = new int[128][]; readonly Dictionary<string, int> _seen = []; long _stop; bool _out; readonly List<Move>[] _lists = [.. Enumerable.Range(0, 64).Select(_ => new List<Move>(64))]; readonly Move[] _killer = new Move[64];
    public long Nodes { get; private set; }
    static ChessEngine()
    {
        foreach (var (c, v) in new[] { ('P', 100), ('N', 320), ('B', 330), ('R', 500), ('Q', 900), ('K', 0) }) { Val[c] = v; Val[char.ToLower(c)] = v; }
        string[] t = ["P0 0 0 0 0 0 0 0 50 50 50 50 50 50 50 50 10 10 20 30 30 20 10 10 5 5 10 25 25 10 5 5 0 0 0 20 20 0 0 0 5 -5 -10 0 0 -10 -5 5 5 10 10 -20 -20 10 10 5 0 0 0 0 0 0 0 0",
            "N-50 -40 -30 -30 -30 -30 -40 -50 -40 -20 0 0 0 0 -20 -40 -30 0 10 15 15 10 0 -30 -30 5 15 20 20 15 5 -30 -30 0 15 20 20 15 0 -30 -30 5 10 15 15 10 5 -30 -40 -20 0 5 5 0 -20 -40 -50 -40 -30 -30 -30 -30 -40 -50",
            "B-20 -10 -10 -10 -10 -10 -10 -20 -10 0 0 0 0 0 0 -10 -10 0 5 10 10 5 0 -10 -10 5 5 10 10 5 5 -10 -10 0 10 10 10 10 0 -10 -10 10 10 10 10 10 10 -10 -10 5 0 0 0 0 5 -10 -20 -10 -10 -10 -10 -10 -10 -20",
            "R0 0 0 0 0 0 0 0 5 10 10 10 10 10 10 5 -5 0 0 0 0 0 0 -5 -5 0 0 0 0 0 0 -5 -5 0 0 0 0 0 0 -5 -5 0 0 0 0 0 0 -5 -5 0 0 0 0 0 0 -5 0 0 0 5 5 0 0 0",
            "Q-20 -10 -10 -5 -5 -10 -10 -20 -10 0 0 0 0 0 0 -10 -10 0 5 5 5 5 0 -10 -5 0 5 5 5 5 0 -5 0 0 5 5 5 5 0 -5 -10 5 5 5 5 5 0 -10 -10 0 5 0 0 0 0 -10 -20 -10 -10 -5 -5 -10 -10 -20",
            "K-30 -40 -40 -50 -50 -40 -40 -30 -30 -40 -40 -50 -50 -40 -40 -30 -30 -40 -40 -50 -50 -40 -40 -30 -30 -40 -40 -50 -50 -40 -40 -30 -20 -30 -30 -40 -40 -30 -30 -20 -10 -20 -20 -20 -20 -20 -20 -10 20 20 0 0 0 0 20 20 20 30 10 0 0 10 30 20"];
        foreach (var s in t) { var v = s[1..].Split(' ').Select(int.Parse).ToArray(); var w = new int[64]; for (int i = 0; i < 64; i++) w[i] = v[(7 - i / 8) * 8 + i % 8]; Pst[s[0]] = w; Pst[char.ToLower(s[0])] = v.Select((_, i) => w[(7 - i / 8) * 8 + i % 8]).ToArray(); }
    }
    static int Eval(ChessBoard b)
    {
        int s = 0, heavy = 0, wk = 0, bk = 0;
        for (int i = 0; i < 64; i++) { char c = b.Sq[i]; if (c == 0) continue; if (c == 'K') { wk = i; continue; } if (c == 'k') { bk = i; continue; } int v = Val[c]; if (v > 100) heavy += v; s += c < 'a' ? v + Pst[c][i] : -v - Pst[c][i]; }
        if (heavy > 2600) s += Pst['K'][wk] - Pst['k'][bk]; else { static int Mid(int k) => 14 - 4 * (Math.Abs(2 * (k % 8) - 7) / 2 + Math.Abs(2 * (k / 8) - 7) / 2); s += Mid(wk) - Mid(bk); int d = Math.Abs(wk % 8 - bk % 8) + Math.Abs(wk / 8 - bk / 8); if (s > 300) s += (14 - d) * 4 - Mid(bk) * 3; else if (s < -300) s -= (14 - d) * 4 - Mid(wk) * 3; }
        return b.White ? s : -s;
    }
    bool Time() { if ((++Nodes & 1023) == 0 && Environment.TickCount64 > _stop) _out = true; return _out; }
    int Quiet(ChessBoard b, int a, int z, int ply)
    {
        if (Time()) return 0; int e = Eval(b); if (e >= z || ply > 40) return e; if (e > a) a = e; var l = _lists[ply]; b.Pseudo(l, true); Sort(b, l, default);
        foreach (var m in l) { if (b.Sq[m.To] is 'K' or 'k') return 30000; var n = b.After(m); if (n.InCheck(b.White)) continue; int v = -Quiet(n, -z, -a, ply + 1); if (_out) return 0; if (v >= z) return v; if (v > a) a = v; }
        return a;
    }
    void Sort(ChessBoard b, List<Move> l, Move first, int ply = 63) { var k = _killer[ply]; int S(Move m) => m == first ? 1000000 : b.Sq[m.To] != 0 ? 10000 + Val[b.Sq[m.To]] * 10 - Val[b.Sq[m.From]] : m.Promo == 'Q' ? 9000 : m == k ? 8000 : Pst[b.Sq[m.From]][m.To] - Pst[b.Sq[m.From]][m.From]; l.Sort((x, y) => S(y).CompareTo(S(x))); }
    int Search(ChessBoard b, int d, int a, int z, int ply)
    {
        if (Time()) return 0; if (b.Half >= 100 || b.Bare()) return 0; bool chk = b.InCheck(b.White); if (chk && ply < 30) d++; if (d <= 0) return Quiet(b, a, z, ply);
        var l = _lists[ply]; b.Pseudo(l); Sort(b, l, default, ply); int n = 0;
        foreach (var m in l)
        {
            var x = b.After(m); if (x.InCheck(b.White)) continue; n++; int v;
            if (n > 4 && d >= 3 && !chk && b.Sq[m.To] == 0 && m.Promo == '\0') { v = -Search(x, d - 2, -a - 1, -a, ply + 1); if (v > a) v = -Search(x, d - 1, -z, -a, ply + 1); } else v = -Search(x, d - 1, -z, -a, ply + 1);
            if (_out) return 0; if (v >= z) { if (b.Sq[m.To] == 0) _killer[ply] = m; return v; } if (v > a) a = v;
        }
        return n == 0 ? chk ? -29000 + ply : 0 : a;
    }
    /// <param name="slack">Centipawns of deliberate inaccuracy for easier levels.</param>
    public Move Best(ChessBoard b, int ms, int maxDepth, int slack, IEnumerable<string> history, Random rnd)
    {
        _seen.Clear(); foreach (var h in history) _seen[h] = _seen.GetValueOrDefault(h) + 1; _stop = Environment.TickCount64 + ms; _out = false; Nodes = 0; Array.Clear(_killer);
        var root = b.Legal(); if (root.Count == 0) throw new InvalidOperationException("The game is over."); var score = root.ToDictionary(m => m, _ => 0); Move best = root[0]; Sort(b, root, default);
        for (int d = 1; d <= maxDepth && !_out; d++)
        {
            int a = -32000; Move now = default; var round = new Dictionary<Move, int>();
            foreach (var m in root) { var x = b.After(m); int v = _seen.GetValueOrDefault(x.Key()) >= 1 ? 0 : -Search(x, d - 1, -32000, slack > 0 ? 32000 : -a, 1); if (_out) break; round[m] = v; if (v > a) { a = v; now = m; } }
            if (round.Count == root.Count || now != default && round.ContainsKey(best)) { if (now != default) best = now; if (round.Count == root.Count) score = round; }
            root.Sort((x, y) => x == best ? -1 : y == best ? 1 : score[y].CompareTo(score[x])); if (a > 28000) break;
        }
        if (slack > 0 && score[best] < 28000) { var ok = root.Where(m => score[m] >= score[best] - slack).ToList(); best = ok[rnd.Next(ok.Count)]; }
        return best;
    }
}

public enum ChessLevel { Easy, Medium, Hard }

/// <summary>One game between the user and Jarvis.</summary>
public sealed class ChessGame
{
    readonly object _gate = new(); readonly List<(ChessBoard Before, Move M, string San)> _moves = []; readonly ChessEngine _engine = new(); int _id;
    public ChessBoard Board { get; private set; } = new(); public bool Active { get; private set; } public bool UserWhite { get; private set; } = true; public ChessLevel Level { get; private set; } = ChessLevel.Medium; public string Result { get; private set; } = ""; public bool Thinking { get; private set; }
    /// <summary>Jarvis moved, or the game ended. Text is meant to be spoken.</summary>
    public event Action<string>? Said;
    public Random Random { get; init; } = new();

    public void New(bool userWhite, ChessLevel level) { lock (_gate) { _id++; Board = new(); _moves.Clear(); Result = ""; UserWhite = userWhite; Level = level; Active = true; Thinking = false; } if (!userWhite) _ = Reply(); }
    public void Close() { lock (_gate) { _id++; Active = false; Thinking = false; } }
    void Finish()
    {
        var b = Board; if (b.Legal().Count == 0) Result = !b.InCheck(b.White) ? "Stalemate. It’s a draw." : b.White == UserWhite ? "Checkmate. I win this one." : "Checkmate. You win. Well played.";
        else if (b.Bare()) Result = "Neither side can checkmate. It’s a draw."; else if (b.Half >= 100) Result = "Fifty moves without progress. It’s a draw."; else { var k = b.Key(); if (_moves.Count(m => m.Before.Key() == k) >= 2) Result = "The position repeated three times. It’s a draw."; }
    }
    void Apply(Move m) { _moves.Add((Board, m, Board.San(m))); Board = Board.After(m); Finish(); }

    /// <summary>Plays the user's move. Returns an error message, or null when it was played.</summary>
    public string? Play(Move m)
    {
        string result;
        lock (_gate)
        {
            if (!Active) return "No game is running."; if (Result.Length > 0) return "This game is over. Start a new one."; if (Board.White != UserWhite) return "It’s my move. One moment.";
            if (!Board.Legal().Contains(m)) return "That move isn’t legal."; Apply(m); result = Result;
        }
        if (result.Length > 0) Said?.Invoke(result); else _ = Reply(); return null;
    }
    async Task Reply()
    {
        int id; ChessBoard b; List<string> past; lock (_gate) { id = _id; b = Board; past = [.. _moves.Select(m => m.Before.Key())]; Thinking = true; }
        var (ms, depth, slack) = Level switch { ChessLevel.Easy => (250, 2, 90), ChessLevel.Medium => (500, 5, 18), _ => (1500, 20, 0) };
        var m = await Task.Run(() => { lock (_engine) return _engine.Best(b, ms, depth, slack, past, Random); }).ConfigureAwait(false); string say;
        lock (_gate) { if (id != _id) return; Thinking = false; say = b.Speak(m); Apply(m); if (Result.Length > 0) say = say.Replace(" Checkmate.", "") + " " + Result; }
        Said?.Invoke(say);
    }
    public string Undo() { lock (_gate) { if (Thinking) return "One moment, I’m thinking."; int n = Math.Min(_moves.Count, Board.White == UserWhite ? 2 : 1); if (n == 0 || !UserWhite && _moves.Count <= 1) return "There’s nothing to take back."; Board = _moves[^n].Before; _moves.RemoveRange(_moves.Count - n, n); Result = ""; _id++; return "Taken back. Your move."; } }
    public string Resign() { lock (_gate) { if (!Active || Result.Length > 0) return "No game is running."; _id++; Thinking = false; return Result = "You resigned. Good game."; } }
    public object State()
    {
        lock (_gate) return new { active = Active, fen = Board.Fen, userWhite = UserWhite, level = Level.ToString(), result = Result, thinking = Thinking, check = Board.InCheck(Board.White), moves = _moves.Select(m => m.San), last = _moves.Count > 0 ? _moves[^1].M.Uci : "", legal = Active && Result.Length == 0 && Board.White == UserWhite ? Board.Legal().Select(m => m.Uci) : [] };
    }
}
