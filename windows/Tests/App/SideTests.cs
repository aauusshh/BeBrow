using Bebrow.Connecting;
using Bebrow.Kit;
using static Bebrow.Tests.Tester;

namespace Bebrow.Tests;

/// <summary>The sidebar: what is in it, the pages in its panel, and what must not get at them.</summary>
static class SideTests
{
    public static void All()
    {
        Runner.Add(Sidebar_sites_come_go_and_stay);
        Runner.Add(Sidebar_page_is_blocked_measured_and_sleeps);
        Runner.Add(Sidebar_lists_bookmarks_and_history);
        Runner.Add(Sidebar_keys_find_and_full_screen);
        Runner.Add(Sidebar_asks_and_keeps_typed_text);
        Runner.Add(Sidebar_is_out_of_reach_for_apps);
        Runner.Add(Sidebar_in_a_private_window);
        Runner.Add(Sidebar_pictures);
    }

    const string Chat = "http://chat.test/side", Music = "http://music.test/side2";

    static async Task Pages(Tester t)
    {
        await Site.Page("/side", "<title>Chat</title><h1>Messages</h1><p>needle one, needle two</p><input id=i><button id=f onclick='document.body.requestFullscreen()'>Full</button><script src='http://pagead2.googlesyndication.com/pagead/js/adsbygoogle.js'></script>");
        await Site.Page("/side2", "<title>Music</title><h1>Songs</h1>");
        await Site.Page("/main", "<title>Article</title><h1>Article</h1><p>A long text.</p>");
        await t.Start("http://news.test/main");
        await Loaded(t.W.Current!);
    }
    static TestSite Site => Tester.Site;

    static async Task<Tab> Show(Tester t, string url)
    {
        var s = t.W.Sidebar;
        if (s.Items.All(i => i.Key != url)) s.Add(url);
        s.Show(s.Items.First(i => i.Key == url));
        await Loaded(s.Shown!);
        await Until(() => s.Shown!.Page is { Visible: true }, "the page to be seen");
        return s.Shown!;
    }

    static async Task Sidebar_sites_come_go_and_stay(Tester t)
    {
        await Pages(t);
        var s = t.W.Sidebar;
        Check(s.Strip.Visible && s.Items.Count == 3 && s.Open is null && !s.Tabs.Any(), "a new sidebar has the three lists and no page");
        var before = t.W.Area;
        Check(before.Right == s.Strip.Box.Left && s.Strip.Box.Right == t.W.Client.Right, "the strip is at the right edge");
        t.W.Sidebar.AddItems()[0].Run!();
        Same(s.Items[^1].Url, "http://news.test/main");
        s.Remove(s.Items[^1]);
        await Until(() => s.Items.Count == 3, "the site to go");
        t.W.Toast.Press();
        Same(s.Items.Count, 4, "Undo brings it back");

        var chat = await Show(t, Chat);
        Check(t.W.Tabs.Count == 1 && t.W.Area.Width < before.Width && s.PageBox.Left >= t.W.Area.Right, "the panel is beside the page and is no tab");
        t.B.Settings["sidebar_side"] = "left";
        Check(s.Strip.Box.Left == 0 && s.PageBox.Right <= t.W.Area.Left && t.W.Area.Right == t.W.Client.Right, "on the left");
        t.B.Settings["sidebar_side"] = "right";
        s.Move(s.For(chat)!, 0);
        Same(s.Strip.Icons.First().Item.Url, Chat, "moved to the front");
        s.Hide();
        Check(t.W.Area.Equals(before) && !chat.Visible && chat.Awake, "closed, and the page goes on for now");
        s.ToTab(s.For(chat)!);
        Check(t.W.Tabs.Contains(chat) && t.W.Current == chat && !chat.InSide && !s.Tabs.Any(), "the same page is a tab now");
        t.B.Settings["sidebar"] = "never";
        Check(!s.Strip.Visible, "hidden");

        await t.Stop();
        await t.StartIn(t.Folder, null);
        Check(t.W.Sidebar.Items[0].Url == Chat && t.W.Sidebar.Items.Count == 5 && !t.W.Sidebar.Strip.Visible && t.W.Sidebar.Open is null, "everything is as it was after a restart");
    }

    static async Task Sidebar_page_is_blocked_measured_and_sleeps(Tester t)
    {
        await Pages(t);
        var chat = await Show(t, Chat);
        await Until(() => chat.Blocked > 0, "the advertisement to be blocked");
        t.B.Manager.Measure();
        await Until(() => chat.Cost.Memory > 0, "its cost");
        t.W.ToggleCosts();
        Check(t.W.Panel!.Root.All.Any(e => e.Name.StartsWith("Chat (sidebar), ", StringComparison.Ordinal)), "it stands in the list of costs");
        t.W.CloseFlyout();
        t.W.Sidebar.Hide();
        await t.Sleep(chat);
        Check(chat.Page is null, "its memory is given back");
        await Show(t, Chat);
        Check(chat.Awake, "and it comes back");
        await Site.Page("/closes", "<title>Closes</title><script>setTimeout(()=>window.close(),300)</script>");
        chat.Page!.Lost?.Invoke();
        await Until(() => chat.Page is null || chat.Loading, "the engine to go", 20);
        await Until(() => t.B.Engine.Ready && chat.Page is { Visible: true } && !chat.Loading, "the panel to come back with a new engine", 40);
    }

    static async Task Sidebar_lists_bookmarks_and_history(Tester t)
    {
        await Pages(t);
        var (s, lib) = (t.W.Sidebar, t.B.Library);
        lib.AddBookmark("http://a.test/main", "Loose one");
        lib.AddBookmark("http://b.test/main", "In a folder", "Work / Deep");
        t.W.ReadLater("http://c.test/main", "For later");
        s.Show(s.Items[0]);
        var list = s.Panel.List;
        Check(list.Texts.SequenceEqual(["Loose one", "Work", MainWindow.LaterFolder]), string.Join("|", list.Texts));
        list.Find("Work")!.Click();
        list.Find("Deep")!.Click();
        Check(list.Texts.Contains("In a folder"), string.Join("|", list.Texts));
        list.Search.Text = "loose";
        list.Fill();
        Same(string.Join("|", list.Texts), "Loose one");
        list.Find("Loose one")!.Click();
        await Until(() => t.W.Current!.Url == "http://a.test/main", "the bookmark to open");
        await Loaded(t.W.Current!);
        s.Show(s.Items[1]);
        list.Find("For later")!.Click();
        Check(!list.Texts.Any(), "what is opened leaves the list");
        await Until(() => t.W.Current!.Url == "http://c.test/main", "the page to open");
        s.Show(s.Items[2]);
        await Until(() => list.Texts.Contains("Article") && list.Texts.First() == "Today", "the history");
        Check(!s.Tabs.Any(), "no page was made for the lists");
        t.Shot("sidebar-history");
    }

    static async Task Sidebar_keys_find_and_full_screen(Tester t)
    {
        await Pages(t);
        var s = t.W.Sidebar;
        var chat = await Show(t, Chat);
        t.ToFront();
        s.TakeFocus();
        await Until(() => s.HasKeys, "the keyboard to be in the panel");
        await Keys("Ctrl+F");
        await Until(() => t.W.Sought == chat, "to look in the panel");
        t.W.FindText("needle", false, true);
        await Wait(300);
        t.W.CloseFind();
        await Until(() => s.HasKeys, "the keyboard to go back");
        await Keys("Ctrl+Plus");
        await Until(() => chat.Page!.Zoom > 1.05, "the panel to be larger");
        Check(Math.Abs(t.W.Current!.Page!.Zoom - 1) < 0.01, "and not the page beside it");
        await Click(chat, "f");
        await Until(() => s.Full && t.W.IsFull && s.PageBox.Width == t.W.Client.Width, "the page to fill the screen");
        Check(!t.W.Current!.Page!.Visible, "the page beside it is covered");
        t.W.LeaveFull();
        await Until(() => !s.Full && !t.W.IsFull && t.W.Current!.Page!.Visible && chat.Page!.Visible, "both again");
        s.TakeFocus();
        await Until(() => s.HasKeys, "the keyboard to be in the panel again");
        await Keys("Ctrl+Shift+K");
        await Until(() => s.Open is null, "the panel to close by key");
        t.Focus();
        await Keys("Ctrl+Shift+K");
        await Until(() => s.Shown == chat, "and to open again");
        await Until(() => s.HasKeys, "the keyboard in it");
        await Keys("Ctrl+W");
        await Until(() => s.Open is null && t.W.Tabs.Count == 1, "Ctrl+W to close the panel and no tab");
    }

    static async Task Sidebar_asks_and_keeps_typed_text(Tester t)
    {
        await Pages(t);
        var s = t.W.Sidebar;
        var chat = await Show(t, Chat);
        chat.Page!.Run("Notification.requestPermission()", _ => { });
        await Until(() => s.Panel.Ask.Visible, "the question in the panel");
        Check(!t.W.Info.Visible && s.Panel.Ask.Name.Contains("chat.test"), s.Panel.Ask.Name);
        Press(s.Panel.Ask, "Block");
        Check(!s.Panel.Ask.Visible);
        await t.Type(chat, "i", "not sent");
        t.W.AskCloseWindow();
        await Until(() => Dialog.Front is { Hwnd: not 0 }, "the question about the text");
        Press(Dialog.Front!.Root, "Keep open");
        await Until(() => t.W.Hwnd != 0 && !t.Quit, "the window to stay");
        s.Remove(s.For(chat)!);
        await Until(() => t.W.Tabs.Contains(chat), "the page to go on in a tab");
        Check(await Str(chat, "i.value") == "not sent", "with the text");
    }

    static async Task Sidebar_is_out_of_reach_for_apps(Tester t)
    {
        await Pages(t);
        var chat = await Show(t, Chat);
        chat.Page!.Focus();
        await Wait(200);
        var guest = new Guest(t.B.Connections, new Caller("Test app", "", "", "", false), "Test app");
        Same(guest.Others, 1, "only the ordinary tab is counted");
        Check(guest.Tabs.Count == 0 && guest.Theirs is GuestTab { Tab: var theirs } && theirs == t.W.Current && theirs != chat, "what the person hands over is the tab, never the panel");
        var mine = (GuestTab)guest.New();
        Check(mine.Tab.Window != t.W && !mine.Tab.Window.Sidebar.Can && !mine.Tab.Window.Sidebar.Strip.Visible, "the app's window has no sidebar");
        mine.Tab.Window.Sidebar.Show(t.W.Sidebar.Items[^1]);
        Check(mine.Tab.Window.Sidebar.Open is null && !mine.Tab.Window.Sidebar.Tabs.Any() && guest.Tabs.Count == 1);
        guest.Leave();
        Check(mine.Tab.Window.Sidebar.Can, "once the app has left, the window is the person's");
    }

    static async Task Sidebar_in_a_private_window(Tester t)
    {
        await Pages(t);
        var usual = await Show(t, Chat);
        await Js(usual, "document.cookie='who=me';localStorage.x='1'");
        var w = t.B.NewWindow(true);
        var s = w.Sidebar;
        s.Show(s.Items.First(i => i.Key == Chat));
        await Loaded(s.Shown!);
        Check(s.Shown!.Private && s.Shown != usual, "a private page of its own");
        Check(await Str(s.Shown, "document.cookie+(localStorage.x||'')") == "", "that knows nothing of the other");
        Check(t.B.Library.History().All(e => e.Url != Chat || e.Visits <= 1), "and leaves no trace");
    }

    /// <summary>What it looks like, and what it takes: closed, open, and closed with its page asleep.</summary>
    static async Task Sidebar_pictures(Tester t)
    {
        await Pages(t);
        async Task<long> Total()
        {
            await Wait(2500);
            long total = 0;
            t.B.Manager.Measure(() => total = t.B.Manager.Snapshot.Total);
            await Until(() => total > 0, "the figures", 12);
            return total >> 20;
        }
        var none = await Total();
        t.W.Sidebar.Add(Music, "Music");
        var chat = await Show(t, Chat);
        var open = await Total();
        t.Shot("sidebar-site");
        t.B.Settings["theme"] = "dark";
        t.B.Settings["sidebar_side"] = "left";
        t.W.Sidebar.Show(t.W.Sidebar.Items[0]);
        await Wait(500);
        t.Shot("sidebar-left-dark");
        t.W.Sidebar.Hide();
        await t.Sleep(chat);
        var asleep = await Total();
        File.WriteAllText(Path.Combine(Runner.Out, "sidebar-memory.txt"), $"closed {none} MB, a small page open {open} MB, closed and asleep {asleep} MB\n");
    }
}
