using System.Text;
using Xunit;

namespace Bebrow.Tests;

public class LibraryTests
{
    [Fact]
    public void History_counts_and_titles()
    {
        using var l = new Library(":memory:");
        l.AddVisit("https://a.example/", "A", 10);
        l.AddVisit("https://a.example/", "", 20);
        l.SetTitle("https://a.example/", "New");
        var e = Assert.Single(l.History());
        Assert.Equal(("New", 2, 20.0), (e.Title, e.Visits, e.When));
    }

    [Fact]
    public void Pictures_of_sites_go_with_the_last_trace_of_the_site()
    {
        using var l = new Library(":memory:");
        l.AddVisit("https://a.example/1", "A", 10);
        l.AddVisit("https://a.example/2", "A", 20);
        l.AddVisit("https://b.example/", "B", 30);
        l.AddBookmark("https://b.example/x", "B");
        foreach (var h in (string[])["a.example", "b.example", "c.example"]) Assert.True(l.KeepIcon(h, "picture of " + h));
        Assert.Equal("picture of a.example", l.Icon("a.example"));
        l.ForgetPage("https://a.example/1");
        Assert.NotEqual("", l.Icon("a.example"));
        Assert.Equal("", l.Icon("c.example"));
        l.ClearHistory();
        Assert.Equal(["", "picture of b.example"], new[] { l.Icon("a.example"), l.Icon("b.example") });
    }

    [Fact]
    public void Bookmarks_keep_their_place_when_they_are_edited()
    {
        using var l = new Library(":memory:");
        foreach (var x in (string[])["one", "two", "three"]) l.AddBookmark($"https://{x}.example/", x);
        Assert.True(l.EditBookmark("https://one.example/", "First", "Work / Now"));
        Assert.Equal(["First|Work / Now", "two|", "three|"], l.BookmarksInOrder().Select(b => $"{b.Title}|{b.Folder}"));
        Assert.Equal("First", l.Bookmark("https://one.example/")?.Title);
        Assert.True(l.OrderBookmarks(["https://three.example/", "https://gone.example/", "https://one.example/"]));
        Assert.Equal(["three", "First", "two"], l.BookmarksInOrder().Select(b => b.Title));
        l.AddBookmark("https://four.example/", "four", "Work");
        Assert.True(l.RenameFolder("Work", "Job"));
        Assert.Equal(["|three", "Job / Now|First", "|two", "Job|four"], l.BookmarksInOrder().Select(b => $"{b.Folder}|{b.Title}"));
        Assert.Equal(["Job", "Job / Now"], l.Folders());
        Assert.True(l.EditBookmark("https://three.example/", "three", "Job"));
        Assert.Equal(["First", "two", "four", "three"], l.BookmarksInOrder().Select(b => b.Title)); // the folder stays where it was
        Assert.False(l.EditBookmark("https://gone.example/", "", ""));
        Assert.Null(l.Bookmark("https://nowhere.example/"));
    }

    [Fact]
    public void Search_treats_wildcards_as_text()
    {
        using var l = new Library(":memory:");
        l.AddVisit("https://a.example/100%25", "100% wool");
        l.AddVisit("https://b.example/", "1000 things");
        Assert.Equal("100% wool", Assert.Single(l.History("100%")).Title);
        Assert.Empty(l.History("_"));
    }

    [Fact]
    public void Site_names_are_completed()
    {
        using var l = new Library(":memory:");
        l.AddVisit("http://www.youtube.com/watch?v=1");
        for (var i = 0; i < 3; i++) l.AddVisit("https://www.youtube.com/feed");
        l.AddVisit("https://you.example/a");
        l.AddVisit("https://news.example/you");
        l.AddBookmark("https://zeit.example/x", "Zeit");
        Assert.Equal(("youtube.com", "https://www.youtube.com/"), l.SiteStarting("yo"));
        Assert.Equal(("www.youtube.com", "https://www.youtube.com/"), l.SiteStarting("WWW.Y"));
        Assert.Equal(("you.example", "https://you.example/"), l.SiteStarting("you.e"));
        Assert.Equal(("zeit.example", "https://zeit.example/"), l.SiteStarting("z"));
        Assert.Null(l.SiteStarting("yo ga"));
        Assert.Null(l.SiteStarting("outube"));
        Assert.Null(l.SiteStarting("%"));
    }

    [Fact]
    public void Suggestions_prefer_frequent_and_recent()
    {
        using var l = new Library(":memory:");
        for (var i = 0; i < 5; i++) l.AddVisit("https://often.example/", "tea");
        l.AddVisit("https://once.example/", "tea");
        Assert.Equal("https://often.example/", l.Suggest("tea")[0].Url);
        Assert.Empty(l.Suggest("  "));
        Assert.Single(l.TopSites());
    }

    [Fact]
    public void Cleared_history_is_gone_from_disk()
    {
        using var f = new Scratch();
        using (var l = new Library(f["library.db"]))
        {
            l.AddVisit("https://very-private-address.example/", "secret title");
            l.AddVisit("https://old.example/", "", 5);
            l.ClearHistory(100);
            Assert.Equal("https://old.example/", Assert.Single(l.History()).Url);
        }
        foreach (var p in Directory.GetFiles(f.Folder)) Assert.DoesNotContain("very-private-address", Encoding.Latin1.GetString(File.ReadAllBytes(p)));
    }

    [Fact]
    public void Bookmarks_and_import()
    {
        using var l = new Library(":memory:");
        l.AddBookmark("https://a.example/", "Mine");
        Assert.True(l.IsBookmarked("https://a.example/"));
        Assert.Equal(1, l.ImportBookmarks([new("https://a.example/", "Theirs", 1), new("https://b.example/", "B", 1, 1, "Folder")]));
        Assert.Equal(["Mine", "B"], l.Bookmarks().Select(b => b.Title));
        Assert.Single(l.Bookmarks("folder"));
        l.RemoveBookmark("https://a.example/");
        Assert.False(l.IsBookmarked("https://a.example/"));
    }

    [Fact]
    public void Damaged_file_is_set_aside()
    {
        using var f = new Scratch();
        File.WriteAllText(f["library.db"], new string('x', 5000));
        using var l = new Library(f["library.db"]);
        l.AddVisit("https://a.example/");
        Assert.Single(l.History());
        Assert.True(File.Exists(f["library.damaged"]));
    }

    [Fact]
    public void A_file_that_another_program_holds_is_not_taken_for_damaged()
    {
        using var f = new Scratch();
        using (var l = new Library(f["library.db"])) l.AddVisit("https://kept.example/");
        var errors = new List<Exception>();
        using (var other = new Sqlite(f["library.db"]))
        {
            other.Run("PRAGMA locking_mode=EXCLUSIVE");
            other.Run("BEGIN EXCLUSIVE");
            using var l = new Library(f["library.db"], errors.Add);
            Assert.True(l.OnlyInMemory);
            Assert.Single(errors);
            l.AddVisit("https://a.example/");
            Assert.Single(l.History());
            Assert.False(l.ClearHistory()); // the real one is still there, so nobody may be told that it is gone
        }
        Assert.False(File.Exists(f["library.damaged"]));
        using var again = new Library(f["library.db"]);
        Assert.Equal("https://kept.example/", Assert.Single(again.History()).Url);
    }

    [Fact]
    public void Changes_that_cannot_be_written_are_reported_and_stop_nothing()
    {
        using var f = new Scratch();
        var errors = new List<Exception>();
        using var l = new Library(f["library.db"], errors.Add);
        using (var other = new Sqlite(f["library.db"]))
        {
            other.Run("BEGIN IMMEDIATE");
            Assert.False(l.AddBookmark("https://a.example/", "A"));
            Assert.Single(errors);
            other.Run("COMMIT");
        }
        Assert.True(l.AddBookmark("https://a.example/", "A"));
        Assert.Single(l.Bookmarks());
    }

    [Fact]
    public void A_page_that_reports_while_quitting_does_no_harm()
    {
        var l = new Library(":memory:");
        l.Dispose();
        l.AddVisit("https://a.example/");
        l.SetTitle("https://a.example/", "x");
    }

    [Fact]
    public void A_file_held_for_a_moment_is_still_written()
    {
        using var f = new Scratch();
        Files.WriteSafely(f["a"], "old"u8);
        var hold = new FileStream(f["a"], FileMode.Open, FileAccess.Read, FileShare.None);
        var let = Task.Run(async () => { await Task.Delay(120); hold.Dispose(); });
        Files.WriteSafely(f["a"], "new"u8);
        let.Wait();
        Assert.Equal("new", File.ReadAllText(f["a"]));
        Assert.Single(Directory.GetFiles(f.Folder));
    }
}

public class OldVersionTests
{
    /// <summary>Files as version 0.1 wrote them.</summary>
    static void Make(string old)
    {
        Directory.CreateDirectory(Path.Combine(old, "session"));
        File.WriteAllText(Path.Combine(old, "settings.json"), "{\"theme\":\"dark\",\"live_tab_limit\":7,\"sites\":{\"a.example\":{\"zoom\":1.5}}}");
        File.WriteAllText(Path.Combine(old, "session", "session.json"),
            "{\"version\":1,\"windows\":[{\"tabs\":[{\"url\":\"https://a.example/\",\"title\":\"A\",\"history\":\"AAAA\"},{\"url\":\"https://b.example/\",\"title\":\"B\",\"pinned\":true}],\"current\":0}]}");
        using var db = new Sqlite(Path.Combine(old, "library.db"));
        db.Run("PRAGMA journal_mode=WAL");
        db.Run("CREATE TABLE history(url TEXT PRIMARY KEY, title TEXT NOT NULL DEFAULT '', visits INTEGER NOT NULL, last REAL NOT NULL)");
        db.Run("CREATE TABLE bookmarks(url TEXT PRIMARY KEY, title TEXT NOT NULL DEFAULT '', added REAL NOT NULL)"); // before folders
        db.Run("INSERT INTO history VALUES('https://a.example/','A',3,100.5)");
        db.Run("INSERT INTO bookmarks VALUES('https://b.example/','B',50)");
    }

    [Fact]
    public void Everything_comes_along_and_the_old_files_stay_as_they_were()
    {
        using var f = new Scratch();
        var (old, data) = (f["Bebrow"], f["Bebrow/Data"]);
        Make(old);
        var before = Directory.GetFiles(old, "*", SearchOption.AllDirectories).ToDictionary(p => p, File.ReadAllBytes);
        Assert.True(OldVersion.Found(old, data));
        Assert.Equal((1, 1, 2), OldVersion.Import(old, data));
        foreach (var (path, bytes) in before) Assert.Equal(bytes, File.ReadAllBytes(path));
        Assert.False(OldVersion.Found(old, data)); // only once
        var s = new Settings(Path.Combine(data, "settings.json"));
        Assert.Equal(("dark", 7.0, 1.5), (s.Text("theme"), s.Number("live_tab_limit"), (double)s.Site("a.example", "zoom")!));
        using var l = new Library(Path.Combine(data, "library.db"));
        Assert.Equal(3, l.History()[0].Visits);
        Assert.Equal("B", l.Bookmarks()[0].Title);
        Assert.Equal(2, SessionStore.TabCount(new SessionStore(Path.Combine(data, "session")).Load()));
        Assert.False(File.Exists(Path.Combine(data, "import.db")));
    }

    [Fact]
    public void Damaged_old_files_do_not_stop_the_start()
    {
        using var f = new Scratch();
        Directory.CreateDirectory(f["Bebrow"]);
        File.WriteAllText(f["Bebrow/library.db"], new string('z', 9000));
        Assert.Equal((0, 0, 0), OldVersion.Import(f["Bebrow"], f["Bebrow/Data"]));
    }
}

public class BookmarksFileTests
{
    const string Chrome = """
        <!DOCTYPE NETSCAPE-Bookmark-file-1>
        <DL><p>
          <DT><H3 ADD_DATE="1" PERSONAL_TOOLBAR_FOLDER="true">Bookmarks bar</H3>
          <DL><p>
            <DT><A HREF="https://a.example/?x=1&amp;y=2" ADD_DATE="1700000000" ICON="data:image/png;base64,AAAA">A &amp; B</A>
            <DT><H3>Work</H3>
            <DL><p>
              <DT><H3>Deep</H3>
              <DL><p><DT><A HREF="https://deep.example/">Deep
                 one</A></DL><p>
            </DL><p>
            <DT><A HREF="javascript:alert(1)">Script</A>
            <DT><A HREF="chrome://settings/">Internal</A>
          </DL><p>
        </DL><p>
        """;

    [Fact]
    public void Reads_what_chrome_writes()
    {
        var found = BookmarksFile.Read(Chrome, 99);
        Assert.Equal([new("https://a.example/?x=1&y=2", "A & B", 1700000000), new Entry("https://deep.example/", "Deep one", 99, 1, "Work / Deep")], found);
    }

    [Fact]
    public void Nonsense_gives_nothing()
    {
        foreach (var x in (string[])["", "hello", "<a href=", "<a href='https://x.example", "<dl><dl></dl></dl></dl>"]) Assert.Empty(BookmarksFile.Read(x, 1));
    }

    [Fact]
    public void Out_and_in_again_is_the_same()
    {
        Entry[] all = [new("https://a.example/?a=1&b=<2>", "Quote \" and <b>", 5), new("https://b.example/", "B", 6, 1, "Work / Deep")];
        Assert.Equal(all, BookmarksFile.Read(BookmarksFile.Write(all), 1));
    }
}
