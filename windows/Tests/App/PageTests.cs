using Bebrow.Kit;
using static Bebrow.Tests.Tester;

namespace Bebrow.Tests;

/// <summary>Settings, history, bookmarks and downloads: the pages that BeBrow draws as pages.</summary>
static class PageTests
{
    public static void All()
    {
        Runner.Add(Settings_change_what_they_say);
        Runner.Add(History_and_bookmark_pages_work);
        Runner.Add(Downloads_page_works);
        Runner.Add(Import_from_a_file);
    }

    static async Task Settings_change_what_they_say(Tester t)
    {
        await t.Start();
        t.W.OpenInternal("settings");
        var tab = t.W.Current!;
        await Until(async () => !tab.Loading && tab.Page is not null && await Num(tab, "document.querySelectorAll('nav a,nav button').length") >= 8, "the settings");
        Same(tab.Url, "bebrow://settings/");
        Same(await Str(tab, "document.title"), "Settings");
        await Js(tab, "s=[...document.querySelectorAll('select')].find(x=>[...x.options].some(o=>o.value==='side'));s.value='side';s.dispatchEvent(new Event('change'));1");
        await Until(() => t.B.Settings.Text("tab_layout") == "side", "the setting", 5);
        await Until(() => t.W.Strip.Side, "the tabs to move", 5);
        t.B.Settings["tab_layout"] = "top";
        foreach (var part in (string[])["tabs", "reading", "privacy", "passwords", "extensions", "sites", "clear", "about"])
        {
            t.W.OpenInternal("settings/" + part);
            await Until(async () => (await Str(t.W.Current!, "location.href")).TrimEnd('/').EndsWith(part), part, 5);
            await Wait(250);
            Check(await Num(t.W.Current!, "document.querySelector('main').innerText.length") > 60, part);
        }
    }

    static async Task History_and_bookmark_pages_work(Tester t)
    {
        await t.Start();
        t.B.Library.AddVisit("https://a.example/");
        t.B.Library.SetTitle("https://a.example/", "A <b>page</b>");
        t.B.Library.AddBookmark("https://b.example/", "Soup");
        t.W.OpenInternal("history");
        var tab = t.W.Current!;
        await Until(async () => tab.Page is not null && !tab.Loading && (await Str(tab, "document.body.innerText")).Contains("A <b>page</b>"), "the page in the list, as text");
        t.W.OpenInternal("bookmarks");
        await Until(async () => t.W.Current is { Page: not null, Loading: false } b && (await Str(b, "document.body.innerText")).Contains("Soup"), "the bookmark");
    }

    static async Task Downloads_page_works(Tester t)
    {
        await Site.Page("/file.bin", new byte[3000], "application/octet-stream");
        await t.Start();
        t.B.Settings["download_dir"] = t.NewFolder("files");
        await t.Open("http://docs03.test/");
        await t.Open("http://a.test/file.bin", false);
        await Until(() => t.B.Downloads.Items is [{ State: "done" }], "the download");
        t.W.OpenInternal("downloads");
        await Until(async () => t.W.Current is { Page: not null, Loading: false } b && (await Str(b, "document.body.innerText")).Contains("file.bin"), "the file in the list");
    }

    static async Task Import_from_a_file(Tester t)
    {
        await t.Start();
        var n = t.B.Library.ImportBookmarks(BookmarksFile.Read("<!DOCTYPE NETSCAPE-Bookmark-file-1><DL><p><DT><H3>Food</H3><DL><p><DT><A HREF=\"https://soup.example/\" ADD_DATE=\"1700000000\">Soup</A></DL><p></DL>", Library.Now));
        Same(n, 1);
        Same(t.B.Library.Bookmarks()[0].Folder, "Food");
    }
}
