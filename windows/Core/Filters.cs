using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Bebrow;

/// <summary>What a request is for, in the words filter lists use.</summary>
[Flags]
public enum Kind : uint
{
    Script = 1, Image = 2, Stylesheet = 4, Xhr = 8, Subdocument = 16, Ping = 32, Media = 64, Font = 128,
    WebSocket = 256, Object = 512, Other = 1024, Popup = 2048,
    Ordinary = 2047,
}

[Flags]
enum Is : ushort
{
    Exception = 1, Important = 2, HostStart = 4, Start = 8, End = 16, ThirdParty = 32, FirstParty = 64, MatchCase = 128,
    Regex = 256, WholePage = 512, NoGenericHiding = 1024, NoHiding = 2048,
    ForPages = WholePage | NoGenericHiding | NoHiding,
}

[StructLayout(LayoutKind.Sequential)]
struct NetRule
{
    public int Pattern, Domains;
    public Kind Kinds;
    public ushort Length, Included, Excluded;
    public Is Flags;
}

[StructLayout(LayoutKind.Sequential)]
struct Slot { public uint Key; public int First, Count; }

/// <summary>One hiding rule under the hash of a host, a class name or an id.</summary>
[StructLayout(LayoutKind.Sequential)]
struct Hide { public ulong Key; public int Text; public ushort Length, Exception; }

/// <summary>One filter list in a form that needs no reading at start: the file is mapped into memory and used as it is.
///
/// Most lines of EasyList and EasyPrivacy are plain host rules (<c>||ads.example^</c>). Those are a sorted table of
/// 64-bit fingerprints. Every other rule is filed under one word it must contain, so an address is only compared with
/// the few rules that share a word with it.</summary>
public sealed unsafe class FilterList : IDisposable
{
    const uint Magic = 0x33464242; // "BBF3". Raise when the layout changes.
    const int Sections = 9;

    readonly MemoryMappedFile _file;
    readonly MemoryMappedViewAccessor _view;
    readonly byte* _p;
    readonly int* _head;
    readonly Dictionary<int, Regex> _regex = [];

    public int Rules => _head[1];
    public string Path { get; }

    FilterList(string path)
    {
        Path = path;
        using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
        {
            if (f.Length < 128) throw new InvalidDataException();
            _file = MemoryMappedFile.CreateFromFile(f, null, 0, MemoryMappedFileAccess.Read, HandleInheritability.None, true);
            _view = _file.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            _view.SafeMemoryMappedViewHandle.AcquirePointer(ref _p);
            _head = (int*)_p;
            var good = _head[0] == (int)Magic && _head[2] == f.Length;
            for (var i = 0; good && i < Sections; i++) good = _head[3 + 2 * i] >= 0 && _head[4 + 2 * i] >= 0 && _head[3 + 2 * i] <= f.Length;
            if (good) return;
        }
        Dispose();
        throw new InvalidDataException();
    }

    /// <summary>The list, or null when the file is missing, damaged or from another version.</summary>
    public static FilterList? Open(string path)
    {
        try { return File.Exists(path) ? new FilterList(path) : null; }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { return null; }
    }

    public void Dispose()
    {
        if (_p != null) _view.SafeMemoryMappedViewHandle.ReleasePointer();
        _view?.Dispose();
        _file?.Dispose();
    }

    ReadOnlySpan<T> Part<T>(int i) where T : unmanaged => new(_p + _head[3 + 2 * i], _head[4 + 2 * i]);
    ReadOnlySpan<ulong> Hosts => Part<ulong>(0);
    ReadOnlySpan<NetRule> Net => Part<NetRule>(1);
    ReadOnlySpan<uint> Domains => Part<uint>(2);
    ReadOnlySpan<Slot> Slots => Part<Slot>(3);
    ReadOnlySpan<int> Filed => Part<int>(4);
    ReadOnlySpan<byte> Text => Part<byte>(5);
    ReadOnlySpan<Hide> SiteHides => Part<Hide>(6);
    ReadOnlySpan<Hide> NameHides => Part<Hide>(7);
    ReadOnlySpan<Hide> PlainHides => Part<Hide>(8);

    // -- answering ---------------------------------------------------------------------------------------

    internal bool HasHost(string host)
    {
        var table = Hosts;
        if (table.Length == 0) return false;
        for (var rest = host.AsSpan(); rest.Length > 0;)
        {
            if (table.BinarySearch(Hash.Of(rest)) >= 0) return true;
            var dot = rest.IndexOf('.');
            if (dot < 0) return false;
            rest = rest[(dot + 1)..];
        }
        return false;
    }

    /// <summary>What the rules of this list say about a request.</summary>
    internal Is Check(in Request r)
    {
        Is found = 0;
        var slots = Slots;
        if (slots.Length == 0) return 0;
        CheckSlot(0, r, ref found);
        var url = r.Lower;
        for (var i = 0; i < url.Length;)
        {
            if (!Hash.IsWord(url[i])) { i++; continue; }
            var start = i;
            while (i < url.Length && Hash.IsWord(url[i])) i++;
            if (i - start >= 2) CheckSlot(Hash.Word(url[start..i]), r, ref found);
        }
        return found;
    }

    void CheckSlot(uint key, in Request r, ref Is found)
    {
        var slots = Slots;
        var mask = slots.Length - 1;
        for (var at = (int)(key * 0x9E3779B1 >> 8) & mask; slots[at].Count != 0; at = (at + 1) & mask)
        {
            if (slots[at].Key != key) continue;
            var net = Net;
            foreach (var id in Filed.Slice(slots[at].First, slots[at].Count))
            {
                ref readonly var rule = ref net[id];
                var what = rule.Flags & (Is.Exception | Is.Important | Is.ForPages);
                if (what == 0) what = Is.HostStart; // stands for "an ordinary block"
                if ((found & what) == what) continue; // nothing new to learn
                if (Matches(id, rule, r)) found |= what;
            }
            return;
        }
    }

    bool Matches(int id, in NetRule rule, in Request r)
    {
        if ((rule.Kinds & r.Kind) == 0 && !(r.ForPage && (rule.Flags & Is.ForPages) != 0)) return false;
        if ((rule.Flags & Is.ThirdParty) != 0 && !r.ThirdParty) return false;
        if ((rule.Flags & Is.FirstParty) != 0 && r.ThirdParty) return false;
        if (rule.Included + rule.Excluded > 0)
        {
            var d = Domains.Slice(rule.Domains, rule.Included + rule.Excluded);
            // The longest name wins: "example.org,~shop.example.org" leaves the shop alone.
            var answer = rule.Included == 0;
            foreach (var h in r.PageHashes) // longest first
            {
                if (d[rule.Included..].Contains(h)) { answer = false; break; }
                if (d[..rule.Included].Contains(h)) { answer = true; break; }
            }
            if (!answer) return false;
        }
        var pattern = Text.Slice(rule.Pattern, rule.Length);
        if ((rule.Flags & Is.Regex) != 0) return MatchesRegex(id, pattern, r, (rule.Flags & Is.MatchCase) != 0);
        var url = (rule.Flags & Is.MatchCase) != 0 ? r.Url : r.Lower;
        if ((rule.Flags & Is.HostStart) != 0)
        {
            // Every place in the host where a name begins.
            for (var at = r.HostAt; at < r.HostEnd;)
            {
                if (Glob(pattern, url[at..], true, (rule.Flags & Is.End) != 0)) return true;
                var dot = url[at..r.HostEnd].IndexOf((byte)'.');
                if (dot < 0) return false;
                at += dot + 1;
            }
            return false;
        }
        return Glob(pattern, url, (rule.Flags & Is.Start) != 0, (rule.Flags & Is.End) != 0);
    }

    bool MatchesRegex(int id, ReadOnlySpan<byte> pattern, in Request r, bool matchCase)
    {
        Regex? re;
        lock (_regex)
        {
            if (!_regex.TryGetValue(id, out re))
            {
                try { re = new Regex(Encoding.UTF8.GetString(pattern), (matchCase ? 0 : RegexOptions.IgnoreCase) | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(20)); }
                catch (ArgumentException) { re = Never; }
                _regex[id] = re;
            }
        }
        try { return re != Never && re.IsMatch(Encoding.UTF8.GetString(r.Url)); }
        catch (RegexMatchTimeoutException) { return false; }
    }

    static readonly Regex Never = new("(?!)");

    static bool Separator(byte c) => !(char.IsAsciiLetterOrDigit((char)c) || c is (byte)'_' or (byte)'-' or (byte)'.' or (byte)'%');

    /// <summary>Does the text match, with * for anything and ^ for a separator or the end?</summary>
    static bool Glob(ReadOnlySpan<byte> pattern, ReadOnlySpan<byte> text, bool atStart, bool atEnd)
    {
        int p = 0, t = 0, star = atStart ? -1 : 0, mark = 0;
        if (!atStart && pattern.Length > 0 && pattern[0] != '*' && pattern[0] != '^')
        {
            t = mark = text.IndexOf(pattern[0]); // jump to the first place it could begin
            if (t < 0) return false;
        }
        while (true)
        {
            if (p == pattern.Length)
            {
                if (!atEnd || t == text.Length) return true;
            }
            else if (pattern[p] == '*')
            {
                star = ++p;
                mark = t;
                continue;
            }
            else if (t < text.Length && (pattern[p] == text[t] || (pattern[p] == '^' && Separator(text[t]))))
            {
                p++;
                t++;
                continue;
            }
            else if (t == text.Length && pattern[p] == '^' && pattern[p..].IndexOfAnyExcept((byte)'^', (byte)'*') < 0) return true;
            if (star < 0) return false;
            p = star;
            t = ++mark;
            if (t > text.Length) return false;
            if (p < pattern.Length && pattern[p] != '^' && pattern[p] != '*')
            {
                var next = text[t..].IndexOf(pattern[p]);
                if (next < 0) return false;
                t = mark = t + next;
            }
        }
    }

    // -- hiding --------------------------------------------------------------------------------------------

    static ReadOnlySpan<Hide> Find(ReadOnlySpan<Hide> table, ulong key)
    {
        int low = 0, high = table.Length;
        while (low < high)
        {
            var mid = (low + high) / 2;
            if (table[mid].Key < key) low = mid + 1; else high = mid;
        }
        var end = low;
        while (end < table.Length && table[end].Key == key) end++;
        return table[low..end];
    }

    string Selector(in Hide h) => Encoding.UTF8.GetString(Text.Slice(h.Text, h.Length));

    internal void ForSite(string host, HashSet<string> hide, HashSet<string> spare)
    {
        for (var rest = host.AsSpan(); rest.Length > 0;)
        {
            foreach (ref readonly var h in Find(SiteHides, Hash.Of(rest))) (h.Exception != 0 ? spare : hide).Add(Selector(h));
            var dot = rest.IndexOf('.');
            if (dot < 0) return;
            rest = rest[(dot + 1)..];
        }
    }

    internal void Everywhere(HashSet<string> hide)
    {
        foreach (ref readonly var h in PlainHides) hide.Add(Selector(h));
    }

    internal void ForName(string name, HashSet<string> hide)
    {
        foreach (ref readonly var h in Find(NameHides, Hash.Of(name))) hide.Add(Selector(h));
    }

    // -- compiling -------------------------------------------------------------------------------------------

    static readonly string[] Procedural =
    [
        ":has-text(", ":contains(", ":xpath(", ":matches-", ":upward(", ":-abp-", ":remove(", ":style(", ":nth-ancestor(", ":watch-attr(",
        ":min-text-length(", ":others(", ":if(", ":if-not(", "+js(", "{", "}",
    ];

    /// <summary>Turns the text of a list into the mapped form.</summary>
    public static byte[] Compile(string text)
    {
        var hosts = new HashSet<ulong>();
        var net = new List<NetRule>();
        var words = new List<string>(); // the plain text of each pattern, for filing
        var domains = new List<uint>();
        var blob = new MemoryStream();
        var texts = new Dictionary<string, int>();
        var site = new List<Hide>();
        var named = new List<(ulong, string)>();
        var plain = new List<string>();
        var spared = new HashSet<string>();
        var rules = 0;

        (int, ushort) Keep(string s)
        {
            var bytes = Encoding.UTF8.GetBytes(s);
            if (!texts.TryGetValue(s, out var at))
            {
                texts[s] = at = (int)blob.Length;
                blob.Write(bytes);
            }
            return (at, (ushort)bytes.Length);
        }

        foreach (var raw in text.AsSpan().EnumerateLines())
        {
            var line = raw.Trim();
            if (line.Length < 2 || line[0] == '!' || (line[0] == '[' && line.StartsWith("[Adblock"))) continue;
            var hash = line.IndexOf('#');
            if (hash >= 0 && IsHiding(line[hash..], out var kind, out var skip))
            {
                rules++;
                if (kind == '?') continue;
                var selector = line[(hash + skip)..].Trim().ToString();
                if (selector.Length == 0 || selector.Length > 4000 || Procedural.Any(selector.Contains)) continue;
                var where = line[..hash].ToString().Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                var exception = kind == '@';
                if (where.All(d => d[0] == '~'))
                {
                    if (exception) spared.Add(selector); // an exception for every site
                    else if (NameIn(selector) is { } name) named.Add((Hash.Of(name), selector));
                    else plain.Add(selector);
                }
                foreach (var d in where)
                {
                    var not = d[0] == '~';
                    var (at, len) = Keep(selector);
                    site.Add(new() { Key = Hash.Of(d.TrimStart('~').ToLowerInvariant()), Text = at, Length = len, Exception = (ushort)(not ^ exception ? 1 : 0) });
                }
                continue;
            }
            if (line.StartsWith("||") && line[^1] == '^' && line[2..^1].IndexOfAnyExcept(HostChars) < 0)
            {
                hosts.Add(Hash.Of(line[2..^1]));
                rules++;
                continue;
            }
            rules++;
            if (ReadRule(line.ToString(), Keep, domains) is not { } got) continue;
            net.Add(got.Rule);
            words.Add(got.Pattern);
        }

        plain.RemoveAll(spared.Contains);
        named.RemoveAll(x => spared.Contains(x.Item2));
        var (slots, filed) = FileRules(net, words);
        var nameHides = named.Distinct().OrderBy(x => x.Item1).Select(x => Make(x.Item1, x.Item2)).ToArray();
        var plainHides = plain.Distinct().Select(s => Make(0, s)).ToArray();
        Hide Make(ulong key, string s)
        {
            var (at, len) = Keep(s);
            return new() { Key = key, Text = at, Length = len };
        }
        return Pack(rules,
            MemoryMarshal.AsBytes<ulong>(hosts.Order().ToArray()), sizeof(ulong),
            MemoryMarshal.AsBytes<NetRule>(net.ToArray()), sizeof(NetRule),
            MemoryMarshal.AsBytes<uint>(domains.ToArray()), sizeof(uint),
            MemoryMarshal.AsBytes<Slot>(slots), sizeof(Slot),
            MemoryMarshal.AsBytes<int>(filed), sizeof(int),
            blob.ToArray(), 1,
            MemoryMarshal.AsBytes<Hide>(site.Distinct().OrderBy(h => h.Key).ToArray()), sizeof(Hide),
            MemoryMarshal.AsBytes<Hide>(nameHides), sizeof(Hide),
            MemoryMarshal.AsBytes<Hide>(plainHides), sizeof(Hide));
    }

    const string Lower = "abcdefghijklmnopqrstuvwxyz0123456789.-";
    static readonly System.Buffers.SearchValues<char> HostChars = System.Buffers.SearchValues.Create(Lower);

    static bool IsHiding(ReadOnlySpan<char> s, out char kind, out int skip)
    {
        (kind, skip) = ('#', 2);
        if (s.StartsWith("##")) return true;
        if (s.StartsWith("#@#")) { (kind, skip) = ('@', 3); return true; }
        if (s.StartsWith("#?#") || s.StartsWith("#$#") || s.StartsWith("#@?#") || s.StartsWith("#@$#") || s.StartsWith("#%#")) { kind = '?'; return true; }
        return false;
    }

    /// <summary>The class or id a selector begins with, as ".name" or "#name".</summary>
    static string? NameIn(string selector)
    {
        if (selector[0] is not ('.' or '#')) return null;
        var i = 1;
        while (i < selector.Length && (char.IsAsciiLetterOrDigit(selector[i]) || selector[i] is '-' or '_')) i++;
        // "a, b" would also have to be found by b, and an escaped name is not worth the trouble.
        return i < 2 || selector.Contains(',') || (i < selector.Length && selector[i] == '\\') ? null : selector[..i];
    }

    static (NetRule Rule, string Pattern)? ReadRule(string line, Func<string, (int, ushort)> keep, List<uint> domains)
    {
        Is flags = 0;
        var pattern = line;
        if (pattern.StartsWith("@@")) { flags |= Is.Exception; pattern = pattern[2..]; }
        Kind only = 0, not = 0;
        var include = new List<uint>();
        var exclude = new List<uint>();
        var regex = pattern.StartsWith('/') && (pattern.EndsWith('/') || pattern.Contains("/$")) && pattern.Length > 2;
        var dollar = regex ? pattern.LastIndexOf("/$", StringComparison.Ordinal) + 1 : pattern.LastIndexOf('$');
        if (dollar > 0 && dollar < pattern.Length - 1)
        {
            foreach (var option in pattern[(dollar + 1)..].Split(','))
            {
                var o = option.Trim().ToLowerInvariant();
                var no = o.StartsWith('~');
                var eq = o.IndexOf('=');
                var name = eq < 0 ? o.TrimStart('~') : o[..eq].TrimStart('~');
                Kind k = name switch
                {
                    "script" => Kind.Script, "image" => Kind.Image, "stylesheet" or "css" => Kind.Stylesheet, "xmlhttprequest" or "xhr" => Kind.Xhr,
                    "subdocument" or "frame" => Kind.Subdocument, "ping" or "beacon" => Kind.Ping, "media" => Kind.Media, "font" => Kind.Font,
                    "websocket" => Kind.WebSocket, "object" or "object-subrequest" => Kind.Object, "other" => Kind.Other, "popup" => Kind.Popup, _ => 0,
                };
                if (k != 0) { if (no) not |= k; else only |= k; continue; }
                switch (name)
                {
                    case "third-party" or "3p": flags |= no ? Is.FirstParty : Is.ThirdParty; break;
                    case "first-party" or "1p": flags |= no ? Is.ThirdParty : Is.FirstParty; break;
                    case "important": flags |= Is.Important; break;
                    case "match-case": flags |= Is.MatchCase; break;
                    case "domain" or "from" when eq > 0:
                        foreach (var d in o[(eq + 1)..].Split('|', StringSplitOptions.RemoveEmptyEntries))
                            (d[0] == '~' ? exclude : include).Add(Hash.Short(d.TrimStart('~')));
                        break;
                    case "document" or "doc":
                        if ((flags & Is.Exception) == 0) return null; // blocking whole pages is not what BeBrow does
                        flags |= Is.WholePage;
                        break;
                    case "generichide" or "ghide": flags |= Is.NoGenericHiding; break;
                    case "elemhide" or "ehide": flags |= Is.NoHiding; break;
                    default: return null; // csp, redirect, removeparam and others: no way to do it, so better not half
                }
            }
            pattern = pattern[..dollar];
        }
        var kinds = only != 0 ? only : not != 0 ? Kind.Ordinary & ~not : Kind.Ordinary;
        if ((flags & Is.ForPages) != 0 && only == 0) kinds = 0;
        if (regex && pattern.Length > 2 && pattern[^1] == '/')
        {
            flags |= Is.Regex;
            pattern = pattern[1..^1];
        }
        else
        {
            if (pattern.StartsWith("||")) { flags |= Is.HostStart; pattern = pattern[2..]; }
            else if (pattern.StartsWith('|')) { flags |= Is.Start; pattern = pattern[1..]; }
            if (pattern.EndsWith('|')) { flags |= Is.End; pattern = pattern[..^1]; }
            if (pattern.StartsWith('*')) { flags &= ~(Is.HostStart | Is.Start); pattern = pattern.TrimStart('*'); }
            if (pattern.EndsWith('*')) { flags &= ~Is.End; pattern = pattern.TrimEnd('*'); }
            if ((flags & Is.MatchCase) == 0) pattern = pattern.ToLowerInvariant();
            if (pattern.Length == 0 && include.Count == 0 && (flags & Is.ForPages) == 0) return null;
        }
        if (Encoding.UTF8.GetByteCount(pattern) > 60000) return null;
        var (at, length) = keep(pattern);
        var rule = new NetRule
        {
            Pattern = at, Length = length, Kinds = kinds, Flags = flags, Domains = domains.Count, Included = (ushort)include.Count, Excluded = (ushort)exclude.Count,
        };
        domains.AddRange(include);
        domains.AddRange(exclude);
        return (rule, pattern);
    }

    /// <summary>Files each rule under its rarest word that must appear whole in a matching address.</summary>
    static (Slot[], int[]) FileRules(List<NetRule> net, List<string> patterns)
    {
        var options = new List<uint>[net.Count];
        var count = new Dictionary<uint, int>();
        for (var r = 0; r < net.Count; r++)
        {
            var list = options[r] = [];
            var f = net[r].Flags;
            if ((f & Is.Regex) != 0) continue;
            var p = Encoding.UTF8.GetBytes(patterns[r].ToLowerInvariant());
            for (var i = 0; i < p.Length;)
            {
                if (!Hash.IsWord(p[i])) { i++; continue; }
                var start = i;
                while (i < p.Length && Hash.IsWord(p[i])) i++;
                var openLeft = start == 0 ? (f & (Is.Start | Is.HostStart)) == 0 : p[start - 1] == '*';
                var openRight = i == p.Length ? (f & Is.End) == 0 : p[i] == '*';
                if (openLeft || openRight || i - start < 2) continue;
                var h = Hash.Word(p.AsSpan(start, i - start));
                list.Add(h);
                count[h] = count.GetValueOrDefault(h) + 1;
            }
        }
        foreach (var common in (string[])["http", "https", "www", "com", "js", "net", "org"]) // in nearly every address
            count[Hash.Word(Encoding.UTF8.GetBytes(common))] = int.MaxValue;
        var groups = new Dictionary<uint, List<int>> { [0] = [] };
        for (var r = 0; r < net.Count; r++)
        {
            var key = options[r].Count == 0 ? 0 : options[r].MinBy(h => count[h]);
            if (!groups.TryGetValue(key, out var g)) groups[key] = g = [];
            g.Add(r);
        }
        var size = 16;
        while (size < groups.Count * 2) size *= 2;
        var slots = new Slot[size];
        var filed = new List<int>(net.Count);
        foreach (var (key, g) in groups)
        {
            if (g.Count == 0) continue;
            var at = (int)(key * 0x9E3779B1 >> 8) & (size - 1);
            while (slots[at].Count != 0) at = (at + 1) & (size - 1);
            slots[at] = new() { Key = key, First = filed.Count, Count = g.Count };
            filed.AddRange(g);
        }
        return (slots, [.. filed]);
    }

    static byte[] Pack(int rules, ReadOnlySpan<byte> a, int sa, ReadOnlySpan<byte> b, int sb, ReadOnlySpan<byte> c, int sc, ReadOnlySpan<byte> d, int sd,
        ReadOnlySpan<byte> e, int se, ReadOnlySpan<byte> f, int sf, ReadOnlySpan<byte> g, int sg, ReadOnlySpan<byte> h, int sh, ReadOnlySpan<byte> i, int si)
    {
        var head = new int[3 + 2 * Sections];
        var o = new MemoryStream();
        o.Write(new byte[128]);
        var n = 0;
        Add(a, sa, o, head, ref n); Add(b, sb, o, head, ref n); Add(c, sc, o, head, ref n); Add(d, sd, o, head, ref n); Add(e, se, o, head, ref n);
        Add(f, sf, o, head, ref n); Add(g, sg, o, head, ref n); Add(h, sh, o, head, ref n); Add(i, si, o, head, ref n);
        head[0] = (int)Magic;
        head[1] = rules;
        head[2] = (int)o.Length;
        var all = o.ToArray();
        MemoryMarshal.AsBytes<int>(head).CopyTo(all);
        return all;

        static void Add(ReadOnlySpan<byte> data, int size, MemoryStream o, int[] head, ref int n)
        {
            while (o.Length % 8 != 0) o.WriteByte(0);
            head[3 + 2 * n] = (int)o.Length;
            head[4 + 2 * n] = data.Length / size;
            o.Write(data);
            n++;
        }
    }
}

static class Hash
{
    /// <summary>64-bit fingerprint (FNV-1a with a final mix). Text is ASCII or already folded.</summary>
    public static ulong Of(ReadOnlySpan<char> text)
    {
        var h = 0xCBF29CE484222325UL;
        foreach (var c in text) h = (h ^ c) * 0x100000001B3;
        h = (h ^ (h >> 32)) * 0xD6E8FEB86659FD93;
        return h ^ (h >> 32);
    }

    public static uint Short(ReadOnlySpan<char> text) => (uint)Of(text);

    public static uint Word(ReadOnlySpan<byte> word)
    {
        var h = 2166136261u;
        foreach (var c in word) h = (h ^ c) * 16777619;
        return h == 0 ? 1 : h;
    }

    public static bool IsWord(byte c) => char.IsAsciiLetterOrDigit((char)c) || c == '%';
}

/// <summary>A request, prepared once and then shown to every list.</summary>
readonly ref struct Request
{
    public readonly ReadOnlySpan<byte> Url, Lower;
    public readonly ReadOnlySpan<uint> PageHashes;
    public readonly int HostAt, HostEnd;
    public readonly bool ThirdParty, ForPage;
    public readonly Kind Kind;

    public Request(ReadOnlySpan<byte> url, ReadOnlySpan<byte> lower, int hostAt, int hostEnd, ReadOnlySpan<uint> pageHashes, bool thirdParty, Kind kind, bool forPage)
    {
        Url = url;
        Lower = lower;
        HostAt = hostAt;
        HostEnd = hostEnd;
        PageHashes = pageHashes;
        ThirdParty = thirdParty;
        Kind = kind;
        ForPage = forPage;
    }
}
