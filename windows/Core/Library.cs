namespace Bebrow;

public sealed record DownloadRow(long Id, string Url, string Path, long Size, string State, double Added);

/// <summary>History, bookmarks and the download list, in one local SQLite file. Same tables as version 0.1.</summary>
public sealed class Library : IDisposable
{
    readonly Sqlite _db;
    readonly Action<Exception>? _failed;
    bool _closed;

    public static double Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;

    /// <summary>The file could not be opened, for example on a full disk. What is noted now is gone when Bebrow closes.</summary>
    public bool OnlyInMemory { get; }

    /// <param name="failed">Hears of changes that could not be written. Without it, such an error is thrown.</param>
    public Library(string path, Action<Exception>? failed = null)
    {
        _failed = failed;
        try
        {
            if (path != ":memory:") Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            try { _db = Open(path); }
            catch (SqliteException e) when (Damaged(e) && File.Exists(path))
            {
                // A damaged file must not stop the browser. Keep it aside and start a new one.
                File.Move(path, Path.ChangeExtension(path, ".damaged"), true);
                foreach (var extra in (string[])["-wal", "-shm"]) File.Delete(path + extra);
                _db = Open(path);
            }
        }
        catch (Exception e) when (failed is not null && e is SqliteException or IOException or UnauthorizedAccessException)
        {
            // The file is fine, only the disk is full or another program holds it. It must not be put aside for that.
            _db = Open(":memory:");
            OnlyInMemory = true;
            failed!(e);
        }
    }

    static bool Damaged(SqliteException e) => (e.Code & 0xFF) is 11 or 26; // corrupt, not a database

    bool Write(Action change)
    {
        if (_closed) return false; // a page can still report while Bebrow is quitting
        try { change(); return true; }
        catch (SqliteException e) when (_failed is not null) { _failed(e); return false; }
    }

    static Sqlite Open(string path)
    {
        var db = new Sqlite(path);
        try
        {
            db.Run("PRAGMA journal_mode=WAL");
            db.Run("PRAGMA synchronous=NORMAL");
            db.Run("PRAGMA cache_size=-512");
            db.Run("CREATE TABLE IF NOT EXISTS history(url TEXT PRIMARY KEY, title TEXT NOT NULL DEFAULT '', visits INTEGER NOT NULL, last REAL NOT NULL)");
            db.Run("CREATE INDEX IF NOT EXISTS history_last ON history(last DESC)");
            db.Run("CREATE TABLE IF NOT EXISTS bookmarks(url TEXT PRIMARY KEY, title TEXT NOT NULL DEFAULT '', added REAL NOT NULL, folder TEXT NOT NULL DEFAULT '')");
            db.Run("CREATE TABLE IF NOT EXISTS downloads(id INTEGER PRIMARY KEY, url TEXT NOT NULL, path TEXT NOT NULL, size INTEGER NOT NULL, state TEXT NOT NULL, added REAL NOT NULL)");
            db.Run("CREATE TABLE IF NOT EXISTS icons(host TEXT PRIMARY KEY, picture TEXT NOT NULL, added REAL NOT NULL)");
            return db;
        }
        catch { db.Dispose(); throw; } // Windows cannot move a file that is still open
    }

    public void Dispose()
    {
        _closed = true;
        _db.Dispose();
    }

    // -- history ------------------------------------------------------------------------------------

    public void AddVisit(string url, string title = "", double? when = null)
    {
        var last = when ?? Now;
        Write(() =>
        {
            if (_db.Run("UPDATE history SET visits=visits+1, last=?, title=CASE WHEN ?!='' THEN ? ELSE title END WHERE url=?", last, title, title, url) == 0)
                _db.Run("INSERT INTO history VALUES(?,?,1,?)", url, title, last);
        });
    }

    public void SetTitle(string url, string title)
    {
        if (title.Length > 0) Write(() => _db.Run("UPDATE history SET title=? WHERE url=? AND title!=?", title, url, title));
    }

    static Entry ReadEntry(Sqlite.Row r) => new(r.Text(0), r.Text(1), r.Number(2), (int)r.Int(3));

    public List<Entry> History(string search = "", int limit = 200)
    {
        var (where, args) = Match(search);
        return _db.Query($"SELECT url,title,last,visits FROM history{where} ORDER BY last DESC LIMIT ?", ReadEntry, [.. args, limit]);
    }

    public bool ForgetPage(string url) => !OnlyInMemory && Write(() =>
    {
        _db.Run("PRAGMA secure_delete=ON");
        _db.Run("DELETE FROM history WHERE url=?", url);
        ForgetIcons();
        _db.Run("PRAGMA wal_checkpoint(TRUNCATE)"); // or the address stays readable in the journal
    });

    /// <returns>False when the history on the disk is still there.</returns>
    public bool ClearHistory(double since = 0) => !OnlyInMemory && Write(() =>
    {
        _db.Run("PRAGMA secure_delete=ON");
        _db.Run("DELETE FROM history WHERE last>=?", since);
        ForgetIcons();
        _db.Run("PRAGMA wal_checkpoint(TRUNCATE)"); // or the old addresses stay readable in the journal
        _db.Run("VACUUM");
        _db.Run("PRAGMA wal_checkpoint(TRUNCATE)");
    });

    static (string, object[]) Match(string search, string also = "''")
    {
        var words = search.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Take(6).ToArray();
        if (words.Length == 0) return ("", []);
        var clause = string.Join(" AND ", words.Select(_ => $"(url||' '||title||' '||{also}) LIKE ? ESCAPE '\\'"));
        return (" WHERE " + clause, [.. words.Select(w => (object)$"%{w.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%")]);
    }

    /// <summary>Pages for the address bar: often and recently visited first.</summary>
    public List<Entry> Suggest(string text, int limit = 6)
    {
        var (where, args) = Match(text);
        if (where.Length == 0) return [];
        return _db.Query($"SELECT url,title,last,visits FROM history{where} ORDER BY visits * 1.0 / (1 + (? - last) / 604800.0) DESC LIMIT ?", ReadEntry, [.. args, Now, limit]);
    }

    /// <summary>The site whose name begins with what was typed: the one visited most, or a bookmarked one. The answer is the
    /// rest of the name and the address to open.</summary>
    public (string Name, string Url)? SiteStarting(string typed)
    {
        typed = typed.ToLowerInvariant();
        if (typed.Length == 0 || typed.Any(c => !(char.IsLetterOrDigit(c) || c is '.' or '-'))) return null;
        var like = typed.Replace("%", "").Replace("_", "");
        var sums = new Dictionary<string, (double Weight, bool Secure)>();
        void Add(string url, double weight)
        {
            var p = Address.Split(url);
            var name = p.Host.StartsWith("www.", StringComparison.Ordinal) && !typed.StartsWith("www.", StringComparison.Ordinal) ? p.Host[4..] : p.Host;
            if (!name.StartsWith(typed, StringComparison.Ordinal) || p.Scheme is not ("http" or "https")) return;
            var key = p.Host + (p.Port.Length > 0 ? ":" + p.Port : "");
            var was = sums.GetValueOrDefault(key);
            sums[key] = (was.Weight + weight, was.Secure || p.Scheme == "https");
        }
        foreach (var e in _db.Query("SELECT url,title,last,visits FROM history WHERE url LIKE ? OR url LIKE ? ORDER BY last DESC LIMIT 400", ReadEntry, $"%://{like}%", $"%://www.{like}%"))
            Add(e.Url, e.Visits / (1 + (Now - e.When) / 604800.0));
        foreach (var e in _db.Query("SELECT url,title,added,0 FROM bookmarks WHERE url LIKE ? OR url LIKE ? LIMIT 100", ReadEntry, $"%://{like}%", $"%://www.{like}%")) Add(e.Url, 1);
        if (sums.Count == 0) return null;
        var best = sums.MaxBy(x => x.Value.Weight);
        var shown = best.Key.StartsWith("www.", StringComparison.Ordinal) && !typed.StartsWith("www.", StringComparison.Ordinal) ? best.Key[4..] : best.Key;
        return (shown, (best.Value.Secure ? "https://" : "http://") + best.Key + "/");
    }

    public List<Entry> TopSites(int limit = 8)
    {
        var seen = new HashSet<string>();
        return [.. _db.Query("SELECT url,title,last,visits FROM history WHERE visits>=2 ORDER BY visits DESC, last DESC LIMIT 60", ReadEntry)
            .Where(e => seen.Add(Settings.SiteKey(Address.Host(e.Url)))).Take(limit)];
    }

    // -- bookmarks ------------------------------------------------------------------------------------

    public bool IsBookmarked(string url) => _db.Query("SELECT 1 FROM bookmarks WHERE url=?", _ => true, url).Count > 0;

    public bool AddBookmark(string url, string title, string folder = "") => Write(() => _db.Run("INSERT OR REPLACE INTO bookmarks VALUES(?,?,?,?)", url, title, Now, folder));

    /// <summary>Add what is not there yet, all or nothing. Returns how many were new.</summary>
    public int ImportBookmarks(IEnumerable<Entry> entries)
    {
        var added = 0;
        _db.Together(() =>
        {
            foreach (var e in entries) added += _db.Run("INSERT OR IGNORE INTO bookmarks VALUES(?,?,?,?)", e.Url, e.Title, e.When, e.Folder);
        });
        return added;
    }

    public int ImportHistory(IEnumerable<Entry> entries)
    {
        var added = 0;
        _db.Together(() =>
        {
            foreach (var e in entries) added += _db.Run("INSERT OR IGNORE INTO history VALUES(?,?,?,?)", e.Url, e.Title, e.Visits, e.When);
        });
        return added;
    }

    public bool RemoveBookmark(string url) => Write(() => _db.Run("DELETE FROM bookmarks WHERE url=?", url));

    /// <summary>The names of all folders, sorted.</summary>
    public List<string> Folders() => _db.Query("SELECT DISTINCT folder FROM bookmarks WHERE folder<>'' ORDER BY folder COLLATE NOCASE", r => r.Text(0));

    /// <summary>Loose ones first, newest on top, then folder by folder.</summary>
    public List<Entry> Bookmarks(string search = "")
    {
        var (where, args) = Match(search, "folder");
        return _db.Query($"SELECT url,title,added,1,folder FROM bookmarks{where} ORDER BY folder COLLATE NOCASE, added DESC",
            r => ReadEntry(r) with { Folder = r.Text(4) }, args);
    }

    /// <summary>In the order in which they came, for the bar. Folders stand where their first bookmark does.</summary>
    public List<Entry> BookmarksInOrder() => _db.Query("SELECT url,title,added,1,folder FROM bookmarks ORDER BY rowid", r => ReadEntry(r) with { Folder = r.Text(4) });

    public Entry? Bookmark(string url) => _db.Query("SELECT url,title,added,1,folder FROM bookmarks WHERE url=?", r => ReadEntry(r) with { Folder = r.Text(4) }, url) is [var e] ? e : null;

    /// <summary>Changes the name and the folder. In a new folder it comes last, so that the folder stays where it is.</summary>
    public bool EditBookmark(string url, string title, string folder)
    {
        var there = BookmarksInOrder();
        var at = there.FindIndex(e => e.Url == url);
        if (at < 0 || !Write(() => _db.Run("UPDATE bookmarks SET title=?, folder=? WHERE url=?", title, folder, url))) return false;
        static string Top(string f) => f.Split(" / ")[0];
        var last = folder.Length == 0 || there[at].Folder == folder ? -1 : there.FindLastIndex(e => e.Url != url && Top(e.Folder) == Top(folder));
        if (last < 0) return true;
        var order = there.Select(e => e.Url).ToList();
        order.Insert(last + 1, url);
        order.RemoveAt(at < last ? at : at + 1);
        return OrderBookmarks(order);
    }

    /// <summary>Folders inside it go with it.</summary>
    public bool RenameFolder(string from, string to) => Write(() => _db.Together(() =>
    {
        foreach (var (url, was) in _db.Query("SELECT url,folder FROM bookmarks WHERE folder<>''", r => (r.Text(0), r.Text(1))))
            if (was == from || was.StartsWith(from + " / ", StringComparison.Ordinal)) _db.Run("UPDATE bookmarks SET folder=? WHERE url=?", to + was[from.Length..], url);
    }));

    /// <summary>Puts them in this order. Those that are not named come after the others, in the order they had.</summary>
    public bool OrderBookmarks(IReadOnlyList<string> urls) => Write(() => _db.Together(() =>
    {
        var there = _db.Query("SELECT url FROM bookmarks ORDER BY rowid", r => r.Text(0));
        var known = new HashSet<string>(there, StringComparer.Ordinal);
        var all = urls.Where(known.Contains).Concat(there).Distinct(StringComparer.Ordinal).ToList();
        for (var i = 0; i < all.Count; i++) _db.Run("UPDATE bookmarks SET rowid=? WHERE url=?", (double)-(i + 1), all[i]);
        _db.Run("UPDATE bookmarks SET rowid=-rowid");
    }));

    // -- the small pictures of sites ------------------------------------------------------------------

    /// <summary>Keeps the picture of a site, so that tabs, bookmarks and frequent sites have it before the site is open.</summary>
    public bool KeepIcon(string host, string picture) => Write(() =>
    {
        _db.Run("INSERT OR REPLACE INTO icons VALUES(?,?,?)", host, picture, Now);
        if (++_icons % 50 == 0) _db.Run("DELETE FROM icons WHERE host NOT IN (SELECT host FROM icons ORDER BY added DESC LIMIT 1500)");
    });

    int _icons;

    /// <summary>Asked for while a window is being drawn, so it never fails.</summary>
    public string Icon(string host)
    {
        if (_closed) return "";
        try { return _db.Query("SELECT picture FROM icons WHERE host=?", r => r.Text(0), host) is [var p] ? p : ""; }
        catch (SqliteException) { return ""; }
    }

    /// <summary>A picture says that somebody was on a site. Without history or a bookmark of that site, it goes too.</summary>
    void ForgetIcons()
    {
        var known = new HashSet<string>(StringComparer.Ordinal);
        foreach (var table in (string[])["history", "bookmarks"])
            foreach (var url in _db.Query($"SELECT url FROM {table}", r => r.Text(0))) known.Add(Address.Host(url));
        foreach (var host in _db.Query("SELECT host FROM icons", r => r.Text(0)))
            if (!known.Contains(host)) _db.Run("DELETE FROM icons WHERE host=?", host);
    }

    // -- downloads ------------------------------------------------------------------------------------

    public long AddDownload(string url, string path, long size, string state)
    {
        return Write(() => _db.Run("INSERT INTO downloads(url,path,size,state,added) VALUES(?,?,?,?,?)", url, path, size, state, Now)) ? _db.LastId : 0;
    }

    public void UpdateDownload(long id, long size, string state)
    {
        Write(() => _db.Run("UPDATE downloads SET size=?, state=? WHERE id=?", size, state, id));
    }

    public List<DownloadRow> Downloads(int limit = 50) =>
        _db.Query("SELECT id,url,path,size,state,added FROM downloads ORDER BY id DESC LIMIT ?",
            r => new DownloadRow(r.Int(0), r.Text(1), r.Text(2), r.Int(3), r.Text(4), r.Number(5)), limit);

    public bool RemoveDownload(long id) => Write(() => _db.Run("DELETE FROM downloads WHERE id=?", id));
    public bool ClearDownloads() => Write(() => _db.Run("DELETE FROM downloads WHERE state!='active'"));
}

/// <summary>Brings settings, bookmarks, history and open tabs over from version 0.1. It only reads there.</summary>
public static class OldVersion
{
    public static bool Found(string old, string data) =>
        !Directory.Exists(data) && (File.Exists(Path.Combine(old, "settings.json")) || File.Exists(Path.Combine(old, "library.db")));

    /// <returns>How many bookmarks, history entries and tabs came along.</returns>
    public static (int Bookmarks, int History, int Tabs) Import(string old, string data)
    {
        Directory.CreateDirectory(data);
        Copy("settings.json");
        var session = Files.ReadJson(Path.Combine(old, "session", "session.json"));
        var tabs = SessionStore.TabCount(session);
        if (tabs > 0) Files.WriteJson(Path.Combine(data, "session", "session.json"), session);
        int bookmarks = 0, history = 0;
        var db = Path.Combine(old, "library.db");
        if (File.Exists(db))
        {
            // Work on a copy, so the old file and its journal stay exactly as they are.
            var copy = Path.Combine(data, "import.db");
            foreach (var extra in (string[])["", "-wal"])
                if (File.Exists(db + extra)) File.Copy(db + extra, copy + extra, true);
            try
            {
                List<Entry> marks, pages;
                using (var from = new Sqlite(copy))
                {
                    pages = from.Query("SELECT url,title,last,visits FROM history", r => new Entry(r.Text(0), r.Text(1), r.Number(2), (int)r.Int(3)));
                    var folders = from.Query("PRAGMA table_info(bookmarks)", r => r.Text(1)).Contains("folder") ? "folder" : "''";
                    marks = from.Query($"SELECT url,title,added,{folders} FROM bookmarks", r => new Entry(r.Text(0), r.Text(1), r.Number(2), 1, r.Text(3)));
                }
                using var to = new Library(Path.Combine(data, "library.db"));
                bookmarks = to.ImportBookmarks(marks);
                history = to.ImportHistory(pages);
            }
            catch (SqliteException) { } // damaged: nothing to bring along, and nothing lost
            foreach (var extra in (string[])["", "-wal", "-shm"]) File.Delete(copy + extra);
        }
        return (bookmarks, history, tabs);

        void Copy(string name)
        {
            var from = Path.Combine(old, name);
            if (File.Exists(from)) File.Copy(from, Path.Combine(data, name), false);
        }
    }
}
