using System.Globalization;
using System.Net;
using System.Text;

namespace Bebrow;

/// <summary>Turning what people type into an address, and addresses into something readable.
/// shared/rules/addresses.json holds cases the Qt version must answer alike.</summary>
public static class Address
{
    static readonly HashSet<string> Schemes = new(StringComparer.OrdinalIgnoreCase)
        { "http", "https", "file", "ftp", "view-source", "about", "data", "blob" };

    static readonly IdnMapping Idn = new() { UseStd3AsciiRules = false, AllowUnassigned = true };

    /// <summary>The parts of an address. Host is empty for addresses without one.</summary>
    public readonly record struct Parts(string Scheme, string User, string Host, string Port, string Rest)
    {
        public bool IsWeb => Scheme is "http" or "https";
        public string Origin => $"{Scheme}://{Host}{(Port.Length > 0 ? ":" + Port : "")}";
    }

    /// <summary>Splits an address the way browsers do. Hosts come back in lower case and in technical (xn--) form.</summary>
    public static Parts Split(string url)
    {
        var colon = url.IndexOf(':');
        if (colon <= 0 || !char.IsAsciiLetter(url[0])) return new("", "", "", "", url);
        for (var i = 0; i < colon; i++)
            if (!char.IsAsciiLetterOrDigit(url[i]) && url[i] is not ('+' or '-' or '.')) return new("", "", "", "", url);
        var scheme = url[..colon].ToLowerInvariant();
        var rest = url[(colon + 1)..];
        if (!rest.StartsWith("//", StringComparison.Ordinal)) return new(scheme, "", "", "", rest);
        rest = rest[2..];
        var end = rest.AsSpan().IndexOfAny("/?#\\");
        var authority = end < 0 ? rest : rest[..end];
        rest = end < 0 ? "" : rest[end..];
        var at = authority.LastIndexOf('@');
        var user = at < 0 ? "" : authority[..at];
        var host = authority[(at + 1)..];
        var port = "";
        var c = host.LastIndexOf(':');
        if (c >= 0 && !host.EndsWith(']') && host[(c + 1)..].All(char.IsAsciiDigit)) (host, port) = (host[..c], host[(c + 1)..]);
        return new(scheme, user, Technical(host), port, rest);
    }

    public static string Host(string url) => Split(url).Host;

    static string Technical(string host)
    {
        host = host.ToLowerInvariant();
        if (Ascii.IsValid(host)) return host;
        try { return Idn.GetAscii(host); }
        catch (ArgumentException) { return host; }
    }

    static bool IsIp(string host) =>
        IPAddress.TryParse(host.Trim('[', ']'), out var ip) && (ip.GetAddressBytes().Length == 16 || host.Count(ch => ch == '.') == 3);

    /// <summary>Hosts that normally have no certificate, so plain http is the sensible default.</summary>
    public static bool IsLocal(string host)
    {
        host = host.ToLowerInvariant().Trim('[', ']');
        if (host == "localhost" || host.EndsWith(".localhost") || host.EndsWith(".local") || host.EndsWith(".test") || host.EndsWith(".internal")) return true;
        if (!IsIp(host) || !IPAddress.TryParse(host, out var ip)) return false;
        if (IPAddress.IsLoopback(ip) || ip.IsIPv6LinkLocal || ip.IsIPv6UniqueLocal) return true;
        var b = ip.GetAddressBytes();
        return b.Length == 4 && (b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and < 32) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254));
    }

    public static bool IsThisComputer(string host) => host is "localhost" or "127.0.0.1" or "[::1]" or "::1";

    public static bool LooksLikeAddress(string text)
    {
        if (text.Length == 0 || text.Any(char.IsWhiteSpace)) return false;
        var cut = text.IndexOfAny(['/', '?', '#']);
        var host = cut < 0 ? text : text[..cut];
        host = host[(host.LastIndexOf('@') + 1)..];
        var colon = host.LastIndexOf(':');
        if (colon >= 0 && colon < host.Length - 1 && host[(colon + 1)..].All(char.IsAsciiDigit)) host = host[..colon];
        else if (colon >= 0 && !IsIp(host)) return false;
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || IsIp(host)) return true;
        if (!host.Contains('.') || host.StartsWith('.') || host.Contains("..")) return false;
        host = host.TrimEnd('.');
        var last = host[(host.LastIndexOf('.') + 1)..];
        // "3.14" is a number. A real ending has no digits, unless it is an internationalised (xn--) one.
        return last.Length >= 2 && (last.All(char.IsLetter) || last.StartsWith("xn--", StringComparison.OrdinalIgnoreCase));
    }

    internal static string Search(string text, string searchUrl) => searchUrl.Replace("%s",
        WebUtility.UrlEncode(text).Replace("(", "%28").Replace(")", "%29").Replace("!", "%21").Replace("*", "%2A"));

    /// <summary>For Ctrl+Enter: "example" becomes www.example.com. Empty when the text is not a bare name.</summary>
    public static string Completed(string text)
    {
        text = text.Trim();
        return text.Length > 0 && text.All(c => char.IsLetterOrDigit(c) || c == '-') ? $"www.{text}.com" : "";
    }

    /// <summary>An address if it looks like one, otherwise a search. Empty when there is nothing to open.</summary>
    public static string FromTyped(string text, string searchUrl)
    {
        text = text.Trim();
        if (text.Length == 0) return "";
        var p = Split(text);
        if (p.Scheme == "javascript") return Search(text, searchUrl); // pasting scripts into the bar is a known trick on people
        if (Schemes.Contains(p.Scheme) && !(p.Scheme.Contains('.') || LooksLikeAddress(text)))
        {
            var good = !p.IsWeb || (p.Host.Length > 0 && !p.User.Contains('@') && !p.Host.Any(ch => char.IsWhiteSpace(ch) || ch is '<' or '>' or '"' or '%'));
            return good ? text.Replace(" ", "%20") : Search(text, searchUrl);
        }
        if (LooksLikeAddress(text))
        {
            var cut = text.IndexOfAny(['/', '?', '#', ':']);
            var host = cut < 0 ? text : text[..cut];
            var full = (IsLocal(host) || host.StartsWith('[') ? "http://" : "https://") + text;
            if (!Split(full).User.Contains('@')) return full;
        }
        return Search(text, searchUrl);
    }

    /// <summary>What a program argument means: a file, an address, or nothing.</summary>
    public static string FromArgument(string text)
    {
        if (text.StartsWith('-')) return "";
        if (!text.Contains("://") && File.Exists(text)) return new Uri(Path.GetFullPath(text)).AbsoluteUri;
        return FromTyped(text, "");
    }

    static string Script(Rune r) => r.Value switch
    {
        < 0x250 or (>= 0x1E00 and < 0x1F00) => "latin",
        >= 0x370 and < 0x400 or (>= 0x1F00 and < 0x2000) => "greek",
        >= 0x400 and < 0x530 => "cyrillic",
        >= 0x530 and < 0x590 => "armenian",
        >= 0x590 and < 0x600 => "hebrew",
        >= 0x600 and < 0x780 => "arabic",
        >= 0x900 and < 0x980 => "devanagari",
        >= 0xE00 and < 0xE80 => "thai",
        >= 0x3040 and < 0x3100 or (>= 0x3400 and < 0xA000) or (>= 0x20000 and < 0x32000) => "han and kana",
        >= 0xAC00 and < 0xD7B0 or (>= 0x1100 and < 0x1200) => "hangul",
        _ => $"block {r.Value >> 8}",
    };

    static bool OneScript(string label) => label.EnumerateRunes().Where(Rune.IsLetter).Select(Script).Distinct().Count() <= 1;

    /// <summary>Latin letters without any mark that are easily taken for an ordinary one.</summary>
    const string Doubles = "ıĸſƅƚƨƽǀǃȷ";

    /// <summary>The host as people should read it. Names that use foreign letters to look like another site, such as
    /// a Cyrillic "apple.com" or a "paypal" with another letter for the l, stay in their technical form (xn--…).</summary>
    public static string ShownHost(string host)
    {
        if (!host.Contains("xn--")) return host;
        string plain;
        try { plain = Idn.GetUnicode(host); }
        catch (ArgumentException) { return host; }
        var labels = plain.Split('.');
        var latin = plain.EnumerateRunes().Where(Rune.IsLetter).All(r => Script(r) == "latin")
            && !plain.Any(ch => Doubles.Contains(ch) && !(ch == 'ı' && labels[^1] is ("tr" or "az"))); // an ordinary letter in Turkish
        var foreignAllThrough = !Ascii.IsValid(labels[^1]) && labels.All(OneScript);
        return latin || foreignAllThrough ? plain : host;
    }

    /// <summary>Short form for the address bar when it is not being edited: the host, then the rest. Leaves out a name
    /// before an @, because "bank.example@evil.example" leads to evil.example.</summary>
    public static (string Host, string Path) Shown(string url)
    {
        var p = Split(url);
        if (p.Host.Length == 0) return ("", p.Scheme is "" ? url : p.Scheme == "file" ? Unescape(url) : url);
        var host = ShownHost(p.Host);
        if (host.StartsWith("www.", StringComparison.Ordinal)) host = host[4..];
        if (p.Port.Length > 0) host += ":" + p.Port;
        if (!p.IsWeb) return (p.Scheme + "://" + host, Unescape(p.Rest));
        return (host, p.Rest == "/" ? "" : Unescape(p.Rest));
    }

    public static string Display(string url)
    {
        var (host, rest) = Shown(url);
        return host + rest;
    }

    /// <summary>Letters of other alphabets become readable again. Spaces, controls and direction marks stay escaped.</summary>
    static string Unescape(string text)
    {
        if (!text.Contains('%')) return text;
        var plain = Uri.UnescapeDataString(text);
        var sb = new StringBuilder(plain.Length);
        foreach (var r in plain.EnumerateRunes())
        {
            var risky = Rune.IsControl(r) || Rune.IsWhiteSpace(r) || Rune.GetUnicodeCategory(r) is UnicodeCategory.Format or UnicodeCategory.OtherNotAssigned
                || r.Value is '%' or 0xFFFD;
            if (risky) return text;
            sb.Append(r);
        }
        return sb.ToString();
    }

    public static string Bytes(double n)
    {
        if (n < 1024 * 1024) return $"{(n is > 0 and < 1024 ? 1 : Math.Max(0, n) / 1024):0} KB";
        var mb = n / (1024 * 1024);
        return mb < 1000 ? $"{mb:0} MB" : $"{mb / 1024:0.0} GB";
    }
}
