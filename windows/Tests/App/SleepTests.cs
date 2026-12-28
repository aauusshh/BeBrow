using WebView2;
using static Bebrow.Tests.Tester;

namespace Bebrow.Tests;

/// <summary>When tabs sleep, when they must not, and that nothing is lost.</summary>
static class SleepTests
{
    static Task Page(string path, string body, string type = "text/html; charset=utf-8") => Site.Page(path, body, type);

    public static void All()
    {
        Runner.Add(Freeze_stops_scripts_and_keeps_the_page);
        Runner.Add(Sleep_frees_the_process_and_coming_back_restores_address_and_place);
        Runner.Add(Live_limit_sleeps_least_recently_used);
        Runner.Add(Many_tabs_opened_at_once_respect_the_limit);
        Runner.Add(Page_that_never_finishes_sleeps_all_the_same);
        Runner.Add(New_background_tab_replaces_an_old_one);
        Runner.Add(Timers_freeze_then_sleep);
        Runner.Add(Unsaved_text_keeps_a_tab_awake);
        Runner.Add(Text_in_an_embedded_frame_counts_too);
        Runner.Add(One_click_is_enough_to_type_anywhere_in_a_page);
        Runner.Add(Search_boxes_are_not_unsaved_work);
        Runner.Add(Audio_keeps_a_tab_awake);
        Runner.Add(No_sound_before_a_click);
        Runner.Add(Sound_rule_can_be_switched_off);
        Runner.Add(Page_that_was_given_files_stays_awake);
        Runner.Add(Site_that_may_notify_stays_awake);
        Runner.Add(Stepping_over_sleeping_tabs_does_not_wake_them);
        Runner.Add(Open_call_keeps_a_tab_awake_until_it_ends);
        Runner.Add(Camera_in_use_keeps_a_tab_awake);
        Runner.Add(Pinned_download_and_chosen_sites_stay_awake);
        Runner.Add(Result_of_a_sent_form_is_not_reloaded);
        Runner.Add(Sleeping_lowers_memory);
        Runner.Add(Pausing_a_busy_tab_is_said_and_can_be_undone);
        Runner.Add(Page_that_opened_a_log_in_window_waits_for_it);
        Runner.Add(Back_and_forward_survive_a_sleep);
    }

    static async Task Freeze_stops_scripts_and_keeps_the_page(Tester t)
    {
        await Page("/tick", "<title>tick</title><script>n=0;setInterval(()=>n++,50)</script>");
        await t.Start();
        var tab = await t.Open("http://a.test/tick");
        await Until(async () => await Num(tab, "n") > 2, "the timer");
        await t.Open("http://docs03.test/");
        await Until(() => tab.Cost.Pid != 0, "the process to be known");
        var pid = tab.Cost.Pid;
        var frozen = new TaskCompletionSource<bool>();
        tab.Freeze("test", frozen.SetResult);
        Check(await frozen.Task, "the engine pauses the page");
        Same(tab.Level, Level.Frozen);
        await Wait(1500);
        t.W.ShowTab(tab);
        Same(tab.Level, Level.Live);
        var n = await Num(tab, "n");
        Check(n < 1500 / 50 * 0.8, $"timers kept running while frozen: {n}");
        t.B.Manager.Measure();
        await Wait(500);
        Same(tab.Cost.Pid, pid, "waking a paused tab must not reload it");
    }

    static async Task Sleep_frees_the_process_and_coming_back_restores_address_and_place(Tester t)
    {
        await Page("/long", "<title>long</title><div style='height:9000px'>tall</div>");
        await t.Start();
        var tab = await t.Open("http://a.test/long");
        await Js(tab, "scrollTo(0,4321)");
        await Until(() => tab.Cost.Pid != 0, "the process to be known");
        var pid = tab.Cost.Pid;
        await t.Open("http://docs03.test/");
        await t.Sleep(tab);
        await Until(() => !Alive(pid), "the process to end", 8);
        Check(tab.Cost.Pid == 0 && tab.Title == "long" && tab.Freed > 0);
        t.W.ShowTab(tab);
        await Loaded(tab);
        Check(tab.Awake);
        await Until(async () => Math.Abs(await Num(tab, "scrollY") - 4321) < 5, "the place on the page", 6);
    }

    static async Task Live_limit_sleeps_least_recently_used(Tester t)
    {
        await t.Start();
        var tabs = new List<Tab>();
        foreach (var i in (int[])[3, 9, 15, 21, 27]) tabs.Add(await t.Open($"http://docs{i:00}.test/"));
        for (var i = 0; i < 4; i++) tabs[i].LastActive = Clock.Now - 100 + i;
        t.B.Settings["live_tab_limit"] = 3.0;
        await Until(() => tabs.Select(x => x.Awake).SequenceEqual([false, false, true, true, true]), "the two oldest to sleep", 8);
        Same(t.B.Manager.AwakeCount, 3);
    }

    static async Task Page_that_never_finishes_sleeps_all_the_same(Tester t)
    {
        await Page("/hangs", "<title>hangs</title>text<img src='/never.png'>");
        await Site.Page("/never.png", "", "image/png", wait: 60);
        await t.Start(s => s["live_tab_limit"] = 1.0);
        var tab = await t.Open("http://a.test/hangs", false);
        await Until(() => tab.Title == "hangs", "the page");
        await t.Open("http://docs03.test/");
        tab.LastActive = Clock.Now - 60;
        await Wait(3000);
        Check(tab is { Loading: true, Awake: true } && tab.Keep.HasFlag(Why.Loading), "at first it may go on loading");
        await Until(() => !tab.Awake, "it to sleep", 32);
        Check(!tab.Moving && tab.Title == "hangs");
    }

    static async Task Many_tabs_opened_at_once_respect_the_limit(Tester t)
    {
        await t.Start(s => s["live_tab_limit"] = 5.0);
        await t.Open("http://docs03.test/");
        var tabs = new List<Tab>();
        for (var n = 10; n < 30; n++) tabs.Add(await t.Open($"http://docs{n:00}.test/", false, true));
        Same(tabs.Count(x => x.Page is not null || x.Making), 4, "one is in front, four more may load");
        var waiting = tabs[^1];
        Check(!waiting.Awake && waiting.Label.Contains("docs29.test"));
        t.W.ShowTab(waiting);
        await Loaded(waiting);
        Check(waiting.Title.Length > 0);
    }

    static async Task New_background_tab_replaces_an_old_one(Tester t)
    {
        await t.Start(s => s["live_tab_limit"] = 2.0);
        var old = await t.Open("http://docs03.test/");
        await t.Open("http://docs09.test/");
        old.LastActive -= 60;
        var fresh = await t.Open("http://docs15.test/", background: true);
        Check(fresh.Awake);
        await Until(() => !old.Awake, "the old tab to make room", 6);
    }

    static async Task Timers_freeze_then_sleep(Tester t)
    {
        await t.Start(s => { s["freeze_minutes"] = 1.0; s["discard_minutes"] = 5.0; });
        var tab = await t.Open("http://docs03.test/");
        await t.Open("http://docs09.test/");
        tab.LastActive = Clock.Now - 61;
        t.B.Manager.Nudge();
        await Until(() => tab.Level == Level.Frozen, "the tab to be paused", 5);
        tab.LastActive = Clock.Now - 301;
        t.B.Manager.Nudge();
        await Until(() => tab.Level == Level.Asleep, "the tab to sleep", 3);
    }

    static async Task Unsaved_text_keeps_a_tab_awake(Tester t)
    {
        await Page("/form", "<title>form</title><textarea id=t></textarea><input id=q name=q>");
        await t.Start();
        var tab = await t.Open("http://a.test/form");
        await t.Type(tab, "t", "a long letter");
        await t.Open("http://docs03.test/");
        t.B.Manager.SleepNow(tab);
        await Wait(700);
        Check(tab.Level == Level.Live && tab.Keep.HasFlag(Why.Form));
        await Js(tab, "t.value=''"); // once the text is gone the tab may sleep again
        t.B.Manager.Nudge();
        await Until(() => !tab.Form, "the text to be gone", 5);
        await t.Sleep(tab);
    }

    static async Task Text_in_an_embedded_frame_counts_too(Tester t)
    {
        await Page("/outer", "<title>outer</title><body style='margin:0'><iframe src='http://b.test/inner' id=f width=400 height=200></iframe>");
        await Page("/inner", "<body style='margin:0'><textarea id=t style='width:300px;height:150px' oninput='new Image().src=`/typed?`+value' onfocus='new Image().src=`/typed?got`' onmousedown='new Image().src=`/typed?down`' onblur='new Image().src=`/typed?lost`'></textarea>");
        await t.Start();
        var tab = await t.Open("http://a.test/outer");
        t.ToFront();
        t.W.FocusAddress(); // from there into the frame with one click
        await Wait(500);
        await MouseClick(t.W.Outside.Left + t.W.S(60), t.W.Outside.Top + t.W.Area.Top + t.W.S(40));
        await Until(() => Is(tab, "document.activeElement===f"), "the keyboard to go into the frame", 5);
        await Wait(200);
        await Keys("d", "r", "a", "f", "t");
        if ((await Site.Asked("typed?draft")).Count == 0)
            throw new Wrong($"the text did not reach the frame; it saw {string.Join(' ', await Site.Asked("typed?"))}; keyboard in {KeyboardIn()}, page has it: {await Js(tab, "document.hasFocus()+' '+document.activeElement.tagName")}, element {t.W.FocusElement?.Name}, active {t.W.Active}");
        await t.Open("http://docs03.test/");
        t.B.Manager.SleepNow(tab);
        await Wait(700);
        Check(tab.Awake && tab.Form);
    }

    static async Task One_click_is_enough_to_type_anywhere_in_a_page(Tester t)
    {
        await Page("/outer2", "<title>outer</title><body style='margin:0'><iframe src='http://b.test/inner2' id=f width=400 height=200></iframe><textarea id=m style='width:300px;height:100px;display:block'></textarea><p style='height:200px'>x");
        await Page("/inner2", "<body style='margin:0'><textarea id=t style='width:300px;height:150px' oninput='parent.postMessage(value,`*`)'></textarea>");
        var said = new List<string>();
        foreach (var hold in (int[])[0, 90])
        foreach (var from in (string[])["address", "page", "window"])
        foreach (var to in (string[])["frame", "main"])
        {
            if (t.B is null) await t.Start();
            var tab = await t.Open("http://a.test/outer2");
            await Js(tab, "got='';onmessage=e=>got=e.data;1");
            t.ToFront();
            await Wait(300);
            if (from == "address") t.W.FocusAddress(); else if (from == "page") t.W.FocusPage(); else Kit.Win.SetFocus(t.W.Hwnd);
            await Wait(400);
            Bebrow.Page.Jot($"click from {from} to {to}, held {hold}");
            var (x, y) = (t.W.Outside.Left + t.W.S(60), t.W.Outside.Top + t.W.Area.Top + t.W.S(to == "frame" ? 40 : 240));
            var tries = 0;
            var ok = false;
            while (!ok && ++tries < 4)
            {
                await MouseClick(x, y, hold: hold);
                await Wait(400);
                await Keys("a");
                await Wait(200);
                ok = to == "frame" ? (await Str(tab, "got")).Length > 0 : (await Str(tab, "m.value")).Length > 0;
            }
            said.Add($"from {from} to {to}, held {hold}: {(ok ? $"works at click {tries}" : "never")}");
            t.W.CloseTab(tab);
        }
        Check(said.All(x => x.EndsWith("click 1", StringComparison.Ordinal)), string.Join("\n", said));
    }

    static async Task Search_boxes_are_not_unsaved_work(Tester t)
    {
        await Page("/search", "<title>s</title><input id=t name=q>");
        await t.Start();
        var tab = await t.Open("http://a.test/search");
        await t.Type(tab, "t", "shoes");
        await t.Open("http://docs03.test/");
        await t.Sleep(tab);
    }

    const string Beep = "c=new AudioContext();o=c.createOscillator();o.connect(c.destination);o.start()";

    static async Task Audio_keeps_a_tab_awake(Tester t)
    {
        await Page("/sound", $"<title>s</title><button id=b onclick='{Beep}'>play</button>");
        await t.Start();
        var tab = await t.Open("http://a.test/sound");
        await Click(tab, "b");
        try { await Until(() => tab.Audible, "sound", 5); }
        catch (Wrong) { throw new Skipped("this machine has no sound output"); }
        await t.Open("http://docs03.test/");
        t.B.Manager.SleepNow(tab);
        await Wait(600);
        Check(tab.Level == Level.Live && tab.Keep.HasFlag(Why.Audio));
    }

    static byte[] Tone()
    {
        const int n = 32000;
        var w = new BinaryWriter(new MemoryStream());
        w.Write("RIFF"u8); w.Write(36 + n * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(8000); w.Write(16000); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(n * 2);
        for (var i = 0; i < n; i++) w.Write((short)(9000 * Math.Sin(i / 3.0)));
        return ((MemoryStream)w.BaseStream).ToArray();
    }

    static async Task No_sound_before_a_click(Tester t)
    {
        await Site.Page("/tone.wav", Tone(), "audio/wav");
        await Page("/loud", "<title>loud</title><button id=b style='width:200px;height:80px'>x</button>" +
            "<audio id=one autoplay src=/tone.wav></audio><audio id=two src=/tone.wav></audio><video id=still autoplay muted src=/tone.wav></video>" +
            "<script>said='';two.play().then(()=>said='played',e=>said=e.name)</script>");
        await t.Start();
        var tab = await t.Open("http://a.test/loud");
        await Until(async () => (await Str(tab, "said")).Length > 0, "the answer to play()");
        Same(await Str(tab, "said"), "NotAllowedError", "sites wait for this very name to fall back to silence");
        await Wait(700);
        Check(await Is(tab, "one.paused"), "sound may not start by itself");
        Check(!await Is(tab, "still.paused"), "silent playback is left alone");
        await Click(tab, "b");
        await Until(() => Is(tab, "navigator.userActivation.hasBeenActive"), "the click", 5);
        await Js(tab, "one.play();1");
        await Until(async () => !await Is(tab, "one.paused"), "sound after a click", 5);
    }

    static async Task Sound_rule_can_be_switched_off(Tester t)
    {
        await Site.Page("/tone.wav", Tone(), "audio/wav");
        await Page("/loud2", "<title>loud</title><audio id=one autoplay src=/tone.wav></audio>");
        await t.Start(s => s["sound_needs_click"] = false);
        var tab = await t.Open("http://a.test/loud2");
        await Until(async () => !await Is(tab, "one.paused"), "the sound", 5);
    }

    static async Task Page_that_was_given_files_stays_awake(Tester t)
    {
        await Page("/upload", "<title>up</title><input type=file id=i style='width:300px;height:80px'>");
        await t.Start();
        var file = Path.Combine(t.NewFolder("files"), "holiday.txt");
        File.WriteAllText(file, "x");
        var tab = await t.Open("http://a.test/upload");
        // The engine's own window for choosing a file cannot be used from here, so the file is put in directly.
        var root = (await Cdp(tab, "DOM.getDocument", "{}")).Map("root")!;
        var node = (await Cdp(tab, "DOM.querySelector", $"{{\"nodeId\":{root.Number("nodeId")},\"selector\":\"#i\"}}")).Number("nodeId");
        await Cdp(tab, "DOM.setFileInputFiles", $"{{\"nodeId\":{node},\"files\":[{Json.Quote(file)}]}}");
        await Until(async () => await Num(tab, "i.files.length") == 1, "the file", 8);
        await Js(tab, "i.value='';1"); // many sites empty the field while they send
        await t.Open("http://docs03.test/");
        t.B.Manager.SleepNow(tab);
        await Wait(600);
        Check(tab.Level == Level.Live && tab.Keep.HasFlag(Why.Files));
        t.W.AskClose(tab); // nothing typed, so no question
        await Until(() => !t.W.Tabs.Contains(tab), "the tab to close", 5);
    }

    static async Task Site_that_may_notify_stays_awake(Tester t)
    {
        await Page("/chat", "<title>chat</title><button id=b style='width:300px;height:200px' onclick='Notification.requestPermission()'>ask</button>");
        await t.Start();
        var tab = await t.Open(t.Local + "/chat");
        await Click(tab, "b");
        await t.Asked("notifications");
        t.Answer("Allow");
        await t.Open("http://docs03.test/");
        Check(tab.Keep.HasFlag(Why.Notify));
    }

    static async Task Stepping_over_sleeping_tabs_does_not_wake_them(Tester t)
    {
        await t.Start();
        var tabs = new List<Tab>();
        foreach (var n in (int[])[3, 9, 15, 21]) tabs.Add(await t.Open($"http://docs{n:00}.test/"));
        foreach (var x in tabs.Take(3)) await t.Sleep(x);
        for (var i = 0; i < 3; i++) t.W.StepTab(1); // to 3, 9, 15
        Check(t.W.Current == tabs[2]);
        await Until(() => tabs[2].Awake, "the tab where the person stopped", 5);
        Check(!tabs[0].Awake && !tabs[1].Awake && !tabs[0].Visible && !tabs[1].Visible);
    }

    const string Call = """
        <title>call</title><script>
        a=new RTCPeerConnection();b=new RTCPeerConnection();
        a.onicecandidate=e=>e.candidate&&b.addIceCandidate(e.candidate);b.onicecandidate=e=>e.candidate&&a.addIceCandidate(e.candidate);
        a.createDataChannel('x');
        a.createOffer().then(o=>a.setLocalDescription(o)).then(()=>b.setRemoteDescription(a.localDescription)).then(()=>b.createAnswer())
         .then(o=>b.setLocalDescription(o)).then(()=>a.setRemoteDescription(b.localDescription));
        </script>
        """;

    static async Task Open_call_keeps_a_tab_awake_until_it_ends(Tester t)
    {
        await Page("/call", Call);
        await t.Start();
        var tab = await t.Open(t.Local + "/call");
        try { await Until(async () => await Str(tab, "a.connectionState") == "connected", "the call", 8); }
        catch (Wrong) { throw new Skipped("no peer connection is possible on this machine"); }
        await t.Open("http://docs03.test/");
        t.B.Manager.SleepNow(tab);
        await Wait(600);
        Check(tab.Awake && tab.Keep.HasFlag(Why.Call));
        await Js(tab, "a.close();b.close();1");
        t.B.Manager.Nudge();
        await Until(() => !tab.Call, "the call to end", 5);
        await t.Sleep(tab);
    }

    static async Task Camera_in_use_keeps_a_tab_awake(Tester t)
    {
        await Page("/cam", "<title>cam</title><script>navigator.mediaDevices.getUserMedia({audio:true,video:true}).then(s=>{window.s=s;document.title='on'})</script>");
        await t.Start();
        var tab = await t.Open(t.Local + "/cam");
        for (var i = 0; i < 2 && tab.Title != "on"; i++)
        {
            await Until(() => t.W.Info.Visible || tab.Title == "on", "the question");
            if (t.W.Info.Visible) t.Answer("Allow");
            await Wait(400);
        }
        await Until(() => tab.Title == "on", "the camera");
        await t.Open("http://docs03.test/");
        await Wait(300);
        Check(tab.Keep.HasFlag(Why.Call));
        t.B.Manager.SleepNow(tab);
        await Wait(600);
        Same(tab.Level, Level.Live);
    }

    static async Task Pinned_download_and_chosen_sites_stay_awake(Tester t)
    {
        await t.Start();
        var a = await t.Open("http://docs03.test/");
        var b = await t.Open("http://docs09.test/");
        var c = await t.Open("http://docs15.test/");
        await t.Open("http://docs21.test/");
        a.Pinned = true;
        b.Downloads = 1;
        t.B.Settings.SetSite("docs15.test", "never_sleep", true);
        foreach (var x in (Tab[])[a, b, c]) { x.LastActive = -1e9; t.B.Manager.SleepNow(x); }
        t.B.Settings["live_tab_limit"] = 1.0;
        await Wait(900);
        Check(a.Level == Level.Live && b.Level == Level.Live && c.Level == Level.Live);
        b.Downloads = 0;
    }

    static async Task Result_of_a_sent_form_is_not_reloaded(Tester t)
    {
        await Page("/ask", "<title>ask</title><form method=post action='/thanks'><input name=a value=1><button id=b>send</button></form>");
        await Page("/thanks", "<title>thanks</title>done");
        await t.Start();
        var tab = await t.Open("http://a.test/ask");
        await Js(tab, "b.click()");
        await Until(() => tab.Title == "thanks", "the answer");
        await t.Open("http://docs03.test/");
        t.B.Manager.SleepNow(tab);
        await Wait(500);
        Check(tab.Awake && tab.Keep.HasFlag(Why.Posted));
    }

    static async Task Sleeping_lowers_memory(Tester t)
    {
        await t.Start();
        var tabs = new List<Tab>();
        foreach (var h in (string[])["dash02", "app05", "feed04", "dash08", "app11", "docs03"]) tabs.Add(await t.Open($"http://{h}.test/"));
        async Task<long> Total()
        {
            var done = false;
            t.B.Manager.Measure(() => done = true);
            await Until(() => done, "the figures", 5);
            return t.B.Manager.Snapshot.Total;
        }
        await Wait(500);
        var before = await Total();
        foreach (var x in tabs.Take(5)) await t.Sleep(x);
        await Wait(1500);
        var after = await Total();
        Check(after < before * 0.8, $"{before >> 20} MB before, {after >> 20} MB after");
        Check(t.B.Manager.GivenBack > 0);
    }

    static async Task Pausing_a_busy_tab_is_said_and_can_be_undone(Tester t)
    {
        // A worker, because the engine already slows down the timers of hidden pages.
        await Page("/busy", "<title>busy</title><script>new Worker(URL.createObjectURL(new Blob(['for(;;);'])))</script>");
        await t.Start(s => s["quiet_busy_tabs"] = true);
        var tab = await t.Open("http://a.test/busy");
        await t.Open("http://docs03.test/");
        t.B.Manager.Measure();
        await Wait(1200);
        t.B.Manager.Measure();
        await Until(() => tab.BusySince is not null, "the meter to see that it is busy", 8);
        tab.BusySince -= 60;
        t.B.Manager.Nudge();
        await Until(() => tab.Level == Level.Frozen, "the busy tab to be paused", 6);
        Check(t.W.Toast.Shown is not null && t.W.Toast.Text.Contains("busy"));
        t.W.Toast.Press();
        Check(tab.Level == Level.Live && tab.Keep.HasFlag(Why.Site));
    }

    static async Task Page_that_opened_a_log_in_window_waits_for_it(Tester t)
    {
        await Page("/login", "<title>shop</title><button id=b style='width:300px;height:200px' onclick=\"w=open('http://docs09.test/','x','width=400,height=300')\">log in</button>");
        await t.Start();
        var tab = await t.Open("http://a.test/login");
        await Click(tab, "b");
        await Until(() => t.B.Tabs.Count() == 2, "the small window", 8);
        var small = t.B.Tabs.First(x => x != tab);
        await Loaded(small);
        Check(tab.Keep.HasFlag(Why.Opener));
        Check(await Is(small, "!!window.opener"), "the two pages must be able to talk, or the log-in never ends");
        small.Window.CloseTab(small);
        Check(!tab.Keep.HasFlag(Why.Opener));
    }

    static async Task Back_and_forward_survive_a_sleep(Tester t)
    {
        await t.Start();
        var tab = await t.Open("http://docs03.test/");
        foreach (var n in (string[])["09", "15"])
        {
            tab.Load($"http://docs{n}.test/");
            await Until(() => tab.Host == $"docs{n}.test" && !tab.Loading && tab.Title.Length > 0, "the next page");
        }
        await Wait(200);
        tab.Back();
        await Until(() => tab.Host == "docs09.test" && !tab.Loading, "the page before");
        await t.Open("http://docs21.test/");
        await t.Sleep(tab);
        Check(tab.CanBack && tab.CanForward);
        t.W.ShowTab(tab);
        await Loaded(tab);
        await Wait(300);
        Check(tab.CanBack && tab.CanForward, "both ways are still open after waking");
        Same(tab.Trail().Stops.Count, 3);
        tab.Forward();
        await Until(() => tab.Host == "docs15.test" && !tab.Loading, "the page after");
        await Wait(300);
        Check(!tab.CanForward);
        tab.Back();
        await Until(() => tab.Host == "docs09.test" && !tab.Loading, "the page before again");
        await Wait(300);
        tab.Back();
        await Until(() => tab.Host == "docs03.test" && !tab.Loading, "the first page");
        await Wait(300);
        Check(!tab.CanBack && tab.CanForward);
        Same(tab.Trail().Stops.Count, 3);
    }
}
