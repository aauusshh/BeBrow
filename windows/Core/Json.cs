using System.Globalization;
using System.Text;

namespace Bebrow;

/// <summary>A small JSON reader and writer. Objects become <see cref="JsonMap"/>, lists <see cref="JsonList"/>,
/// numbers double, and everything else its plain C# type. It needs no reflection, so it costs nothing at start.</summary>
public sealed class JsonMap : Dictionary<string, object?>
{
    public JsonMap() : base(StringComparer.Ordinal) { }
    public string Text(string key, string fallback = "") => TryGetValue(key, out var v) && v is string s ? s : fallback;
    public double Number(string key, double fallback = 0) => TryGetValue(key, out var v) && v is double d ? d : fallback;
    public bool Flag(string key, bool fallback = false) => TryGetValue(key, out var v) && v is bool b ? b : fallback;
    public JsonList List(string key) => TryGetValue(key, out var v) && v is JsonList l ? l : [];
    public JsonMap? Map(string key) => TryGetValue(key, out var v) ? v as JsonMap : null;
}

public sealed class JsonList : List<object?>;

public static class Json
{
    public static object? Parse(string text)
    {
        var r = new Reader(text);
        var value = r.Value(0);
        r.Space();
        return r.AtEnd ? value : throw new FormatException("text after the end of the JSON value");
    }

    /// <summary>The value, or null when the text is not JSON.</summary>
    public static object? TryParse(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        try { return Parse(text); }
        catch (FormatException) { return null; }
    }

    public static string Write(object? value)
    {
        var sb = new StringBuilder();
        Append(sb, value);
        return sb.ToString();
    }

    static void Append(StringBuilder sb, object? value)
    {
        switch (value)
        {
            case null: sb.Append("null"); break;
            case bool b: sb.Append(b ? "true" : "false"); break;
            case string s: Quote(sb, s); break;
            case int i: sb.Append(i.ToString(CultureInfo.InvariantCulture)); break;
            case long l: sb.Append(l.ToString(CultureInfo.InvariantCulture)); break;
            case double d: sb.Append(double.IsFinite(d) ? d.ToString("R", CultureInfo.InvariantCulture) : "null"); break;
            case IEnumerable<KeyValuePair<string, object?>> map:
                sb.Append('{');
                var first = true;
                foreach (var (k, v) in map)
                {
                    if (!first) sb.Append(',');
                    first = false;
                    Quote(sb, k);
                    sb.Append(':');
                    Append(sb, v);
                }
                sb.Append('}');
                break;
            case IEnumerable<object?> list:
                sb.Append('[');
                var head = true;
                foreach (var v in list)
                {
                    if (!head) sb.Append(',');
                    head = false;
                    Append(sb, v);
                }
                sb.Append(']');
                break;
            default: throw new ArgumentException($"cannot write {value.GetType()}");
        }
    }

    public static string Quote(string s)
    {
        var sb = new StringBuilder(s.Length + 2);
        Quote(sb, s);
        return sb.ToString();
    }

    static void Quote(StringBuilder sb, string s)
    {
        sb.Append('"');
        foreach (var c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                // "<" and the two line separators are safe in JSON but not in every script it is pasted into.
                case < ' ' or '<' or '\u2028' or '\u2029': sb.Append("\\u").Append(((int)c).ToString("x4")); break;
                default: sb.Append(c); break;
            }
        }
        sb.Append('"');
    }

    ref struct Reader(string text)
    {
        readonly string s = text;
        int i;

        public readonly bool AtEnd => i >= s.Length;

        public void Space()
        {
            while (i < s.Length && s[i] is ' ' or '\n' or '\r' or '\t' or '\uFEFF') i++;
        }

        readonly FormatException Bad() => new($"not JSON at {i}");

        public object? Value(int depth)
        {
            if (depth > 200) throw Bad();
            Space();
            if (i >= s.Length) throw Bad();
            switch (s[i])
            {
                case '{':
                    i++;
                    var map = new JsonMap();
                    Space();
                    if (Take('}')) return map;
                    do
                    {
                        Space();
                        var key = Str();
                        Space();
                        if (!Take(':')) throw Bad();
                        map[key] = Value(depth + 1);
                        Space();
                    } while (Take(','));
                    if (!Take('}')) throw Bad();
                    return map;
                case '[':
                    i++;
                    var list = new JsonList();
                    Space();
                    if (Take(']')) return list;
                    do
                    {
                        list.Add(Value(depth + 1));
                        Space();
                    } while (Take(','));
                    if (!Take(']')) throw Bad();
                    return list;
                case '"': return Str();
                case 't': Word("true"); return true;
                case 'f': Word("false"); return false;
                case 'n': Word("null"); return null;
                default:
                    var start = i;
                    while (i < s.Length && s[i] is >= '0' and <= '9' or '-' or '+' or '.' or 'e' or 'E') i++;
                    if (double.TryParse(s.AsSpan(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out var d)) return d;
                    throw Bad();
            }
        }

        bool Take(char c)
        {
            if (i < s.Length && s[i] == c) { i++; return true; }
            return false;
        }

        void Word(string w)
        {
            if (string.CompareOrdinal(s, i, w, 0, w.Length) != 0) throw Bad();
            i += w.Length;
        }

        string Str()
        {
            if (!Take('"')) throw Bad();
            var start = i;
            while (i < s.Length && s[i] != '"' && s[i] != '\\') i++;
            if (i >= s.Length) throw Bad();
            if (s[i] == '"') return s[start..i++];
            var sb = new StringBuilder(s, start, i - start, 256);
            while (true)
            {
                if (i >= s.Length) throw Bad();
                var c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) throw Bad();
                c = s[i++];
                switch (c)
                {
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'u':
                        if (i + 4 > s.Length || !ushort.TryParse(s.AsSpan(i, 4), NumberStyles.HexNumber, null, out var u)) throw Bad();
                        sb.Append((char)u);
                        i += 4;
                        break;
                    case '"' or '\\' or '/': sb.Append(c); break;
                    default: throw Bad();
                }
            }
        }
    }
}
