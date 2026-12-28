using Bebrow;
using Xunit;

public class OtherBrowserTests : IDisposable
{
    readonly string _at = Directory.CreateTempSubdirectory("bebrow-other-").FullName;
    string Local => Path.Combine(_at, "local");
    string Roaming => Path.Combine(_at, "roaming");
    string Room => Path.Combine(_at, "room");
    const double Now = 1_790_000_000;
    static long Chrome(double t) => (long)((t + 11644473600) * 1e6);

    public void Dispose() => Directory.Delete(_at, true);

    string Put(string text, params string[] path)
    {
        var f = Path.Combine([_at, .. path]);
        Directory.CreateDirectory(Path.GetDirectoryName(f)!);
        File.WriteAllText(f, text);
        return f;
    }

    void ChromeHere(string profile = "Default")
    {
        Put($$"""
            {"roots":{"bookmark_bar":{"type":"folder","name":"Bookmarks bar","children":[
              {"type":"url","name":"News","url":"https://news.test/","date_added":"{{Chrome(Now - 100)}}"},
              {"type":"folder","name":"Cooking","children":[{"type":"url","name":"Bread","url":"https://bread.test/a","date_added":"0"},
                {"type":"folder","name":"Cakes","children":[{"type":"url","name":"Plum","url":"https://cake.test/","date_added":"x"}]}]},
              {"type":"url","name":"A script","url":"javascript:alert(1)"},{"type":"url","name":"Settings","url":"chrome://settings"}]},
             "other":{"type":"folder","name":"Other","children":[{"type":"url","name":"Shop","url":"http://shop.test/"}]},"sync_transaction_version":"1"},"version":1}
            """, "local", "Google", "Chrome", "User Data", profile, "Bookmarks");
        var file = Path.Combine(Local, "Google", "Chrome", "User Data", profile, "History");
        using var db = new Sqlite(file);
        db.Run("CREATE TABLE urls(id INTEGER PRIMARY KEY,url TEXT,title TEXT,visit_count INTEGER,typed_count INTEGER,last_visit_time INTEGER,hidden INTEGER)");
        void Add(string url, double when, int hidden = 0) => db.Run("INSERT INTO urls(url,title,visit_count,typed_count,last_visit_time,hidden) VALUES(?,?,?,0,?,?)", url, "t", 3, Chrome(when), hidden);
        Add("https://seen.test/", Now - 60);
        Add("https://frame.test/", Now - 60, 1);
        Add("https://long-ago.test/", Now - 200 * 86400);
        Add("chrome://version", Now - 60);
    }

    [Fact]
    public void Nothing_there_is_nothing_found() => Assert.Empty(OtherBrowsers.Find(Local, Roaming));

    [Fact]
    public void Bookmarks_and_history_of_chrome()
    {
        ChromeHere();
        var from = Assert.Single(OtherBrowsers.Find(Local, Roaming));
        Assert.Equal("Google Chrome", from.Name);
        var (marks, pages) = OtherBrowsers.Read(from, Room, Now, true, true);
        Assert.Equal(["News|https://news.test/|", "Bread|https://bread.test/a|Cooking", "Plum|https://cake.test/|Cooking / Cakes", "Shop|http://shop.test/|Other bookmarks"], marks!.Select(m => $"{m.Title}|{m.Url}|{m.Folder}"));
        Assert.Equal(Now - 100, marks![0].When, 1.0);
        Assert.Equal(Now, marks[1].When); // no date, or one that makes no sense
        var page = Assert.Single(pages!);
        Assert.Equal(("https://seen.test/", 3), (page.Url, page.Visits));
        Assert.Equal(Now - 60, page.When, 1.0);
        Assert.Empty(Directory.GetFiles(Room)); // no copy stays
    }

    [Fact]
    public void Every_person_in_chrome_has_a_line()
    {
        ChromeHere();
        ChromeHere("Profile 2");
        Put("""{"profile":{"info_cache":{"Default":{"name":"Ann"},"Profile 2":{"name":""}}}}""", "local", "Google", "Chrome", "User Data", "Local State");
        Assert.Equal(["Google Chrome, Ann", "Google Chrome, Profile 2"], OtherBrowsers.Find(Local, Roaming).Select(b => b.Name));
    }

    [Fact]
    public void Bookmarks_and_history_of_firefox()
    {
        var folder = Path.Combine(Roaming, "Mozilla", "Firefox", "Profiles", "x1.default-release");
        Directory.CreateDirectory(folder);
        using (var db = new Sqlite(Path.Combine(folder, "places.sqlite")))
        {
            db.Run("CREATE TABLE moz_places(id INTEGER PRIMARY KEY,url TEXT,title TEXT,visit_count INTEGER,hidden INTEGER,last_visit_date INTEGER)");
            db.Run("CREATE TABLE moz_bookmarks(id INTEGER PRIMARY KEY,type INTEGER,fk INTEGER,parent INTEGER,title TEXT,dateAdded INTEGER,guid TEXT,position INTEGER)");
            void Place(int id, string url) => db.Run("INSERT INTO moz_places VALUES(?,?,'p',2,0,?)", id, url, (long)((Now - 50) * 1e6));
            void Mark(int id, int type, int fk, int parent, string title, string guid) => db.Run("INSERT INTO moz_bookmarks VALUES(?,?,?,?,?,?,?,?)", id, type, fk, parent, title, (long)((Now - 9) * 1e6), guid, id);
            Place(1, "https://one.test/"); Place(2, "https://two.test/"); Place(3, "place:sort=8");
            Mark(1, 2, 0, 0, "", "root________"); Mark(2, 2, 0, 1, "menu", "menu________"); Mark(3, 2, 0, 1, "tags", "tags________");
            Mark(4, 1, 1, 2, "One", "aaaaaaaaaaaa"); Mark(5, 2, 0, 2, "Work", "bbbbbbbbbbbb"); Mark(6, 1, 2, 5, "Two", "cccccccccccc"); Mark(7, 1, 3, 2, "Often visited", "dddddddddddd");
            Mark(8, 2, 0, 3, "a tag", "eeeeeeeeeeee"); Mark(9, 1, 1, 8, "", "ffffffffffff");
        }
        var from = Assert.Single(OtherBrowsers.Find(Local, Roaming));
        Assert.Equal("Firefox", from.Name);
        var (marks, pages) = OtherBrowsers.Read(from, Room, Now, true, true);
        Assert.Equal(["One|https://one.test/|Bookmarks menu", "Two|https://two.test/|Bookmarks menu / Work"], marks!.Select(m => $"{m.Title}|{m.Url}|{m.Folder}"));
        Assert.Equal(["https://one.test/", "https://two.test/"], pages!.Select(p => p.Url).Order());
    }

    [Fact]
    public void Damaged_files_are_said_and_do_no_harm()
    {
        Put("{ not json", "local", "Google", "Chrome", "User Data", "Default", "Bookmarks");
        Put("not a database, and long enough to be read as one, or at least looked at", "local", "Google", "Chrome", "User Data", "Default", "History");
        var (marks, pages) = OtherBrowsers.Read(OtherBrowsers.Find(Local, Roaming)[0], Room, Now, true, true);
        Assert.Null(marks);
        Assert.Null(pages);
        Assert.Empty(Directory.GetFiles(Room));
    }

    [Fact]
    public void Only_what_was_asked_for_is_read()
    {
        ChromeHere();
        var (marks, pages) = OtherBrowsers.Read(OtherBrowsers.Find(Local, Roaming)[0], Room, Now, true, false);
        Assert.NotNull(marks);
        Assert.Null(pages);
    }
}
