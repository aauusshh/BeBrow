using Bebrow.Kit;
using static Bebrow.Tests.Tester;

namespace Bebrow.Tests;

/// <summary>What extensions can do in BeBrow. The list in the documentation comes from the file that this writes.</summary>
static class ExtensionTests
{
    public static void All()
    {
        Runner.Add(Extension_works_inside_pages_and_blocks_requests);
        Runner.Add(Extension_can_be_switched_off_and_removed);
        Runner.Add(Extension_button_opens_its_window_and_knows_the_tab);
        Runner.Add(Extension_comes_out_of_a_file);
    }

    static string Make(Tester t)
    {
        var at = Path.Combine(t.NewFolder("extension"), "Probe");
        Directory.CreateDirectory(at);
        void Write(string name, string text) => File.WriteAllText(Path.Combine(at, name), text);
        Write("manifest.json", """
            {"manifest_version":3,"name":"Probe","version":"1.0",
             "background":{"service_worker":"back.js"},
             "action":{"default_popup":"popup.html"},"options_ui":{"page":"options.html","open_in_tab":true},
             "content_scripts":[{"matches":["http://*/*"],"js":["page.js"],"css":["page.css"],"run_at":"document_end"}],
             "declarative_net_request":{"rule_resources":[{"id":"r","enabled":true,"path":"rules.json"}]},
             "permissions":["storage","tabs","scripting","declarativeNetRequest","contextMenus","alarms","notifications","bookmarks","history","downloads","cookies","tabGroups","sidePanel","webNavigation","webRequest","identity","offscreen","activeTab"],
             "host_permissions":["http://*/*"]}
            """);
        Write("rules.json", """[{"id":1,"priority":1,"action":{"type":"block"},"condition":{"urlFilter":"unwanted-by-probe","resourceTypes":["script","image"]}}]""");
        Write("page.css", "h1{color:rgb(1,2,3)!important}");
        Write("page.js", "document.documentElement.dataset.probe='here';chrome.runtime.sendMessage('try',a=>document.documentElement.dataset.answer=a);chrome.storage.local.get('first').then(v=>{const f=v.first??String(Math.random());if(!v.first)chrome.storage.local.set({first:f});document.documentElement.dataset.first=f});");
        Write("popup.html", "<title>Probe window</title><body style='margin:0;width:300px;height:200px'><p id=p>popup<script src=popup.js></script>");
        Write("popup.js", "chrome.tabs.query({active:true,currentWindow:true},t=>p.textContent=t[0]?.url??'none')");
        Write("options.html", "<title>Probe options</title><p id=o>options<script src=options.js></script>");
        Write("options.js", "chrome.storage.local.get('kept').then(v=>document.title='Probe options '+v.kept)");
        Write("back.js", """
            const tries = {
              'keeping settings (storage)': async () => { await chrome.storage.local.set({kept: 5}); return (await chrome.storage.local.get('kept')).kept === 5; },
              'list of tabs (tabs.query)': async () => (await chrome.tabs.query({})).length > 0,
              'opening a tab (tabs.create)': async () => { const x = await chrome.tabs.create({url: 'http://docs03.test/made', active: false}); return !!x.id; },
              'scripts into a page (scripting)': async (tab) => (await chrome.scripting.executeScript({target: {tabId: tab}, func: () => document.title}))[0].result.length > 0,
              'styles into a page (scripting)': async (tab) => { await chrome.scripting.insertCSS({target: {tabId: tab}, css: 'p{color:rgb(4,5,6)}'}); return true; },
              'blocking rules (declarativeNetRequest)': async () => { await chrome.declarativeNetRequest.updateDynamicRules({addRules: [{id: 9, action: {type: 'block'}, condition: {urlFilter: 'also-unwanted'}}]}); return (await chrome.declarativeNetRequest.getDynamicRules()).length === 1; },
              'watching requests (webRequest)': async () => { chrome.webRequest.onBeforeRequest.addListener(() => {}, {urls: ['http://*/*']}); return true; },
              'entries in the right-click menu (contextMenus)': async () => new Promise(r => chrome.contextMenus.create({id: 'm', title: 'Probe entry', contexts: ['all']}, () => r(!chrome.runtime.lastError))),
              'timers (alarms)': async () => { await chrome.alarms.create('a', {delayInMinutes: 5}); return !!(await chrome.alarms.get('a')); },
              'cookies': async () => { await chrome.cookies.set({url: 'http://a.test/', name: 'p', value: '1'}); return (await chrome.cookies.get({url: 'http://a.test/', name: 'p'})).value === '1'; },
              'notifications': async () => !!(await chrome.notifications.create({type: 'basic', iconUrl: 'data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==', title: 'x', message: 'y'})),
              'downloads': async () => Array.isArray(await chrome.downloads.search({})),
              'bookmarks': async () => (await chrome.bookmarks.getTree()).length > 0,
              'history': async () => Array.isArray(await chrome.history.search({text: ''})),
              'window list (windows)': async () => (await chrome.windows.getAll()).length > 0,
              'number on the toolbar button (action)': async () => { await chrome.action.setBadgeText({text: '1'}); return (await chrome.action.getBadgeText({})) === '1'; },
              'opening its popup itself (action.openPopup)': async () => { await chrome.action.openPopup(); return true; },
              'side panel': async (tab) => { await chrome.sidePanel.setOptions({path: 'popup.html', enabled: true}); return true; },
              'tab groups': async (tab) => typeof (await chrome.tabs.group({tabIds: tab})) === 'number',
              'signing in (identity)': async () => typeof chrome.identity.launchWebAuthFlow === 'function',
              'hidden page (offscreen)': async () => { await chrome.offscreen.createDocument({url: 'popup.html', reasons: ['DOM_PARSER'], justification: 'x'}); return true; },
            };
            const soon = (p) => Promise.race([p, new Promise((_, no) => setTimeout(() => no(new Error('no answer')), 1500))]);
            let done;
            chrome.runtime.onMessage.addListener((m, from, answer) => {
              if (m !== 'try') return;
              done ??= (async () => {
                const said = [];
                for (const [name, f] of Object.entries(tries)) {
                  let r; try { r = await soon(f(from.tab?.id)) ? 'works' : 'answers, but wrongly'; } catch (e) { r = 'does not work: ' + e.message; }
                  said.push(name + '\t' + r);
                }
                return said.join('\n');
              })();
              done.then(answer);
              return true;
            });
            """);
        return at;
    }

    /// <summary>Adds the extension the way the settings page does, with the restart it needs the first time.</summary>
    static async Task Add(Tester t)
    {
        await t.Start();
        t.B.Extensions.Add(t.W, Make(t), "Probe");
        await t.Stop();
        await t.Start();
        Check(t.B.Engine.Extensions, "the engine knows of extensions");
        for (var i = 0; !(await List(t)).Any(x => x.Name == "Probe"); i++)
        {
            if (t.W.Toast.Text.Contains("not accept") || i > 40) throw new Wrong($"the extension was not added: {t.W.Toast.Text}");
            await Wait(300);
        }
    }

    static async Task<List<(string Id, string Name, bool On)>> List(Tester t)
    {
        List<(string, string, bool)>? got = null;
        t.B.WithAnyPage(p => p.Extensions(l => got = l));
        await Until(() => got is not null, "the list of extensions", 8);
        return got!;
    }

    static async Task Extension_works_inside_pages_and_blocks_requests(Tester t)
    {
        await Site.Page("/with", "<title>with</title><h1 id=h>x</h1><p>p</p><script src=/unwanted-by-probe.js></script><img src=/wanted.png>", "text/html; charset=utf-8");
        await Add(t);
        var tab = await t.Open("http://a.test/with");
        Same(await Str(tab, "document.documentElement.dataset.probe"), "here", "its script runs in pages");
        Same(await Str(tab, "getComputedStyle(h).color"), "rgb(1, 2, 3)", "its styles too");
        Same((await Site.Asked("unwanted-by-probe")).Count, 0, "its rules block");
        await Until(() => Is(tab, "!!document.documentElement.dataset.answer"), "the tries in its background", 45);
        var said = await Str(tab, "document.documentElement.dataset.answer");
        File.WriteAllText(Path.Combine(Runner.Out, "extensions.txt"), said);
        foreach (var must in (string[])["keeping settings", "scripts into a page", "styles into a page", "blocking rules", "entries in the right-click menu", "timers"])
            Check(said.Split('\n').First(l => l.StartsWith(must, StringComparison.Ordinal)).EndsWith("works", StringComparison.Ordinal), said);
        // What lies behind its toolbar button opens in a tab.
        var id = (await List(t)).First(x => x.Name == "Probe").Id;
        t.W.NewTab($"chrome-extension://{id}/options.html");
        await Until(() => t.W.Current!.Title == "Probe options 5", "its options page", 8);
    }

    /// <summary>The button shows the extension's own page in a small window, and that page is told which tab it was opened on.</summary>
    static async Task Extension_button_opens_its_window_and_knows_the_tab(Tester t)
    {
        await Add(t);
        await t.Open("http://docs01.test/other");
        await t.Open("http://a.test/with");
        await Until(() => t.B.Extensions.All.Any(x => x.Name == "Probe"), "the toolbar to know it", 10);
        var x = t.B.Extensions.All.Single(e => e.Name == "Probe");
        Check(x is { Opens: true, On: true }, "its button opens something");
        t.B.Extensions.Pin(x.Id, true);
        await Until(() => t.B.Extensions.All.Single().Pinned, "the button of its own", 5);
        t.W.OpenExtension(t.B.Extensions.All.Single());
        await Until(() => t.W.Panel is ExtensionWindow { Said.Length: > 0 }, "the window", 10);
        var said = ((ExtensionWindow)t.W.Panel!).Said; // the extension of this test may send the tab on to another page meanwhile
        Check(said == "http://a.test/with" || said == t.W.Current!.Url, $"the tab it is asked about, not {said}");
        var box = t.W.Panel.Client;
        Check(Math.Abs(box.Width - t.W.S(300)) <= t.W.S(30) && Math.Abs(box.Height - t.W.S(200)) <= t.W.S(40), $"as large as its page: {box.Width} x {box.Height}");
        t.W.CloseFlyout();
    }

    static async Task Extension_comes_out_of_a_file(Tester t)
    {
        await Add(t);
        var zip = Path.Combine(t.NewFolder("zip"), "Second.zip");
        var from = Make(t);
        File.WriteAllText(Path.Combine(from, "manifest.json"), File.ReadAllText(Path.Combine(from, "manifest.json")).Replace("\"Probe\"", "\"Second\""));
        System.IO.Compression.ZipFile.CreateFromDirectory(from, zip);
        t.B.Extensions.AddFile(t.W, zip);
        await Until(() => Dialog.Front is { Title: "Add this extension?" }, "the question", 8);
        Dialog.Front!.Default!.Click();
        for (var i = 0; !(await List(t)).Any(x => x.Name == "Second"); i++) { Check(i < 40, "added: " + t.W.Toast.Text); await Wait(300); }
    }

    static async Task Extension_can_be_switched_off_and_removed(Tester t)
    {
        await Site.Page("/with", "<title>with</title><h1 id=h>x</h1>", "text/html; charset=utf-8");
        await Add(t);
        JsonMap Listed() => ((JsonList)(t.B.Extensions.ForPage())["items"]!).Cast<JsonMap>().Single();
        async Task<JsonMap> Shown() { for (var i = 0; ; i++) { if ((t.B.Extensions.ForPage()).ContainsKey("items")) { t.B.Extensions.ForPage(); await Wait(300); return Listed(); } if (i > 40) throw new Wrong("no list"); await Wait(100); } }
        var x = await Shown(); // and none of the engine's own parts
        Check(x.Text("name") == "Probe" && x.Flag("on") && x.Flag("popup") && x.Flag("options"), Json.Write(x));
        var id = x.Text("id");
        var kept = new List<string>();
        foreach (var on in (bool[])[true, false, true, false])
        {
            var done = false;
            t.B.Extensions.Switch(id, "Probe", on, () => done = true);
            await Until(() => done, "the switch", 8);
            var tab = await t.Open("http://a.test/with");
            Same(await Is(tab, "!!document.documentElement.dataset.probe"), on, "whether its script runs in pages");
            if (on) { await Until(() => Is(tab, "!!document.documentElement.dataset.first"), "its storage", 5); kept.Add(await Str(tab, "document.documentElement.dataset.first")); }
            x = await Shown();
            Check(x.Text("id") == id && x.Text("name") == "Probe" && x.Flag("on") == on, Json.Write(x));
        }
        File.WriteAllLines(Path.Combine(Runner.Out, "kept.txt"), kept);
        t.B.Extensions.Remove(id);
        await Until(() => !Directory.EnumerateDirectories(t.B.ExtensionsFolder).Any(), "its folder to be gone", 8);
        Check(!(await List(t)).Any(e => e.Name == "Probe"), "gone from the engine too");
    }
}
