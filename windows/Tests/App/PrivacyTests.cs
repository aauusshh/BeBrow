using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Bebrow.Kit;
using static Bebrow.Tests.Tester;

namespace Bebrow.Tests;

/// <summary>What pages may not do, and what must not be kept.</summary>
static class PrivacyTests
{
    static Task Page(string path, string body, string type = "text/html; charset=utf-8") => Site.Page(path, body, type);

    public static void All()
    {
        Runner.Add(Page_processes_are_sandboxed);
        Runner.Add(Switches_never_weaken_the_engine);
        Runner.Add(Private_window_leaves_nothing);
        Runner.Add(History_is_recorded);
        Runner.Add(Camera_needs_a_yes);
        Runner.Add(Location_asks);
        Runner.Add(Notifications_ask);
        Runner.Add(Bad_certificate_cannot_be_passed);
        Runner.Add(Sites_learn_which_look_was_chosen);
        Runner.Add(Page_without_a_background_is_readable_in_the_dark);
        Runner.Add(Page_from_this_computer_cannot_read_other_files);
        Runner.Add(Links_to_other_programs_ask_first);
        Runner.Add(Copy_buttons_work_but_reading_the_clipboard_asks);
        Runner.Add(Server_that_asks_for_a_name_and_password);
        Runner.Add(Password_is_hidden_while_it_is_typed);
        Runner.Add(Popups_need_a_click);
        Runner.Add(Web_pages_cannot_open_or_read_Bebrows_own_pages);
        Runner.Add(Clearing_data_clears_it);
        Runner.Add(Protection_against_dangerous_sites_follows_the_switch);
    }

    [DllImport("advapi32")] static extern int OpenProcessToken(nint p, uint access, out nint token);
    [DllImport("advapi32")] static extern unsafe int GetTokenInformation(nint token, int what, void* to, uint n, out uint got);
    [DllImport("advapi32")] static extern unsafe uint* GetSidSubAuthority(void* sid, uint n);
    [DllImport("advapi32")] static extern unsafe byte* GetSidSubAuthorityCount(void* sid);

    static unsafe (uint Level, bool Container) Trust(int pid)
    {
        var h = Win.OpenProcess(0x1000, 0, (uint)pid);
        Check(h != 0 && OpenProcessToken(h, 8, out _) != 0, "the process can be looked at");
        OpenProcessToken(h, 8, out var token);
        byte* b = stackalloc byte[256];
        Check(GetTokenInformation(token, 25, b, 256, out _) != 0); // integrity level
        var sid = *(void**)b;
        var level = *GetSidSubAuthority(sid, (uint)(*GetSidSubAuthorityCount(sid) - 1));
        int container;
        GetTokenInformation(token, 29, &container, 4, out _);
        Win.CloseHandle(token);
        Win.CloseHandle(h);
        return (level, container != 0);
    }

    static async Task Page_processes_are_sandboxed(Tester t)
    {
        await t.Start();
        var tab = await t.Open("http://docs03.test/");
        await Until(() => tab.Cost.Pid != 0, "the process to be known");
        var (level, container) = Trust(tab.Cost.Pid);
        Check(level < 0x1000 || container, $"a page runs with integrity level 0x{level:X}"); // below "low" is "untrusted"
    }

    static async Task Switches_never_weaken_the_engine(Tester t)
    {
        await t.Start();
        foreach (var mode in (string[])["auto", "on", "off"])
        {
            t.B.Settings["hardware_acceleration"] = mode;
            t.B.Settings["sound_needs_click"] = mode == "on";
            foreach (var bad in (string[])["no-sandbox", "disable-web-security", "ignore-certificate", "disable-features", "disable-site-isolation", "allow-running-insecure", "user-agent", "remote-debugging", "disable-gpu-sandbox"])
                Check(!Engine.Arguments(t.B.Settings).Contains(bad, StringComparison.OrdinalIgnoreCase), bad);
        }
    }

    static async Task Private_window_leaves_nothing(Tester t)
    {
        await t.Start();
        await t.Open("http://docs03.test/");
        var w = t.B.NewWindow(true, ["http://docs09.test/"]);
        var x = w.Current!;
        await Loaded(x);
        Check(x.Page!.Private);
        await Js(x, "document.cookie='secret=1';localStorage.k='v';1");
        Check((await Str(x, "document.cookie")).Contains("secret"));
        t.B.SaveSession();
        Check(!File.ReadAllText(Path.Combine(t.Folder, "session", "session.json")).Contains("docs09"));
        w.CloseTab(x);
        t.B.WindowClosing(w);
        await Wait(500);
        Check(!t.B.Library.History().Any(e => e.Url.Contains("docs09")));
        var tab = await t.Open("http://docs09.test/");
        Same(await Str(tab, "document.cookie+(localStorage.k||'')"), "");
    }

    static async Task History_is_recorded(Tester t)
    {
        await t.Start();
        var tab = await t.Open("http://docs09.test/");
        await Wait(300);
        var all = t.B.Library.History();
        Same(all.Count, 1);
        Same(all[0].Url, "http://docs09.test/");
        Same(all[0].Title, tab.Title);
    }

    static async Task Camera_needs_a_yes(Tester t)
    {
        await Page("/ask-cam", "<title>x</title><script>navigator.mediaDevices.getUserMedia({video:true}).then(()=>document.title='yes',()=>document.title='no')</script>");
        await t.Start();
        var tab = await t.Open(t.Local + "/ask-cam");
        await t.Asked("camera");
        await Wait(300);
        Same(tab.Title, "x", "nothing may happen before the answer");
        t.Answer("Block");
        await Until(() => tab.Title == "no", "the page to be refused", 5);
    }

    static async Task Asks(Tester t, string what, string word)
    {
        await Page("/ask2", $"<title>x</title><button id=b style='width:300px;height:200px' onclick='{what}'>ask</button>");
        await t.Start();
        var tab = await t.Open(t.Local + "/ask2");
        await Click(tab, "b");
        await t.Asked(word);
    }
    static Task Location_asks(Tester t) => Asks(t, "navigator.geolocation.getCurrentPosition(()=>0,()=>0)", "location");
    static Task Notifications_ask(Tester t) => Asks(t, "Notification.requestPermission()", "notifications");

    static async Task Bad_certificate_cannot_be_passed(Tester t)
    {
        using var key = RSA.Create(2048);
        var ask = new CertificateRequest("CN=wrong.example", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var made = ask.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(2));
        using var cert = X509CertificateLoader.LoadPkcs12(made.Export(X509ContentType.Pkcs12), null);
        var served = 0;
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        _ = Task.Run(async () =>
        {
            while (true)
            {
                var next = await l.AcceptTcpClientAsync();
                _ = Task.Run(() => Serve(next));
            }
            async Task Serve(TcpClient next)
            {
                using var c = next;
                try
                {
                    await using var s = new SslStream(c.GetStream());
                    await s.AuthenticateAsServerAsync(cert);
                    if (await s.ReadAsync(new byte[100]) > 0) served++;
                }
                catch (Exception e) when (e is IOException or AuthenticationException_ or System.Security.Authentication.AuthenticationException) { }
            }
        });
        await t.Start();
        var tab = await t.Open("http://docs03.test/");
        t.W.OpenUrl($"https://127.0.0.1:{((IPEndPoint)l.LocalEndpoint).Port}/");
        await Until(() => tab.Problem is not null, "the warning", 12);
        Check(tab.Problem!.Text.StartsWith("127.0.0.1 ", StringComparison.Ordinal) && t.W.Address.Box.Text.Contains("127.0.0.1"), $"it names the site that failed: {tab.Problem.Text} / {t.W.Address.Box.Text}");
        Check(tab.Problem.Text.Contains("for another site") || tab.Problem.Text.Contains("nobody this computer trusts"), tab.Problem.Text);
        Same(tab.Problem!.Kind, "certificate");
        Check(t.W.Notice.Visible);
        Check(!t.W.Notice.All.OfType<TextButton>().Any(b => b.Showing && b.Name.Contains("continue", StringComparison.OrdinalIgnoreCase)));
        Same(served, 0, "nothing may be sent to a server that is not who it says");
        l.Stop();
    }
    sealed class AuthenticationException_ : Exception;

    static async Task Sites_learn_which_look_was_chosen(Tester t)
    {
        await Page("/look", "<title>look</title>");
        await t.Start(s => s["theme"] = "dark");
        var tab = await t.Open("http://a.test/look");
        const string dark = "matchMedia('(prefers-color-scheme: dark)').matches";
        Check(await Is(tab, dark));
        t.B.Settings["theme"] = "light";
        await Until(async () => !await Is(tab, dark), "the page to follow", 5);
    }

    [DllImport("user32")] static extern nint GetDC(nint h);
    [DllImport("user32")] static extern int ReleaseDC(nint h, nint dc);
    [DllImport("gdi32")] static extern uint GetPixel(nint dc, int x, int y);

    static async Task Page_without_a_background_is_readable_in_the_dark(Tester t)
    {
        await Page("/bare", "<title>bare</title><p>Dark text on whatever is behind it.");
        await Page("/dark", "<title>dark</title><meta name=color-scheme content=dark><p>Light text.");
        await t.Start(s => s["theme"] = "dark");
        uint Behind()
        {
            var r = t.W.ToScreen(t.W.Area);
            var dc = GetDC(0);
            var c = GetPixel(dc, (r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2);
            ReleaseDC(0, dc);
            return c & 0xFF;
        }
        Check(Behind() < 60, $"an empty tab is dark, not {Behind()}");
        await t.Open("http://a.test/bare");
        await Until(() => Behind() > 250, "a white ground", 5);
        var second = await t.Open("http://a.test/dark");
        await Until(() => Behind() < 60, "a dark ground for a page that asks for it", 5);
        await t.Sleep(t.W.Tabs[0]);
        t.W.ShowTab(t.W.Tabs[0]);
        await Until(() => Behind() > 250, "a white ground after sleeping", 8);
        t.B.Settings["theme"] = "light";
        await Wait(700);
        t.B.Settings["theme"] = "dark"; // while the page is open
        await Wait(1200);
        Check(Behind() > 250, $"the ground stays white when the look changes, not {Behind()}");
    }

    static async Task Page_from_this_computer_cannot_read_other_files(Tester t)
    {
        var folder = t.NewFolder("files");
        File.WriteAllText(Path.Combine(folder, "a.html"), """
            <title>local</title><img id=p src=pic.svg><iframe id=f src=secret.txt></iframe><script>
            out='waiting';x=new XMLHttpRequest();x.onload=()=>out='read '+x.responseText;x.onerror=()=>out='refused';
            try{x.open('GET','secret.txt');x.send()}catch(e){out='refused'}
            frame=()=>{try{return f.contentDocument.body.innerText}catch(e){return ''}}</script>
            """);
        File.WriteAllText(Path.Combine(folder, "secret.txt"), "SECRET");
        File.WriteAllText(Path.Combine(folder, "pic.svg"), "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"/>");
        await t.Start();
        var tab = await t.Open(new Uri(Path.Combine(folder, "a.html")).AbsoluteUri);
        await Until(async () => await Str(tab, "out") != "waiting", "the page's try", 8);
        Same(await Str(tab, "out"), "refused");
        Check(!(await Str(tab, "frame()")).Contains("SECRET"));
        Same(await Num(tab, "p.naturalWidth"), 10, "its own pictures are shown");
    }

    static async Task Links_to_other_programs_ask_first(Tester t)
    {
        using var root = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Classes\bebrowtest");
        root.SetValue("URL Protocol", "");
        using (var c = root.CreateSubKey(@"shell\open\command")) c.SetValue("", "cmd.exe /c exit");
        await Page("/mail", "<title>mail</title><a id=a href='bebrowtest:ann@x.test' style='display:block;width:300px;height:80px'>write</a>");
        await t.Start();
        var tab = await t.Open("http://a.test/mail");
        await Click(tab, "a");
        await t.Asked("wants to open", 5);
        t.Answer("Cancel");
        Check(!t.W.Info.Visible);
        await Click(tab, "a");
        await t.Asked("wants to open", 5);
        t.Answer("Cancel");
        await Click(tab, "a");
        await t.Asked("wants to open", 5);
        tab.Load("http://docs03.test/");
        await Loaded(tab);
        Check(!t.W.Info.Visible, "the question of the page before is still there");
        await Js(tab, "navigator.geolocation.getCurrentPosition(()=>0,()=>0);1");
        tab.Load("http://a.test/mail");
        await Until(() => tab.Title == "mail" && !tab.Loading, "the page before");
        Check(!t.W.Info.Visible && tab.Questions.Count == 0, "the question for the location is still there");
        await Js(tab, "a.href='nosuchprogram:x';1");
        await Click(tab, "a");
        await Until(() => t.W.Toast.Text.Contains("No program"), "word that nothing opens such links", 5);
        Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\bebrowtest", false);
    }

    static async Task Copy_buttons_work_but_reading_the_clipboard_asks(Tester t)
    {
        await Page("/copy", "<title>copy</title><button id=b style='width:300px;height:80px'>x</button><button id=c style='width:300px;height:80px;display:block'>y</button><script>said='';" +
            "b.onclick=()=>navigator.clipboard.writeText('from the page').then(()=>said='wrote',e=>said=e.name);c.onclick=()=>navigator.clipboard.readText().then(t=>said='read '+t,e=>said=e.name)</script>");
        await t.Start();
        var tab = await t.Open(t.Local + "/copy");
        t.Focus();
        await Wait(400);
        await Click(tab, "b");
        await Until(async () => (await Str(tab, "said")).Length > 0, "the copy", 5);
        Same(await Str(tab, "said"), "wrote");
        Check(!t.W.Info.Visible);
        await Js(tab, "said='';1");
        await Click(tab, "c");
        await t.Asked("copied", 5);
        Same(await Str(tab, "said"), "");
    }

    static async Task Server_that_asks_for_a_name_and_password(Tester t)
    {
        await Site.Page("/kitchen", "<title>kitchen</title>welcome", login: "ann:tea time");
        var right = "Basic " + Convert.ToBase64String("ann:tea time"u8);
        await t.Start();
        var tab = await t.Open(t.Local + "/kitchen", false);
        await Until(() => t.W.Asking is not null, "the question", 8);
        Press(t.W.Asking!.Root, "Cancel");
        await Wait(700);
        Check(!(await Site.Logins()).Contains(right), "nothing may be sent after Cancel");
        Check(t.W.Asking is null, "Cancel must not lead straight to the next question");
        tab.Load(t.Local + "/kitchen");
        await Until(() => t.W.Asking is not null, "the question", 8);
        var boxes = t.W.Asking!.Root.All.OfType<TextBox>().ToList();
        (boxes[0].Text, boxes[1].Text) = ("ann", "tea time");
        Press(t.W.Asking.Root, "Log in");
        await Until(() => tab.Title == "kitchen", "the page behind the log-in", 8);
        await t.Stop();
        foreach (var f in Directory.GetFiles(t.Folder, "*", SearchOption.TopDirectoryOnly).Concat(Directory.GetFiles(Path.Combine(t.Folder, "session"))))
            Check(!Encoding.Latin1.GetString(File.ReadAllBytes(f)).Contains("tea time"), f);
    }

    /// <summary>Two passwords of the same length look the same, two names do not, and copying gives nothing away.</summary>
    static async Task Password_is_hidden_while_it_is_typed(Tester t)
    {
        await Site.Page("/shed", "<title>shed</title>welcome", login: "ann:tea time");
        await t.Start();
        await t.Open(t.Local + "/shed", false);
        await Until(() => t.W.Asking is not null, "the question", 8);
        var boxes = t.W.Asking!.Root.All.OfType<TextBox>().ToList();
        async Task<byte[]> Looks(TextBox box, string text)
        {
            box.Text = "";
            box.TakeFocus();
            foreach (var c in text) Win.SendMessageW(box.Edit, 0x102, c, 0);
            Same(box.Text, text);
            box.SelectAll();
            Win.SendMessageW(box.Edit, 0x301, 0, 0); // copy
            Win.SetFocus(t.W.Asking!.Hwnd); // no caret and nothing marked in the picture
            await Wait(300);
            var file = Path.Combine(Runner.Out, $"{box.Name}-{text}.png");
            Tester.Picture(Place(box.Edit), file);
            return File.ReadAllBytes(file);
        }
        static unsafe Rect Place(nint h) { Rect r; Win.GetWindowRect(h, &r); return r; }
        static unsafe string Copied()
        {
            if (Win.OpenClipboard(0) == 0) return "busy";
            var h = Win.GetClipboardData(13);
            var text = h == 0 ? "" : new string((char*)Win.GlobalLock(h));
            if (h != 0) Win.GlobalUnlock(h);
            Win.CloseClipboard();
            return text;
        }
        Win.Copy(t.W.Hwnd, "before");
        var (narrow, wide) = (await Looks(boxes[1], "iiiiiiii"), await Looks(boxes[1], "WWWWWWWW"));
        Same(Copied(), "before");
        Check(Enumerable.SequenceEqual(narrow, wide), "the letters of a password can be told apart on the screen");
        Check(!Enumerable.SequenceEqual(await Looks(boxes[0], "iiiiiiii"), await Looks(boxes[0], "WWWWWWWW")), "the pictures show what is typed");
        Press(t.W.Asking.Root, "Cancel");
    }

    static async Task Popups_need_a_click(Tester t)
    {
        await Page("/pop", "<title>pop</title><script>setTimeout(()=>open('http://b.test/x'),200)</script>");
        await t.Start();
        await t.Open("http://a.test/pop");
        await Wait(1000);
        Same(t.B.Tabs.Count(), 1);
    }

    static async Task Web_pages_cannot_open_or_read_Bebrows_own_pages(Tester t)
    {
        await Page("/evil", "<title>evil</title><a id=a href='bebrow://settings' style='display:block;width:300px;height:60px'>x</a><iframe id=f src='bebrow://settings'></iframe>" +
            "<script>said='';fetch('bebrow://settings/api',{method:'POST',body:'{\"do\":\"settings\"}'}).then(r=>r.text()).then(x=>said='read '+x,e=>said='refused')</script>");
        await t.Start();
        var tab = await t.Open("http://a.test/evil");
        await Until(async () => (await Str(tab, "said")).Length > 0, "the answer", 5);
        Check(!(await Str(tab, "said")).Contains("values"), await Str(tab, "said"));
        await Js(tab, "location='bebrow://settings';1");
        await Wait(700);
        Same(tab.Host, "a.test");
        await Click(tab, "a");
        await Wait(700);
        Same(tab.Host, "a.test");
        await Js(tab, "open('bebrow://settings');1");
        await Wait(500);
        Check(!t.B.Tabs.Any(x => x.Internal));
    }

    static async Task Clearing_data_clears_it(Tester t)
    {
        await t.Start();
        var tab = await t.Open("http://docs09.test/");
        await Js(tab, "document.cookie='keep=1;max-age=9999';localStorage.k='v';1");
        await Wait(300);
        Same(t.B.Library.History().Count, 1);
        var done = false;
        t.B.ClearData(true, true, true, false, 0, all => done = all);
        await Until(() => done, "the clearing", 15);
        Same(t.B.Library.History().Count, 0);
        tab.Reload();
        await Wait(200);
        await Loaded(tab);
        Same(await Str(tab, "document.cookie+(localStorage.k||'')"), "");
    }

    static async Task Protection_against_dangerous_sites_follows_the_switch(Tester t)
    {
        await t.Start();
        var tab = await t.Open("http://docs03.test/");
        Check(tab.Page!.Reputation, "on unless the person switches it off");
        t.B.Settings["smartscreen"] = false;
        await Wait(200);
        Check(!tab.Page.Reputation);
    }
}
