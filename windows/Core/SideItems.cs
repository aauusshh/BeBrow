namespace Bebrow;

/// <summary>One thing in the sidebar: a tool of BeBrow's own, or a site that the person put there.</summary>
public sealed record SideItem(string Tool, string Url = "", string Name = "")
{
    public bool IsSite => Tool.Length == 0;
    /// <summary>What tells it from the others. No two items have the same one.</summary>
    public string Key => IsSite ? Url : Tool;
}

/// <summary>What the sidebar holds, as it is kept in the settings: ["bookmarks", {"url": "https://a.example/", "name": "A"}].
/// Whatever is wrong in there is left out.</summary>
public static class SideItems
{
    public const int Most = 60;
    const int LongestName = 60, LongestUrl = 2000;

    /// <summary>The tools, in the order in which a new sidebar has them.</summary>
    public static readonly string[] Tools = ["bookmarks", "later", "history"];

    public static List<SideItem> Read(string text)
    {
        // Nobody has changed anything yet. An empty list is something else: all of them were taken out.
        if (Json.TryParse(text) is not JsonList all) return [.. Tools.Select(t => new SideItem(t))];
        var items = new List<SideItem>();
        foreach (var x in all)
        {
            var item = x switch
            {
                string tool when Tools.Contains(tool) => new SideItem(tool),
                JsonMap m => Site(m.Text("url"), m.Text("name")),
                _ => null,
            };
            if (item is not null && items.Count < Most && items.All(i => i.Key != item.Key)) items.Add(item);
        }
        return items;
    }

    public static string Write(IEnumerable<SideItem> items)
    {
        JsonList all = [.. items.Select(i => i.IsSite ? new JsonMap { ["url"] = i.Url, ["name"] = i.Name } : (object)i.Tool)];
        return Json.Write(all);
    }

    /// <summary>A site for the sidebar. Null for addresses that are no web page: BeBrow's own pages and files stay out.</summary>
    public static SideItem? Site(string url, string name = "")
    {
        if (url.Length > LongestUrl || url.Any(char.IsControl) || Address.Split(url) is not { Scheme: "http" or "https", Host.Length: > 0 }) return null;
        name = new string([.. name.Where(c => !char.IsControl(c))]).Trim();
        if (name.Length == 0) name = NameFor(url);
        return new("", url, name.Length > LongestName ? name[..LongestName].TrimEnd() : name);
    }

    /// <summary>The site and not the title of the page: a title may hold a name, a number of messages or the subject of a mail.</summary>
    public static string NameFor(string url)
    {
        var host = Address.ShownHost(Address.Host(url));
        return host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host;
    }

    /// <summary>For a site without a picture.</summary>
    public static string Letter(string name) => name.FirstOrDefault(char.IsLetterOrDigit) is var c and not '\0' ? char.ToUpperInvariant(c).ToString() : "?";

    /// <summary>How wide the panel is: as wide as the person wants, as long as the page beside it keeps enough room to be read.</summary>
    public static int Width(int wanted, int room, int page) => Math.Min(wanted, Math.Max(room - page, room / 2));
}
