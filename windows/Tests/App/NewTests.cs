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
        Runner.Add(Page_in_front_gives_back_and_keeps_all);
        Runner.Add(Minimised_window_draws_nothing);
        Runner.Add(Clean_names_for_profiles);
        Runner.Add(Bookmarks_go_from_one_computer_to_the_other);
        Runner.Add(Many_bookmarks_gone_are_asked_about);
        Runner.Add(Settings_page_for_several_computers);
        Runner.Add(Keys_of_ones_own);
        Runner.Add(Speed_of_a_video);
        Runner.Add(Sums_and_short_words_in_the_address_field);
        Runner.Add(Cookie_notices_are_told_no);
        Runner.Add(Nothing_but_a_cookie_notice_is_answered);
        Runner.Add(Nothing_that_costs_is_answered);
    }

    static Task Page(string path, string html) => Site.Page(path, html, "text/html; charset=utf-8");

    static Action<Settings> Shares(string folder, string name) => s => { s["share_folder"] = folder; s["share_name"] = name; };

    static async Task Bookmarks_go_from_one_computer_to_the_other(Tester t)
    {
        var (folder, desk, lap) = (t.NewFolder("shared"), t.NewFolder("desk"), t.NewFolder("lap"));
        await t.StartIn(desk, s => { Tester.Calm(s); Shares(folder, "Desk")(s); });
        await t.Open("http://docs01.test/");
        t.B.Library.AddBookmark("https://one.example/", "One", "News");
        t.B.Library.AddBookmark("https://two.example/", "Two");
        t.B.MarksChanged();
        await Until(() => Directory.GetFiles(folder, "Bebrow on Desk (*).json").Length == 1, "the file of the first computer", 15);
        t.B.NewWindow(true, ["http://docs03.test/"]);
        await Wait(500);
        await t.Stop();
        var told = Json.Write(Files.ReadJson(Directory.GetFiles(folder, "Bebrow on Desk (*).json")[0]));
        Check(told.Contains("docs01.test"), "the open tab is told");
        Check(!told.Contains("docs03.test"), "a private tab is never told");

        await t.StartIn(lap, s => { Tester.Calm(s); Shares(folder, "Lap")(s); });
        await Until(() => t.B.Library.Bookmarks().Count == 2, "the bookmarks to arrive", 15);
        Same(t.B.Library.Bookmark("https://one.example/")!.Value.Folder, "News");
        var other = t.B.Sharing.Others.Single();
        Same(other.Name, "Desk");
        Check(other.Tabs.Any(x => x.Url.Contains("docs01.test")), "the tab of the other computer");
        t.B.Library.RemoveBookmark("https://two.example/");
        t.B.Library.EditBookmark("https://one.example/", "First", "News");
        t.B.Sharing.Send(other, "http://docs02.test/", "Second page", t.W);
        await Wait(500);
        await t.Stop();

        await t.StartIn(desk, null);
        await Until(() => t.B.Library.Bookmarks() is [{ Title: "First", Folder: "News" }], "the changes of the other computer", 15);
        t.W.Raise();
        t.B.Sharing.Look();
        await t.Asked("Lap sent this page: Second page, docs02.test");
        t.Answer("Open");
        await Until(() => t.W.Tabs.Any(x => x.Url.Contains("docs02.test")), "the page that was sent", 10);
        // Switched off, nothing of this computer stays in the folder.
        t.B.Settings["share_folder"] = "";
        await Until(() => Directory.GetFiles(folder, "Bebrow on Desk (*).json").Length == 0, "its file to go", 5);
        Same(t.B.Library.Bookmarks().Count, 1);
    }

    static async Task Many_bookmarks_gone_are_asked_about(Tester t)
    {
        var folder = t.NewFolder("shared");
        await t.Start(Shares(folder, "Desk"));
        string Told() => Directory.GetFiles(folder, "Bebrow on Desk (*).json") is [var f, ..] && Files.ReadJson(f) is { } m ? Json.Write(m) : "";
        t.B.Library.ImportBookmarks(Enumerable.Range(0, 30).Select(i => new Entry($"https://{i}.example/", "n", 1000 + i)));
        t.B.Sharing.Look();
        await Until(() => Told().Contains("29.example"), "the file", 10);
        for (var i = 0; i < 25; i++) t.B.Library.RemoveBookmark($"https://{i}.example/");
        t.B.Sharing.Look();
        await t.Asked("25 bookmarks are gone");
        Check(Told().Contains("\"title\":\"n\",\"folder\":\"\",\"added\":1000"), "nothing is told before the answer");
        t.Answer("Bring them back here");
        await Until(() => t.B.Library.Bookmarks().Count == 30, "the bookmarks to come back", 5);
    }

    static async Task Settings_page_for_several_computers(Tester t)
    {
        var folder = t.NewFolder("shared");
        Files.WriteJson(Path.Combine(folder, "Bebrow on Lap (0123456789ab).json"), new Computer { Id = "0123456789ab", Name = "Lap <b>", When = Library.Now, Marks = { ["https://one.example/"] = new("One", "", 5, 5, false) } }.ToJson());
        await t.Start(Shares(folder, "Desk"));
        t.W.OpenInternal("settings/computers");
        await Loaded(t.W.Current!);
        await Until(async () => (await Str(t.W.Current!, "document.body.innerText")).Contains("Lap <b>"), "the other computer in the list", 15);
        Check((await Str(t.W.Current!, "document.body.innerText")).Contains("1 bookmark, 0 open tabs"));
        t.ToFront();
        await Wait(500);
        t.Shot("several-page");
        t.W.OpenInternal("settings/privacy");
        await Wait(1200);
        t.Shot("several-privacy");
        t.W.OpenInternal("settings/computers");
        await Until(async () => (await Str(t.W.Current!, "document.body.innerText")).Contains("Lap <b>"), "the list again", 15);
        await Js(t.W.Current!, "[...document.querySelectorAll('button')].find(b=>b.textContent==='Remove').click()");
        await Until(() => Directory.GetFiles(folder, "Bebrow on Lap*").Length == 0, "the file of the old computer to go", 5);
        Same(t.B.Library.Bookmarks().Count, 1);
    }

    static async Task Keys_of_ones_own(Tester t)
    {
        await t.Start();
        t.B.Settings["own_keys"] = "{\"new_tab\":\"F8\",\"reader\":\"\"}";
        var n = t.W.Tabs.Count;
        Check(t.W.Shortcut(0x77), "F8 is taken");
        await Until(() => t.W.Tabs.Count == n + 1, "a new tab", 5);
        Check(!t.W.Shortcut(0x78), "F9 goes to the page now");
        Same(t.W.Commands().First(i => i.Text == "New tab").Keys, "F8");
        t.W.OpenInternal("settings/keyboard");
        await Loaded(t.W.Current!);
        await Until(async () => await Num(t.W.Current!, "document.querySelectorAll('section .row').length") > 60, "the list of commands", 15);
        const string Button = "document.querySelector('[data-id=print]')";
        await Js(t.W.Current!, $"{Button}.focus(),{Button}.click()");
        await Until(async () => await Str(t.W.Current!, Button + ".textContent") == "Press the keys…", "the page to wait", 5);
        Check(t.W.Shortcut(0x76), "F7 goes to the settings"); // does something else otherwise
        await Until(async () => await Str(t.W.Current!, Button + ".textContent") == "F7", "the new keys", 5);
        Check((await Str(t.W.Current!, "document.querySelector('.note').textContent")).Contains("F7 did “Text cursor on the page” before."));
        Same(t.B.Keys.Of("F7"), "print");
        t.ToFront();
        await Wait(500);
        t.Shot("keyboard");
        await Js(t.W.Current!, $"{Button}.click()");
        await Until(() => t.B.KeysWanted is not null, "the settings to wait", 5);
        t.W.ShowTab(t.W.Tabs[0]);
        n = t.W.Tabs.Count;
        t.W.Shortcut(0x77);
        await Until(() => t.W.Tabs.Count == n + 1, "keys to work again in another tab", 5);
    }

    static async Task Speed_of_a_video(Tester t)
    {
        await Page("/video", "<title>video</title><video id=v width=320 height=200></video>");
        await t.Start();
        var tab = await t.Open("http://a.test/video");
        t.B.Settings["own_keys"] = "{\"video_faster\":\"F8\"}";
        t.W.Shortcut(0x77);
        await Until(async () => await Num(tab, "v.playbackRate") == 1.25, "a faster video", 5);
    }

    static async Task Cookie_notices_are_told_no(Tester t)
    {
        const string box = "<!doctype html><title>n</title><p>words</p><div class=zz style='position:fixed;bottom:0;width:100%;height:160px;background:#ccc'><span>We use cookies to improve your visit.</span>";
        static string Press(string what) => $"<button onclick=\"document.querySelector('p').textContent='said {what}';this.closest('div').remove()\">{(what == "no" ? "Reject all" : "Accept all")}</button>";
        await Page("/both", box + Press("yes") + Press("no") + "</div>");
        await Page("/yes", box + Press("yes") + "</div>");
        await Page("/again", box + Press("yes") + "<button onclick='location.reload()'>Reject all</button></div><script>sessionStorage.n=1+ +(sessionStorage.n||0)</script>");
        // A maker's notice in a frame of another site, as news sites have it.
        await Page("/framed", "<!doctype html><title>f</title><p>words</p><iframe width=600 height=300 src='http://b.test/index.html?message_id=1&consentUUID=x'></iframe><script>onmessage=e=>document.querySelector('p').textContent=e.data</script>");
        await Page("/index.html", "<!doctype html><div class=message>Cookies?<button class='message-button sp_choice_type_11' onclick=\"parent.postMessage('said yes','*')\">Accept</button><button class='message-button sp_choice_type_13' onclick=\"parent.postMessage('said no','*')\">Reject</button></div>");
        const string text = "document.querySelector('p').textContent";
        await t.Start();
        var tab = await t.Open("http://a.test/both");
        await Wait(1500);
        Same(await Str(tab, text), "words");
        t.B.Settings["cookie_notices"] = "no";
        tab.Reload();
        await Until(async () => await Str(tab, text) == "said no", "the notice to be refused", 15);
        foreach (var (name, notice) in ((JsonMap)Json.Parse(Built.Text("traps.json"))!).Map("notices")!)
        {
            await Page("/maker-" + name.Length, "<!doctype html><title>t</title><p>words</p>" + notice);
            tab = await t.Open("http://a.test/maker-" + name.Length);
            await Until(async () => await Str(tab, text) == "said no", name, 15);
        }
        tab = await t.Open("http://a.test/framed");
        await Until(async () => await Str(tab, text) == "said no", "the notice in a frame to be refused", 20);
        tab = await t.Open("http://a.test/again");
        var only = await t.Open("http://b.test/yes");
        await Wait(8000);
        Same(await Str(only, text), "words");
        t.W.ShowTab(tab);
        await Wait(4000);
        Same(await Str(tab, "sessionStorage.n"), "3");
    }

    /// <summary>Boxes that look like a notice and ask for something else, or offer no plain no. The version for Mac and Linux has the same.</summary>
    static Task Nothing_but_a_cookie_notice_is_answered(Tester t) => Traps(t, 0);
    static Task Nothing_that_costs_is_answered(Tester t) => Traps(t, 1);

    static async Task Traps(Tester t, int half)
    {
        await t.Start(s => { s["cookie_notices"] = "no"; s["live_tabs"] = "all"; });
        var all = (JsonMap)Json.Parse(Built.Text("traps.json"))!;
        var boxes = all.Map("walls")!.Select(w => (Name: w.Key, Box: (string)w.Value!)).ToList();
        foreach (var (name, trap) in all.Map("traps")!)
        {
            var row = string.Concat(((JsonList)((JsonList)trap!)[1]!).OfType<string>().Select(b => $"<button>{b}</button>"));
            boxes.Add((name, $"<div role=dialog style='position:fixed;bottom:0;left:0;width:100%;min-height:160px;background:#ccc;z-index:99'><span>{((JsonList)trap!)[0]}</span>{row}</div>"));
        }
        const string told = "<script>addEventListener('click',e=>{if(e.target.textContent!=='Settings')document.querySelector('p').textContent='pressed '+e.target.textContent},true)</script>";
        foreach (var (name, box) in boxes.Where((_, i) => i % 2 == half))
        {
            var path = "/trap-" + name.Replace(' ', '-');
            await Page(path, $"<!doctype html><title>t</title><p>words</p>{told}{box}<footer>We use cookies. <a href='#c'>Cookie settings</a></footer>");
            var tab = await t.Open($"http://a.test{path}");
            await Wait(4500);
            if (await Str(tab, "document.querySelector('p').textContent") is not "words" and var said) throw new Wrong($"{name}: {said}");
        }
    }

    static async Task Sums_and_short_words_in_the_address_field(Tester t)
    {
        await t.Start(s => s["search_words"] = "doc http://docs01.test/?q=%s");
        await t.Open("http://docs02.test/");
        t.ToFront();
        await Wait(200);
        await Keys("Ctrl+L", "1", "2", "Shift+8", "3", "Dot", "5");
        await Until(() => t.W.Address.List is { } l && l.Rows.Any(r => r.Text == "= 42"), "the answer", 5);
        Same(t.W.Address.List!.Chosen!.Icon, "search", "Enter still searches");
        t.Shot("several-sum");
        await Keys("Down", "Enter");
        await Until(() => t.W.Toast.Text.Contains("Copied 42"), "the answer to be copied", 3);
        await Keys("Ctrl+L", "d", "o", "c", "Space", "b", "l", "u", "e", "Space", "m", "o", "o", "n");
        await Until(() => t.W.Address.List?.Chosen is { Text: "blue moon" }, "the search on that site", 5);
        await Keys("Enter");
        await Until(() => t.W.Current!.Url == "http://docs01.test/?q=blue+moon", "the search", 8);
    }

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

    /// <summary>Half a minute after loading, a heavy page in front gives back what it no longer needs. What the person sees and wrote must stay.</summary>
    static async Task Page_in_front_gives_back_and_keeps_all(Tester t)
    {
        await Page("/heavy", """
            <title>heavy</title><textarea id=w></textarea><canvas id=c width=20 height=20></canvas><canvas id=g width=20 height=20></canvas><div id=ticks>0</div><script>
            const d=c.getContext('2d');d.fillStyle='#f00';d.fillRect(0,0,20,20);
            const gl=g.getContext('webgl',{preserveDrawingBuffer:true});let lost=0;g.addEventListener('webglcontextlost',()=>lost++);if(gl){gl.clearColor(0,1,0,1);gl.clear(gl.COLOR_BUFFER_BIT)}
            let kept=[];for(let i=0;i<2e6;i++)kept.push({i,t:'x'+i});kept=kept.slice(0,1000);
            setInterval(()=>ticks.textContent=+ticks.textContent+1,100);
            const all=()=>{const p=new Uint8Array(4);gl?.readPixels(5,5,1,1,gl.RGBA,gl.UNSIGNED_BYTE,p);return [w.value,d.getImageData(5,5,1,1).data.join(),gl?p.join():'0,255,0,255',lost,kept[999].t,document.activeElement===w].join(' ')};
            </script>
            """);
        await t.Start();
        var tab = await t.Open("http://a.test/heavy");
        t.ToFront();
        await Js(tab, "w.focus();w.value='not sent yet'");
        await Wait(4000);
        const string wanted = "not sent yet 255,0,0,255 0,255,0,255 0 x999 true";
        Same(await Str(tab, "all()"), wanted);
        Task<long> Megabytes() { var got = new TaskCompletionSource<long>(); t.B.Manager.Measure(() => got.TrySetResult(tab.Cost.Memory >> 20)); return got.Task; }
        var before = await Megabytes();
        Check(before >= 120, $"the page is not heavy enough for this test: {before} MB");
        await Wait(40_000);
        Same(await Str(tab, "all()"), wanted);
        var ticks = await Num(tab, "+ticks.textContent");
        Check(ticks > 300, $"its clock stood still: {ticks}");
        var after = await Megabytes();
        Check(after < before, $"nothing was given back: {before} MB, then {after} MB");
        Console.WriteLine($"a page in front: {before} MB, then {after} MB");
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
