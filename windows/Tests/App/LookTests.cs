using System.Runtime.InteropServices;
using Bebrow.Kit;
using static Bebrow.Tests.Tester;

namespace Bebrow.Tests;

/// <summary>How it looks, from 100% to 200%, and how it works without a mouse or without eyes.</summary>
static class LookTests
{
    public static void All()
    {
        Runner.Add(Tab_strip_fits_any_number_of_tabs);
        Runner.Add(Upper_edge_of_a_maximised_window_belongs_to_the_tabs);
        Runner.Add(Upper_edge_of_a_window_still_resizes_and_moves_it);
        Runner.Add(Edges_belong_to_the_tabs_down_the_side);
        Runner.Add(Live_tabs_are_chosen_where_people_look);
        Runner.Add(Every_button_has_a_name);
        Runner.Add(Keyboard_reaches_everything_in_the_window);
        Runner.Add(Screen_readers_see_the_tabs);
        Runner.Add(Pictures_of_the_window);
        Runner.Add(Contrast_themes_are_followed);
        Runner.Add(Larger_text_makes_the_window_larger);
        Runner.Add(Text_never_runs_out_of_its_button);
    }

    static async Task Tab_strip_fits_any_number_of_tabs(Tester t)
    {
        await t.Start();
        var had = 1;
        foreach (var count in (int[])[1, 6, 14, 40])
        {
            for (; had < count; had++) t.W.RestoreTab(new JsonMap { ["url"] = $"http://docs{had:00}.test/", ["title"] = $"Document {had}" });
            t.W.ShowTab(t.W.Tabs[count / 2]);
            await Wait(150);
            var boxes = t.W.Strip.Kids.OfType<TabElement>().Select(e => e.Box).ToList();
            Same(boxes.Count, count);
            var seen = boxes.Where(b => !b.Empty).ToList();
            Check(seen.Zip(seen.Skip(1)).All(p => p.First.Right <= p.Second.Left), "tabs must not overlap");
            var front = boxes[count / 2];
            Check(!front.Empty && front.Left >= 0 && front.Right <= t.W.Client.Width, "the tab in front must be in view");
            var hidden = boxes.Count(b => b.Empty);
            Check(t.W.Strip.AllButton.Showing == hidden > 0 && (hidden == 0 || t.W.Strip.AllButton.Box.Right < t.W.Client.Width - t.W.S(130)), $"{hidden} tabs out of view, button at {t.W.Strip.AllButton.Box}");
            t.Shot($"strip-{count}");
        }
        // A page that has just been made asks for the keyboard, which would close the list.
        await Loaded(t.W.Current!);
        await Wait(300);
        t.W.Strip.AllButton.Click();
        await Wait(300);
        t.Shot("all-tabs");
        Check(t.W.Panel is TabSearch, "the button lists the tabs");
        t.W.CloseFlyout();
    }

    static async Task Every_button_has_a_name(Tester t)
    {
        await t.Start();
        await t.Open("http://docs03.test/");
        t.W.ToggleCosts();
        await Wait(300);
        void Look(Surface s)
        {
            foreach (var e in s.Root.All.Where(e => e.Showing && e.Role is Role.Button or Role.CheckBox or Role.Radio or Role.Tab or Role.Link or Role.MenuItem or Role.ListItem))
                Check(e.Name.Length > 0, $"a {e.Role} without a name in {s.GetType().Name}, {e.GetType().Name}");
        }
        Look(t.W);
        Look(t.W.Panel!);
        t.W.CloseFlyout();
        t.W.MainMenu();
        await Wait(200);
        Look(Menu.Open!);
        Menu.Open!.CloseAll();
    }

    static async Task Keyboard_reaches_everything_in_the_window(Tester t)
    {
        await t.Start();
        await t.Open("http://docs03.test/");
        await t.Open("http://docs09.test/");
        t.ToFront();
        await Wait(300);
        await Keys("Ctrl+L");
        await Until(() => t.W.Address.Box.HasFocus, "the address field", 5);
        var seen = new HashSet<string>();
        for (var i = 0; i < 30; i++)
        {
            await Keys("Tab");
            if (t.W.FocusElement is { } e) seen.Add(e.Name);
        }
        foreach (var name in (string[])["Back", "Reload", "Downloads", "Menu"])
            Check(seen.Any(s => s.StartsWith(name)) || name == "Back", $"{name} cannot be reached; reached: {string.Join(", ", seen)}");
        await Keys("Ctrl+L", "F6");
        await Until(() => t.W.FocusElement is TabElement, "the tabs by F6", 5);
        t.Shot("focus-on-tab");
        await Keys("Left");
        Check(t.W.FocusElement is TabElement { Tab.Host: "docs03.test" }, "arrow keys move between tabs");
        await Keys("Enter");
        await Until(() => t.W.Current!.Host == "docs03.test", "the chosen tab", 5);
    }

    // What a screen reader sees, read through the same interface that Narrator uses.
    readonly record struct Seen(int Type, string Name, string Status, bool Selected, bool Focusable, bool Value);

    static unsafe List<Seen> Read(nint window)
    {
        var got = new List<Seen>();
        Guid cls = new("ff48dba4-60ef-4201-aa87-54103eef594e"), iid = new("30cbe57d-d9d0-452a-ab13-7ac5ac4825ee"); // CUIAutomation, IUIAutomation
        void* u, root, any, all;
        Check(Win.CoCreateInstance(&cls, null, 1, &iid, &u) >= 0, "Windows' accessibility service starts");
        var t = *(void***)u;
        ((delegate* unmanaged[Stdcall]<void*, nint, void**, int>)t[6])(u, window, &root); // ElementFromHandle
        ((delegate* unmanaged[Stdcall]<void*, void**, int>)t[21])(u, &any); // CreateTrueCondition
        ((delegate* unmanaged[Stdcall]<void*, int, void*, void**, int>)(*(void***)root)[6])(root, 4, any, &all); // FindAll among descendants
        int n;
        ((delegate* unmanaged[Stdcall]<void*, int*, int>)(*(void***)all)[3])(all, &n);
        for (var i = 0; i < n; i++)
        {
            void* one;
            ((delegate* unmanaged[Stdcall]<void*, int, void**, int>)(*(void***)all)[4])(all, i, &one);
            var e = one;
            var v = *(void***)e;
            int type, focusable;
            ((delegate* unmanaged[Stdcall]<void*, int*, int>)v[21])(e, &type);
            ((delegate* unmanaged[Stdcall]<void*, int*, int>)v[27])(e, &focusable);
            string Text(int slot)
            {
                char* s = null;
                ((delegate* unmanaged[Stdcall]<void*, char**, int>)v[slot])(e, &s);
                var r = s is null ? "" : new string(s);
                Marshal.FreeBSTR((nint)s);
                return r;
            }
            bool Flag(int property)
            {
                long* x = stackalloc long[3];
                x[0] = 0;
                ((delegate* unmanaged[Stdcall]<void*, int, void*, int>)v[10])(e, property, x);
                return (short)x[0] == 11 && (short)x[1] != 0;
            }
            got.Add(new(type - 50000, Text(23), Text(42), Flag(30079), focusable != 0, Flag(30043)));
            Marshal.Release((nint)e);
        }
        return got;
    }

    static async Task Screen_readers_see_the_tabs(Tester t)
    {
        await t.Start();
        await t.Open("http://docs03.test/");
        await t.Open("http://docs09.test/");
        await Wait(300);
        var h = t.W.Hwnd;
        var all = await Task.Run(() => Read(h));
        File.WriteAllLines(Path.Combine(Runner.Out, "screen-reader.txt"), all.Select(e => e.ToString()));
        const int button = 0, edit = 4, tab = 18, item = 19;
        Check(all.Any(e => e.Type == tab), "the strip is a list of tabs");
        var tabs = all.Where(e => e.Type == item).ToList();
        Same(tabs.Count, 2);
        Check(!tabs[0].Selected && tabs[1].Selected, "which tab is in front is said");
        Check(tabs.All(e => e.Name.Length > 3 && e.Focusable));
        Check(all.Any(e => e.Type == edit && e.Name.Contains("ddress")), "the address field has a name");
        foreach (var b in (string[])["Back", "Forward", "Reload", "Downloads", "Menu", "New tab", "Close"]) Check(all.Any(e => e.Type == button && e.Name.StartsWith(b)), b);
        Check(all.Count(e => e.Type is 30 or 20 or 25) > 3, "the page itself can be read too"); // document, text, pane
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct ContrastInfo { public int Size, Flags; public nint Scheme; }
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int SystemParametersInfoW(uint what, int n, ref ContrastInfo p, uint flags);

    /// <summary>Changes the whole Windows, so only on a machine nobody works on.</summary>
    static void ContrastTheme(bool on)
    {
        var i = new ContrastInfo { Size = Marshal.SizeOf<ContrastInfo>() };
        SystemParametersInfoW(0x42, i.Size, ref i, 0);
        i.Flags = on ? i.Flags | 1 : i.Flags & ~1;
        SystemParametersInfoW(0x43, i.Size, ref i, 2);
    }

    static async Task Contrast_themes_are_followed(Tester t)
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") is null) return;
        await t.Start();
        await t.Open("http://docs03.test/");
        var slept = await t.Open("http://news06.test/");
        await t.Open("http://shop07.test/");
        await t.Sleep(slept);
        var usual = t.W.Look;
        try
        {
            ContrastTheme(true);
            await Until(() => t.W.Look.Contrast, "BeBrow to follow", 8);
            await Wait(2500);
            t.ToFront();
            await Wait(500);
            var p = t.W.Look;
            foreach (var (name, ink) in ((string, uint)[])[("text", p.Ink), ("soft text", p.Soft), ("lines", p.Line), ("the mark", p.Accent), ("the lines of the tabs", p.Meter), ("warnings", p.Warn)])
                Check(Contrast(ink, p.Surface) >= 4.5, $"{name}: only {Contrast(ink, p.Surface):0.0} to 1");
            t.Shot("contrast", true);
            t.W.ToggleCosts();
            await Wait(500);
            t.Shot("contrast-costs", true);
            t.W.CloseFlyout();
            t.W.OpenInternal("settings");
            await Wait(1500);
            t.Shot("contrast-settings", true);
        }
        finally { ContrastTheme(false); }
        await Until(() => t.W.Look == usual, "the usual look to come back", 8);
        await Wait(1500);
        t.Shot("contrast-off");
    }

    static double Contrast(uint a, uint b)
    {
        static double L(uint c)
        {
            static double Part(uint v) { var x = v / 255.0; return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
            return 0.2126 * Part(c >> 16 & 0xFF) + 0.7152 * Part(c >> 8 & 0xFF) + 0.0722 * Part(c & 0xFF);
        }
        var (x, y) = (L(a), L(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    static async Task Larger_text_makes_the_window_larger(Tester t)
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") is null) return;
        using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Accessibility");
        try
        {
            k.SetValue("TextScaleFactor", 140);
            await t.Start();
            await t.Open("http://docs03.test/");
            await t.Open("http://news06.test/");
            Same(t.W.S(100), (int)Math.Round(140 * Win.GetDpiForWindow(t.W.Hwnd) / 96.0), "sizes follow");
            await Wait(500);
            t.Shot("text-140");
            t.W.MainMenu();
            await Wait(400);
            t.Shot("text-140-menu", true);
            Menu.Open?.CloseAll();
        }
        finally { k.DeleteValue("TextScaleFactor", false); }
    }

    static async Task Pictures_of_the_window(Tester t)
    {
        await t.Start();
        await t.Open("http://docs03.test/");
        var second = await t.Open("http://news06.test/");
        await t.Open("http://shop07.test/");
        var slept = await t.Open("http://dash08.test/");
        await t.Open("http://app11.test/");
        foreach (var x in t.W.Tabs) for (var i = 0; i < 3; i++) t.B.Library.AddVisit(x.Url, x.Title); // sites that are opened often
        await t.Sleep(second);
        t.W.ShowTab(slept);
        var done = false;
        t.B.Manager.Measure(() => done = true);
        await Until(() => done, "figures", 5);
        await MouseTo(5, 5);
        await Wait(700);
        t.Shot("window-light");
        t.W.ToggleCosts();
        await Wait(700);
        t.Shot("costs-light", true);
        t.W.CloseFlyout();
        t.W.MainMenu();
        await Wait(400);
        t.Shot("menu-light", true);
        Menu.Open?.CloseAll();
        t.W.NewTab();
        await Wait(500);
        t.Shot("newtab-light");
        t.B.Settings["theme"] = "dark";
        await Wait(500);
        t.Shot("newtab-dark");
        t.W.OpenInternal("settings");
        await Wait(1200);
        t.Shot("settings-dark");
        t.W.ShowTab(slept);
        await Wait(500);
        t.Shot("window-dark");
        t.B.Settings["tab_layout"] = "side";
        await Wait(600);
        t.Shot("side-dark");
        t.B.Settings["theme"] = "light";
        await Wait(600);
        t.Shot("side-light");
        t.B.Settings["tab_layout"] = "top";
        t.W.OpenInternal("settings/about");
        await Wait(700);
        t.Shot("about");
        t.W.OpenInternal("settings/privacy");
        await Wait(1200);
        t.Shot("settings-light");
        var p = t.B.NewWindow(true);
        await Wait(700);
        t.Shot("private", true);
        t.B.WindowClosing(p);
        await Wait(300);
    }

    static nint Part(MainWindow w, int x, int y)
    {
        var p = w.ToScreen(x, y);
        return Win.SendMessageW(w.Hwnd, 0x84, 0, (nint)((p.Y << 16) | (p.X & 0xFFFF)));
    }

    static async Task<List<Tab>> Four(Tester t)
    {
        foreach (var n in (string[])["03", "05", "07", "09"]) await t.Open($"http://docs{n}.test/");
        await Wait(300);
        return [.. t.W.Tabs];
    }

    static async Task Upper_edge_of_a_maximised_window_belongs_to_the_tabs(Tester t)
    {
        await t.Start();
        var (w, tabs) = (t.W, await Four(t));
        Win.ShowWindow(w.Hwnd, 3);
        await Until(() => Win.IsZoomed(w.Hwnd) != 0, "the maximised window", 5);
        await Wait(500);
        int Middle(Tab x) => w.Strip.For(x)!.Box is var b ? w.ToScreen(b.Left + b.Width / 2, 0).X : 0;
        var top = w.ToScreen(0, 0).Y;
        Same(top, 0); // the first row of the screen
        async Task Shows(Tab x, string why) => await Until(() => w.Current == x, why, 3);

        foreach (var y in (int[])[0, 1, 3, 5, 6])
        {
            await MouseClick(Middle(tabs[0]), y);
            await Shows(tabs[0], $"the first tab after a click {y} rows from the top");
            await MouseClick(Middle(tabs[2]), y);
            await Shows(tabs[2], $"the third tab after a click {y} rows from the top");
        }
        Check(w.HotElement == w.Strip.For(tabs[2]), "the tab under the mouse is lit");
        t.Shot("edge-maximised", true);

        // The corner of the screen is the first tab, and the place above a close mark is the tab and not the mark.
        await MouseClick(w.ToScreen(0, 0).X, 0);
        await Shows(tabs[0], "the first tab after a click into the corner");
        var second = w.ToScreen(w.Strip.For(tabs[1])!.Box);
        await MouseClick(second.Right - w.S(16), 0);
        await Shows(tabs[1], "the second tab after a click above its close mark");
        Same(w.Tabs.Count, 4);

        // The other buttons of the mouse, and the other things in the row.
        await MouseClick(Middle(tabs[3]), 0, true);
        await Until(() => Menu.Open is not null, "the menu of the tab", 5);
        Menu.Open!.CloseAll();
        await Wait(200);
        await MiddleClick(Middle(tabs[3]), 0);
        await Until(() => w.Tabs.Count == 3, "the tab to close", 5);
        var add = w.ToScreen(w.Strip.NewButton.Box);
        await MouseClick((add.Left + add.Right) / 2, 0);
        await Until(() => w.Tabs.Count == 4 && w.Current!.Blank, "the new tab", 5);
        var right = w.Client.Right;
        Same(Part(w, right - 1, 0), (nint)20);
        Same(Part(w, right - w.S(46) - 1, 0), (nint)9);
        Same(Part(w, right - 2 * w.S(46) - 1, 0), (nint)8);

        // Dragging from the first row moves the tab.
        var from = w.ToScreen(w.Strip.For(tabs[0])!.Box);
        await MouseTo((from.Left + from.Right) / 2, 0);
        MouseDown();
        await Wait(60);
        await MouseTo((from.Left + from.Right) / 2 + w.S(20), 0);
        await MouseTo(from.Right + from.Width * 3 / 4, 0);
        MouseUp();
        await Wait(200);
        Same(w.Tabs.IndexOf(tabs[0]), 1);
        Check(Win.IsZoomed(w.Hwnd) != 0, "the window stayed maximised");

        // The empty part is still the title bar: two quick clicks make the window small again.
        var empty = right - 3 * w.S(46) - w.S(10);
        Same(Part(w, empty, 0), (nint)2);
        await DoubleClick(w.ToScreen(empty, 0).X, 0);
        await Until(() => Win.IsZoomed(w.Hwnd) == 0, "the window in its ordinary size", 5);
    }

    static async Task Upper_edge_of_a_window_still_resizes_and_moves_it(Tester t)
    {
        await t.Start();
        var (w, tabs) = (t.W, await Four(t));
        unsafe { Win.SetWindowPos(w.Hwnd, 0, 40, 60, 900, 600, 0x14); }
        await Wait(300);
        var before = w.Outside;
        int Middle(Tab x) => w.Strip.For(x)!.Box is var b ? w.ToScreen(b.Left + b.Width / 2, 0).X : 0;

        // Every row above the tab switches to it, the ones that resize too, and the window stays as it is.
        for (var y = 0; y < w.S(8); y++)
            foreach (var x in (Tab[])[tabs[0], tabs[2]])
            {
                await MouseClick(Middle(x), before.Top + y);
                await Until(() => w.Current == x, $"the tab after a click {y} rows from the top", 3);
            }
        Check(w.Outside.Equals(before), "a click does not move or resize the window");
        await MouseClick(Middle(tabs[1]), before.Top, true);
        await Until(() => Menu.Open is not null, "the menu of the tab", 5);
        Menu.Open!.CloseAll();
        await Wait(200);
        await MiddleClick(Middle(tabs[1]), before.Top);
        await Until(() => w.Tabs.Count == 3, "the tab to close", 5);
        await MouseClick(w.ToScreen(w.Strip.NewButton.Box).Left + w.S(12), before.Top);
        await Until(() => w.Tabs.Count == 4 && w.Current!.Blank, "the new tab", 5);
        Check(w.Outside.Equals(before), "nor do the other buttons");

        async Task Pull(int x, int y, int dx, int dy)
        {
            await MouseTo(x, y);
            MouseDown();
            await Wait(80);
            for (var i = 1; i <= 4; i++) await MouseTo(x + dx * i / 4, y + dy * i / 4);
            MouseUp();
            await Wait(250);
        }
        // Pulling the edge resizes, over a tab as well as beside the tabs, and changes no tab.
        var shown = w.Current;
        await Pull(Middle(tabs[0]), before.Top, 0, 40);
        Check(Math.Abs(w.Outside.Top - before.Top - 40) <= 2 && w.Outside.Bottom == before.Bottom, $"the edge moved over a tab: {before.Top} to {w.Outside.Top}");
        Same(w.Current, shown);
        var free = w.Client.Right - 3 * w.S(46) - w.S(10);
        await Pull(w.ToScreen(free, 0).X, w.Outside.Top, 0, -40);
        Check(Math.Abs(w.Outside.Top - before.Top) <= 2 && w.Outside.Bottom == before.Bottom, "the edge moved beside the tabs");
        // Pulling the empty part moves the window.
        var at = w.Outside;
        await Pull(w.ToScreen(free, 0).X, at.Top + w.S(20), 30, 25);
        Check(w.Outside.Width == at.Width && w.Outside.Height == at.Height && Math.Abs(w.Outside.Left - at.Left - 30) <= 2 && Math.Abs(w.Outside.Top - at.Top - 25) <= 2, "the window moved");
        Same(Part(w, w.Client.Right - w.S(20), w.S(4)), (nint)20);
    }

    static async Task Edges_belong_to_the_tabs_down_the_side(Tester t)
    {
        await t.Start(s => s["tab_layout"] = "side");
        var (w, tabs) = (t.W, await Four(t));
        Win.ShowWindow(w.Hwnd, 3);
        await Wait(600);
        foreach (var x in (Tab[])[tabs[0], tabs[2]])
        {
            var b = w.ToScreen(w.Strip.For(x)!.Box);
            await MouseClick(w.ToScreen(0, 0).X, (b.Top + b.Bottom) / 2);
            await Until(() => w.Current == x, "the tab after a click at the left edge of the screen", 3);
        }
        var menu = w.ToScreen(w.Root.All.First(e => e.Name == "Menu").Box);
        await MouseClick((menu.Left + menu.Right) / 2, 0);
        await Until(() => Menu.Open is not null, "the menu after a click above its button", 5);
        Menu.Open!.CloseAll();
        await Wait(200);
        Same(Part(w, ((Element)w.Address).Box.Left + w.S(80), 0), (nint)2);
        t.Shot("edge-side", true);
    }

    static async Task Live_tabs_are_chosen_where_people_look(Tester t)
    {
        var asked = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powershell", "-NoProfile -Command (Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory") { RedirectStandardOutput = true, UseShellExecute = false })!;
        var bytes = double.Parse(asked.StandardOutput.ReadToEnd().Trim());
        Console.WriteLine($"This computer has {bytes / (1L << 30):0.00} GB, so {Settings.FitsHere} tabs");
        Same(Settings.FitsHere, Settings.Fitting(bytes));

        // At the first start.
        await t.Start(s => { s["live_tabs"] = "auto"; s["welcomed"] = false; });
        var (w, s) = (t.W, t.B.Settings);
        await Until(() => w.NewPage.Welcome.Visible, "the first start", 5);
        async Task Pick(TextButton b, string words)
        {
            await t.MouseClick(b);
            await Until(() => Menu.Open is not null, "the menu", 5);
            await Wait(200);
            Menu.Open!.Root.All.First(e => e.Name == words).Click();
            await Until(() => Menu.Open is null, "the choice", 5);
            await Wait(100);
        }
        TextButton Button(Element root) => root.All.OfType<TextButton>().First(b => b.Drops);
        Same(Button(w.NewPage).Name, $"Fits this computer: {Settings.FitsHere}");
        Same(t.B.Manager.Rules.LiveLimit, Settings.FitsHere);
        await Wait(300);
        t.Shot("first-start");
        await t.MouseClick(Button(w.NewPage));
        await Until(() => Menu.Open is not null, "the menu", 5);
        await Wait(300);
        t.Shot("first-start-menu", true);
        Menu.Open!.CloseAll();
        await Pick(Button(w.NewPage), "No limit");
        Same((s.Text("live_tabs"), Button(w.NewPage).Name), ("all", "No limit"));

        // Without a limit, tabs that were not used for a minute stay. With one, the oldest go.
        var tabs = new List<Tab>();
        foreach (var n in (string[])["03", "05", "07", "09", "11", "13", "15", "17"]) tabs.Add(await t.Open($"http://docs{n}.test/"));
        for (var i = 0; i < 7; i++) tabs[i].LastActive = Clock.Now - 60 + i;
        await Wait(6500);
        Same(t.B.Manager.AwakeCount, 8);

        // In the list of what tabs cost.
        w.ToggleCosts();
        await Wait(700);
        t.Shot("costs-limit", true);
        await Pick(Button(w.Panel!.Root), "5 tabs");
        Same((s.Text("live_tabs"), s.LiveLimit, Button(w.Panel!.Root).Name), ("number", 5, "5 tabs"));
        await Until(() => t.B.Manager.AwakeCount == 5, "the three oldest to sleep", 8);
        Check(!tabs[0].Awake && !tabs[1].Awake && !tabs[2].Awake && tabs[3].Awake);
        w.CloseFlyout();

        // In the settings.
        w.OpenInternal("settings/tabs");
        await Until(() => w.Current!.Page is not null && !w.Current.Loading && w.Current.Title == "Settings", "the settings", 10);
        await Until(async () => await Js(w.Current!, "document.querySelectorAll('.pair select').length") is 1.0, "the page to be drawn", 5);
        Same(await Js(w.Current!, "document.querySelector('.pair select').value+' '+document.querySelector('.pair input').value+' '+document.querySelector('.pair input').hidden"), "number 5 false");
        t.Shot("settings-tabs");
        await Js(w.Current!, "(()=>{const i=document.querySelector('.pair input');i.value=7;i.dispatchEvent(new Event('change'))})()");
        await Until(() => s.LiveLimit == 7, "my own number", 3);
        await Js(w.Current!, "(()=>{const i=document.querySelector('.pair select');i.value='auto';i.dispatchEvent(new Event('change'))})()");
        await Until(() => s.LiveLimit == Settings.FitsHere, "the number that fits", 3);
        Same(await Js(w.Current!, "getComputedStyle(document.querySelector('.pair input')).display"), "none");
    }

    static async Task Text_never_runs_out_of_its_button(Tester t)
    {
        await t.Start();
        await t.Open("http://docs03.test/");
        t.W.Info.Ask("A question that is long enough to need more than one line in a narrow window, as some of them are.", [("Close tab", () => { }), ("Keep it open", () => { })]);
        foreach (var width in (int[])[420, 640, 1000])
        {
            unsafe { Win.SetWindowPos(t.W.Hwnd, 0, 40, 20, width, 600, 0x14); }
            await Wait(250);
            foreach (var b in t.W.Info.All.OfType<TextButton>())
            {
                Check(b.Box.Width >= b.Wants(t.W.Canvas), $"“{b.Name}” is cut off at {width}");
                Check(t.W.Info.Box.Has(b.Box.Left, b.Box.Top) && t.W.Info.Box.Has(b.Box.Right - 1, b.Box.Bottom - 1), $"“{b.Name}” lies outside the message at {width}");
            }
            t.Shot($"narrow-{width}");
        }
    }
}
