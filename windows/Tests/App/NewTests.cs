using Bebrow.Kit;
using static Bebrow.Tests.Tester;

namespace Bebrow.Tests;

/// <summary>What came with 0.3: groups, two pages side by side, profiles, kept answers, and help with reading.</summary>
static class NewTests
{
    public static void All()
    {
        Runner.Add(Groups_come_back_after_a_restart);
        Runner.Add(Closed_group_hides_its_tabs);
        Runner.Add(Two_pages_side_by_side);
        Runner.Add(Kept_answers_are_not_asked_again);
        Runner.Add(Wishes_for_reading_reach_the_page);
        Runner.Add(Dark_pages_and_a_site_without);
        Runner.Add(Letters_on_links_open_them);
        Runner.Add(Only_with_encryption);
        Runner.Add(Hidden_things_stay_hidden);
        Runner.Add(A_site_with_a_window_of_its_own);
        Runner.Add(Every_command_can_be_found);
        Runner.Add(Interface_grows);
        Runner.Add(Hidden_music_saves_memory);
        Runner.Add(Minimised_window_draws_nothing);
        Runner.Add(Clean_names_for_profiles);
    }

    static Task Page(string path, string html) => Site.Page(path, html, "text/html; charset=utf-8");

    static async Task Groups_come_back_after_a_restart(Tester t)
    {
        await t.Start();
        var tabs = new List<Tab>();
        foreach (var n in (string[])["01", "02", "03", "04"]) tabs.Add(await t.Open($"http://docs{n}.test/"));
        var g = t.W.NewGroup([tabs[0], tabs[2]], "Soup");
        Check(t.W.Tabs.IndexOf(tabs[2]) == t.W.Tabs.IndexOf(tabs[0]) + 1, "the tabs of a group lie side by side");
        g.Colour = 3;
        t.W.Toggle(g);
        await t.Stop();
        await t.Start();
        Same(t.W.Tabs.Count(x => x.Group is not null), 2);
        var back = t.W.Tabs.First(x => x.Group is not null).Group!;
        Check(back is { Name: "Soup", Colour: 3, Closed: true }, $"{back.Name} {back.Colour} {back.Closed}");
        Same(string.Join(' ', t.W.Of(back).Select(x => x.Host)), "docs01.test docs03.test");
    }

    static async Task Closed_group_hides_its_tabs(Tester t)
    {
        await t.Start();
        var (a, b, c) = (await t.Open("http://docs01.test/"), await t.Open("http://docs02.test/"), await t.Open("http://docs03.test/"));
        var g = t.W.NewGroup([b, c]);
        t.W.ShowTab(c);
        t.W.Toggle(g);
        Same(t.W.Current, a, "the tab in front has to be one that shows");
        t.W.StepTab(1);
        Same(t.W.Current, a, "going to the next tab passes over a closed group");
        t.W.ShowTab(b);
        Check(!g.Closed, "a tab that is shown opens its group");
    }

    static async Task Two_pages_side_by_side(Tester t)
    {
        await t.Start();
        var (a, b) = (await t.Open("http://docs01.test/"), await t.Open("http://docs02.test/"));
        t.W.ShowBeside(a);
        await Wait(400);
        Check(a.Page!.Visible && b.Page!.Visible, "both pages show");
        var (x, y) = (await Num(a, "innerWidth"), await Num(b, "innerWidth"));
        Check(Math.Abs(x - y) < 20 && x > 200, $"{x} and {y}");
        await t.Stop();
        await t.Start();
        Check(t.W.Tabs.Count(z => z.Partner is not null) == 2, "the pair is there after a restart");
        t.W.EndSplit();
        Check(t.W.Tabs.All(z => z.Partner is null));
    }

    static async Task Kept_answers_are_not_asked_again(Tester t)
    {
        await Page("/keep", "<title>x</title><script>navigator.mediaDevices.getUserMedia({video:true}).then(()=>document.title='yes',()=>document.title='no')</script>");
        await t.Start();
        var tab = await t.Open(t.Local + "/keep");
        await t.Asked("camera");
        t.Answer("Always allow");
        await Until(() => tab.Title == "yes", "the camera", 8);
        await t.Stop();
        await t.Start();
        tab = await t.Open(t.Local + "/keep");
        await Until(() => tab.Title == "yes", "the camera without a question", 8);
        Same(t.Question, "");
        var origin = Address.Split(t.Local + "/").Origin;
        t.B.Settings.SetRight(origin, "camera", null);
        tab.Reload();
        await t.Asked("camera");
    }

    static async Task Wishes_for_reading_reach_the_page(Tester t)
    {
        await Page("/read", "<title>read</title><p id=p style='font-family:serif'>Some <a id=a href=/x style='text-decoration:none'>words</a></p>");
        await t.Start();
        var tab = await t.Open("http://a.test/read");
        Same(await Str(tab, "getComputedStyle(a).textDecorationLine"), "none");
        t.B.Settings["underline_links"] = true; // open pages change at once
        t.B.Settings["page_font"] = "Verdana";
        await Until(async () => await Str(tab, "getComputedStyle(a).textDecorationLine") == "underline", "the line under links", 5);
        Check((await Str(tab, "getComputedStyle(p).fontFamily")).Contains("Verdana"));
        tab = await t.Open("http://b.test/read");
        await Until(async () => await Str(tab, "getComputedStyle(a).textDecorationLine") == "underline", "the same in a new page", 5);
        t.B.Settings["page_zoom"] = 150.0;
        await Until(async () => Math.Abs(await Num(tab, "devicePixelRatio") / (t.W.Dpi / 96.0) - 1.5) < 0.05, "the usual zoom", 5);
        t.B.Settings["less_motion"] = true;
        await Until(() => Is(tab, "matchMedia('(prefers-reduced-motion: reduce)').matches"), "the wish for less movement", 5);
    }

    static async Task Dark_pages_and_a_site_without(Tester t)
    {
        await Page("/white", "<title>white</title><body style='background:#fff;color:#000'>text");
        await t.Start(s => s["dark_pages"] = true);
        var tab = await t.Open("http://a.test/white");
        Check(tab.Page!.Darkened);
        t.B.Settings.SetSite("a.test", "dark", false);
        await t.Open("http://a.test/white");
        tab.Reload();
        await Until(() => !tab.Page!.Darkened, "the page without it, as wished for this site", 5);
    }

    static async Task Letters_on_links_open_them(Tester t)
    {
        await Page("/links", "<title>links</title><a href='/target'>only link</a>");
        await Page("/target", "<title>target</title>there");
        await t.Start();
        var tab = await t.Open("http://a.test/links");
        t.Focus();
        t.W.ShowHints();
        await Wait(500);
        Check(await Is(tab, "document.documentElement.outerHTML.length>0"));
        await Cdp(tab, "Input.dispatchKeyEvent", """{"type":"keyDown","key":"a","text":"a","code":"KeyA","windowsVirtualKeyCode":65}""");
        if (tab.Title != "target") foreach (var c in "sdfghjkl") { await Wait(150); if (tab.Title == "target") break; await Cdp(tab, "Input.dispatchKeyEvent", $"{{\"type\":\"keyDown\",\"key\":\"{c}\",\"text\":\"{c}\"}}"); }
        await Until(() => tab.Title == "target", "the link to be followed", 5);
    }

    static async Task Only_with_encryption(Tester t)
    {
        await t.Start(s => s["https_only"] = true);
        var w = t.W;
        w.NewTab("http://open.example/");
        var tab = w.Current!;
        await Until(() => tab.Problem is { Kind: "open" }, "the notice", 20);
        w.TryHttp();
        await Until(() => tab.Problem is null && tab.Page is not null && !tab.Loading && tab.Url.StartsWith("http://open.example", StringComparison.Ordinal), "the site after a yes", 10);
        var near = await t.Open(t.Local + "/");
        Check(near.Problem is null, "this computer needs no encryption");
    }

    static async Task Hidden_things_stay_hidden(Tester t)
    {
        await Page("/busy", "<title>busy</title><div id=box class=promo>buy</div><p>text</p>");
        await t.Start();
        var tab = await t.Open("http://a.test/busy");
        Check(await Num(tab, "box.offsetHeight") > 0);
        t.B.Settings["own_rules"] = "a.test##.promo";
        tab.Reload();
        await Loaded(tab);
        await Until(async () => await Num(tab, "box.offsetHeight") == 0, "the rule", 5);
    }

    static async Task A_site_with_a_window_of_its_own(Tester t)
    {
        await Page("/app", "<title>Player</title><a id=l href='http://b.test/other' target=_blank style='display:block;height:200px'>out</a>");
        await t.Start();
        await t.Open("http://docs01.test/");
        var a = t.B.OpenApp("http://a.test/app");
        await Loaded(a.Current!);
        Check(!a.Strip.Visible && !a.Kept);
        Same(t.B.OpenApp("http://a.test/app"), a, "one window for each");
        await Click(a.Current!, "l");
        await Until(() => t.B.Windows.First(w => w.Kept).Tabs.Any(x => x.Host == "b.test"), "the link in a window with tabs", 8);
        Same(a.Tabs.Count, 1);
        t.B.SaveSession();
        Check(!File.ReadAllText(Path.Combine(t.Folder, "session", "session.json")).Contains("a.test/app"), "it is not one of the tabs that come back");
    }

    static async Task Every_command_can_be_found(Tester t)
    {
        await t.Start();
        await t.Open("http://docs01.test/");
        var all = t.W.Commands();
        Check(all.Count > 45, all.Count.ToString());
        Same(all.Count, all.Select(i => i.Text).Distinct().Count(), "each once");
        t.W.FindCommand();
        await Until(() => t.W.Panel is CommandSearch, "the list", 3);
        t.W.Panel!.SavePicture(Path.Combine(Runner.Out, "commands.png"));
    }

    static async Task Interface_grows(Tester t)
    {
        await t.Start();
        await t.Open("http://docs01.test/");
        var before = t.W.Area.Top;
        t.B.Settings["interface_size"] = 200.0;
        await Until(() => t.W.Area.Top > before * 1.5, "larger bars", 5);
        t.B.Settings["interface_size"] = 100.0;
        await Until(() => t.W.Area.Top == before, "the size from before", 5);
    }

    static async Task Hidden_music_saves_memory(Tester t)
    {
        await Page("/tune", "<title>tune</title><script>let c=new AudioContext(),o=c.createOscillator();o.connect(c.destination);o.start();window.n=0;setInterval(()=>n++,1000)</script>");
        await t.Start(s => { s["sound_needs_click"] = false; s["freeze_minutes"] = s["discard_minutes"] = 0.1; });
        var tab = await t.Open("http://a.test/tune");
        await Until(() => tab.Audible, "sound", 10);
        await t.Open("http://docs01.test/");
        await Until(() => tab.Lean, "the wish for less memory", 40);
        Same(tab.Level, Level.Live, "music goes on");
        t.W.ShowTab(tab);
        Check(!tab.Lean, "in front it may use what it needs");
        Win.SendMessageW(t.W.Hwnd, 0x0006, 0, 0); // another program is in use now
        await Wait(3000);
        Check(!tab.Lean, "not at once");
        t.W._leftAt -= 60;
        await Until(() => tab.Lean, "the wish for less memory while another program is in use", 25);
        Win.SendMessageW(t.W.Hwnd, 0x0006, 1, 0);
        Check(!tab.Lean, "back again");
    }

    static async Task Minimised_window_draws_nothing(Tester t)
    {
        await t.Start();
        var tab = await t.Open("http://docs01.test/");
        Win.ShowWindow(t.W.Hwnd, 6);
        await Until(() => t.W.Minimised && !tab.Page!.Visible, "the page to stop drawing", 5);
        Win.ShowWindow(t.W.Hwnd, 9);
        await Until(() => tab.Page!.Visible, "the page to be back", 5);
        Same(await Str(tab, "document.visibilityState"), "visible");
    }

    static Task Clean_names_for_profiles(Tester t)
    {
        foreach (var (typed, want) in ((string, string)[])[("Work", "Work"), ("  Work ", "Work"), ("", ""), ("..", ""), ("con", "_con"), ("COM1.x", "_COM1.x")]) Same(Profiles.Clean(typed), want);
        Check(Profiles.Clean(@"..\..\up").IndexOfAny(['\\', '/']) < 0, Profiles.Clean(@"..\..\up"));
        Check(!Profiles.DataOf(Profiles.Clean(@"..\up")).Contains(@"..\"));
        return Task.CompletedTask;
    }
}
