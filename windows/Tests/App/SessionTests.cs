using System.Diagnostics;
using Bebrow.Kit;
using static Bebrow.Tests.Tester;

namespace Bebrow.Tests;

/// <summary>Tabs that come back, and more than one BeBrow.</summary>
static class SessionTests
{
    public static void All()
    {
        Runner.Add(Window_fits_the_screen_and_stays_where_it_was);
        Runner.Add(Tabs_come_back_without_loading);
        Runner.Add(Two_hundred_tabs_do_not_slow_the_start);
        Runner.Add(Tabs_survive_a_killed_program);
        Runner.Add(Address_from_another_program_cannot_bring_switches);
        Runner.Add(Newer_engine_is_offered);
        Runner.Add(Second_start_hands_over_and_a_polite_stop_is_clean);
        Runner.Add(Link_that_comes_while_closing_is_not_lost);
        Runner.Add(Closed_tab_can_be_reopened);
        Runner.Add(Settings_and_tabs_of_version_0_1_come_over_and_stay_there);
        Runner.Add(Engine_that_ends_is_started_again);
    }

    static async Task Window_fits_the_screen_and_stays_where_it_was(Tester t)
    {
        await t.Start();
        await t.Open("http://docs03.test/");
        var r = t.W.Outside;
        var work = Floating.WorkArea(r);
        Check(r.Width <= work.Width && r.Height <= work.Height);
        unsafe { Win.SetWindowPos(t.W.Hwnd, 0, work.Left + 90, work.Top + 60, 800, 500, 0x14); }
        await Wait(200);
        var before = t.W.Outside;
        await t.Stop();
        await t.StartIn(t.Folder, null);
        await Wait(300);
        Same(t.W.Outside.ToString(), before.ToString(), "the window moves a little with every start");
    }

    static async Task Tabs_come_back_without_loading(Tester t)
    {
        await t.Start();
        await t.Open("http://docs03.test/");
        var x = await t.Open("http://docs09.test/");
        x.Load("http://docs15.test/");
        await Until(() => x.Title.Contains("15"), "the second page");
        await Wait(300);
        await t.Open("http://docs21.test/");
        await t.Stop();
        await Site.Reset();
        await t.StartIn(t.Folder, null);
        var tabs = t.W.Tabs;
        Same(string.Join(' ', tabs.Select(y => y.Host)), "docs03.test docs15.test docs21.test");
        Check(t.W.Current == tabs[2]);
        await Loaded(tabs[2]);
        Check(tabs[0].Page is null && tabs[1].Page is null, "tabs in the back must not load");
        Check((await Site.Asked("docs03")).Count == 0 && (await Site.Asked("docs15")).Count == 0);
        t.W.ShowTab(tabs[1]);
        await Loaded(tabs[1]);
        Check(tabs[1].CanBack, "the tab's history came back too");
        tabs[1].Back();
        await Until(() => tabs[1].Host == "docs09.test" && !tabs[1].Loading, "the page before");
    }

    static async Task Two_hundred_tabs_do_not_slow_the_start(Tester t)
    {
        await t.Start();
        await t.Open("http://docs03.test/");
        await t.Stop();
        var path = Path.Combine(t.Folder, "session", "session.json");
        async Task<double> Show()
        {
            var clock = Stopwatch.StartNew();
            var b = t.B = new Browser(t.Folder) { Ended = () => { } };
            b.Start([], false);
            var ms = clock.Elapsed.TotalMilliseconds;
            await Until(() => b.Engine.Ready && t.W.Current is { Loading: false }, "the first page", 30);
            return ms;
        }
        var one = await Show();
        await t.Stop();
        var data = (JsonMap)Files.ReadJson(path)!;
        var tabs = data.List("windows").OfType<JsonMap>().First().List("tabs");
        var text = Json.Write(tabs[0]);
        for (var i = 0; i < 199; i++) tabs.Add(Json.Parse(text.Replace("docs03", $"docs{i % 30:00}")));
        Files.WriteJson(path, data);
        var many = await Show();
        Same(t.W.Tabs.Count, 200);
        Same(t.W.Tabs.Count(x => x.Page is not null), 1, "only the page in front is loaded");
        File.AppendAllText(Path.Combine(Runner.Out, "piles.txt"), $"window with 1 tab after {one:0} ms, with 200 tabs after {many:0} ms\n");
        Check(many < one + 250, $"with 200 tabs the window came after {many:0} ms, with one after {one:0}");
        t.Shot("two-hundred");
    }

    static string Exe => Path.Combine(AppContext.BaseDirectory, "Bebrow.exe");

    static Process Program(string folder, params string[] urls)
    {
        if (!File.Exists(Exe)) throw new Skipped("Bebrow.exe is not beside the tests");
        var s = new ProcessStartInfo(Exe) { UseShellExecute = false };
        s.ArgumentList.Add("--data-dir=" + folder);
        foreach (var u in urls) s.ArgumentList.Add(u);
        return Process.Start(s)!;
    }

    static List<string> Saved(string folder)
    {
        var m = Files.ReadJson(Path.Combine(folder, "session", "session.json")) as JsonMap;
        return m is null ? [] : [.. m.List("windows").OfType<JsonMap>().SelectMany(w => w.List("tabs")).OfType<JsonMap>().Select(x => x.Text("url"))];
    }

    static async Task Tabs_survive_a_killed_program(Tester t)
    {
        var folder = t.NewFolder("crash");
        // Even when set not to bring tabs back.
        File.WriteAllText(Path.Combine(folder, "settings.json"), "{\"startup\":\"new_tab\",\"auto_update_lists\":false,\"check_updates\":false,\"welcomed\":true}");
        string[] urls = ["http://docs03.test/", "http://docs09.test/", "http://docs15.test/"];
        using (var p = Program(folder, urls))
        {
            await Until(() => Saved(folder).Count == 3, "the session file", 25);
            await Wait(300);
            p.Kill();
            await p.WaitForExitAsync();
        }
        await Wait(1500); // the engine's processes notice and end
        await t.StartIn(folder, null);
        Same(string.Join(' ', t.W.Tabs.Select(x => x.Url)), string.Join(' ', urls));
        Check(t.Question.Contains("3 tabs are back"), t.Question);
    }

    static async Task Address_from_another_program_cannot_bring_switches(Tester t)
    {
        Same(Bebrow.Program.Rest("\"C:\\x y\\Bebrow.exe\" --open \"https://x.example/a?b\""), "https://x.example/a?b");
        var (folder, other) = (t.NewFolder("one"), Path.Combine(t.NewFolder("two"), "taken"));
        File.WriteAllText(Path.Combine(folder, "settings.json"), "{\"auto_update_lists\":false,\"check_updates\":false,\"welcomed\":true}");
        using var p = Process.Start(new ProcessStartInfo(Exe, $"--data-dir=\"{folder}\" --open \"http://docs03.test/\" --private \"--data-dir={other}\"") { UseShellExecute = false })!;
        await Until(() => Saved(folder).Count == 1, "a tab in the ordinary place", 25);
        Check(!Directory.Exists(other), "the switch after the address was obeyed");
        using (var q = Program(folder, "--quit-running")) await q.WaitForExitAsync(new CancellationTokenSource(10000).Token);
        await p.WaitForExitAsync(new CancellationTokenSource(10000).Token);
    }

    static async Task Newer_engine_is_offered(Tester t)
    {
        await t.Start();
        await t.Open("http://docs03.test/");
        t.B.Engine.NewVersion!(); // what the engine calls when Windows has installed a newer one
        await t.Asked("newer WebView2 Runtime");
        Check(t.B.EngineUpdated);
        t.Shot("newer-engine");
        t.Answer("Later");
        Check(!t.W.Info.Visible && t.W.Tabs.Count == 1);
    }

    static async Task Second_start_hands_over_and_a_polite_stop_is_clean(Tester t)
    {
        var folder = t.NewFolder("one");
        File.WriteAllText(Path.Combine(folder, "settings.json"), "{\"auto_update_lists\":false,\"check_updates\":false,\"welcomed\":true}");
        using var p = Program(folder, "http://docs03.test/");
        await Until(() => Saved(folder).Count == 1, "the first tab", 25);
        using (var q = Program(folder, "http://docs09.test/"))
        {
            await q.WaitForExitAsync(new CancellationTokenSource(10000).Token);
            Same(q.ExitCode, 0);
        }
        await Until(() => Saved(folder).Count == 2, "the second address to arrive", 10);
        using (var q = Program(folder, "--quit-running")) await q.WaitForExitAsync(new CancellationTokenSource(10000).Token);
        await p.WaitForExitAsync(new CancellationTokenSource(10000).Token);
        Same(p.ExitCode, 0);
        Check(!File.Exists(Path.Combine(folder, "session", "running")));
        Check(!File.Exists(Path.Combine(folder, "error.txt")), File.Exists(Path.Combine(folder, "error.txt")) ? File.ReadAllText(Path.Combine(folder, "error.txt")) : "");
    }

    static async Task Link_that_comes_while_closing_is_not_lost(Tester t)
    {
        await t.Start();
        await t.Open("http://docs03.test/");
        t.W.AskCloseWindow(); // asks the page about typed text first, and that takes a moment
        t.B.FromOutside(["http://docs09.test/"], false);
        await Until(() => t.B.Windows.Count == 1 && t.W.Tabs.Count == 2 && t.W.Current is { Loading: false, Host: "docs09.test" }, "the link", 10);
        await Wait(1000);
        Check(!t.B.Quitting, "BeBrow closed all the same");
        t.B.FromOutside(["http://docs15.test/"], false);
        t.W.AskCloseWindow();
        await Until(() => t.W.Tabs.Count == 3, "a link just before closing", 10);
        await Wait(1000);
        Check(!t.B.Quitting, "BeBrow closed all the same");
        t.W.AskCloseWindow();
        await Until(() => t.B.Quitting, "the end", 5);
    }

    static async Task Closed_tab_can_be_reopened(Tester t)
    {
        await t.Start();
        await t.Open("http://docs03.test/");
        var x = await t.Open("http://docs09.test/");
        t.W.CloseTab(x);
        Same(string.Join(' ', t.W.Tabs.Select(y => y.Host)), "docs03.test");
        t.W.Reopen();
        Same(string.Join(' ', t.W.Tabs.Select(y => y.Host)), "docs03.test docs09.test");
    }

    static async Task Settings_and_tabs_of_version_0_1_come_over_and_stay_there(Tester t)
    {
        var old = t.NewFolder("old");
        Directory.CreateDirectory(Path.Combine(old, "session"));
        File.WriteAllText(Path.Combine(old, "settings.json"), "{\"theme\":\"dark\",\"live_tab_limit\":7,\"sites\":{\"docs03.test\":{\"never_sleep\":true}}}");
        File.WriteAllText(Path.Combine(old, "session", "session.json"), "{\"version\":1,\"windows\":[{\"tabs\":[{\"url\":\"http://docs03.test/\",\"title\":\"One\"},{\"url\":\"http://docs09.test/\",\"title\":\"Two\"}],\"current\":1}]}");
        using (var lib = new Library(Path.Combine(old, "library.db")))
        {
            lib.AddBookmark("https://soup.example/", "Soup");
            lib.AddVisit("https://seen.example/");
        }
        var before = Snapshot(old);
        var folder = Path.Combine(t.NewFolder(), "Data");
        Check(OldVersion.Found(old, folder));
        var (marks, pages, tabs) = OldVersion.Import(old, folder);
        Same((marks, pages, tabs), (1, 1, 2));
        Same(Snapshot(old), before, "the old files must stay as they are");
        await t.StartIn(folder, null);
        Same(string.Join(' ', t.W.Tabs.Select(x => x.Host)), "docs03.test docs09.test");
        Same(t.B.Settings.Text("theme"), "dark");
        Same(t.B.Settings.Number("live_tab_limit"), 7);
        Check(t.B.Settings.Site("docs03.test", "never_sleep") is true);
        Check(t.B.Library.IsBookmarked("https://soup.example/"));
        static string Snapshot(string folder) => string.Join('\n', Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Order().Select(f => f + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f)))));
    }

    static async Task Engine_that_ends_is_started_again(Tester t)
    {
        await t.Start();
        var tab = await t.Open("http://docs03.test/");
        var pid = 0;
        var before = tab.Page;
        t.B.Engine.Processes(all => pid = all.First(p => p.Main).Pid);
        await Until(() => pid != 0, "the engine's processes", 5);
        Tester.Stop(pid);
        await Until(() => tab.Page != before, "the loss to be noticed", 8);
        await Loaded(tab);
        await Until(() => tab.Page is not null && !tab.Loading, "the page to come back", 15);
        Check(tab.Problem is null);
        Check(t.W.Toast.Text.Contains("started again"), t.W.Toast.Text);
    }
}
