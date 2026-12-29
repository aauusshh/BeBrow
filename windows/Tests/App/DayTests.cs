using Bebrow.Kit;
using static Bebrow.Tests.Tester;

namespace Bebrow.Tests;

/// <summary>An ordinary day with real sites, as a person would spend it: real mouse, real keyboard, a picture after each step.
/// Not part of the usual tests, because sites change. Run with BEBROW_REAL=1.</summary>
static class DayTests
{
    static readonly List<string> Said = [];
    static int _n;

    public static void All()
    {
        Runner.Add(Day_reading);
        Runner.Add(Day_video);
        Runner.Add(Day_documents);
        Runner.Add(Day_window);
        Runner.Add(Day_services);
        Runner.Add(Day_translation);
        Runner.Add(Day_words);
        Runner.Add(Day_one_tab);
        Runner.Add(Day_human_checks);
        Runner.Add(Day_one_site);
        Runner.Add(Day_dark);
        Runner.Add(Front_page_pictures);
        Runner.Add(Memory_by_live_tabs);
        Runner.Add(Day_extensions);
        Runner.Add(Day_store);
        Runner.Add(Day_noes_1);
        Runner.Add(Day_noes_2);
        Runner.Add(Day_noes_3);
        Runner.Add(Day_noes_4);
        Runner.Add(Day_noes_5);
    }

    static void Note(string what)
    {
        Said.Add(what);
        File.WriteAllLines(Path.Combine(Runner.Out, "day.txt"), Said);
        Runner.StillGoing();
    }

    static async Task Look(Tester t, string name, int wait = 600, bool all = false)
    {
        await Wait(wait);
        t.Shot($"day-{++_n:00}-{name}", all);
        Note($"{_n:00} {name}: {t.W.Current?.Url} | {t.W.Current?.Title}{(t.W.Current?.Problem is { } p ? " | " + p.Title : "")}{(t.W.Info.Visible ? " | asks: " + t.W.Info.Name : "")}");
    }

    static async Task Step(string name, Func<Task> run)
    {
        try { await run(); }
        catch (Exception e) { Note($"!! {name}: {e.Message.Split('\n')[0]}"); }
    }

    /// <summary>Where on the screen the middle of an element is.</summary>
    static async Task<(int X, int Y)> At(Tester t, string element)
    {
        var tab = t.W.Current!;
        await Js(tab, $"{element}.scrollIntoView({{block:'center',behavior:'instant'}});1");
        await Wait(250);
        if (Json.TryParse(await Str(tab, $"JSON.stringify({element}.getBoundingClientRect())")) is not JsonMap r) throw new Wrong($"{element} is not there: {await Str(tab, $"(()=>{{try{{return document.URL+' '+document.readyState+' '+{element}+' '+JSON.stringify({element}.getBoundingClientRect())}}catch(e){{return ''+e}}}})()")} / {Json.Write(await Js(tab, "1+1"))}");
        var d = await Num(tab, "devicePixelRatio");
        return ((int)(t.W.Outside.Left + t.W.Area.Left + (r.Number("x") + r.Number("width") / 2) * d), (int)(t.W.Outside.Top + t.W.Area.Top + (r.Number("y") + r.Number("height") / 2) * d));
    }

    static async Task Write(string text)
    {
        foreach (var c in text) await Keys(c == ' ' ? "Space" : c == '.' ? "Dot" : c.ToString());
    }

    static async Task Go(Tester t, string url, int seconds = 25)
    {
        t.W.OpenUrl(url);
        try { await Until(() => t.W.Current is { Loading: false } c && (c.Problem is not null || c.Title.Length > 0), url + " to load", seconds); }
        catch (Wrong) { Note($"!! {url} was still loading after {seconds} s"); }
    }

    /// <summary>Real sites with cookie notices: as they come, then with "Say no to them", then as they come again, which shows whether the no was kept.</summary>
    static Task Day_noes_1(Tester t) => Noes(t, 1);
    static Task Day_noes_2(Tester t) => Noes(t, 2);
    static Task Day_noes_3(Tester t) => Noes(t, 3);
    static Task Day_noes_4(Tester t) => Noes(t, 4);
    static Task Day_noes_5(Tester t) => Noes(t, 5);

    static async Task Noes(Tester t, int part)
    {
        const string notice = """
            (()=>{for(const f of document.querySelectorAll('iframe'))if(/sp_message|consent|cookie|trustarc/i.test(f.id+f.title+f.src)&&f.checkVisibility()&&f.getBoundingClientRect().height>60)return 'frame '+(f.title||f.id);
            const found=(root)=>{for(const e of root.querySelectorAll('*')){if(e.shadowRoot){const r=found(e.shadowRoot);if(r)return r}const s=getComputedStyle(e);
            if((s.position==='fixed'||s.position==='sticky'||e.matches('dialog,[role=dialog]'))&&e.checkVisibility({opacityProperty:true,visibilityProperty:true})&&e.getBoundingClientRect().height>40){const x=e.innerText||'';if(x.length<6000&&/cookie/i.test(x)&&e.querySelector('button,a'))return x.replace(/\s+/g,' ').slice(0,60)}}return ''};
            return found(document)})()
            """;
        string[] sites = ["https://stackoverflow.com/questions", "https://www.theguardian.com/international", "https://www.bbc.com/news", "https://www.spiegel.de/", "https://www.zeit.de/index", "https://www.lemonde.fr/", "https://www.heise.de/",
            "https://www.dw.com/en/", "https://www.ikea.com/de/de/", "https://www.booking.com/", "https://www.trustpilot.com/", "https://www.gov.uk/", "https://european-union.europa.eu/index_en", "https://www.elpais.com/", "https://www.repubblica.it/",
            "https://www.nos.nl/", "https://www.cookiebot.com/en/", "https://usercentrics.com/", "https://www.onetrust.com/", "https://www.bahn.de/", "https://www.lufthansa.com/de/en/homepage", "https://www.nature.com/", "https://www.reuters.com/", "https://www.ft.com/", "https://www.unity.com/", "https://www.docker.com/"];
        await t.Start(s => { s["block_third_party_cookies"] = false; });
        foreach (var site in sites.Chunk(6).ElementAt(part - 1)) await Step(site, async () =>
        {
            var said = new List<string>();
            foreach (var way in new[] { "", "no", "" })
            {
                t.B.Settings["cookie_notices"] = way;
                await Go(t, site, 9);
                await Wait(way == "no" ? 13000 : 4500);
                said.Add(await Str(t.W.Current!, notice));
                if (way == "no") t.Shot("day-no-" + Address.Host(site));
                t.W.CloseTab(t.W.Current!);
            }
            Note($"{(said[0].Length == 0 ? "none " : said[1].Length + said[2].Length == 0 ? "GONE " : said[1].Length == 0 ? "BACK " : "STAYS")} {Address.Host(site)}: {string.Join(" | ", said)}");
        });
    }

    /// <summary>All extensions that BeBrow offers with one click, straight from their makers, and what is behind their buttons.</summary>
    static async Task Day_extensions(Tester t)
    {
        await t.Start();
        var first = true;
        foreach (var k in KnownExtension.All)
            await Step(k.Name, async () =>
            {
                t.W.Toast.Say("-");
                t.B.Extensions.Do(t.W, new() { ["act"] = "known", ["key"] = k.Key });
                await Until(() => Dialog.Front is { Title: "Add this extension?" } || t.W.Toast.Text.Contains("not added", StringComparison.Ordinal), "the question", 90);
                Check(Dialog.Front is not null, t.W.Toast.Text);
                await Look(t, "asks-" + k.Key, 400, true);
                Dialog.Front!.Default!.Click();
                if (first)
                {
                    first = false;
                    await Until(() => t.W.Info.Visible, "the wish to start again", 10);
                    await t.Stop();
                    await t.Start();
                }
                var said = "";
                for (var i = 0; i < 200 && !t.B.Extensions.All.Any(x => x.About?.Name.StartsWith(k.Name.Split(' ', '-')[0], StringComparison.OrdinalIgnoreCase) == true); i++)
                {
                    if (t.W.Toast.Text != said) Note($"   after {i * 0.2:F1} s: {said = t.W.Toast.Text}");
                    await Wait(200);
                }
                Check(t.B.Extensions.All.Any(x => x.About?.Name.StartsWith(k.Name.Split(' ', '-')[0], StringComparison.OrdinalIgnoreCase) == true), "it is there");
            });
        t.W.OpenUrl("https://en.wikipedia.org/wiki/Web_browser");
        await Until(() => t.W.Current is { Loading: false, Title.Length: > 0 }, "a page", 25);
        await Wait(4000);
        foreach (var x in t.B.Extensions.All.ToList())
            await Step(x.Name, async () =>
            {
                Note($"{x.Name} {x.About?.Version}: on {x.On}, opens {x.Opens}");
                if (!x.Opens) return;
                while (t.W.Tabs.Count > 1) t.W.CloseTab(t.W.Tabs[^1]);
                t.W.OpenExtension(x);
                await Until(() => t.W.Panel is ExtensionWindow { Said.Length: > 0 }, "its window to say something", 15);
                await Look(t, "opens-" + Downloads.SafeName(x.Name), 1500, true);
                Note("   says: " + ((ExtensionWindow)t.W.Panel!).Said.ReplaceLineEndings(" | "));
                t.W.CloseFlyout();
            });
    }

    /// <summary>The Chrome Web Store: BeBrow says that it cannot add anything, before and after its button is pressed.</summary>
    static async Task Day_store(Tester t)
    {
        await t.Start();
        await Go(t, "https://chromewebstore.google.com/detail/ublock-origin-lite/ddkjiahejlhfcafbddmgiahcphecmpfh");
        await Look(t, "store", 5000);
        Check(t.W.Info.Visible, "the store cannot be used, and BeBrow says so");
        t.W.Info.Hide();
        await Step("add", async () =>
        {
            await Js(t.W.Current!, "[...document.querySelectorAll('button')].find(b=>/no thanks/i.test(b.innerText))?.click();1");
            await Wait(600);
            var (x, y) = await At(t, "[...document.querySelectorAll('button')].find(b=>/^add to/i.test(b.innerText.trim()))");
            await MouseClick(x, y);
            await Look(t, "store-pressed", 6000, true);
            await Keys("Tab");
            await Keys("Enter");
            await Look(t, "store-answered", 6000, true);
            Note("   says: " + t.W.Toast.Text);
        });
    }

    static async Task Day_reading(Tester t)
    {
        await t.Start();
        await Look(t, "first-window", 1200);
        await Keys("Ctrl+L");
        await Write("en.wikipedia.org");
        await Look(t, "typing");
        await Keys("Enter");
        await Until(() => t.W.Current is { Loading: false, Title.Length: > 0 }, "Wikipedia", 20);
        await Look(t, "wikipedia", 1500);
        await Go(t, "https://en.wikipedia.org/wiki/Web_browser");
        await Look(t, "article", 1000);
        await Step("links", async () =>
        {
            foreach (var i in (int[])[1, 2, 3])
            {
                var (x, y) = await At(t, $"document.querySelectorAll('#mw-content-text p a:not([href^=\"#\"])')[{i}]");
                await Hold("Ctrl", () => MouseClick(x, y));
            }
            await Look(t, "three-links-in-the-background", 2500);
            Check(t.W.Tabs.Count == 4, $"{t.W.Tabs.Count} tabs");
            await Keys("Ctrl+Tab"); await Look(t, "next-tab", 1500);
            await Keys("Ctrl+W"); await Look(t, "closed", 500);
            Check(t.W.Tabs.Count == 3, $"{t.W.Tabs.Count} tabs after closing one");
            await Keys("Ctrl+Shift+T"); await Look(t, "back-again", 1500);
            await Keys("Ctrl+1");
        });
        await Step("find", async () => { await Keys("Ctrl+F"); await Write("engine"); await Look(t, "find", 900); await Keys("Enter", "Enter"); await Look(t, "find-third", 500); await Keys("Esc"); });
        await Step("menus", async () =>
        {
            var (x, y) = await At(t, "document.querySelector('#mw-content-text p a:not([href^=\"#\"])')");
            await MouseClick(x, y, true); await Look(t, "menu-of-a-link", 500, true); await Keys("Esc");
            (x, y) = await At(t, "document.querySelector('#mw-content-text figure img, #mw-content-text .infobox img')");
            await MouseClick(x, y, true); await Look(t, "menu-of-a-picture", 500, true); await Keys("Esc");
            await Js(t.W.Current!, "(()=>{const p=[...document.querySelectorAll('#mw-content-text p')].find(p=>p.innerText.length>200);const r=document.createRange();r.setStart(p.firstChild,0);r.setEnd(p.childNodes[1],1);const s=getSelection();s.removeAllRanges();s.addRange(r);return 1})()");
            (x, y) = await At(t, "[...document.querySelectorAll('#mw-content-text p')].find(p=>p.innerText.length>200).childNodes[1]");
            await MouseClick(x, y, true); await Look(t, "menu-of-a-selection", 500, true); await Keys("Esc");
        });
        await Step("zoom", async () => { await Keys("Ctrl+Plus", "Ctrl+Plus"); await Look(t, "zoomed", 500); await Keys("Ctrl+0"); });
        await Step("reader", async () => { await Keys("F9"); await Look(t, "reader", 1200); await Keys("F9"); });
        await Step("costs", async () => { await Keys("Shift+Esc"); await Look(t, "costs", 2500); await Keys("Shift+Esc"); });
        await Step("tab search", async () => { await Keys("Ctrl+Shift+A"); await Write("web"); await Look(t, "tab-search", 500); await Keys("Esc"); });
    }

    static async Task Day_video(Tester t)
    {
        await t.Start();
        t.W.OpenUrl("https://example.com/");
        await Until(() => t.W.Current is { Loading: false, Title.Length: > 0 }, "a page", 20);
        var tab = t.W.Current!;
        Note("formats: " + await Str(tab, "['video/mp4; codecs=\"avc1.640028\"','audio/mp4; codecs=\"mp4a.40.2\"','video/mp4; codecs=\"hvc1.1.6.L93.B0\"','video/webm; codecs=\"vp9\"','video/mp4; codecs=\"av01.0.05M.08\"','audio/mp4; codecs=\"ec-3\"','audio/mpeg'].map(x=>x+' '+MediaSource.isTypeSupported(x)).join(' | ')"));
        foreach (var system in (string[])["com.widevine.alpha", "com.microsoft.playready", "com.microsoft.playready.recommendation", "com.microsoft.playready.recommendation.3000", "org.w3.clearkey"])
        {
            await Js(tab, $"said='';navigator.requestMediaKeySystemAccess('{system}',[{{initDataTypes:['cenc'],videoCapabilities:[{{contentType:'video/mp4; codecs=\"avc1.4d401e\"',robustness:'{(system.Contains("widevine") ? "SW_SECURE_DECODE" : "")}'}}],audioCapabilities:[{{contentType:'audio/mp4; codecs=\"mp4a.40.2\"'}}]}}]).then(a=>a.createMediaKeys()).then(()=>said='yes',e=>said='no: '+e.name+' '+e.message);1");
            try { await Until(() => Is(tab, "said!==''"), "an answer", 45); } catch (Wrong) { }
            Note($"copy protection {system}: {await Str(tab, "said||'no answer'")}");
        }
        await Step("mp4", async () =>
        {
            await Go(t, "https://www.w3schools.com/html/html5_video.asp");
            var v = "document.querySelector('video')";
            var (x, y) = await At(t, v);
            await MouseClick(x, y);
            await Wait(4000);
            Note("H.264 and AAC in a file: " + await Str(t.W.Current!, $"JSON.stringify({{t:{v}.currentTime,w:{v}.videoWidth,frames:{v}.webkitDecodedFrameCount,sound:{v}.webkitAudioDecodedByteCount,from:{v}.currentSrc}})"));
            await Look(t, "video-file");
        });
        await Step("youtube", async () =>
        {
            await Go(t, "https://www.youtube.com/watch?v=aqz-KE-bpKQ", 40);
            await Look(t, "youtube", 6000);
            var v = "document.querySelector('video')";
            await Js(t.W.Current!, $"{v}?.play();1");
            await Wait(6000);
            Note("YouTube: " + await Str(t.W.Current!, $"JSON.stringify({{t:{v}?.currentTime,w:{v}?.videoWidth,frames:{v}?.webkitDecodedFrameCount,muted:{v}?.muted,says:document.querySelector('.ytp-error,yt-playability-error-supported-renderers')?.innerText}})"));
            await Look(t, "youtube-playing");
            var (x, y) = await At(t, v);
            await MouseClick(x, y); await Keys("F"); await Look(t, "youtube-full-screen", 1500, true); await Keys("Esc");
        });
        await Step("protected video", async () =>
        {
            await Go(t, "https://reference.dashif.org/dash.js/latest/samples/drm/widevine.html", 40);
            await Wait(5000);
            var v = "document.querySelector('video')";
            var (x, y) = await At(t, v);
            await MouseClick(x, y);
            await Wait(8000);
            if (await Num(t.W.Current!, v + ".currentTime") is not > 1) { await Js(t.W.Current!, $"{v}.play();1"); await Wait(5000); }
            Note("protected test video: " + await Str(t.W.Current!, $"JSON.stringify({{t:{v}?.currentTime,w:{v}?.videoWidth,frames:{v}?.webkitDecodedFrameCount,keys:!!{v}?.mediaKeys,text:document.body.innerText.match(/(widevine|playready)[^\\n]*/ig)?.slice(0,4)}})"));
            await Look(t, "protected-video");
        });
    }

    static async Task Day_documents(Tester t)
    {
        await t.Start();
        await Go(t, "https://www.w3.org/WAI/ER/tests/xhtml/testfiles/resources/pdf/dummy.pdf");
        await Look(t, "pdf", 3000);
        await Go(t, "https://example.com/");
        await Keys("Ctrl+P"); await Look(t, "print", 5000, true); await Keys("Esc"); await Wait(800);
        await Step("download", async () =>
        {
            t.W.OpenUrl("https://github.com/git/git/archive/refs/tags/v2.0.0.zip");
            await Look(t, "downloading", 1500);
            await Until(() => t.B.Downloads.Items.Count > 0 && !t.B.Downloads.Items[0].Active, "the download", 60);
            await Keys("Ctrl+J"); await Look(t, "downloads", 1200);
        });
        await Go(t, "https://upload.wikimedia.org/wikipedia/commons/0/02/SVG_logo.svg"); await Look(t, "svg");
        await Go(t, "https://api.github.com/repos/git/git"); await Look(t, "json");
        await Go(t, "http://neverssl.com/"); await Look(t, "not-encrypted", 1200);
        await Go(t, "https://expired.badssl.com/"); await Look(t, "expired-certificate");
        await Go(t, "https://no-such-site-anywhere.example/"); await Look(t, "no-such-site");
        await Keys("Ctrl+H"); await Look(t, "history", 1200);
    }

    static async Task Day_window(Tester t)
    {
        await t.Start();
        foreach (var u in (string[])["https://www.bbc.com/", "https://github.com/git/git", "https://developer.mozilla.org/", "https://news.ycombinator.com/"])
        {
            t.W.NewTab(u);
            await Wait(2500);
        }
        await Look(t, "four-sites", 3000);
        await Step("drag", async () =>
        {
            var strip = Place(t, t.W.Tabs[^1]);
            await Drag((strip.Left + strip.Right) / 2 - 20, (strip.Top + strip.Bottom) / 2, strip.Left - 260, (strip.Top + strip.Bottom) / 2);
            await Look(t, "tab-moved");
            strip = Place(t, t.W.Tabs[1]);
            var n = t.W.Tabs.Count;
            await Drag((strip.Left + strip.Right) / 2 - 20, (strip.Top + strip.Bottom) / 2, strip.Left + 60, strip.Bottom + 320);
            await Look(t, "tab-pulled-out", 1200, true);
            Check(t.B.Windows.Count == 2 && t.B.Windows.Sum(w => w.Tabs.Count) == n, $"{t.B.Windows.Count} windows, {string.Join(' ', t.B.Windows.Select(w => w.Tabs.Count))} tabs of {n}");
            t.B.Windows[1].Close();
        });
        await Wait(800);
        t.ToFront();
        Win.ShowWindow(t.W.Hwnd, 3); await Look(t, "maximized", 900, true);
        Win.ShowWindow(t.W.Hwnd, 6); await Wait(600); Win.ShowWindow(t.W.Hwnd, 9); await Look(t, "after-minimizing", 900, true);
        await Keys("F11"); await Look(t, "full-screen", 900, true); await Keys("F11");
        Win.ShowWindow(t.W.Hwnd, 9);
        t.B.Settings["tab_layout"] = "side"; await Look(t, "tabs-at-the-side", 900);
        t.B.Settings["theme"] = "dark"; await Look(t, "dark", 1500);
    }

    static async Task Day_translation(Tester t)
    {
        await t.Start();
        await Go(t, "https://fr.wikipedia.org/wiki/Chat");
        t.W.Translate();
        await Wait(9000);
        await Look(t, "translated", 1500);
        Note("translated: " + t.W.Current!.Url + " | " + t.W.Current!.Title);
    }

    static async Task Day_services(Tester t)
    {
        await t.Start();
        foreach (var (name, url) in ((string, string)[])[("google-sign-in", "https://accounts.google.com/"), ("netflix", "https://www.netflix.com/login"), ("spotify", "https://open.spotify.com/"), ("youtube-home", "https://www.youtube.com/"), ("microsoft", "https://login.live.com/"), ("github-sign-in", "https://github.com/login"), ("google-search", "https://www.google.com/search?q=web+browser"), ("maps", "https://www.google.com/maps"), ("teams", "https://teams.microsoft.com/"), ("figma", "https://www.figma.com/login"), ("notion", "https://www.notion.so/login"), ("whatsapp", "https://web.whatsapp.com/"), ("discord", "https://discord.com/login")])
        {
            await Go(t, url);
            await Look(t, name, 3500);
            Note("   says: " + (await Str(t.W.Current!, "document.body?.innerText.replace(/\\s+/g,' ').slice(0,300)")));
        }
    }

    /// <summary>Sites that asked for a proof of being human: is it BeBrow's blocking, or the engine, or the machine?</summary>
    static async Task Day_human_checks(Tester t)
    {
        // One way per machine, because a site remembers an address that it has seen before.
        var way = Environment.GetEnvironmentVariable("BEBROW_WAY") ?? "both";
        await t.Start(s => { s["blocking"] = way is "both" or "blocking"; s["block_third_party_cookies"] = way is "both" or "cookies"; });
        foreach (var (name, u) in ((string, string)[])[("nyt", "https://www.nytimes.com/"), ("etsy", "https://www.etsy.com/"), ("medium", "https://medium.com/"), ("npm", "https://www.npmjs.com/package/react"), ("reddit", "https://www.reddit.com/"), ("imdb", "https://www.imdb.com/")])
        {
            await Go(t, u, 12);
            await Look(t, $"check-{name}-{way}", 3500);
            Note($"   {way} says: " + await Str(t.W.Current!, "document.title+' | '+document.body?.innerText.replace(/\\s+/g,' ').slice(0,100)"));
            Note("   blocked: " + string.Join(", ", t.W.Current!.BlockedHosts.Select(b => $"{b.Key} {b.Value}")));
        }
    }

    /// <summary>Sites, some of which know no dark look, and kinds of files in the dark look.</summary>
    static async Task Day_dark(Tester t)
    {
        await t.Start(s => s["theme"] = "dark");
        foreach (var (name, u) in ((string, string)[])[("wikipedia", "https://en.wikipedia.org/wiki/Web_browser"), ("github", "https://github.com/git/git"), ("hacker-news", "https://news.ycombinator.com/"), ("stackoverflow", "https://stackoverflow.com/questions"),
            ("amazon", "https://www.amazon.com/"), ("google", "https://www.google.com/search?q=web+browser"), ("craigslist", "https://www.craigslist.org/about/sites"), ("gnu", "https://www.gnu.org/licenses/gpl-3.0.html"),
            ("text", "https://www.gnu.org/licenses/gpl-3.0.txt"), ("json", "https://api.github.com/repos/git/git"), ("picture", "https://upload.wikimedia.org/wikipedia/commons/4/47/PNG_transparency_demonstration_1.png"), ("pdf", "https://www.w3.org/WAI/ER/tests/xhtml/testfiles/resources/pdf/dummy.pdf")])
        {
            await Go(t, u, 15);
            await Look(t, "dark-" + name, 1500);
        }
    }

    /// <summary>One site that looks wrong (BEBROW_SITE), with parts of BeBrow switched off (BEBROW_WAY): how much text is there after how long?</summary>
    static async Task Day_one_site(Tester t)
    {
        var way = Environment.GetEnvironmentVariable("BEBROW_WAY") ?? "all";
        await t.Start(s =>
        {
            if (way is "no-blocking" or "nothing") s["blocking"] = false;
            if (way is "all-cookies" or "nothing") s["block_third_party_cookies"] = false;
            if (way is "sound" or "nothing") s["sound_needs_click"] = false;
        });
        foreach (var url in (Environment.GetEnvironmentVariable("BEBROW_SITE") ?? "https://example.com/").Split(' '))
        {
            await Go(t, url, 20);
            var tab = t.W.Current!;
            await Js(tab, "addEventListener('error',e=>(self.wrong??=[]).push(String(e.message).slice(0,150)));addEventListener('unhandledrejection',e=>(self.wrong??=[]).push('promise: '+String(e.reason).slice(0,150)));1");
            for (var i = 0; i < 8; i++)
            {
                Note($"   {way} {url} after {i * 3} s: {await Str(tab, "document.body?.innerText.length+' letters, '+document.querySelectorAll('*').length+' elements, '+JSON.stringify(self.wrong??[])")}");
                await Wait(3000);
            }
            Note("   blocked: " + string.Join(", ", tab.BlockedHosts.Select(b => $"{b.Key} {b.Value}")));
            await Look(t, $"site-{way}", 200);
        }
    }

    /// <summary>One tab that visits many sites. What do the pages it has left still cost, and does going back load again?</summary>
    static async Task Day_one_tab(Tester t)
    {
        await t.Start();
        foreach (var u in (string[])["https://github.com/git/git", "https://www.youtube.com/", "https://www.google.com/maps", "https://en.wikipedia.org/wiki/Web_browser"])
        {
            await Go(t, u, 12);
            await Js(t.W.Current!, "addEventListener('pageshow',e=>shown=e.persisted);1");
            await Wait(2500);
            await Figures(u);
        }
        foreach (var n in (int[])[1, 2])
        {
            var from = t.W.Current!.Url;
            var began = Clock.Now;
            t.W.GoBack();
            await Until(() => t.W.Current is { Loading: false } c && c.Url != from, "the page before", 20);
            Note($"back {n}: {Clock.Now - began:0.00} s, kept alive: {Json.Write(await Js(t.W.Current!, "self.shown??null"))}");
        }
        await Wait(3000);
        await Figures("after going back twice");

        foreach (var s in (int[])[15, 15, 20, 30]) { await Wait(s * 1000); await Figures($"{s} s later"); }

        async Task Figures(string after)
        {
            var got = false;
            t.B.Manager.Measure(() => got = true);
            await Until(() => got, "the figures", 5);
            List<EngineProcess>? all = null;
            t.B.Engine.Processes(l => all = l);
            await Until(() => all is not null, "the processes", 5);
            var read = new WindowsProcesses();
            long Of(IEnumerable<EngineProcess> l) => l.Sum(p => read.Read(p.Pid)?.Memory ?? 0) >> 20;
            var id = t.W.Current!.Page!.Id;
            var s = t.B.Manager.Snapshot;
            Note($"{after}: in all {s.Total >> 20} MB, tab {t.W.Current!.Cost.Memory >> 20} | page processes: this page {Of(all!.Where(p => p.Pages.Contains(id)))}, its frames {Of(all!.Where(p => !p.Pages.Contains(id) && p.FramesOf.Contains(id)))}, others with a page {Of(all!.Where(p => p.Renders && p.Pages.Count > 0 && !p.Pages.Contains(id)))} ({all!.Count(p => p.Renders && p.Pages.Count > 0 && !p.Pages.Contains(id))}), with nothing named {Of(all!.Where(p => p.Renders && p.Pages.Count + p.FramesOf.Count == 0))} ({all!.Count(p => p.Renders && p.Pages.Count + p.FramesOf.Count == 0)}), other frames {Of(all!.Where(p => p.Renders && p.Pages.Count == 0 && p.FramesOf.Count > 0 && !p.FramesOf.Contains(id)))} | not pages {Of(all!.Where(p => !p.Renders))} ({all!.Count(p => !p.Renders)})");
        }
    }

    /// <summary>Typing on real pages: search fields, drop-down lists, dates, files.</summary>
    static async Task Day_words(Tester t)
    {
        await t.Start();
        await Go(t, "https://duckduckgo.com/");
        await Step("search", async () =>
        {
            var (x, y) = await At(t, "document.querySelector('[name=q]')");
            await MouseClick(x, y); await Write("small browser"); await Look(t, "suggestions-of-the-site", 1200); await Keys("Enter"); await Look(t, "results", 4000);
        });
        await Go(t, "https://httpbin.org/forms/post"); await Look(t, "form");
        await Step("form", async () =>
        {
            var (x, y) = await At(t, "document.querySelector('input[name=custname]')");
            await MouseClick(x, y); await Write("recieve "); await Keys("Tab"); await Write("123"); await Look(t, "filled");
            (x, y) = await At(t, "document.querySelector('textarea')");
            await MouseClick(x, y); await Write("i recieve it "); await Look(t, "misspelled", 2500);
            (x, y) = await At(t, "document.querySelector('textarea')");
            await MouseClick((int)(t.W.Outside.Left + t.W.Area.Left + await Num(t.W.Current!, "document.querySelector('textarea').getBoundingClientRect().x") + 25), y - (int)await Num(t.W.Current!, "document.querySelector('textarea').clientHeight/2-10"), true);
            await Look(t, "menu-of-a-misspelled-word", 500, true); await Keys("Esc");
            await Keys("Ctrl+W"); await Look(t, "closing-with-text", 700);
        });
    }

    /// <summary>Thirty real sites in one window, and what all of BeBrow takes when more or fewer of them may stay live.</summary>
    static async Task Memory_by_live_tabs(Tester t)
    {
        await t.Start(s => s["live_tabs"] = "all");
        t.W.OpenUrl("https://example.com/");
        await Wait(1500);
        var sites = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "sites.txt")).Select(l => l.Split('#')[0].Trim()).Where(l => l.Length > 0).Take(30).ToList();
        foreach (var url in sites)
        {
            var tab = t.W.NewTab(url.Contains("://") ? url : "https://" + url, true);
            for (var i = 0; i < 24 && (tab.Loading || tab.Title.Length == 0); i++) await Wait(250);
            Runner.StillGoing();
        }
        await Wait(12000);
        foreach (var limit in (int[])[1000, 16, 8, 5])
        {
            if (limit < 1000) t.B.Settings["live_tab_limit"] = (double)limit;
            await Wait(limit < 1000 ? 12000 : 1000); // sleeping, then the engine hands the memory back
            for (var i = 0; i < 2; i++) { var done = false; t.B.Manager.Measure(() => done = true); await Until(() => done, "figures", 12); await Wait(1000); }
            Note($"{(limit < 1000 ? limit + " live at most" : "no limit")}: {t.B.Manager.AwakeCount} awake of {t.W.Tabs.Count}, all of BeBrow {t.B.Manager.Snapshot.Total / 1048576} MB, processor {t.B.Manager.Snapshot.Cpu:0}%");
        }
    }

    /// <summary>The pictures of README.md. They want a screen of 1920 by 1080 at 150%, see scale.ps1.</summary>
    static async Task Front_page_pictures(Tester t)
    {
        await t.Start(s => { s["live_tabs"] = "auto"; s["theme"] = "light"; s["freeze_minutes"] = 2.0; s["discard_minutes"] = 15.0; });
        var w = t.W;
        unsafe { Win.SetWindowPos(w.Hwnd, 0, 60, 12, 1716, 1000, 0x14); }
        (string Url, string Title)[] sites =
        [
            ("https://www.nasa.gov/", "NASA"), ("https://en.wikipedia.org/wiki/Sourdough", "Sourdough - Wikipedia"), ("https://en.wikipedia.org/wiki/Moon", "Moon - Wikipedia"),
            ("https://www.openstreetmap.org/#map=13/38.7139/-9.1394", "OpenStreetMap"), ("https://developer.mozilla.org/en-US/docs/Web/HTML", "HTML | MDN"), ("https://www.gutenberg.org/", "Project Gutenberg"),
        ];
        foreach (var (url, _) in sites) { w.NewTab(url); await Go(t, url); await Wait(1500); Runner.StillGoing(); }
        foreach (var x in w.Tabs.Where(x => x.Blank).ToList()) w.CloseTab(x);
        var (bread, moon) = (w.Tabs[1], w.Tabs[2]);
        w.ShowTab(moon);
        await Js(moon, "document.querySelectorAll('#siteNotice,#centralNotice,.vector-sitenotice-container').forEach(e=>e.remove());scrollTo(0,0);1");
        await t.Sleep(bread);
        async Task Figures()
        {
            for (var i = 0; i < 2; i++) { var done = false; t.B.Manager.Measure(() => done = true); await Until(() => done, "figures", 12); await Wait(9000); }
        }
        await Figures();
        await MouseTo(1900, 1060);
        foreach (var look in (string[])["light", "dark"])
        {
            t.B.Settings["theme"] = look;
            await Wait(1200);
            t.Shot("front-window-" + look);
            w.ToggleCosts();
            await Wait(1500);
            t.Shot("front-costs-" + look);
            w.CloseFlyout();
            t.B.Settings["tab_layout"] = "side";
            await Wait(1200);
            t.Shot("front-side-" + look);
            t.B.Settings["tab_layout"] = "top";
            w.OpenInternal("settings/tabs");
            await Until(() => w.Current is { Loading: false, Title: "Settings" }, "the settings", 10);
            await Wait(1000);
            t.Shot("front-settings-" + look);
            w.CloseTab(w.Current!);
            for (var n = 0; n < sites.Length; n++) for (var i = 0; i < 9 - n; i++) t.B.Library.AddVisit(sites[n].Url, sites[n].Title);
            w.NewTab();
            await Wait(1200);
            t.Shot("front-new-" + look);
            w.CloseTab(w.Current!);
            w.ShowTab(moon);
        }
        t.B.Settings["theme"] = "light";
        w.OpenInternal("settings/reading");
        await Until(() => w.Current is { Loading: false, Title: "Settings" }, "the settings", 10);
        await Wait(1000);
        t.Shot("front-reading");
        t.B.Settings["connect_on"] = true;
        w.OpenInternal("settings/connect");
        await Wait(2500);
        t.Shot("front-connect");
        t.B.Settings["connect_on"] = false;
        w.CloseTab(w.Current!);
        w.NewGroup([w.Tabs[0], w.Tabs[3]], "Space");
        w.NewGroup([w.Tabs[4], w.Tabs[5]], "Reading");
        w.ShowTab(moon);
        w.ShowBeside(bread);
        await Js(moon, "document.querySelectorAll('#siteNotice,#centralNotice,.vector-sitenotice-container').forEach(e=>e.remove());scrollTo(0,0);1");
        await Until(() => bread is { Loading: false, Title.Length: > 0 }, "the page beside it", 20);
        await Js(bread, "document.querySelectorAll('#siteNotice,#centralNotice,.vector-sitenotice-container').forEach(e=>e.remove());scrollTo(0,0);1");
        await Wait(1500);
        t.Shot("front-beside");
        t.B.NewWindow(true, []);
        await Wait(1500);
        unsafe { Win.SetWindowPos(t.B.Windows[^1].Hwnd, 0, 60, 12, 1716, 1000, 0x14); }
        await Wait(1000);
        Tester.Picture(t.B.Windows[^1].Outside, Path.Combine(Runner.Out, "front-private.png"));
    }

    static Rect Place(Tester t, Tab tab) { var e = t.W.Strip.For(tab)!; return e.Surface!.ToScreen(e.Box); }

    static async Task Hold(string key, Func<Task> run) { KeyDown(key); try { await run(); } finally { KeyUp(key); } }

    static async Task Drag(int x, int y, int toX, int toY)
    {
        await MouseTo(x, y);
        MouseDown();
        for (var i = 1; i <= 16; i++) { await MouseTo(x + (toX - x) * i / 16, y + (toY - y) * i / 16); }
        await Wait(200);
        MouseUp();
        await Wait(200);
    }
}
