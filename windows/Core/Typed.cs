using System.Globalization;

namespace Bebrow;

/// <summary>Two things the address field does by itself: sums, and short words for searches, such as "yt music". Nothing of it leaves the computer
/// before Enter. shared/rules/typed.json holds cases the Qt version must answer alike.</summary>
public static class Typed
{
    /// <summary>The answer to a sum, or an empty text when it is none.</summary>
    public static string Sum(string text)
    {
        text = text.Trim();
        if (text.EndsWith('=')) text = text[..^1];
        if (text.Length is 0 or > 100) return "";
        text = text.Replace('×', '*').Replace('÷', '/').Replace('−', '-').Replace("% of ", "%*");
        if (text.Any(c => !(char.IsAsciiDigit(c) || "+-*/^%()., ".Contains(c))) || !text.Any(char.IsAsciiDigit)) return "";
        // A date or a telephone number is no sum.
        foreach (var sign in "-/") if (text.Count(c => c == sign) > 1 && text.All(c => char.IsAsciiDigit(c) || c == sign)) return "";
        var r = new Reader(text);
        var answer = r.Whole();
        if (!r.Good || !r.Calculated || !double.IsFinite(answer) || Math.Abs(answer) >= 1e15) return "";
        var said = answer.ToString("0.##########", CultureInfo.InvariantCulture);
        return said == "-0" ? "0" : said;
    }

    ref struct Reader(string text)
    {
        readonly string s = text;
        int i, _deep;
        public bool Good = true, Calculated;

        public double Whole()
        {
            var v = Add();
            if (Next() != '\0') Good = false;
            return v;
        }

        char Next()
        {
            while (i < s.Length && s[i] == ' ') i++;
            return i < s.Length ? s[i] : '\0';
        }

        double Add()
        {
            var v = Times();
            while (Good && Next() is '+' or '-')
            {
                var minus = s[i++] == '-';
                var w = Times();
                v = minus ? v - w : v + w;
                Calculated = true;
            }
            return v;
        }

        double Times()
        {
            var v = Signed();
            while (Good && Next() is '*' or '/')
            {
                var by = s[i++] == '/';
                var w = Signed();
                v = by ? v / w : v * w;
                Calculated = true;
            }
            return v;
        }

        double Signed()
        {
            if (Next() == '-') { i++; return -Deeper(); }
            var v = One();
            while (Next() == '%') { i++; v /= 100; }
            if (Next() != '^') return v;
            i++;
            Calculated = true;
            return Math.Pow(v, Deeper());
        }

        double Deeper()
        {
            if (++_deep > 50) { Good = false; return 0; }
            var v = Signed();
            _deep--;
            return v;
        }

        double One()
        {
            if (Next() == '(')
            {
                i++;
                if (++_deep > 50) { Good = false; return 0; }
                var v = Add();
                _deep--;
                if (Next() == ')') i++; else Good = false;
                return v;
            }
            var from = i;
            while (i < s.Length && (char.IsAsciiDigit(s[i]) || s[i] is '.' or ',')) i++;
            return Number(s[from..i]);
        }

        /// <summary>A comma before three digits stands between thousands, any other one before the decimals.</summary>
        double Number(string n)
        {
            var parts = n.Split(',');
            if (parts.Length > 1 && !n.Contains('.') && parts.Length == 2 && parts[1].Length != 3) n = $"{parts[0]}.{parts[1]}";
            else if (parts.Length > 1 && parts.Skip(1).Any(p => p.Split('.')[0].Length != 3)) Good = false;
            else n = n.Replace(",", "");
            if (n.Length == 0 || !char.IsAsciiDigit(n[^1]) || !double.TryParse(n, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v)) { Good = false; return 0; }
            return v;
        }
    }

    /// <summary>The words and where they search, from the settings: one to a line, first the word, then an address with %s in it.</summary>
    public static IEnumerable<(string Word, string Address)> Words(string lines) =>
        lines.Split('\n').Select(l => l.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(p => p.Length == 2 && Share.IsPage(p[1]) && p[1].Contains("%s") && !p[1].Any(char.IsWhiteSpace)).Select(p => (p[0].ToLowerInvariant(), p[1]));

    /// <summary>For "yt music": the word, and where it leads. Empty when the text does not begin with such a word.</summary>
    public static (string Word, string Address) Search(string text, string lines)
    {
        var p = text.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (p.Length < 2) return ("", "");
        var found = Words(lines).FirstOrDefault(w => w.Word.Equals(p[0], StringComparison.OrdinalIgnoreCase));
        return found.Word is null ? ("", "") : (found.Word, Address.Search(p[1], found.Address));
    }
}
