namespace Bebrow;

/// <summary>A browser on this computer that has bookmarks or history of its own.</summary>
public sealed record OtherBrowser(string Name, string Folder, bool IsFirefox);

/// <summary>Brings bookmarks and history over from another browser, when somebody asks for it. It reads copies, changes
/// nothing there, and never opens the files with passwords or cookies.</summary>
public static class OtherBrowsers
{
    // Where the browsers built on Chromium keep their people. The first ones are below the local folder of the account, the others below the roaming one.
    static readonly (string Name, string[] Path)[] Local =
    [
        ("Google Chrome", ["Google", "Chrome", "User Data"]), ("Microsoft Edge", ["Microsoft", "Edge", "User Data"]), ("Brave", ["BraveSoftware", "Brave-Browser", "User Data"]),
        ("Vivaldi", ["Vivaldi", "User Data"]), ("Chromium", ["Chromium", "User Data"]), ("Yandex Browser", ["Yandex", "YandexBrowser", "User Data"]),
    ];
    static readonly (string Name, string[] Path)[] Roaming = [("Opera", ["Opera Software", "Opera Stable"]), ("Opera GX", ["Opera Software", "Opera GX Stable"])];

    public static List<OtherBrowser> Find(string local, string roaming)
    {
        var found = new List<OtherBrowser>();
        foreach (var (name, path) in Local) Chromium(name, Path.Combine([local, .. path]));
        foreach (var (name, path) in Roaming) Chromium(name, Path.Combine([roaming, .. path]));
        var people = Folders(Path.Combine(roaming, "Mozilla", "Firefox", "Profiles")).Where(f => File.Exists(Path.Combine(f, "places.sqlite"))).ToList();
        foreach (var f in people)
        {
            var own = Path.GetFileName(f);
            found.Add(new(people.Count == 1 ? "Firefox" : $"Firefox, {own[(own.IndexOf('.') + 1)..]}", f, true));
        }
        return found;

        void Chromium(string name, string folder)
        {
            var all = Folders(folder).Prepend(folder).Where(f => File.Exists(Path.Combine(f, "Bookmarks")) || File.Exists(Path.Combine(f, "History"))).ToList();
            if (all.Count == 0) return;
            var names = (Files.ReadJson(Path.Combine(folder, "Local State")) as JsonMap)?.Map("profile")?.Map("info_cache");
            foreach (var f in all)
            {
                var own = names?.Map(Path.GetFileName(f))?.Text("name") ?? "";
                found.Add(new(all.Count == 1 ? name : $"{name}, {(own.Length > 0 ? own : Path.GetFileName(f))}", f, false));
            }
        }
    }

    static string[] Folders(string of)
    {
        try { return Directory.Exists(of) ? Directory.GetDirectories(of) : []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <param name="room">A folder of BeBrow's own for the copies, which are deleted again.</param>
    /// <returns>Null in place of what could not be read.</returns>
    public static (List<Entry>? Bookmarks, List<Entry>? History) Read(OtherBrowser from, string room, double now, bool bookmarks, bool history)
    {
        List<Entry>? marks = null, pages = null;
        if (from.IsFirefox)
            Copied(Path.Combine(from.Folder, "places.sqlite"), room, db =>
            {
                if (bookmarks) marks = FirefoxBookmarks(db, now);
                if (history)
                    pages = db.Query("SELECT url,title,last_visit_date/1000000.0,visit_count FROM moz_places WHERE hidden=0 AND visit_count>0 AND last_visit_date>? ORDER BY last_visit_date DESC LIMIT 20000",
                        r => new Entry(r.Text(0), r.Text(1), r.Number(2), (int)r.Int(3)), (long)((now - Days) * 1e6));
            });
        else
        {
            if (bookmarks) marks = ChromiumBookmarks(Path.Combine(from.Folder, "Bookmarks"), now);
            if (history)
                Copied(Path.Combine(from.Folder, "History"), room, db => pages = db.Query(
                    "SELECT url,title,last_visit_time/1000000.0-11644473600,visit_count FROM urls WHERE hidden=0 AND visit_count>0 AND last_visit_time>? ORDER BY last_visit_time DESC LIMIT 20000",
                    r => new Entry(r.Text(0), r.Text(1), r.Number(2), (int)r.Int(3)), (long)((now - Days + Since1601) * 1e6)));
        }
        if (pages is not null) pages = [.. pages.Where(p => Web(p.Url))];
        return (marks, pages);
    }

    const double Days = 90 * 86400, Since1601 = 11644473600;

    /// <summary>Scripts saved as bookmarks and a browser's own pages stay behind.</summary>
    static bool Web(string url) => url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    static List<Entry>? ChromiumBookmarks(string file, double now)
    {
        if (!File.Exists(file)) return [];
        if (Files.ReadJson(file) is not JsonMap all || all.Map("roots") is not { } roots) return null;
        var found = new List<Entry>();
        void Go(JsonMap at, string folder, int depth)
        {
            foreach (var x in at.List("children").OfType<JsonMap>())
            {
                if (x.Text("type") == "folder")
                {
                    var name = x.Text("name").Trim();
                    if (depth < 50) Go(x, folder.Length == 0 ? name : name.Length == 0 ? folder : $"{folder} / {name}", depth + 1);
                }
                else if (Web(x.Text("url")))
                {
                    var when = double.TryParse(x.Text("date_added"), System.Globalization.CultureInfo.InvariantCulture, out var t) ? t / 1e6 - Since1601 : 0;
                    found.Add(new(x.Text("url"), x.Text("name"), when is > 0 && when <= now ? when : now, 1, folder));
                }
            }
        }
        // What lies on the bar there comes to the bar here. Everything else gets a folder, or the bar would be full of it.
        foreach (var (name, root) in roots)
            if (root is JsonMap m) Go(m, name switch { "bookmark_bar" => "", "synced" => "Mobile bookmarks", _ => "Other bookmarks" }, 0);
        return found;
    }

    static List<Entry> FirefoxBookmarks(Sqlite db, double now)
    {
        var rows = db.Query("SELECT b.id,b.parent,b.title,b.dateAdded/1000000.0,b.type,p.url,b.guid FROM moz_bookmarks b LEFT JOIN moz_places p ON p.id=b.fk ORDER BY b.parent, b.position",
            r => (Id: r.Int(0), Parent: r.Int(1), Title: r.Text(2), When: r.Number(3), Type: r.Int(4), Url: r.Text(5), Guid: r.Text(6)));
        var folders = rows.Where(r => r.Type == 2).ToDictionary(r => r.Id);
        var found = new List<Entry>();
        foreach (var r in rows.Where(r => r.Type == 1 && Web(r.Url)))
        {
            var path = new List<string>();
            var tag = false;
            var own = "";
            for (var (at, n) = (r.Parent, 0); n < 50 && folders.TryGetValue(at, out var f); (at, n) = (f.Parent, n + 1))
            {
                if (f.Guid.EndsWith("____", StringComparison.Ordinal)) { (tag, own) = (f.Guid.StartsWith("tags", StringComparison.Ordinal), f.Guid.TrimEnd('_')); break; } // one of Firefox's own folders. A tag is a second bookmark in a hidden one
                if (f.Title.Trim().Length > 0) path.Insert(0, f.Title.Trim());
            }
            if (own is "menu" or "unfiled" or "mobile") path.Insert(0, own switch { "menu" => "Bookmarks menu", "mobile" => "Mobile bookmarks", _ => "Other bookmarks" });
            if (!tag) found.Add(new(r.Url, r.Title, r.When is > 0 && r.When <= now ? r.When : now, 1, string.Join(" / ", path)));
        }
        return found;
    }

    /// <summary>The other browser may be open and writing, so look at a copy. It is gone afterwards.</summary>
    static void Copied(string file, string room, Action<Sqlite> look)
    {
        var copy = Path.Combine(room, "import.db"); // a name that the remover knows
        for (var again = 0; again < 2; again++)
            try
            {
                Directory.CreateDirectory(room);
                foreach (var extra in (string[])["", "-wal"])
                    if (File.Exists(file + extra)) File.Copy(file + extra, copy + extra, true);
                using var db = new Sqlite(copy);
                look(db);
                return;
            }
            catch (Exception e) when (e is SqliteException or IOException or UnauthorizedAccessException) { }
            finally
            {
                foreach (var extra in (string[])["", "-wal", "-shm", "-journal"])
                    try { File.Delete(copy + extra); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
    }
}
