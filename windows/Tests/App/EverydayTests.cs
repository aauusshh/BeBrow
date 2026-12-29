using Bebrow.Kit;
using static Bebrow.Tests.Tester;

namespace Bebrow.Tests;

/// <summary>What people do all day.</summary>
static class EverydayTests
{
    static Task Page(string path, string body, string type = "text/html; charset=utf-8") => Site.Page(path, body, type);

    public static void All()
    {
        Runner.Add(Find_in_page);
        Runner.Add(Back_forward_reload_and_bookmark);
        Runner.Add(Zoom_is_remembered_per_site);
        Runner.Add(Download);
        Runner.Add(File_opened_in_a_new_tab_leaves_no_empty_tab);
        Runner.Add(Page_that_changes_its_own_address_keeps_its_name);
        Runner.Add(Address_always_belongs_to_the_page_that_is_shown);
        Runner.Add(Closing_a_tab_with_unsent_text_asks_first);
        Runner.Add(Closing_other_tabs_spares_unsent_text);
        Runner.Add(Closing_the_window_with_unsent_text_asks_first);
        Runner.Add(Figures_appear_right_after_the_start);
        Runner.Add(Tab_moves_to_a_window_of_its_own_without_reloading);
        Runner.Add(Failed_page_does_not_keep_the_old_name);
        Runner.Add(Page_messages_name_the_site_and_can_be_silenced);
        Runner.Add(Background_tabs_cannot_interrupt);
        Runner.Add(Page_may_object_to_being_closed);
        Runner.Add(Silenced_page_can_still_be_left);
        Runner.Add(Unreachable_site_gives_a_clear_notice);
        Runner.Add(Crashed_page_does_not_take_the_browser_down);
        Runner.Add(Full_screen_shows_only_the_page);
        Runner.Add(Reader_view);
        Runner.Add(Tab_search_finds_sleeping_tabs);
        Runner.Add(Dark_and_light_and_side_tabs_keep_pages);
        Runner.Add(Server_errors_with_a_page_of_their_own_are_shown);
        Runner.Add(Page_menu_has_what_is_needed);
        Runner.Add(Full_screen_and_back);
        Runner.Add(Spelling_is_checked);
        Runner.Add(Nothing_piles_up);
        Runner.Add(Hundreds_of_random_steps_do_no_harm);
        Runner.Add(Bookmarks_and_history_come_over_from_another_browser);
        Runner.Add(Bookmarks_in_a_bar);
        Runner.Add(Video_in_a_small_window);
        Runner.Add(Closed_tabs_are_in_a_list);
        Runner.Add(Page_opens_in_another_browser);
        Runner.Add(Menus_inside_the_menu_open_with_mouse_and_keyboard);
        Runner.Add(Pictures_of_sites_are_there_after_a_restart);
        Runner.Add(Many_tabs_can_be_put_in_order);
        Runner.Add(Whole_page_as_a_picture);
        Runner.Add(Print_to_pdf);
        Runner.Add(Address_field_suggests_and_opens);
    }

    static async Task Find_in_page(Tester t)
    {
        await Page("/find", "<title>f</title>apple pear apple plum apple");
        await t.Start();
        await t.Open("http://a.test/find");
        t.ToFront();
        await Keys("Ctrl+F");
        await Until(() => t.W.Finder is not null, "the find bar", 5);
        var f = t.W.Finder!;
        string Count() => f.Root.All.OfType<Label>().First().Name;
        await Keys("a", "p", "p", "l", "e");
        await Until(() => Count().Contains("of 3"), "three matches", 5);
        f.Box.SelectAll();
        await Keys("m", "e", "l", "o", "n");
        await Until(() => Count() == "No match", "no match", 5);
        await Keys("Esc");
        await Until(() => t.W.Finder is null, "the find bar to close", 5);
    }

    static async Task Back_forward_reload_and_bookmark(Tester t)
    {
        await t.Start();
        var tab = await t.Open("http://docs03.test/");
        var first = tab.Title;
        tab.Load("http://docs09.test/");
        await Until(() => tab.Title != first && tab.Title.Length > 0 && !tab.Loading, "the second page");
        Check(tab.CanBack && !tab.CanForward);
        t.W.GoBack();
        await Until(() => tab.Title == first && !tab.Loading, "the first page", 8);
        Check(tab.CanForward);
        t.W.ToggleBookmark();
        Check(t.B.Library.IsBookmarked("http://docs03.test/"));
        t.W.ToggleBookmark();
        Check(!t.B.Library.IsBookmarked("http://docs03.test/"));
    }

    static async Task Zoom_is_remembered_per_site(Tester t)
    {
        await t.Start();
        var tab = await t.Open("http://docs03.test/");
        t.W.Zoom(1);
        await Wait(300);
        Check(Math.Abs(tab.Page!.Zoom - 1.1) < 0.01, $"{tab.Page.Zoom}");
        var other = await t.Open("http://docs09.test/");
        Check(Math.Abs(other.Page!.Zoom - 1) < 0.01, $"{other.Page.Zoom}");
        var again = await t.Open("http://docs03.test/");
        await Wait(500);
        Check(Math.Abs(again.Page!.Zoom - 1.1) < 0.01, $"{again.Page.Zoom}");
        again.Load("http://docs15.test/");
        await Until(() => again.Host == "docs15.test" && !again.Loading, "another site in the same tab");
        Check(Math.Abs(again.Page.Zoom - 1) < 0.01, $"{again.Page.Zoom}");
        Check(t.B.Settings.Site("docs03.test", "zoom") is 1.1);
    }

    static async Task Download(Tester t)
    {
        await Site.Page("/file.bin", new byte[300_000], "application/octet-stream");
        await Page("/dl", "<title>d</title><a id=a href='/file.bin' download>get</a>");
        await t.Start();
        var to = t.NewFolder("files");
        t.B.Settings["download_dir"] = to;
        var tab = await t.Open("http://a.test/dl");
        await Click(tab, "a");
        await Until(() => t.B.Downloads.Items.Count == 1, "the download", 8);
        var d = t.B.Downloads.Items[0];
        await Until(() => d.State == "done", "its end");
        // Windows and Office warn before they open such a file only when it carries this mark.
        await Until(() => { try { return File.ReadAllText(d.Path + ":Zone.Identifier").Contains("ZoneId=3"); } catch (IOException) { return false; } }, "the mark that says it is from the internet", 5);
        Same(new FileInfo(Path.Combine(to, "file.bin")).Length, 300_000L);
        Same(tab.Downloads, 0);
        Check(t.W.Tabs.Count == 1 && tab.Problem is null);
        await Click(tab, "a");
        await Until(() => t.B.Downloads.Items.Count == 2 && t.B.Downloads.Items[0].State == "done", "the second one");
        Same(Directory.GetFiles(to).Length, 2, "a second file with the same name must not replace the first");
    }

    static async Task File_opened_in_a_new_tab_leaves_no_empty_tab(Tester t)
    {
        await Site.Page("/file.bin", new byte[3000], "application/octet-stream");
        await Page("/dl2", "<title>d</title><a id=a href='/file.bin' target=_blank style='display:block;width:300px;height:80px'>get</a>");
        await t.Start();
        t.B.Settings["download_dir"] = t.NewFolder("files");
        var tab = await t.Open("http://a.test/dl2");
        await Click(tab, "a");
        await Until(() => t.B.Downloads.Items is [{ State: "done" }, ..], "the download");
        await Wait(500);
        Check(t.W.Tabs.Count == 1 && t.W.Current == tab, $"{t.W.Tabs.Count} tabs");
        // The same with the address typed into the only tab.
        t.W.CloseTab(tab);
        t.W.Current!.Load("http://a.test/file.bin");
        await Until(() => t.B.Downloads.Items.Count == 2, "the second download");
        await Until(() => t.W.Current!.Blank, "the new tab page", 5);
        Same(t.W.Tabs.Count, 1);
    }

    static async Task<Tab> Letter(Tester t)
    {
        await Page("/letter", "<title>letter</title><textarea id=t></textarea>");
        var tab = await t.Open("http://a.test/letter");
        await t.Type(tab, "t", "dear");
        return tab;
    }

    static async Task Page_that_changes_its_own_address_keeps_its_name(Tester t)
    {
        await Page("/map", "<title>Map</title>map");
        await t.Start();
        var tab = await t.Open("http://a.test/map");
        await Js(tab, "history.pushState(1,'','/map/@1,2');navigator.storage.persist().then(x=>kept=x);1");
        await Until(() => tab.Url == "http://a.test/map/@1,2", "the new address", 5);
        await Wait(500);
        Same(tab.Title, "Map");
        Same(t.Question, "", "keeping data is nothing to ask about");
        Check(t.B.Library.History("a.test/map/@", 5) is [{ Title: "Map" }], "in the history with its name");
    }

    /// <summary>A visit that comes to nothing must not leave its address above the page from before.</summary>
    static async Task Address_always_belongs_to_the_page_that_is_shown(Tester t)
    {
        await Page("/here", "<title>here</title>here");
        await Site.Page("/file.zip", new byte[3000], "application/zip");
        using var silent = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0); // takes calls and never answers
        silent.Start();
        await t.Start(s => s["download_dir"] = t.NewFolder("downloads"));
        var tab = await t.Open("http://a.test/here");
        string Shown() => t.W.Address.Box.Text.Replace("http://", ""); // the start is only shown while the field is in use
        var here = Shown();
        t.W.OpenUrl("http://b.test/file.zip"); // becomes a download
        await Until(() => t.B.Downloads.Items.Count == 1 && !t.B.Downloads.Items[0].Active, "the download", 10);
        await Until(() => !tab.Loading, "the tab to be done", 5);
        Same(Shown(), here);
        Same($"{tab.Url} {tab.Title}", "http://a.test/here here");
        t.W.OpenUrl($"http://127.0.0.1:{((System.Net.IPEndPoint)silent.LocalEndpoint).Port}/"); // stopped before anything came
        await Wait(700);
        tab.StopLoading();
        await Wait(700);
        Same(Shown(), here);
        Same(tab.Url, "http://a.test/here");
        t.W.OpenUrl("http://127.0.0.1:9/"); // nobody answers there
        await Until(() => tab.Problem is not null, "the notice", 15);
        Check(tab.Problem!.Text.Contains("127.0.0.1") && Shown().Contains("127.0.0.1"), $"{tab.Problem.Text} / {Shown()}");
        Check(!t.B.Library.History("127.0.0.1:9", 5).Any() && t.B.Library.History("a.test", 5).Any(), "only pages that came are in the history");
        t.W.LeaveProblem();
        await Until(() => Shown() == here, "the page from before", 8);
    }

    static async Task Closing_a_tab_with_unsent_text_asks_first(Tester t)
    {
        await t.Start();
        var other = await t.Open("http://docs03.test/");
        var tab = await Letter(t);
        var w = t.W;
        w.ShowTab(other);
        w.AskClose(tab);
        await t.Asked("not been sent", 5);
        Check(w.Tabs.Contains(tab) && w.Current == tab, "the tab it is about comes to the front");
        t.Answer("Keep it open");
        Check(!w.Info.Visible && w.Tabs.Contains(tab));
        w.AskClose(tab);
        await t.Asked("not been sent", 5);
        w.AskClose(tab); // asking to close it a second time is an answer
        Check(!w.Tabs.Contains(tab) && !w.Info.Visible);
    }

    static async Task Closing_other_tabs_spares_unsent_text(Tester t)
    {
        await t.Start();
        var tab = await Letter(t);
        var keep = await t.Open("http://docs03.test/");
        var gone = await t.Open("http://docs09.test/");
        t.W.ShowTab(keep);
        t.W.CloseThese(t.W.Tabs.Where(x => x != keep));
        await Until(() => !t.W.Tabs.Contains(gone), "the other tab to close", 5);
        await Wait(200);
        Check(t.W.Tabs.SequenceEqual([tab, keep]));
    }

    static async Task Closing_the_window_with_unsent_text_asks_first(Tester t)
    {
        await t.Start();
        var tab = await Letter(t);
        t.W.AskCloseWindow();
        await Until(() => Dialog.Front is not null, "the question", 5);
        Press(Dialog.Front!.Root, "Keep open");
        await Wait(200);
        Check(!t.Quit && tab.Page is not null);
        await Js(tab, "t.value='';1");
        t.W.AskCloseWindow();
        await Until(() => t.Quit, "BeBrow to close", 5);
    }

    static async Task Figures_appear_right_after_the_start(Tester t)
    {
        await t.Start();
        await Until(() => t.B.Manager.Snapshot.Total > 0, "the first figures", 1.5);
    }

    static async Task Tab_moves_to_a_window_of_its_own_without_reloading(Tester t)
    {
        await t.Start();
        var first = await t.Open("http://docs03.test/");
        var tab = await t.Open("http://docs09.test/");
        await Js(tab, "window.mark=7;1");
        var old = t.W;
        old.MoveOut(tab);
        await Wait(300);
        var fresh = tab.Window;
        Check(fresh != old && old.Tabs.SequenceEqual([first]) && fresh.Tabs.SequenceEqual([tab]));
        Check(fresh.Current == tab && tab.Visible);
        Same(await Num(tab, "window.mark"), 7);
        Check(old.Current == first);
        t.Shot("moved-out", true);
    }

    static async Task Failed_page_does_not_keep_the_old_name(Tester t)
    {
        await t.Start();
        var tab = await t.Open("http://docs03.test/");
        var was = tab.Title;
        tab.Load("http://127.0.0.1:9/");
        await Until(() => tab.Problem is not null, "the notice", 8);
        Check(!tab.Label.Contains(was) && tab.Label.Contains("127.0.0.1"), tab.Label);
    }

    static async Task<Dialog> Message(Tester t)
    {
        await Until(() => t.W.Asking is not null, "the page's message", 5);
        return t.W.Asking!;
    }

    static async Task Page_messages_name_the_site_and_can_be_silenced(Tester t)
    {
        await t.Start();
        var tab = await t.Open("http://docs03.test/");
        tab.Page!.Run("window.said='';setTimeout(()=>{alert('one');said=confirm('two')+'|'+prompt('name?','you')},10)");
        var d = await Message(t);
        Check(d.Root.All.Any(e => e.Name.Contains("docs03.test")), "the message names the site");
        Check(!d.Root.All.OfType<CheckBox>().Any());
        Press(d.Root, "OK");
        await Until(() => t.W.Asking is { } x && x != d, "the second message", 5);
        d = t.W.Asking!;
        Check(d.Root.All.OfType<CheckBox>().Any(), "silence is offered from the second one on");
        Press(d.Root, "OK");
        await Until(() => t.W.Asking is { } x && x != d, "the third message", 5);
        d = t.W.Asking!;
        d.Root.All.OfType<TextBox>().First().Text = "Ann";
        Press(d.Root, "OK");
        await Until(async () => await Str(tab, "said") == "true|Ann", "the answers", 5);
        tab.Page.Run("setTimeout(()=>{alert('four');for(let i=0;i<50;i++)alert(i);said=String(confirm('more?'))},10)");
        d = await Message(t);
        d.Root.All.OfType<CheckBox>().First().Click();
        Press(d.Root, "OK");
        await Until(async () => await Str(tab, "said") == "false", "silence", 5);
        Check(t.W.Asking is null);
    }

    static async Task Background_tabs_cannot_interrupt(Tester t)
    {
        await t.Start();
        var tab = await t.Open("http://docs03.test/");
        var front = await t.Open("http://docs09.test/");
        tab.Page!.Run("window.said='';setTimeout(()=>{alert('look at me');said=String(confirm('sure?'))},10)");
        await Until(async () => await Str(tab, "said") == "false", "the silent answers", 8);
        Check(t.W.Asking is null && t.W.Current == front);
    }

    const string Editor = "<title>editor</title><button id=b style='width:300px;height:200px'>x</button><script>addEventListener('beforeunload',e=>{e.preventDefault();e.returnValue='x'})</script>";

    static async Task Page_may_object_to_being_closed(Tester t)
    {
        await Page("/editor", Editor);
        await t.Start();
        await t.Open("http://docs03.test/");
        var tab = await t.Open("http://a.test/editor");
        await Click(tab, "b");
        await Until(() => Is(tab, "navigator.userActivation.hasBeenActive"), "the click", 5);
        t.W.AskClose(tab);
        var d = await Message(t);
        Press(d.Root, "Stay");
        await Wait(1800);
        Check(t.W.Tabs.Contains(tab), "the person chose to stay");
        t.W.AskClose(tab);
        Press((await Message(t)).Root, "Leave");
        await Until(() => !t.W.Tabs.Contains(tab), "the tab to close", 5);
    }

    static async Task Silenced_page_can_still_be_left(Tester t)
    {
        await Page("/editor", Editor);
        await t.Start();
        var tab = await t.Open("http://a.test/editor");
        await Click(tab, "b");
        await Until(() => Is(tab, "navigator.userActivation.hasBeenActive"), "the click", 5);
        tab.Silenced = true;
        tab.Load("http://docs03.test/");
        await Until(() => tab.Host == "docs03.test" && !tab.Loading, "the other page", 8);
        Check(t.W.Asking is null);
    }

    static async Task Unreachable_site_gives_a_clear_notice(Tester t)
    {
        await t.Start();
        var tab = await t.Open("http://127.0.0.1:1/", false);
        await Until(() => tab.Problem is not null, "the notice", 20);
        Check(tab.Problem!.Kind == "load" && t.W.Notice.Visible);
        await Wait(300);
        t.Shot("page-failed");
    }

    static async Task Crashed_page_does_not_take_the_browser_down(Tester t)
    {
        await t.Start();
        var tab = await t.Open("http://docs03.test/");
        var other = await t.Open("http://docs09.test/");
        t.W.ShowTab(tab);
        await Until(() => tab.Cost.Pid != 0, "the process to be known");
        Stop(tab.Cost.Pid);
        await Until(() => tab.Problem is not null, "the notice", 8);
        Same(tab.Problem!.Kind, "crash");
        await Wait(200);
        t.Shot("page-crashed");
        Press(t.W.Notice, "Try again");
        await Until(() => tab.Problem is null && tab.Page is not null && !tab.Loading, "the tab to come back");
        Check(await Is(tab, "document.body.innerText.length>100"));
        Check(other.Problem is null);
    }

    static async Task Full_screen_shows_only_the_page(Tester t)
    {
        await t.Start();
        var one = await t.Open("http://docs03.test/");
        var two = await t.Open("http://docs09.test/");
        var edit = t.W.Address.Box;
        t.ToFront();
        await Keys("Ctrl+L", "F11");
        Check(t.W.IsFull && !edit.HasFocus && Win.IsWindowVisible(edit.Edit) == 0, "the address is gone, and the keyboard is with the page");
        await Keys("Ctrl+Shift+Tab");
        await Until(() => t.W.Current == one, "the other tab");
        await Wait(300);
        Check(t.W.IsFull && Win.IsWindowVisible(edit.Edit) == 0, "still nothing but the page");
        await Keys("Ctrl+L");
        Check(!t.W.IsFull && edit.HasFocus && Win.IsWindowVisible(edit.Edit) != 0, "the address bar is back when it is wanted");
        await Keys("Esc", "F6", "F11");
        Check(t.W.IsFull && t.W.FocusElement is null, "a hidden tab does not keep the keyboard");
        await Keys("Ctrl+T");
        await Until(() => t.W.Current is { Blank: true }, "a new tab");
        Check(!t.W.IsFull && edit.HasFocus, "a new tab has its address bar");
        Check(two.Title.Length > 0);
    }

    static async Task Reader_view(Tester t)
    {
        var text = string.Concat(Enumerable.Repeat("<p>" + string.Concat(Enumerable.Repeat("A sentence with enough words to count as an article. ", 6)) + "</p>", 8));
        await Page("/article", $"<title>Story</title><nav>menu</nav><article><h1>Story</h1>{text}<canvas width=700 height=300></canvas><table><tr>{string.Concat(Enumerable.Repeat("<td>a_long_word_in_a_wide_table</td>", 12))}</tr></table></article><aside>junk</aside><script>window.x=1</script>");
        await t.Start();
        var tab = await t.Open("http://a.test/article");
        tab.ToggleReader(() => { });
        await Until(() => tab.Reader, "the reader view", 5);
        Check(!await Is(tab, "!!document.querySelector('nav')"));
        Check((await Str(tab, "document.body.innerText")).Contains("A sentence"));
        t.Shot("reader");
        Check(await Is(tab, "document.documentElement.scrollWidth<=innerWidth&&!document.querySelector('canvas')"), "the wide table fits");
        tab.ToggleReader(() => { });
        await Until(async () => !tab.Reader && !tab.Loading && await Is(tab, "!!document.querySelector('nav')"), "the whole page", 8);
    }

    static async Task Tab_search_finds_sleeping_tabs(Tester t)
    {
        await t.Start();
        var a = await t.Open("http://docs03.test/");
        await t.Open("http://docs09.test/");
        await t.Sleep(a);
        t.ToFront();
        await Wait(200);
        await Keys("Ctrl+Shift+A");
        await Until(() => t.W.Panel is TabSearch, "the search", 5);
        var box = t.W.Panel!.Root.All.OfType<TextBox>().First();
        await Until(() => box.HasFocus, "the search field", 5);
        foreach (var c in a.Title.Split(' ')[^1]) await Keys(c.ToString());
        await Until(() => t.W.Panel!.Root.All.Count(e => e.Role == Role.ListItem) == 1, "one result", 5);
        await Keys("Enter");
        await Until(() => t.W.Current == a && a.Awake, "the tab to wake", 5);
    }

    static async Task Dark_and_light_and_side_tabs_keep_pages(Tester t)
    {
        await t.Start();
        var tab = await t.Open("http://docs03.test/");
        await Js(tab, "window.mark=1");
        foreach (var (name, value) in ((string, string)[])[("theme", "dark"), ("tab_layout", "side"), ("theme", "light"), ("tab_layout", "top")])
        {
            t.B.Settings[name] = value;
            await Wait(300);
            Same(await Num(tab, "window.mark"), 1);
            Check(tab.Page!.Visible);
        }
    }

    static async Task Server_errors_with_a_page_of_their_own_are_shown(Tester t)
    {
        await Site.Page("/gone", "<title>Not here</title><h1>We looked everywhere</h1>", status: 404);
        await t.Start();
        var tab = await t.Open("http://a.test/gone");
        Check(tab.Problem is null, tab.Problem?.Text ?? "");
        Same(tab.Title, "Not here");
    }

    static async Task Page_menu_has_what_is_needed(Tester t)
    {
        await Page("/menu", "<title>m</title><a id=a href='http://b.test/x' style='display:block;width:300px;height:80px'>link</a><img id=i src='/img/1.png?w=200&h=100' width=200 height=100><p><textarea id=f>text</textarea><p id=e style='height:200px'>empty</p>");
        await t.Start();
        var tab = await t.Open("http://a.test/menu");
        t.Focus();
        async Task<List<string>> Of(string element)
        {
            await Click(tab, element, "right");
            await Until(() => Menu.Open is not null, "the menu", 5);
            await Wait(150);
            if (element == "a") t.Shot("page-menu");
            var got = Menu.Open!.Root.All.Where(e => e.Role == Role.MenuItem).Select(e => e.Name).ToList();
            Menu.Open.CloseAll();
            await Wait(150);
            return got;
        }
        var link = await Of("a");
        foreach (var w in (string[])["Open link in new tab", "Copy link", "Save link as…"]) Check(link.Contains(w), $"no “{w}” in {string.Join(", ", link)}");
        var picture = await Of("i");
        foreach (var w in (string[])["Save picture as…", "Copy picture"]) Check(picture.Contains(w), $"no “{w}” in {string.Join(", ", picture)}");
        var field = await Of("f");
        foreach (var w in (string[])["Paste", "Select all"]) Check(field.Contains(w), $"no “{w}” in {string.Join(", ", field)}");
        var page = await Of("e");
        foreach (var w in (string[])["Back", "Reload"]) Check(page.Any(x => x.StartsWith(w)), $"no “{w}” in {string.Join(", ", page)}");
    }

    static async Task Full_screen_and_back(Tester t)
    {
        await Page("/video", "<title>v</title><button id=b style='width:300px;height:80px' onclick='document.documentElement.requestFullscreen().then(()=>said=1,e=>said=e.name+e.message)'>full</button><script>said=`not asked`</script>");
        await t.Start();
        var tab = await t.Open("http://a.test/video");
        var before = t.W.Outside.ToString();
        t.Focus();
        // With the real mouse: the engine gives the whole screen only for a click that it saw itself.
        await MouseClick(t.W.Outside.Left + t.W.S(60), t.W.Outside.Top + t.W.Area.Top + t.W.S(40));
        await Wait(500);
        if (!t.W.IsFull) throw new Wrong($"the page was told: {await Js(tab, "said")}; the engine says {tab.Page!.FullScreen}");
        await Wait(300);
        Same(t.W.Area.Top, 0);
        await Keys("Esc");
        await Until(() => !t.W.IsFull, "the window", 5);
        await Wait(200);
        Same(t.W.Outside.ToString(), before);
        await Keys("F11");
        await Until(() => t.W.IsFull, "full screen by key", 5);
        await Keys("F11");
        await Until(() => !t.W.IsFull, "the window again", 5);
        Same(t.W.Outside.ToString(), before);
    }

    static async Task Spelling_is_checked(Tester t)
    {
        await Page("/plain", "<title>p</title>text");
        await Page("/spell", "<title>s</title><textarea id=t lang=en-US spellcheck=true style='width:300px;height:100px'></textarea>");
        // More than once, because without WakeSpelling it depends on chance whether the first page is checked.
        for (var n = 1; n <= 4; n++)
        {
            await t.Start();
            var tab = await t.Open("http://a.test/plain");
            await Until(() => t.B.SpellingAwake, "the spell checker", 8);
            tab.Load("http://a.test/spell");
            await Until(() => tab.Title == "s" && !tab.Loading, "the page");
            t.Focus();
            List<string> names = [];
            for (var i = 0; i < 4 && !names.Contains("receive"); i++)
            {
                await Js(tab, "t.value='';1");
                await t.Type(tab, "t", "recieve ");
                await Wait(400);
                await Click(tab, "t", "right");
                await Until(() => Menu.Open is not null, "the menu", 5);
                names = Menu.Open!.Root.All.Where(e => e.Role == Role.MenuItem).Select(e => e.Name).ToList();
                if (n == 1 && names.Contains("receive")) t.Shot("spelling");
                Menu.Open.CloseAll();
            }
            Check(names.Contains("receive"), $"start {n}: no suggestion for “recieve” in {await Str(tab, "t.value+'/'+document.activeElement.id")}, only: " + string.Join(", ", names));
            await t.Stop();
            t.Forget();
        }
    }

    [System.Runtime.InteropServices.DllImport("user32")] static extern int GetGuiResources(nint process, int kind);

    /// <summary>Hours of use in half a minute: what is opened and closed again must leave nothing in BeBrow's own process.</summary>
    static async Task Nothing_piles_up(Tester t)
    {
        await t.Start(s => s["live_tab_limit"] = 3.0);
        await t.Open("http://docs03.test/");
        async Task Work(int times)
        {
            for (var i = 0; i < times; i++)
            {
                var tab = await t.Open($"http://docs{i % 30:00}.test/", i % 3 == 0, i % 3 != 0);
                t.W.ToggleCosts(); await Wait(30); t.W.CloseFlyout();
                t.W.MainMenu(); await Wait(30); Menu.Open?.CloseAll();
                t.W.SearchTabs(); await Wait(30); t.W.CloseFlyout();
                t.W.OpenFind(); await Wait(20); t.W.CloseFind();
                t.B.Settings["theme"] = i % 2 == 0 ? "dark" : "light";
                t.W.Toast.Say($"Number {i}");
                if (i % 5 == 4) { var w = t.B.NewWindow(); await Wait(150); w.Close(); }
                t.W.CloseTab(tab);
                await Wait(60);
            }
            await Wait(2500);
        }
        (int Gdi, int User, int Handles, long Memory) Now()
        {
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            using var p = System.Diagnostics.Process.GetCurrentProcess();
            return (GetGuiResources(p.Handle, 0), GetGuiResources(p.Handle, 1), p.HandleCount, p.PrivateMemorySize64 >> 20);
        }
        await Work(20); // things that are made once and kept
        var before = Now();
        await Work(40);
        var after = Now();
        File.AppendAllText(Path.Combine(Runner.Out, "piles.txt"), $"{before} -> {after}\n");
        Check(after.Gdi - before.Gdi < 15 && after.User - before.User < 15 && after.Handles - before.Handles < 60 && after.Memory - before.Memory < 12, $"after 40 more tabs and windows: {before} -> {after}");
    }

    /// <summary>Somebody who presses everything in any order. The steps are the same in every run, so a fault can be found again.</summary>
    static async Task Hundreds_of_random_steps_do_no_harm(Tester t)
    {
        await t.Start(s => s["live_tab_limit"] = 4.0);
        await t.Open("http://docs03.test/");
        var dice = new Random(int.TryParse(Environment.GetEnvironmentVariable("BEBROW_SEED"), out var seed) ? seed : 5);
        var began = Environment.TickCount64;
        var steps = 0;
        string[] keys = ["Ctrl+T", "Ctrl+W", "Ctrl+Shift+T", "Ctrl+Tab", "Ctrl+Shift+Tab", "Ctrl+1", "Ctrl+9", "Ctrl+L", "Esc", "Tab", "Tab", "Shift+Tab", "F6", "F5", "Ctrl+F", "a", "b", "Ctrl+A", "Down", "Up", "Alt+Left", "Alt+Right",
            "Ctrl+D", "Ctrl+J", "Ctrl+Shift+A", "Shift+Esc", "F9", "F11", "F11", "Ctrl+M", "Ctrl+0", "Ctrl+B", "Ctrl+H", "Ctrl+,", "Ctrl+Shift+S", "Ctrl+Shift+PageDown", "Ctrl+Shift+PageUp", "PageDown", "Home", "Space", "Left", "Right",
            "Ctrl+Shift+B", "Ctrl+Shift+B", "Ctrl+Shift+D", "Alt+F", "Alt+F", "Enter", "Del"];
        string[] kinds = ["docs", "news", "shop", "dash", "app"];
        var last = new Queue<string>();
        void Did(string what) { last.Enqueue(what); if (last.Count > 12) last.Dequeue(); }
        try
        {
            for (var i = 0; i < 400 && Environment.TickCount64 - began < 40_000; i++)
            {
                steps = i + 1;
                if (t.B.Windows.Count == 0 || t.B.Quitting) throw new Wrong("BeBrow closed");
                var w = t.B.Front ?? t.W;
                var tabs = w.Tabs;
                var some = tabs.Count > 0 ? tabs[dice.Next(tabs.Count)] : null;
                switch (dice.Next(24))
                {
                    case 0 or 1: Did("open"); if (tabs.Count < 15) w.NewTab($"http://{kinds[dice.Next(kinds.Length)]}{dice.Next(30):00}.test/", dice.Next(2) == 0); break;
                    case 2: Did("show"); if (some is not null) w.ShowTab(some); break;
                    case 3: Did("sleep"); if (some is not null) w.SleepOne(some); break;
                    case 4: Did("close"); if (some is not null && tabs.Count > 1) w.CloseTab(some); break;
                    case 5: Did("move"); if (some is not null) w.MoveTab(some, dice.Next(tabs.Count)); break;
                    case 6: Did("side or top"); t.B.Settings["tab_layout"] = dice.Next(2) == 0 ? "side" : "top"; break;
                    case 7: Did("look"); t.B.Settings["theme"] = dice.Next(2) == 0 ? "dark" : "light"; break;
                    case 8: Did("size"); unsafe { Win.SetWindowPos(w.Hwnd, 0, dice.Next(60), dice.Next(40), 420 + dice.Next(560), 320 + dice.Next(360), 0x14); } break;
                    case 9: Did("menu"); w.MainMenu(); await Wait(30); Menu.Open?.CloseAll(); break;
                    case 10: Did("another window"); if (t.B.Windows.Count < 3) t.B.NewWindow(dice.Next(3) == 0); else t.B.Windows.First(x => x != t.B.Windows[0]).AskCloseWindow(); break;
                    case 11: Did("a window of its own"); if (some is not null && tabs.Count > 2 && t.B.Windows.Count < 3) w.MoveOut(some); break;
                    case 12: Did("click"); t.Focus(); await MouseClick(w.Outside.Left + 20 + dice.Next(Math.Max(1, w.Outside.Width - 260)), w.Outside.Top + 12 + dice.Next(Math.Max(1, w.Outside.Height - 40))); Menu.Open?.CloseAll(); break;
                    default:
                        if (!t.B.Windows.Any(x => x.Hwnd == Win.GetForegroundWindow()) && dice.Next(4) == 0) { await Keys("Esc"); t.ToFront(); }
                        var k = keys[dice.Next(keys.Length)];
                        Did(k);
                        await Keys(k);
                        break;
                }
                await Wait(dice.Next(90));
                if (Bebrow.Program.Errors.Count > 0) throw new Wrong($"an error at step {i}");
            }
            await Wait(1500);
            await Keys("Esc", "Esc");
            while (t.B.Windows.Count > 1) { t.B.WindowClosing(t.B.Windows[^1]); await Wait(300); }
            if (t.W.Tabs.Count == 0) t.W.NewTab();
            t.W.Info.Hide();
            var tab = await t.Open("http://docs09.test/");
            Check(tab.Title.Length > 0 && t.W.Current == tab, "a page still opens");
            Check(steps > 100, $"only {steps} steps were made");
        }
        catch (Exception e) when (e is Wrong) { throw new Wrong($"{e.Message}; before it: {string.Join(", ", last)}"); }
    }

    static async Task Bookmarks_and_history_come_over_from_another_browser(Tester t)
    {
        await t.Start();
        var local = t.NewFolder("local");
        try
        {
            BringOver.Elsewhere = (local, t.NewFolder("roaming"));
            t.W.OpenInternal("bookmarks");
            await Loaded(t.W.Current!);
            BringOver.Ask(t.W);
            await Until(() => Dialog.Front is not null, "the dialog", 5);
            Check(Dialog.Front!.Root.All.Any(e => e.Name == "No other browser found"));
            Press(Dialog.Front!.Root, "Close");

            var folder = Path.Combine(local, "Google", "Chrome", "User Data", "Default");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "Bookmarks"), """{"roots":{"bookmark_bar":{"type":"folder","children":[{"type":"url","name":"Bread","url":"https://bread.test/"},{"type":"folder","name":"Work","children":[{"type":"url","name":"Desk","url":"https://desk.test/"}]}]}}}""");
            using (var db = new Sqlite(Path.Combine(folder, "History")))
            {
                db.Run("CREATE TABLE urls(url TEXT,title TEXT,visit_count INTEGER,last_visit_time INTEGER,hidden INTEGER)");
                db.Run("INSERT INTO urls VALUES('https://seen.test/','Seen',4,?,0)", (long)((Library.Now - 60 + 11644473600) * 1e6));
                BringOver.Ask(t.W);
                await Until(() => Dialog.Front is not null, "the dialog", 5);
                await Wait(400);
                t.Shot("bring-over", true);
                Press(Dialog.Front!.Root, "Bring over");
                await Until(() => t.W.Toast.Text.Contains("came over"), "the end", 15);
            }
            Same(t.W.Toast.Text, "2 bookmarks and 1 page of history came over from Google Chrome");
            Check(t.W.Marks.Visible && t.W.Marks.Kids.Count(k => k.Name is "Bread" or "Work") == 2, "they are in the bar");
            Same(string.Join(' ', t.B.Library.Bookmarks().Select(b => b.Folder + ":" + b.Title)), ":Bread Work:Desk");
            Check(t.B.Library.History().Any(h => h.Url == "https://seen.test/"));
            await Until(async () => (await Str(t.W.Current!, "document.body.innerText")).Contains("Desk"), "the list on the open page", 5);
            await Wait(200);
            t.Shot("bookmarks-page");
            Check(Directory.GetFiles(t.B.Folder, "import*").Length == 0, "a copy stayed");
        }
        finally { BringOver.Elsewhere = null; }
    }

    /// <summary>A page with a round picture of its own in this colour.</summary>
    static Task Pictured(string path, string title, string color) =>
        Page(path, $"<title>{title}</title><link rel=icon href=\"data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 16 16'%3E%3Ccircle cx='8' cy='8' r='8' fill='{color}'/%3E%3C/svg%3E\"><h1>{title}</h1>");

    static async Task Bookmarks_in_a_bar(Tester t)
    {
        await Pictured("/red", "Red bread", "red");
        await t.Start();
        var tab = await t.Open("http://a.test/red");
        t.ToFront();
        await Wait(300);
        await Keys("Ctrl+Shift+B");
        await Until(() => t.W.Marks.Visible, "the bar", 5);
        await Wait(200);
        t.Shot("bar-empty");
        string Row() => string.Join('|', t.W.Marks.Kids.Where(k => k.Visible && k.Role == Role.Button && k is not IconButton and not TextButton).Select(k => k.Name));
        Element Of(string name) => t.W.Marks.Kids.First(k => k.Name == name);
        await Keys("Ctrl+D");
        await Until(() => Row() == "Red bread", "the first one", 5);
        var lib = t.B.Library;
        lib.AddBookmark("http://docs03.test/", "Third", "Work");
        lib.AddBookmark("http://docs09.test/", "Ninth", "Work / Deep");
        lib.AddBookmark("http://docs15.test/", "Fifteenth with a name that is much too long for one button");
        lib.AddBookmark("http://b.test/", "Last");
        t.B.MarksChanged();
        Same(Row(), "Red bread|Work|Fifteenth with a name that is much too long for one button|Last");
        await Wait(300);
        t.Shot("bar");

        // A page opens in this tab, with the middle button behind it, and a folder opens as a menu.
        await t.MouseClick(Of("Last"));
        await Until(() => t.W.Current!.Url == "http://b.test/", "the page", 8);
        await t.MouseClick(Of("Work"));
        await Until(() => Menu.Open is not null, "the menu", 5);
        await Wait(250);
        t.Shot("bar-folder", true);
        Check(Menu.Open!.Root.All.Any(e => e.Name == "Third") && Menu.Open.Root.All.Any(e => e.Name == "Deep"));
        Menu.Open.Root.All.First(e => e.Name == "Third").Click();
        await Until(() => t.W.Current!.Url == "http://docs03.test/", "the page in the folder", 8);

        // Moving with the mouse: the last one to the front, then the first one into the folder.
        async Task Drag(Element from, int x)
        {
            var a = t.W.ToScreen(from.Box);
            await MouseTo(a.Left + a.Width / 2, a.Top + a.Height / 2);
            MouseDown();
            await Wait(60);
            await MouseTo(a.Left + a.Width / 2 + 12 * Math.Sign(x - a.Left), a.Top + a.Height / 2 + 2);
            await MouseTo(x, a.Top + a.Height / 2);
            await Wait(80);
            t.Shot("bar-drag");
            MouseUp();
            await Wait(250);
        }
        await Drag(Of("Last"), t.W.ToScreen(Of("Red bread").Box).Left + 3);
        Same(Row(), "Last|Red bread|Work|Fifteenth with a name that is much too long for one button");
        var work = t.W.ToScreen(Of("Work").Box);
        await Drag(Of("Red bread"), work.Left + work.Width / 2);
        Same(Row(), "Last|Work|Fifteenth with a name that is much too long for one button");
        Same(lib.Bookmark("http://a.test/red")!.Value.Folder, "Work");
        t.W.Toast.Press();
        Same(lib.Bookmark("http://a.test/red")!.Value.Folder, "");
        Same(t.W.Current!.Url, "http://docs03.test/", "dragging opens nothing");

        // With the keyboard: move, remove, undo.
        t.W.Focus(Of("Last"));
        await Keys("Ctrl+Shift+Right");
        await Until(() => Row().StartsWith("Red bread|Last|", StringComparison.Ordinal) || Row().StartsWith("Red bread|Work|Last|", StringComparison.Ordinal) || Row().StartsWith("Work|Last|", StringComparison.Ordinal), $"it to move: {Row()}", 3);
        var before = Row();
        t.W.Focus(Of("Last"));
        await Keys("Del");
        await Until(() => !Row().Contains("Last"), "it to go", 3);
        t.W.Toast.Press();
        Same(Row(), before, "undo brings it back to its place");

        // Name and folder.
        EditBookmark.Ask(t.W, "http://b.test/");
        await Until(() => Dialog.Front is not null, "the dialog", 5);
        var fields = Dialog.Front!.Root.All.OfType<TextBox>().ToList();
        (fields[0].Text, fields[1].Text) = ("Butter", "Work / Deep");
        await Wait(300);
        t.Shot("edit-bookmark", true);
        Press(Dialog.Front.Root, "Save");
        await Until(() => !Row().Contains("Last"), "it to move", 3);
        Same(lib.Bookmark("http://b.test/")!.Value with { When = 0 }, new Entry("http://b.test/", "Butter", 0, 1, "Work / Deep"));

        // More than fit.
        for (var i = 0; i < 120; i++) lib.AddBookmark($"http://c.test/{i}", $"Number {i}");
        t.B.MarksChanged();
        await Wait(200);
        t.Shot("bar-full");
        Check(!Row().Contains("Number 119"));
        await t.MouseClick(t.W.Marks.Kids.First(k => k.Name == "More bookmarks"));
        await Until(() => Menu.Open is not null, "the rest", 5);
        await Wait(250);
        t.Shot("bar-more", true);
        Check(Menu.Open!.Root.All.Any(e => e.Name == "Number 119"));
        await Keys("Esc");
        t.B.Settings["tab_layout"] = "side";
        t.B.Settings["theme"] = "dark";
        await Wait(500);
        t.Shot("bar-side-dark");
        await Keys("Ctrl+Shift+B");
        await Until(() => !t.W.Marks.Visible, "the bar to go", 5);
        Check(tab.Window == t.W);
    }

    static async Task Video_in_a_small_window(Tester t)
    {
        await Page("/video", """
            <title>video</title><h1>Two videos</h1><video id=small width=120 muted playsinline></video><br><video id=big width=480 muted playsinline></video>
            <script>for (const v of document.querySelectorAll("video")) { const c = document.createElement("canvas"), g = c.getContext("2d"); let n = 0;
              c.width = 320; c.height = 180; setInterval(() => { g.fillStyle = `hsl(${n++ % 360} 70% 45%)`; g.fillRect(0, 0, 320, 180); g.fillStyle = "#fff"; g.font = "40px sans-serif"; g.fillText(v.id + " " + n, 20, 100); }, 50);
              v.srcObject = c.captureStream(20); v.play(); }</script>
            """);
        await t.Start();
        var tab = await t.Open("http://a.test/video");
        await Until(() => Is(tab, "document.querySelector('#big').videoWidth > 0"), "the video", 10);
        t.W.SmallVideo();
        await Until(() => tab.Small, "the small window", 8);
        Same(await Str(tab, "document.pictureInPictureElement.id"), "big");
        await Wait(800);
        t.Shot("small-video", true);
        // Without sound and out of sight, and still somebody watches it.
        t.W.NewTab();
        tab.LastActive -= 3600;
        t.B.Settings["freeze_minutes"] = 0.1;
        await t.Apply();
        await Wait(1500);
        Check(tab.Awake && tab.Level == Level.Live && tab.Keep.HasFlag(Why.Small), $"{tab.Level} {tab.Keep}");
        t.B.Settings["freeze_minutes"] = 500.0;
        t.W.ShowTab(tab);
        t.W.SmallVideo();
        await Until(() => Is(tab, "document.pictureInPictureElement === null"), "it to go back", 5);
        var none = await t.Open("http://docs03.test/");
        t.W.SmallVideo();
        await Until(() => t.W.Toast.Text == "No video was found on this page", "a word", 5);
        Check(!none.Small);
    }

    static async Task Closed_tabs_are_in_a_list(Tester t)
    {
        await t.Start();
        var a = await t.Open("http://docs03.test/");
        await t.Open("http://docs09.test/");
        var c = await t.Open("http://docs15.test/");
        var title = a.Title;
        t.W.CloseTab(a);
        t.W.CloseTab(c);
        t.ToFront();
        await Keys("Alt+F");
        await Until(() => Menu.Open is not null, "the menu", 5);
        await t.MouseClick(Menu.Open!.Root.All.First(e => e.Name == "Recently closed"));
        await Until(() => Menu.Open?.Below is not null, "the menu beside it", 3);
        await Wait(400);
        t.Shot("recently-closed", true);
        var below = Menu.Open?.Below ?? throw new Wrong("the menu beside it did not stay open");
        Check(below.Root.All.Any(e => e.Name == title));
        await t.MouseClick(below.Root.All.First(e => e.Name == title));
        await Until(() => t.W.Current!.Url == "http://docs03.test/" && t.W.Tabs[0] == t.W.Current, "the first tab, where it was", 8);
        Same(t.W.Closed.Count, 1);
    }

    static async Task Page_opens_in_another_browser(Tester t)
    {
        await t.Start();
        // The machine has Chrome and Edge.
        var found = Registration.Others();
        Check(found.Any(b => b.Name.Contains("Chrome")) && found.Any(b => b.Name.Contains("Edge")) && !found.Any(b => b.Name.Contains("BeBrow")), string.Join(", ", found.Select(b => b.Name)));
        // What a browser would be given: a script stands in for one and writes it down.
        var note = Path.Combine(t.NewFolder("other"), "given.txt");
        var stand = Path.Combine(Path.GetDirectoryName(note)!, "stand in.cmd");
        File.WriteAllText(stand, $"@echo off\r\n>\"{note}\" echo [%~1] [%~2]\r\n");
        Check(Registration.OpenIn(stand, "http://a.test/one two"));
        await Until(() => File.Exists(note) && File.ReadAllText(note).Length > 0, "the address to arrive", 8);
        Same(File.ReadAllText(note).Trim(), "[http://a.test/one%20two] []");
        foreach (var bad in (string[])["file:///c:/windows/system32/calc.exe", "javascript:alert(1)", "--version", "bebrow://settings"]) Check(!Registration.OpenIn(stand, bad), bad);
    }

    static async Task Menus_inside_the_menu_open_with_mouse_and_keyboard(Tester t)
    {
        await t.Start();
        await t.Open("http://docs03.test/");
        t.ToFront();
        await Keys("Alt+F");
        await Until(() => Menu.Open is not null, "the menu", 5);
        await Wait(200);
        t.Shot("main-menu", true);
        var top = Menu.Open!;
        var rows = top.Root.All.Where(e => e is { Role: Role.MenuItem, Enabled: true, Expanded: not null }).ToList();
        Check(rows.Count >= 4, $"{rows.Count} menus inside");
        foreach (var row in rows)
        {
            var at = top.ToScreen(row.Box);
            await MouseTo(at.Left + 60, at.Top + at.Height / 2);
            await Until(() => top.Below is { Hwnd: not 0 } && row.Expanded == true, $"“{row.Name}” to open", 3);
            await Wait(250);
            Check(Menu.Open == top && top.Below is { Hwnd: not 0 }, $"“{row.Name}” stays open");
            if (row.Name is "Show" or "This page") t.Shot("menu-" + row.Name.Split(' ')[0].ToLowerInvariant(), true);
        }
        await Keys("Esc", "Esc");
        await Until(() => Menu.Open is null, "the menu to close", 3);

        // The same by keyboard: S finds Search, Sleep, Show and Settings, Right opens, Left goes back, Escape closes.
        await Keys("Alt+F");
        await Until(() => Menu.Open is not null, "the menu again", 5);
        await Wait(150);
        for (var i = 0; i < 30 && Menu.Open?.FocusElement?.Name != "Show"; i++) await Keys("Down");
        await Keys("Right");
        await Until(() => Menu.Open?.Below?.FocusElement is not null, "the menu inside, with the keyboard in it", 3);
        await Keys("Left");
        await Until(() => Menu.Open is { Below: null, FocusElement.Name: "Show" }, "the way back", 3);
        await Keys("Right", "Enter");
        await Until(() => Menu.Open is null && t.W.Marks.Visible, "the bookmarks bar", 3);
    }

    static async Task Pictures_of_sites_are_there_after_a_restart(Tester t)
    {
        await Pictured("/red", "Red bread", "red");
        await t.Start(s => s["startup"] = "restore");
        var a = await t.Open("http://a.test/red");
        await Until(() => a.Icon is not null && t.B.Library.Icon("a.test").Length > 0, "the picture", 10);
        await t.Open("http://docs03.test/");
        var folder = t.B.Folder;
        await t.Stop();
        await t.StartIn(folder, null);
        await Until(() => t.W.IsSettled && t.W.Tabs.Count >= 2, "the tabs", 10);
        var back = t.W.Tabs.First(x => x.Url == "http://a.test/red");
        Check(!back.Awake && back.Icon is not null, "a sleeping tab has its picture");
        t.W.NewTab();
        await Wait(500);
        t.Shot("site-pictures");
        t.W.OpenInternal("history");
        await Loaded(t.W.Current!);
        await Until(async () => await Num(t.W.Current!, "document.querySelectorAll('.item img').length") >= 1, "the picture in the history", 5);
        t.Shot("history");
        var hidden = t.B.NewWindow(true, ["http://b.test/"]);
        await Wait(1500);
        Same(t.B.Library.Icon("b.test"), "", "a private window leaves no picture");
        hidden.AskCloseWindow();
        t.B.ClearData(true, false, false, false, 0, _ => { });
        Same(t.B.Library.Icon("a.test"), "", "it goes with the history");
        Check(back.Icon is null);
    }

    static async Task Many_tabs_can_be_put_in_order(Tester t)
    {
        await t.Start();
        foreach (var u in (string[])["http://docs03.test/", "http://a.shop.test/x", "http://docs09.test/", "http://b.shop.test/y", "http://docs03.test/#part", "http://docs09.test/", "http://docs03.test/"]) t.W.NewTab(u, true);
        t.W.CloseTab(t.W.Tabs[0]);
        string Now() => string.Join(' ', t.W.Tabs.Select(x => x.Url.Replace("http://", "").Replace(".test/", "")));
        await Until(() => t.W.Tabs.Count == 7, "the tabs", 5);
        t.W.Pin(t.W.Tabs[3]);
        Same(Now(), "b.shopy docs03 a.shopx docs09 docs03#part docs09 docs03");
        t.W.SameSitesTogether();
        Same(Now(), "b.shopy docs03 docs03#part docs03 a.shopx docs09 docs09");
        t.W.Toast.Press();
        Same(Now(), "b.shopy docs03 a.shopx docs09 docs03#part docs09 docs03");
        t.W.ShowTab(t.W.Tabs[^1]);
        await Loaded(t.W.Current!);
        t.W.CloseDoubles();
        await Until(() => t.W.Toast.Text == "3 tabs closed", "word of it", 5);
        Same(Now(), "b.shopy a.shopx docs09 docs03");
        t.W.Toast.Press();
        Same(t.W.Tabs.Count, 7);
        Same(t.W.Current!.Url, "http://docs03.test/");
        t.B.Library.AddBookmark("http://docs09.test/", "Mine", "Work");
        t.W.BookmarkAll();
        var folder = $"Tabs of {DateTime.Now:d MMMM}";
        Same(t.B.Library.Bookmarks().Count(b => b.Folder == folder), 4, "docs03 twice, once with a part, and the two shops");
        Same(t.B.Library.Bookmark("http://docs09.test/")!.Value.Folder, "Work", "this one stays where it was");
        t.W.Toast.Press();
        Same(string.Join(' ', t.B.Library.Folders()), "Work");
    }

    static async Task Whole_page_as_a_picture(Tester t)
    {
        await Page("/long", "<title>long</title><style>body{margin:0}div{height:1500px}</style><div style='background:#f00'></div><div style='background:#0f0'></div><div style='background:#00f'></div>");
        await t.Start();
        var tab = await t.Open("http://a.test/long");
        var to = Path.Combine(t.NewFolder("pictures"), "long.png");
        t.W.SavePicture(tab, to);
        await Until(() => t.W.Toast.Text.StartsWith("Saved long.png", StringComparison.Ordinal), "the picture", 10);
        var b = File.ReadAllBytes(to);
        Check(b.Length > 100 && b[1] == 'P', "a picture");
        var high = b[20] << 24 | b[21] << 16 | b[22] << 8 | b[23];
        Same((int)Math.Round(high / (t.W.Dpi / 96.0)), 4500);
    }

    static async Task Print_to_pdf(Tester t)
    {
        await t.Start();
        var tab = await t.Open("http://docs03.test/");
        var to = Path.Combine(t.NewFolder("files"), "page.pdf");
        bool? ok = null;
        tab.Page!.SavePdf(to, x => ok = x);
        await Until(() => ok is not null, "the PDF");
        Check(ok == true && File.ReadAllBytes(to).AsSpan(0, 5).SequenceEqual("%PDF-"u8));
    }

    static async Task Address_field_suggests_and_opens(Tester t)
    {
        await t.Start();
        await t.Open("http://docs03.test/");
        await t.Open("http://docs09.test/");
        t.ToFront();
        await Wait(200);
        await Keys("Ctrl+L");
        await Until(() => t.W.Address.Box.HasFocus, "the address field", 5);
        foreach (var c in "docs03") await Keys(c.ToString());
        await Until(() => t.W.Address.List is { } l && l.Rows.Any(r => r.Target.Contains("docs03.test")), "a suggestion", 5);
        await Wait(150);
        t.Shot("suggestions");
        await Keys("Enter");
        await Until(() => t.W.Current!.Host == "docs03.test" && !t.W.Current.Loading, "the page", 8);
        await Until(() => Is(t.W.Current!, "document.hasFocus()"), "the page to have the keyboard", 3);
        // The same from a new tab, whose page has to be made first.
        await Keys("Ctrl+T");
        await Until(() => t.W.Current!.Blank && t.W.Address.Box.HasFocus, "a new tab", 5);
        foreach (var c in "docs09") await Keys(c.ToString());
        await Keys("Enter");
        await Until(() => t.W.Current!.Host == "docs09.test" && !t.W.Current.Loading, "the second page", 8);
        await Until(() => Is(t.W.Current!, "document.hasFocus()"), "the second page to have the keyboard", 3);
        Check(!t.W.Address.Box.HasFocus && t.W.Address.Box.Text == "docs09.test", t.W.Address.Box.Text);
        // A page that should not come up again: Shift+Delete on its line.
        foreach (var old in t.W.Tabs.Where(x => x.Host == "docs03.test").ToArray()) t.W.CloseTab(old); // or the list offers the tab instead
        await Keys("Ctrl+L");
        foreach (var c in "ocs03") await Keys(c.ToString());
        await Until(() => t.W.Address.List is { } l && l.Rows.Any(r => r is { Icon: "history" } && r.Target.Contains("docs03.test")), "the page in the list", 5);
        for (var i = 0; i < 9 && t.W.Address.List!.Chosen is not { Icon: "history" }; i++) await Keys("Down");
        await Keys("Shift+Del");
        await Until(() => t.B.Library.History("docs03", 10).Count == 0, "it to be forgotten", 3);
        await Keys("Esc", "Esc", "Ctrl+U");
        await Until(() => t.W.Current!.Url == "view-source:http://docs09.test/" && !t.W.Current.Loading, "the source", 8);
    }
}
