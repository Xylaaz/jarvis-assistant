using System.Globalization;
using System.Text.RegularExpressions;

namespace Jarvis.Core;

/// <summary>Instant, exact answers for spoken or typed arithmetic. No AI involved.</summary>
public static class Calculator
{
    const RegexOptions I = RegexOptions.IgnoreCase;
    /// <summary>Returns a sentence such as "1 + 1 is 2.", or null when the text is not a sum.</summary>
    public static string? TryAnswer(string text)
    {
        var t = text.Trim().TrimEnd('?', '.', '!', ' '); if (t.Length is 0 or > 200) return null;
        t = Regex.Replace(t, @"^(?:(?:yo|hey|ok|okay|so|and|um|uh|well|bro|dude|jarvis|it was|it's|i said|can you tell me|do you know|please)[\s,]+)+", "", I);
        t = Regex.Replace(t, @"[\s,]+(?:bro|man|jarvis|please|buddy|dude(?<!(?:plus|minus|times|by|over|[+*/x-])\s+dude))$", "", I);
        t = Regex.Replace(t, @"^(?:hey |ok |so |and )*(?:what(?:'s| is| does| are)?|how much (?:is|are)|calculate|compute|work out|solve|tell me|do the math(?: on)?)\s+(?:the )?(?:answer (?:to|of) |result of |sum of |value of )?", "", I);
        t = Regex.Replace(t, @"\s*(?:=|(?:is |are )?equals?(?: to)?|(?:is |are )equal(?: to)?|is|makes?|come to)\s*(?:what|how much)?\s*$", "", I);
        // Speech recognition often writes a number next to "plus" as a word that sounds like it.
        const string Op = @"(?:plus|minus|times|over|multiplied by|divided by|[+*/x-])";
        foreach (var (w, n) in new[] { ("to|too|do|dude|due|tu|tool", "two"), ("for|fore|floor", "four"), ("ate|aid", "eight"), ("won|wan", "one"), ("tree|free", "three"), ("sicks|sex", "six"), ("tin", "ten"), ("nigh|nein", "nine") })
            t = Regex.Replace(t, $@"\b(?:{w})\b(?=\s+{Op}(?:\s|$))|(?<=(?:^|\s){Op}\s+)(?:{w})\b", n, I);
        t = Durations.WordsToDigits(t).ToLowerInvariant(); t = Regex.Replace(t, @"(?<=\d),(?=\d{3}\b)", "");
        t = Regex.Replace(t, @"\bpoint\s+(?=\d)", "."); t = Regex.Replace(t, @"(\d)\s+\.(\d)", "$1.$2");
        t = Regex.Replace(t, @"\b(?:the )?square root of\b|√", " sqrt "); t = Regex.Replace(t, @"\b(?:the )?cube root of\b", " cbrt ");
        t = Regex.Replace(t, @"\bto the power of\b|\braised to(?: the)?\b|\*\*", "^"); t = Regex.Replace(t, @"\bsquared\b", "^2"); t = Regex.Replace(t, @"\bcubed\b", "^3");
        t = Regex.Replace(t, @"\b(?:plus|add(?:ed to)?)\b", "+"); t = Regex.Replace(t, @"\b(?:minus|take away|less)\b|[−–]", "-"); t = Regex.Replace(t, @"\b(?:times|multiplied by|multiply by)\b|[×·]|(?<=[\d)\s])x(?=[\d(\s])", "*"); t = Regex.Replace(t, @"\b(?:divided by|over|divide by)\b|÷", "/"); t = Regex.Replace(t, @"\bmod(?:ulo)?\b", "m");
        t = Regex.Replace(t, @"\s*(?:percent|per cent|%)\s+of\s+", " %* "); t = Regex.Replace(t, @"\s*(?:percent|per cent)\b", "%"); t = Regex.Replace(t, @"\bhalf of\b", "0.5 *");
        if (!Regex.IsMatch(t, @"^(?:[\d.+\-*/^%()m\s]|sqrt|cbrt)+$") || !Regex.IsMatch(t, @"\d") || !Regex.IsMatch(t, @"[+*/^%m]|sqrt|cbrt|\d\s*-\s*\d|\)\s*-|-\s*\(") || Regex.IsMatch(t, @"^\s*\d{1,4}\s*[/-]\s*\d{1,2}\s*[/-]\s*\d{1,4}\s*$|^\s*24\s*/\s*7\s*$")) return null;
        var p = new Parser(t); double v; try { v = p.All(); } catch (FormatException) { return null; }
        var shown = Regex.Replace(t.Replace("%*", "% of").Replace("*", "×").Replace("/", "÷").Replace("sqrt", "√").Replace("cbrt", "∛").Replace("m", "mod"), @"\s+", " ").Trim(); shown = Regex.Replace(shown, @"\s*([+×÷^])\s*", m => m.Groups[1].Value == "^" ? "^" : $" {m.Groups[1].Value} "); shown = Regex.Replace(shown, @"\s+%", "%"); shown = Regex.Replace(shown, @"√ (?=\d)", "√"); shown = Regex.Replace(shown, @"(?<=[\d)])\s*-\s*(?=[\d(])", " − ").Trim();
        if (double.IsNaN(v)) return "That has no real answer."; if (double.IsInfinity(v)) return p.DividedByZero ? "You can’t divide by zero." : "That number is too big for me to work out.";
        var r = Math.Round(v, 10); bool exact = Math.Abs(v) < 1e15; var s = exact ? r.ToString(Math.Abs(r) >= 10000 ? "#,0.######" : "0.######", CultureInfo.InvariantCulture) : v.ToString("0.#####e+0", CultureInfo.InvariantCulture); if (s == "-0") s = "0";
        bool rounded = exact && Math.Abs(double.Parse(s.Replace(",", ""), CultureInfo.InvariantCulture) - v) > 1e-9 * Math.Max(1, Math.Abs(v)); return $"{shown} is {(rounded ? "about " : "")}{s}.";
    }
    public static string Speak(string s) => s.Replace("×", "times").Replace("÷", "divided by").Replace(" + ", " plus ").Replace(" − ", " minus ").Replace("√", "the square root of ").Replace("∛", "the cube root of ").Replace("^2 ", " squared ").Replace("^3 ", " cubed ").Replace("^", " to the power of ").Replace("%", " percent").Replace("is -", "is minus ");

    sealed class Parser(string s)
    {
        int _i; int _depth; public bool DividedByZero;
        char Peek() { while (_i < s.Length && s[_i] == ' ') _i++; return _i < s.Length ? s[_i] : '\0'; }
        bool Eat(char c) { if (Peek() != c) return false; _i++; return true; }
        bool Word(string w) { Peek(); if (string.CompareOrdinal(s, _i, w, 0, w.Length) != 0) return false; _i += w.Length; return true; }
        public double All() { var v = Sum(); if (Peek() != '\0') throw new FormatException(); return v; }
        double Sum() { var v = Product(); while (true) if (Eat('+')) v = Plus(v, 1); else if (Eat('-')) v = Plus(v, -1); else return v; }
        // "200 + 10%" means ten percent of 200, as on a pocket calculator.
        double Plus(double v, int sign) { int at = _i; var r = Product(); var piece = s[at.._i].Trim(); return Regex.IsMatch(piece, @"^[\d.]+\s*%$") ? v + sign * v * r : v + sign * r; }
        double Product()
        {
            var v = Unary();
            while (true)
                if (Peek() == '%' && _i + 1 < s.Length && s[_i + 1] == '*') { _i += 2; v = v / 100 * Unary(); }
                else if (Eat('*')) v *= Unary(); else if (Eat('/')) { var d = Unary(); if (d == 0) DividedByZero = true; v = d == 0 ? double.PositiveInfinity : v / d; } else if (Eat('m')) v %= Unary(); else return v;
        }
        double Unary() { if (++_depth > 100) throw new FormatException(); try { if (Eat('-')) return -Unary(); if (Eat('+')) return Unary(); if (Word("sqrt")) return Math.Sqrt(Unary()); if (Word("cbrt")) return Math.Cbrt(Unary()); return Power(); } finally { _depth--; } }
        double Power() { var v = Atom(); if (Eat('^')) v = Math.Pow(v, Unary()); if (Peek() == '%' && !(_i + 1 < s.Length && s[_i + 1] == '*')) { _i++; v /= 100; } return v; }
        double Atom()
        {
            if (Eat('(')) { var v = Sum(); if (!Eat(')')) throw new FormatException(); return v; }
            Peek(); int a = _i; while (_i < s.Length && (char.IsDigit(s[_i]) || s[_i] == '.')) _i++;
            return double.TryParse(s[a.._i], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) ? n : throw new FormatException();
        }
    }
}
