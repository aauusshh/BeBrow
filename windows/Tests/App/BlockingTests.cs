using static Bebrow.Tests.Tester;

namespace Bebrow.Tests;

/// <summary>Blocking in the real engine, and the choices people make per site.</summary>
static class BlockingTests
{
    static Task Page(string path, string body, string type = "text/html; charset=utf-8") => Site.Page(path, body, type);

    public static void All()
    {
        Runner.Add(Ads_are_not_requested_and_are_counted);
        Runner.Add(One_click_turns_blocking_off_for_this_site_only);
        Runner.Add(Ad_boxes_are_hidden);
        Runner.Add(Blocked_frames_do_not_load);
        Runner.Add(JavaScript_switch_per_site);
        Runner.Add(Third_party_cookies_are_refused);
        Runner.Add(Lite_mode_holds_back_large_pictures_fonts_and_autoplay);
        Runner.Add(Sites_are_told_not_to_sell_or_share);
        Runner.Add(Page_scripts_find_nothing_of_Bebrow);
    }

    static readonly string[] Trackers = ["doubleclick", "googlesyndication", "google-analytics", "facebook", "hotjar", "taboola", "amazon-adsystem"];

    static async Task Ads_are_not_requested_and_are_counted(Tester t)
    {
        await t.Start();
        var tab = await t.Open("http://news00.test/");
        await Wait(500);
        Check(tab.Blocked >= 3, $"only {tab.Blocked} were blocked");
        var all = await Site.Asked();
        foreach (var x in Trackers) Check(!all.Any(r => r.Contains(x)), $"{x} was asked for");
        Check(all.Any(r => r.StartsWith("news00.test")));
        Check(t.W.Address.Shield.Name.Contains("blocked on this page"));
    }

    static async Task One_click_turns_blocking_off_for_this_site_only(Tester t)
    {
        await t.Start();
        var tab = await t.Open("http://news00.test/");
        Check(!await Is(tab, "!!window.__adKeep"));
        t.W.ToggleBlocking();
        await Until(() => tab.Loading, "the page to load again", 3);
        await Loaded(tab);
        await Until(() => Is(tab, "!!window.__adKeep"), "the ad script to run", 6);
        Same(tab.Blocked, 0);
        var other = await t.Open("http://news06.test/");
        await Wait(300);
        Check(other.Blocked > 0);
        t.W.ShowTab(tab);
        t.W.ToggleBlocking();
        await Until(() => tab.Loading, "the page to load again", 3);
        await Loaded(tab);
        await Wait(300);
        Check(!await Is(tab, "!!window.__adKeep"), "a script from the cache must not slip through");
    }

    static async Task Ad_boxes_are_hidden(Tester t)
    {
        await Page("/box", "<title>box</title><div class='ad-slot' id=a>ad</div><div id=c>content</div>");
        await t.Start();
        var tab = await t.Open("http://a.test/box");
        await Until(async () => await Str(tab, "getComputedStyle(a).display") == "none", "the box to disappear", 5);
        Same(await Str(tab, "getComputedStyle(c).display"), "block");
    }

    static async Task Blocked_frames_do_not_load(Tester t)
    {
        await Page("/framed", "<title>framed</title><iframe src='http://ad.doubleclick.net/adframe'></iframe><iframe src='http://b.test/ok'></iframe>");
        await Page("/ok", "fine");
        await t.Start();
        var tab = await t.Open("http://a.test/framed");
        await Until(async () => (await Site.Asked("b.test/ok")).Count > 0, "the harmless frame");
        Same((await Site.Asked("doubleclick")).Count, 0, $"blocked {tab.Blocked}: {string.Join(", ", tab.BlockedHosts.Keys)}; asked: {string.Join(", ", await Site.Asked("doubleclick"))}");
        Check(tab.Blocked >= 1);
    }

    static async Task JavaScript_switch_per_site(Tester t)
    {
        await Page("/js", "<title>js</title><p id=p>off</p><script>p.textContent='on'</script>");
        await t.Start();
        t.B.Settings.SetSite("a.test", "javascript", false);
        var tab = await t.Open("http://a.test/js");
        async Task<string> Said(Tab x)
        {
            // Not through the page's scripts, which are the thing being tested.
            var root = (await Cdp(x, "DOM.getDocument", "{\"depth\":-1}")).Map("root")!;
            var id = (await Cdp(x, "DOM.querySelector", $"{{\"nodeId\":{root.Number("nodeId")},\"selector\":\"#p\"}}")).Number("nodeId");
            return (await Cdp(x, "DOM.getOuterHTML", $"{{\"nodeId\":{id}}}")).Text("outerHTML");
        }
        Check((await Said(tab)).Contains("off"), "scripts ran although they are switched off");
        var other = await t.Open("http://b.test/js");
        Check((await Said(other)).Contains("on"));
        // The same tab, from a site without scripts to one with, by a link.
        tab.Load("http://b.test/js");
        await Until(() => tab.Host == "b.test" && !tab.Loading, "the other site");
        Check((await Said(tab)).Contains("on"));
    }

    static async Task Third_party_cookies_are_refused(Tester t)
    {
        // Names under localhost count as safe without https, so a cookie may be marked for use in other sites there.
        await Page("/setcookie", "<script>document.cookie='x=1;path=/;SameSite=None;Secure';parent.postMessage(document.cookie,'*')</script>");
        await Page("/listen", "<title>l</title><script>got=null;onmessage=e=>got=e.data</script><iframe src='http://b.localhost/setcookie'></iframe>");
        async Task<string> Got()
        {
            var tab = await t.Open("http://a.localhost/listen");
            await Until(async () => await Js(tab, "got") is not null, "the frame to answer", 5);
            return await Str(tab, "got");
        }
        await t.Start();
        Same(await Got(), "");
        await t.Stop();
        await t.Start(s => s["block_third_party_cookies"] = false);
        Same(await Got(), "x=1", "with the setting off");
    }

    static async Task Lite_mode_holds_back_large_pictures_fonts_and_autoplay(Tester t)
    {
        var at = t.Local;
        await Page("/lite", $"<title>lite</title><style>@font-face{{font-family:x;src:url({at}/f.woff2)}}body{{font-family:x}}</style>" +
            $"<img id=big src='{at}/img/1.png?w=800&h=600' width=400 height=300><img id=small src='{at}/img/2.png?w=20&h=20'>text");
        await t.Start(s => s["lite_mode"] = true);
        var tab = await t.Open(at + "/lite");
        await Until(async () => await Num(tab, "small.naturalWidth") == 20, "the small picture");
        await Until(() => Is(tab, "!!document.querySelector('.bebrow-picture')"), "the button in place of the large one");
        Same(await Num(tab, "big.naturalWidth"), 0);
        Same((await Site.Asked("/f.woff2")).Count, 0);
        var label = await Str(tab, "document.querySelector('.bebrow-picture').textContent");
        Check(label.Contains("KB") || label.Contains("MB"), label);
        await Click(tab, "document.querySelector('.bebrow-picture')");
        await Until(async () => await Num(tab, "big.naturalWidth") == 800, "the large picture after asking for it");
    }

    static async Task Sites_are_told_not_to_sell_or_share(Tester t)
    {
        await Page("/gpc", "<title>gpc</title>");
        await t.Start();
        var tab = await t.Open("http://a.test/gpc");
        Check(await Is(tab, "navigator.globalPrivacyControl===true"));
    }

    static async Task Page_scripts_find_nothing_of_Bebrow(Tester t)
    {
        await t.Start();
        var tab = await t.Open("http://docs03.test/");
        var names = await Str(tab, "Object.getOwnPropertyNames(window).filter(n=>/bebrow/i.test(n)).join()");
        Same(names, "");
        Check(!(await Str(tab, "navigator.userAgent")).Contains("Bebrow"));
        Check((await Str(tab, "navigator.userAgent")).Contains("Edg/"), "Bebrow does not pretend to be another browser");
    }
}
