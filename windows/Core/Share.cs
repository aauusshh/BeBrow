namespace Bebrow;

/// <summary>What is known of one bookmark on all computers together. One that was removed stays known for half a year, so that a
/// computer which was off meanwhile hears of it.</summary>
public readonly record struct Mark(string Title, string Folder, double Added, double Changed, bool Gone);

/// <summary>A page that one computer sends to another.</summary>
public readonly record struct Sent(string Key, string To, string Url, string Title, double When);

/// <summary>What one computer tells the others: its bookmarks, its open tabs, and pages sent to one of them. Each computer writes a
/// file of its own and only reads those of the others, so two of them never write the same file.</summary>
public sealed class Computer
{
    public string Id = "", Name = "";
    public double When;
    public Dictionary<string, Mark> Marks = new(StringComparer.Ordinal);
    public List<Entry> Tabs = [];
    public List<Sent> Sent = [];

    public JsonMap ToJson()
    {
        var marks = new JsonMap();
        foreach (var (url, m) in Marks.OrderBy(m => m.Key, StringComparer.Ordinal))
            marks[url] = m.Gone ? new JsonMap { ["changed"] = m.Changed, ["gone"] = true } : new JsonMap { ["title"] = m.Title, ["folder"] = m.Folder, ["added"] = m.Added, ["changed"] = m.Changed };
        JsonList tabs = [.. Tabs.Select(t => new JsonMap { ["url"] = t.Url, ["title"] = t.Title })];
        JsonList sent = [.. Sent.Select(s => new JsonMap { ["key"] = s.Key, ["to"] = s.To, ["url"] = s.Url, ["title"] = s.Title, ["when"] = s.When })];
        return new() { ["bebrow"] = 1.0, ["id"] = Id, ["name"] = Name, ["when"] = When, ["bookmarks"] = marks, ["tabs"] = tabs, ["sent"] = sent };
    }

    /// <summary>Reads what another computer wrote. The file lies where others may be able to write too, so anything that is not a
    /// web page with sensible texts is left out. Null when it is no such file.</summary>
    public static Computer? Read(object? data)
    {
        if (data is not JsonMap m || m.Number("bebrow") != 1 || !Share.IsId(m.Text("id"))) return null;
        var c = new Computer { Id = m.Text("id"), Name = Share.Tidy(m.Text("name"), 60), When = m.Number("when") };
        foreach (var (url, value) in m.Map("bookmarks") ?? [])
        {
            if (value is not JsonMap b || !Share.IsPage(url) || b.Number("changed") is not (> 0 and < 1e11 and var changed)) continue;
            c.Marks[url] = b.Flag("gone") ? new("", "", 0, changed, true) : new(Share.Tidy(b.Text("title"), 500), Share.Tidy(b.Text("folder"), 500), b.Number("added") is > 0 and < 1e11 and var a ? a : changed, changed, false);
        }
        foreach (var t in m.List("tabs").OfType<JsonMap>().Where(t => Share.IsPage(t.Text("url"))).Take(Share.MostTabs)) c.Tabs.Add(new(t.Text("url"), Share.Tidy(t.Text("title"), 500), c.When));
        foreach (var s in m.List("sent").OfType<JsonMap>().Where(s => Share.IsPage(s.Text("url")) && Share.IsId(s.Text("key"))).Take(Share.MostSent))
            c.Sent.Add(new(s.Text("key"), s.Text("to"), s.Text("url"), Share.Tidy(s.Text("title"), 500), s.Number("when")));
        return c;
    }
}

/// <summary>Keeps the bookmarks of several computers the same through a folder that they all see, without an account or a server.
/// For every address the newest change counts, wherever it was made.</summary>
public static class Share
{
    public const int MostTabs = 500, MostSent = 30;
    const double HalfYear = 183 * 86400.0, Month = 30 * 86400.0;

    public static bool IsPage(string url) => url.Length < 8192 && (url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) && !url.Any(char.IsControl);
    public static bool IsId(string id) => id.Length == 12 && id.All(char.IsAsciiHexDigitLower);
    public static string NewId() => Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();

    public static string Tidy(string text, int most)
    {
        text = new([.. text.Select(c => char.IsControl(c) ? ' ' : c)]);
        if (text.Length <= most) return text.Trim();
        return text[..(char.IsHighSurrogate(text[most - 1]) ? most - 1 : most)].Trim();
    }

    public static string FileName(string name, string id)
    {
        name = new([.. Tidy(name, 40).Select(c => c is '<' or '>' or ':' or '"' or '/' or '\\' or '|' or '?' or '*' ? '-' : c)]);
        return $"Bebrow on {(name.Length > 0 ? name : "a computer")} ({id}).json";
    }

    /// <summary>How many bookmarks have gone here since the last look.</summary>
    public static int Gone(Dictionary<string, Mark> known, IEnumerable<Entry> here)
    {
        var there = here.Select(e => e.Url).ToHashSet(StringComparer.Ordinal);
        return known.Count(m => !m.Value.Gone && !there.Contains(m.Key));
    }

    /// <summary>More than half of them at once may be a damaged file and no wish.</summary>
    public static bool ManyGone(Dictionary<string, Mark> known, IEnumerable<Entry> here) => Gone(known, here) is > 10 and var gone && gone * 2 > known.Count(m => !m.Value.Gone);

    /// <summary>Writes into <paramref name="known"/> what was added, changed and removed here since the last look.</summary>
    public static void Notice(Dictionary<string, Mark> known, IEnumerable<Entry> here, double now)
    {
        var there = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in here)
        {
            if (!IsPage(e.Url) || !there.Add(e.Url)) continue;
            var (title, folder) = (Tidy(e.Title, 500), Tidy(e.Folder, 500));
            // A clock that was ahead must not make later changes count for nothing.
            if (!known.TryGetValue(e.Url, out var was)) known[e.Url] = new(title, folder, e.When, now, false);
            else if (was.Gone || was.Title != title || was.Folder != folder) known[e.Url] = new(title, folder, e.When, Math.Max(now, was.Changed + 1), false);
        }
        foreach (var (url, was) in known.ToList())
            if (was.Gone ? now - was.Changed > HalfYear : !there.Contains(url))
                if (was.Gone) known.Remove(url); else known[url] = new("", "", 0, Math.Max(now, was.Changed + 1), true);
    }

    /// <summary>The first look on a computer that joins. What it has was there before, so an older name or folder for the same page
    /// gives way to that of the others, but nothing that is here goes because it was once removed somewhere else.</summary>
    public static void Join(Dictionary<string, Mark> known, IEnumerable<Entry> here, IEnumerable<Computer> others, double now)
    {
        var gone = others.SelectMany(o => o.Marks).Where(m => m.Value.Gone).Select(m => m.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var e in here)
            if (IsPage(e.Url)) known[e.Url] = new(Tidy(e.Title, 500), Tidy(e.Folder, 500), e.When, gone.Contains(e.Url) ? now : Math.Min(e.When, now), false);
    }

    /// <summary>Takes over what is newer on the others. At the very same moment, there being goes before gone, and then the texts
    /// decide, so that all computers come to the same end.</summary>
    public static void Take(Dictionary<string, Mark> known, IEnumerable<Computer> others)
    {
        foreach (var o in others)
            foreach (var (url, m) in o.Marks)
                if (!known.TryGetValue(url, out var was) || Newer(m, was)) known[url] = m;
    }

    static bool Newer(Mark a, Mark b)
    {
        if (a.Changed != b.Changed) return a.Changed > b.Changed;
        if (a.Gone != b.Gone) return b.Gone;
        var by = string.CompareOrdinal(a.Folder, b.Folder);
        return (by != 0 ? by : string.CompareOrdinal(a.Title, b.Title)) > 0;
    }

    /// <summary>What has to be done here to get there: bookmarks to add, to change and to remove.</summary>
    public static (List<Entry> Add, List<Entry> Change, List<string> Remove) Steps(Dictionary<string, Mark> known, IEnumerable<Entry> here)
    {
        List<Entry> add = [], change = [];
        List<string> remove = [];
        var there = new Dictionary<string, Entry>(StringComparer.Ordinal);
        foreach (var e in here) there[e.Url] = e;
        foreach (var (url, m) in known)
        {
            var have = there.TryGetValue(url, out var e);
            if (m.Gone) { if (have) remove.Add(url); }
            else if (!have) add.Add(new(url, m.Title, m.Added, 1, m.Folder));
            else if (Tidy(e.Title, 500) != m.Title || Tidy(e.Folder, 500) != m.Folder) change.Add(new(url, m.Title, m.Added, 1, m.Folder));
        }
        add.Sort((a, b) => a.When != b.When ? a.When.CompareTo(b.When) : string.CompareOrdinal(a.Url, b.Url));
        return (add, change, remove);
    }

    /// <summary>One file for each computer: a service that copies the folder may have made a second one when two copies met.</summary>
    public static List<Computer> Newest(IEnumerable<Computer> all, string mine) =>
        [.. all.Where(c => c.Id != mine).GroupBy(c => c.Id, StringComparer.Ordinal).Select(g => g.MaxBy(c => c.When)!).OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.Id, StringComparer.Ordinal)];

    /// <summary>Pages sent to this computer that it has not shown yet, oldest first.</summary>
    public static List<(Computer From, Sent Page)> Arrived(IEnumerable<Computer> others, string mine, ICollection<string> seen, double now) =>
        [.. others.SelectMany(o => o.Sent.Select(s => (o, s))).Where(x => x.s.To == mine && !seen.Contains(x.s.Key) && now - x.s.When < Month).OrderBy(x => x.s.When)];

    /// <summary>What was sent stays in the file for a month, or until 30 more have been sent.</summary>
    public static List<Sent> Kept(IEnumerable<Sent> sent, double now) => [.. sent.Where(s => now - s.When < Month).OrderBy(s => s.When).TakeLast(MostSent)];
}
