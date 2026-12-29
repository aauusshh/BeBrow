using System.Runtime.InteropServices;
using System.Text;

namespace Bebrow;

/// <summary>What the lists allow a page as a whole.</summary>
public readonly record struct PageRules(bool AllowAll, bool NoGeneralHiding, bool NoHiding);

/// <summary>Answers "should this request load?" and "what should this page hide?".</summary>
public sealed class Blocker
{
    public sealed record Source(string Key, string Title, string Url);

    public static readonly Source[] Sources =
    [
        new("easylist", "EasyList (ads)", "https://easylist.to/easylist/easylist.txt"),
        new("easyprivacy", "EasyPrivacy (trackers)", "https://easylist.to/easylist/easyprivacy.txt"),
        new("cookies", "EasyList Cookie (consent notices)", "https://secure.fanboy.co.nz/fanboy-cookiemonster.txt"),
    ];

    volatile FilterList[] _lists = [];

    public int Rules => _lists.Sum(l => l.Rules);
    public bool Ready => _lists.Length > 0;

    /// <summary>Replaces the lists in one step. The old ones stay mapped until the program ends, because a request
    /// may be looking at them on another thread.</summary>
    public void Use(IEnumerable<FilterList> lists) => _lists = [.. lists];

    public bool Blocks(string url, string host, string pageHost, Kind kind, PageRules page = default)
    {
        var lists = _lists;
        if (lists.Length == 0 || page.AllowAll || host.Length == 0) return false;
        var hit = false;
        if (host != pageHost && kind != Kind.Popup) // host rules are about other people's servers
            foreach (var l in lists) hit |= l.HasHost(host);
        var found = Look(lists, url, pageHost, kind, false);
        if ((found & Is.Important) != 0) return true;
        return (hit || (found & Is.HostStart) != 0) && (found & Is.Exception) == 0;
    }

    static Is Look(FilterList[] lists, string url, string pageHost, Kind kind, bool forPage)
    {
        if (url.Length > 8192) url = url[..8192]; // data inside an address, not worth reading
        Span<byte> raw = stackalloc byte[url.Length <= 2048 ? url.Length : 0];
        if (raw.Length < url.Length) raw = new byte[url.Length];
        Span<byte> lower = stackalloc byte[url.Length <= 2048 ? url.Length : 0];
        if (lower.Length < url.Length) lower = new byte[url.Length];
        for (var i = 0; i < url.Length; i++)
        {
            var c = url[i] < 128 ? (byte)url[i] : (byte)'?';
            raw[i] = c;
            lower[i] = c is >= (byte)'A' and <= (byte)'Z' ? (byte)(c | 32) : c;
        }
        var start = lower.IndexOf("://"u8);
        start = start < 0 ? 0 : start + 3;
        var end = lower[start..].IndexOfAny((byte)'/', (byte)'?', (byte)'#');
        end = end < 0 ? url.Length : start + end;
        var at = lower[start..end].LastIndexOf((byte)'@');
        if (at >= 0) start += at + 1;

        Span<uint> hashes = stackalloc uint[12];
        var n = 0;
        for (var rest = pageHost.AsSpan(); rest.Length > 0 && n < hashes.Length;)
        {
            hashes[n++] = Hash.Short(rest);
            var dot = rest.IndexOf('.');
            if (dot < 0) break;
            rest = rest[(dot + 1)..];
        }
        var third = !SameSite(Encoding.ASCII.GetString(lower[start..end]), pageHost);
        Is found = 0;
        var r = new Request(raw, lower, start, end, hashes[..n], third, kind, forPage);
        foreach (var l in lists) found |= l.Check(r);
        return found;
    }

    /// <summary>Exceptions that cover a whole page. Ask once per page and hand the answer to <see cref="Blocks"/>.</summary>
    public PageRules ForPage(string url)
    {
        var found = Look(_lists, url, Address.Host(url), 0, true);
        if ((found & Is.Exception) == 0) return default;
        return new((found & Is.WholePage) != 0, (found & Is.NoGenericHiding) != 0, (found & Is.NoHiding) != 0);
    }

    static readonly HashSet<string> SharedEndings =
        [.. "co com net org gov edu ac or ne go gob nom mil sch ltd plc me info web id in biz".Split(' ')];
    static readonly HashSet<string> SharedHosts =
        [.. "github.io gitlab.io pages.dev workers.dev netlify.app vercel.app herokuapp.com blogspot.com web.app firebaseapp.com azurewebsites.net cloudfront.net amazonaws.com appspot.com r2.dev fly.dev onrender.com".Split(' ')];

    /// <summary>The part of a host that one owner holds. A short list of shared endings stands in for the full public
    /// suffix list, which would be larger than everything else here together.</summary>
    public static string Site(string host)
    {
        var port = host.LastIndexOf(':');
        if (port > 0 && !host.EndsWith(']')) host = host[..port];
        var labels = host.Split('.');
        if (labels.Length <= 2 || labels.All(l => l.All(char.IsAsciiDigit))) return host;
        var take = labels[^1].Length == 2 && SharedEndings.Contains(labels[^2]) ? 3 : 2;
        if (SharedHosts.Contains($"{labels[^2]}.{labels[^1]}")) take = 3;
        return string.Join('.', labels[^Math.Min(take, labels.Length)..]);
    }

    public static bool SameSite(string a, string b) => a == b || Site(a) == Site(b);

    // -- hiding -------------------------------------------------------------------------------------

    /// <summary>Style rules that hide empty ad boxes on this page.</summary>
    public string PageCss(string host, PageRules page = default)
    {
        if (page.AllowAll || page.NoHiding) return "";
        HashSet<string> hide = [], spare = [];
        foreach (var l in _lists)
        {
            l.ForSite(host, hide, spare);
            if (!page.NoGeneralHiding) l.Everywhere(hide);
        }
        hide.ExceptWith(spare);
        return Css(hide);
    }

    /// <summary>General hiding rules, but only for class names and ids the page really uses.</summary>
    public string CssForNames(string host, IEnumerable<string> classes, IEnumerable<string> ids, PageRules page = default)
    {
        if (page.AllowAll || page.NoHiding || page.NoGeneralHiding) return "";
        HashSet<string> hide = [], spare = [], unused = [];
        foreach (var l in _lists)
        {
            foreach (var c in classes) l.ForName("." + c, hide);
            foreach (var i in ids) l.ForName("#" + i, hide);
            l.ForSite(host, unused, spare);
        }
        hide.ExceptWith(spare);
        return Css(hide);
    }

    static string Css(IEnumerable<string> selectors)
    {
        // One rule per selector: a single unsupported selector would void a joined list.
        var sb = new StringBuilder();
        foreach (var s in selectors.Order(StringComparer.Ordinal)) sb.Append(s).Append("{display:none!important}\n");
        return sb.ToString();
    }

    // -- list files ------------------------------------------------------------------------------------

    /// <summary>Refuse a login page or an error page that arrived in place of a list.</summary>
    public static bool LooksLikeList(string text)
    {
        var head = text.AsSpan(0, Math.Min(4000, text.Length));
        return text.Length > 1000 && !head.Contains("<html", StringComparison.OrdinalIgnoreCase) && (head.Contains("[Adblock", StringComparison.Ordinal) || head.TrimStart().StartsWith("!"));
    }

    public static string Version(string text)
    {
        foreach (var line in text.AsSpan(0, Math.Min(4000, text.Length)).EnumerateLines())
        {
            var l = line.TrimStart("! \t");
            foreach (var word in (string[])["Version:", "Last modified:"])
                if (line.StartsWith("!") && l.StartsWith(word, StringComparison.OrdinalIgnoreCase)) return l[word.Length..].Trim().ToString();
        }
        return "unknown";
    }
}

/// <summary>The list files on disk. The program folder holds the compiled lists BeBrow ships with. Newer ones that were
/// downloaded lie in the data folder and win.</summary>
public sealed class FilterFiles(string shipped, string downloaded)
{
    static string Suffix => ".list";

    string? Newest(string key)
    {
        if (Directory.Exists(downloaded))
            foreach (var p in Directory.GetFiles(downloaded, $"{key}-*{Suffix}").OrderByDescending(p => p, StringComparer.Ordinal)) return p;
        return null;
    }

    public List<FilterList> Open(IEnumerable<string> keys)
    {
        var lists = new List<FilterList>();
        foreach (var key in keys)
        {
            var list = Newest(key) is { } p ? FilterList.Open(p) : null;
            list ??= FilterList.Open(Path.Combine(shipped, key + Suffix));
            if (list is not null) lists.Add(list);
        }
        return lists;
    }

    /// <summary>The rules the person wrote, as one more list. Null when there are none.</summary>
    public FilterList? Own(string rules)
    {
        if (rules.Trim().Length == 0) return null;
        var path = Path.Combine(downloaded, $"own-{Fingerprint(rules):x16}{Suffix}");
        if (!File.Exists(path)) Files.WriteSafely(path, FilterList.Compile(rules));
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
        return FilterList.Open(path);
    }

    static ulong Fingerprint(string s) => BitConverter.ToUInt64(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(s)));

    /// <summary>Keeps a downloaded list. False when it is not one.</summary>
    public bool Store(string key, string text, DateTime utc)
    {
        if (!Blocker.LooksLikeList(text)) return false;
        Files.WriteSafely(Path.Combine(downloaded, $"{key}-{utc:yyyyMMddHHmmss}{Suffix}"), FilterList.Compile(text));
        Files.WriteJson(Path.Combine(downloaded, key + ".json"), new JsonMap { ["version"] = Blocker.Version(text), ["when"] = new DateTimeOffset(utc).ToUnixTimeSeconds() });
        return true;
    }

    /// <summary>When the list was last fetched, in Unix time. 0 while the shipped one is in use.</summary>
    public double When(string key) => Files.ReadJson(Path.Combine(downloaded, key + ".json")) is JsonMap m ? m.Number("when") : 0;

    public string VersionOf(string key) =>
        (Files.ReadJson(Path.Combine(downloaded, key + ".json")) ?? Files.ReadJson(Path.Combine(shipped, key + ".json"))) is JsonMap m ? m.Text("version") : "";

    /// <summary>Removes downloaded lists that a newer one has replaced. Call at start, before anything is mapped.</summary>
    public void Tidy()
    {
        if (!Directory.Exists(downloaded)) return;
        foreach (var g in Directory.GetFiles(downloaded, "*" + Suffix).GroupBy(p => Path.GetFileName(p).Split('-')[0]))
            foreach (var old in (g.Key == "own" ? g.OrderByDescending(File.GetLastWriteTimeUtc) : g.OrderByDescending(p => p, StringComparer.Ordinal)).Skip(1))
                try { File.Delete(old); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
