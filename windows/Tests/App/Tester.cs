using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Bebrow.Kit;
using WebView2;

namespace Bebrow.Tests;

/// <summary>One Bebrow with an empty data folder, and hands to use it with.</summary>
sealed class Tester
{
    readonly List<string> _folders = [];
    public Browser B { get; internal set; } = null!;
    public string Folder { get; private set; } = "";
    public bool ErrorsExpected { get; set; }
    public bool Quit { get; private set; }

    public MainWindow W => B.Windows[0];
    public static TestSite Site => Runner.Site;
    public string Local => Site.Local;

    public string NewFolder(string what = "data")
    {
        var f = Path.Combine(Path.GetTempPath(), "bebrow-tests", $"{Guid.NewGuid().ToString("N")[..8]}-{what}");
        Directory.CreateDirectory(f);
        _folders.Add(f);
        return f;
    }

    /// <summary>The next start gets a folder of its own again.</summary>
    public void Forget() => Folder = "";

    // -- starting and stopping ----------------------------------------------------------------------------------

    /// <summary>Settings for tests: they decide themselves when tabs sleep.</summary>
    public static void Calm(Settings s)
    {
        s["freeze_minutes"] = s["discard_minutes"] = 500.0;
        s["quiet_busy_tabs"] = false;
        s["live_tab_limit"] = 50.0;
        s["battery_mode"] = "off";
        s["auto_update_lists"] = false;
        s["check_updates"] = false;
        s["welcomed"] = true;
    }

    public async Task Start(params string[] urls) => await Start(null, urls);
    public async Task Start(Action<Settings>? set, params string[] urls)
    {
        if (Folder.Length == 0) Folder = NewFolder();
        await StartIn(Folder, s => { Calm(s); set?.Invoke(s); }, urls);
    }

    public async Task StartIn(string folder, Action<Settings>? set, params string[] urls)
    {
        Folder = folder;
        Quit = false;
        B = new Browser(folder) { Ended = () => Quit = true };
        set?.Invoke(B.Settings);
        B.Start(urls, false);
        await Until(() => B.Engine.Ready && B.Blocker.Ready, "the engine and the lists", 30);
        ToFront();
    }

    /// <summary>Closes Bebrow the ordinary way and waits for the engine to let go of its files.</summary>
    public async Task Stop()
    {
        if (B is null || B.Quitting) return;
        var pids = new List<int>();
        if (B.Engine.Ready) { var done = false; B.Engine.Processes(l => { pids = [.. l.Select(p => p.Pid)]; done = true; }); for (var i = 0; i < 100 && !done; i++) await Task.Delay(50); }
        B.Quit();
        B.Engine.Reset();
        for (var i = 0; i < 200 && pids.Any(Alive); i++) await Task.Delay(25);
        foreach (var p in pids.Where(Alive)) Stop(p);
    }

    public static bool Alive(int pid)
    {
        try { using var p = System.Diagnostics.Process.GetProcessById(pid); return !p.HasExited; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }

    public static void Stop(int pid)
    {
        try { System.Diagnostics.Process.GetProcessById(pid).Kill(); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    public async Task End()
    {
        await Stop();
        foreach (var f in _folders)
            for (var i = 0; i < 20; i++)
                try { if (Directory.Exists(f)) Directory.Delete(f, true); break; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { await Task.Delay(100); }
    }

    // -- waiting and checking --------------------------------------------------------------------------------------

    public static async Task Until(Func<bool> ready, string what, double seconds = 10)
    {
        var end = Clock.Now + seconds;
        while (!ready())
        {
            if (Clock.Now > end) throw new Wrong("waited in vain for " + what);
            await Task.Delay(20);
        }
    }

    public static async Task Until(Func<Task<bool>> ready, string what, double seconds = 10)
    {
        var end = Clock.Now + seconds;
        while (!await ready())
        {
            if (Clock.Now > end) throw new Wrong("waited in vain for " + what);
            await Task.Delay(40);
        }
    }

    public static Task Wait(int ms) => Task.Delay(ms);

    public static void Check(bool right, string why = "", [CallerArgumentExpression(nameof(right))] string what = "")
    {
        if (!right) throw new Wrong(why.Length > 0 ? $"{why} ({what})" : what);
    }

    public static void Same<T>(T got, T wanted, string why = "", [CallerArgumentExpression(nameof(got))] string what = "")
    {
        if (!EqualityComparer<T>.Default.Equals(got, wanted)) throw new Wrong($"{what} is “{got}”, not “{wanted}”{(why.Length > 0 ? ": " + why : "")}");
    }

    // -- tabs and pages -----------------------------------------------------------------------------------------------

    public async Task<Tab> Open(string url, bool wait = true, bool background = false)
    {
        var w = W;
        Tab t;
        if (w.Current is { Blank: true } c && !background) (t = c).Load(url);
        else t = w.NewTab(url, background);
        if (wait) await Loaded(t);
        return t;
    }

    public static Task Loaded(Tab t) => Until(() => t.Problem is not null || (t.Page is not null && !t.Loading && t.Title.Length > 0), $"{t.Url} to load", 20);

    /// <summary>The value of a script in the page, as Json reads it.</summary>
    public static async Task<object?> Js(Tab t, string code)
    {
        if (t.Page is not { } p) throw new Wrong("the tab has no page");
        var done = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        p.Run(code, done.SetResult);
        if (await Task.WhenAny(done.Task, Task.Delay(8000)) != done.Task) throw new Wrong($"no answer to {code[..Math.Min(60, code.Length)]}");
        return Json.TryParse(await done.Task);
    }

    public static async Task<double> Num(Tab t, string code) => await Js(t, code) as double? ?? double.NaN;
    public static async Task<string> Str(Tab t, string code) => await Js(t, code) as string ?? "";
    public static async Task<bool> Is(Tab t, string code) => await Js(t, code) is true;

    public static async Task<JsonMap> Cdp(Tab t, string method, string json)
    {
        var done = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        t.Page!.Command(method, json, done.SetResult);
        if (await Task.WhenAny(done.Task, Task.Delay(8000)) != done.Task) throw new Wrong($"no answer to {method}");
        return Json.TryParse(await done.Task) as JsonMap ?? [];
    }

    /// <summary>A mouse click in the middle of an element. The engine takes it as one made by a person.</summary>
    public static async Task Click(Tab t, string element, string button = "left")
    {
        await Wait(100);
        var r = (JsonMap)Json.Parse(await Str(t, $"JSON.stringify({element}.getBoundingClientRect())"))!;
        var x = (r.Number("x") + Math.Min(r.Number("width"), 60) / 2).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var y = (r.Number("y") + Math.Min(r.Number("height"), 30) / 2).ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (var what in (string[])["mousePressed", "mouseReleased"])
            t.Page?.Command("Input.dispatchMouseEvent", $"{{\"type\":\"{what}\",\"x\":{x},\"y\":{y},\"button\":\"{button}\",\"clickCount\":1}}");
        await Wait(50);
    }

    /// <summary>Puts the keyboard into a field of the page and types there.</summary>
    public async Task Type(Tab t, string field, string text)
    {
        await Click(t, field);
        await Until(() => Is(t, $"document.activeElement==={field}"), "the keyboard to reach the field", 5);
        foreach (var c in text) await Cdp(t, "Input.dispatchKeyEvent", $"{{\"type\":\"char\",\"text\":{Json.Quote(c.ToString())}}}");
        await Until(async () => (await Str(t, $"{field}.value")).Contains(text), "the typed text", 5);
    }

    public async Task Sleep(Tab t)
    {
        B.Manager.SleepNow(t);
        await Until(() => !t.Awake, "the tab to sleep", 6);
    }

    public Task Apply() { B.Manager.Nudge(); return Wait(500); }

    // -- the window -----------------------------------------------------------------------------------------------------

    public string Question => W.Info.Visible ? W.Info.Name : "";
    public Task Asked(string part = "", double seconds = 8) => Until(() => W.Info.Visible && W.Info.Name.Contains(part), $"a question about {(part.Length > 0 ? part : "something")}", seconds);
    public void Answer(string button) => Press(W.Info, button);
    /// <summary>Yes to a page's question. Where the answer may be kept, the button says for how long.</summary>
    public void Allow() => Answer(W.Info.All.Any(e => e is TextButton && e.Name == "Allow") ? "Allow" : "Allow this time");
    public static void Press(Element within, string button) =>
        (within.All.FirstOrDefault(e => e is TextButton && e.Name == button) ?? throw new Wrong($"there is no button “{button}”, only {string.Join(", ", within.All.OfType<TextButton>().Select(b => b.Name))}")).Click();

    /// <summary>Windows lets a program come to the front only after someone used it, so press a key that does nothing.</summary>
    public void ToFront()
    {
        if (Win.GetForegroundWindow() == W.Hwnd) return;
        Send([new() { Type = 1, Key = 0x88 }, new() { Type = 1, Key = 0x88, Flags = 2 }]); // F-key 25, which nothing listens to
        W.Raise();
    }

    public unsafe void Focus()
    {
        ToFront();
        W.FocusPage();
    }

    /// <summary>A picture of the window as it is on the screen, page included.</summary>
    public string Shot(string file, bool wholeScreen = false)
    {
        var path = Path.Combine(Runner.Out, file + ".png");
        var r = wholeScreen || B is null || B.Windows.Count == 0 ? Floating.WorkArea(new(0, 0, 1, 1)) : W.Outside;
        if (!wholeScreen && B is { Windows.Count: > 0 }) Win.UpdateWindow(W.Hwnd);
        Picture(r, path);
        return path;
    }

    public static void Picture(Rect r, string path)
    {
        using var c = new Canvas();
        c.Resize(r.Width, r.Height, 1);
        var screen = Win.GetDC(0);
        Win.BitBlt(c.Dc, 0, 0, r.Width, r.Height, screen, r.Left, r.Top, 0x40CC0020);
        c.Save(path);
    }

    // -- keys and mouse of the computer ------------------------------------------------------------------------------------

    [StructLayout(LayoutKind.Explicit, Size = 40)]
    struct Input
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort Key; [FieldOffset(10)] public ushort Scan; [FieldOffset(12)] public uint Flags;
        [FieldOffset(8)] public int X; [FieldOffset(12)] public int Y; [FieldOffset(16)] public uint Data; [FieldOffset(20)] public uint MouseFlags;
    }
    [DllImport("user32")] static extern unsafe uint SendInput(uint n, Input* i, int size);
    [DllImport("user32")] static extern int SetCursorPos(int x, int y);

    /// <summary>Real key presses, as from a keyboard: "Ctrl+Shift+A", "Tab", "x".</summary>
    public static async Task Keys(params string[] all)
    {
        foreach (var k in all)
        {
            var parts = k.Split('+');
            var codes = parts.Select(p => (ushort)(p switch
            {
                "Ctrl" => 0x11, "Shift" => 0x10, "Alt" => 0x12, "Tab" => 9, "Enter" => 13, "Esc" => 27, "Space" => 32, "Left" => 0x25, "Up" => 0x26, "Right" => 0x27, "Down" => 0x28,
                "Home" => 0x24, "End" => 0x23, "Del" => 0x2E, "PageDown" => 0x22, "PageUp" => 0x21, "Plus" => 0xBB, "Dot" => 0xBE, _ when p.Length > 1 && p[0] == 'F' => 0x6F + int.Parse(p[1..]), _ => char.ToUpperInvariant(p[0]),
            })).ToArray();
            Send([.. codes.Select(c => new Input { Type = 1, Key = c, Flags = Extended(c) }), .. codes.Reverse().Select(c => new Input { Type = 1, Key = c, Flags = 2 | Extended(c) })]);
            await Wait(90);
        }
        static uint Extended(ushort c) => c is >= 0x21 and <= 0x2E ? 1u : 0;
    }

    /// <summary>The text in the clipboard.</summary>
    public static unsafe string Copied()
    {
        if (Win.OpenClipboard(0) == 0) return "busy";
        var h = Win.GetClipboardData(13);
        var text = h == 0 ? "" : new string((char*)Win.GlobalLock(h));
        if (h != 0) Win.GlobalUnlock(h);
        Win.CloseClipboard();
        return text;
    }

    static ushort Code(string key) => key switch { "Ctrl" => 0x11, "Shift" => 0x10, "Alt" => 0x12, _ => char.ToUpperInvariant(key[0]) };
    public static void KeyDown(string key) => Send([new() { Type = 1, Key = Code(key) }]);
    public static void KeyUp(string key) => Send([new() { Type = 1, Key = Code(key), Flags = 2 }]);
    public static void MouseDown() => Send([new() { MouseFlags = 2 }]);
    public static void MouseUp() => Send([new() { MouseFlags = 4 }]);

    static unsafe void Send(Input[] i) { fixed (Input* p = i) SendInput((uint)i.Length, p, sizeof(Input)); }

    [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetClassNameW(nint h, [Out] char[] s, int n);
    [DllImport("user32")] static extern bool GetGUIThreadInfo(uint thread, ref GuiInfo i);
    struct GuiInfo { public uint Size, Flags; public nint Active, Focus, Capture, Menu, Move, Caret; public int L, T, R, B; }
    /// <summary>The class of the window that gets the keys now.</summary>
    public static string KeyboardIn()
    {
        var i = new GuiInfo();
        i.Size = (uint)Marshal.SizeOf<GuiInfo>();
        if (!GetGUIThreadInfo(0, ref i) || i.Focus == 0) return "nothing";
        var name = new char[100];
        return new string(name, 0, GetClassNameW(i.Focus, name, 100));
    }

    public static async Task MouseTo(int x, int y) { SetCursorPos(x, y); await Wait(60); }
    /// <summary>All four parts at once: on a title bar, Windows holds up this program for half a second after the first.</summary>
    public static async Task DoubleClick(int x, int y)
    {
        await MouseTo(x, y);
        Send([new() { MouseFlags = 2 }, new() { MouseFlags = 4 }, new() { MouseFlags = 2 }, new() { MouseFlags = 4 }]);
        await Wait(80);
    }
    public static async Task MiddleClick(int x, int y)
    {
        await MouseTo(x, y);
        Send([new() { MouseFlags = 0x20 }]);
        await Wait(40);
        Send([new() { MouseFlags = 0x40 }]);
        await Wait(80);
    }
    public static async Task MouseClick(int x, int y, bool right = false, int hold = 40)
    {
        await MouseTo(x, y);
        Send([new() { MouseFlags = right ? 8u : 2u }]);
        if (hold > 0) await Wait(hold);
        Send([new() { MouseFlags = right ? 0x10u : 4u }]);
        await Wait(80);
    }

    public async Task MouseClick(Element e, bool right = false)
    {
        var r = e.Surface!.ToScreen(e.Box);
        await MouseClick((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2, right);
    }
}
