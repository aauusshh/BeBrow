using System.Globalization;

namespace Bebrow.Connecting;

/// <summary>One tab, as far as a connected app gets to it.</summary>
public interface IPage
{
    /// <summary>The address as the engine knows it.</summary>
    string Url { get; }
    bool Loading { get; }
    bool Gone { get; }
    /// <summary>Why there is no page to see, such as a connection that failed. "" when there is one.</summary>
    string Trouble { get; }
    /// <summary>One command to the engine. "" when it failed.</summary>
    Task<string> Command(string method, JsonMap with);
    void Go(string url);
    /// <summary>back, forward or reload. False when there is nothing to go to.</summary>
    bool Turn(string way);
    /// <summary>While the app acts, a page gets no downloads, no permissions and no other programs out of it.</summary>
    bool Acting { get; set; }
    /// <summary>With <see cref="Acting"/>: a file that the page saves now is let through, because the person said that it may.</summary>
    bool Saving { get; set; }
    /// <summary>With <see cref="Acting"/>: whether a question of the page with these words, OK and Cancel, gets an OK. Null for never.</summary>
    Func<string, bool>? Agrees { get; set; }
    /// <summary>What the engine says the next time this happens in the tab. "" when that is not waited for any more.</summary>
    Task<string> Next(string method, CancellationToken stop);
    /// <summary>What was refused since the last call, in words, or "".</summary>
    string Refused();
    /// <summary>The page would lose something typed in it, so BeBrow did not leave it for the app. Asked once.</summary>
    bool Stays();
    /// <summary>What the page said in a small window of its own while the app acted, and nobody had to answer. Asked once.</summary>
    string Heard();
}

/// <summary>Eyes and hands in one tab: the page script, and a mouse and a keyboard that the engine moves.
/// Everything that acts is decided before it gets here.</summary>
public sealed class Hands(IPage page, string script, Rules rules)
{
    /// <summary>Set anew for every call.</summary>
    public CancellationToken Stop { get; set; }
    CancellationToken stop => Stop;
    public IPage Page => page;
    /// <summary>Longest wait for a page to come to rest, in milliseconds.</summary>
    public int Patience { get; set; } = 8000;
    int _world;

    static string N(double d) => d.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>Asks the page script something. It lives in a world of its own that is made again after every new page.</summary>
    public async Task<object?> Ask(string expression)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            stop.ThrowIfCancellationRequested();
            if (page.Gone) throw new Ended("The tab was closed.");
            if (_world == 0)
            {
                var tree = Json.TryParse(await page.Command("Page.getFrameTree", [])) as JsonMap;
                if (tree?.Map("frameTree")?.Map("frame")?.Text("id") is not { Length: > 0 } frame) return null;
                var made = Json.TryParse(await page.Command("Page.createIsolatedWorld", new() { ["frameId"] = frame, ["worldName"] = "bebrow" })) as JsonMap;
                if (made is null || (_world = (int)made.Number("executionContextId")) == 0) return null;
                await Evaluate(script);
            }
            var (ok, value) = await Evaluate(expression);
            if (ok) return value;
            _world = 0;
        }
        return null;
    }

    async Task<(bool Ok, object? Value)> Evaluate(string expression)
    {
        var a = Json.TryParse(await page.Command("Runtime.evaluate", new() { ["expression"] = expression, ["contextId"] = _world, ["returnByValue"] = true, ["timeout"] = 9000 })) as JsonMap;
        if (a is null || a.ContainsKey("exceptionDetails")) return (false, null);
        var r = a.Map("result");
        return (true, r is not null && r.TryGetValue("value", out var v) ? v : null);
    }

    public async Task<Outline?> Look()
    {
        // The address is taken before and after: a page that changes in between is read again.
        for (var i = 0; i < 3; i++)
        {
            var url = page.Url;
            var said = await Ask("JSON.stringify(eyes.look(1500000))") as string;
            if (page.Url != url && !Guard.SameSite(page.Url, url)) { _world = 0; continue; }
            if (said is not null) return Outline.Read(said, page.Url, rules);
            await Task.Delay(300, stop);
        }
        return null;
    }

    /// <summary>Where a control can be pressed right now.</summary>
    /// <summary>What lay over the last control that could not be reached: its first words, and the numbers of its buttons.</summary>
    public (string Name, List<int> Inside, string Frame) Over { get; private set; } = ("", [], "");

    (Control?, double, double, string) Note(JsonMap m)
    {
        Over = m.Map("by") is { } by ? (Guard.Plain(by.Text("n")), [.. by.List("rs").OfType<double>().Select(r => (int)r)], Guard.Plain(by.Text("f"))) : ("", [], "");
        return (m.ContainsKey("r") ? Control.From(m) : null, m.Number("x"), m.Number("y"), m.Text("why"));
    }

    /// <param name="to">Where to scroll it: "" only into sight, "middle" away from bars at the top and bottom, "high" away from a notice in a lower corner.</param>
    public async Task<(Control? Control, double X, double Y, string Why)> Aim(int r, string to = "") =>
        await Ask($"eyes.aim({r}, {(to.Length > 0 ? $"'{to}'" : "true")})") is JsonMap m
            ? Note(m)
            : (null, 0, 0, "gone");

    /// <summary>The same once it can be reached and has stopped moving. Right after loading, pages push things around, lay
    /// something over them for a moment and put others in their place.</summary>
    public async Task<(Control? Control, double X, double Y, string Why)> Still(int r, int patience = 2500)
    {
        var last = await Aim(r);
        var under = 0;
        for (var until = Environment.TickCount64 + patience; last.Control is not null && Environment.TickCount64 < until;)
        {
            await Task.Delay(90, stop);
            var now = await Aim(r, last.Why != "covered" ? "" : ++under is > 5 and < 11 ? "high" : "middle");
            if (now.Control is null || (now.Why.Length == 0 && last.Why.Length == 0 && Math.Abs(now.X - last.X) < 1 && Math.Abs(now.Y - last.Y) < 1)) return now;
            last = now;
        }
        return last;
    }

    async Task Mouse(string type, double x, double y, bool press = false) =>
        await page.Command("Input.dispatchMouseEvent", new() { ["type"] = type, ["x"] = x, ["y"] = y, ["button"] = press ? "left" : "none", ["buttons"] = type == "mousePressed" ? 1 : 0, ["clickCount"] = press ? 1 : 0 });

    /// <summary>Moves the mouse there, looks where it really is, and only then presses. When it says false, nothing was pressed.</summary>
    public async Task<bool> Press(int r, double x, double y)
    {
        double wx = x, wy = y;
        for (var i = 0; i < 3; i++)
        {
            await Ask($"eyes.arrived({r})");
            await Mouse("mouseMoved", wx, wy);
            JsonMap? at = null;
            // A page that is still busy hears of the mouse a little later.
            for (var wait = 0; wait < 8 && (at = await Ask($"eyes.arrived({r})") as JsonMap) is not null && at.Flag("none"); wait++) await Task.Delay(40, stop);
            if (at is null) return false;
            if (at.Flag("none")) { wx += .5; continue; }
            if (at.Flag("on") && Math.Abs(at.Number("x") - x) < 6 && Math.Abs(at.Number("y") - y) < 6)
            {
                stop.ThrowIfCancellationRequested();
                await Mouse("mousePressed", wx, wy, true);
                await Mouse("mouseReleased", wx, wy, true);
                return true;
            }
            // On a zoomed page the engine may count in other units than the page does.
            if (at.Number("x") > 1 && at.Number("y") > 1) (wx, wy) = (wx * x / at.Number("x"), wy * y / at.Number("y"));
        }
        return false;
    }

    /// <summary>What lies under this place of the window. A control, or a plain spot without a name.</summary>
    public async Task<Control?> At(double x, double y) => await Ask($"eyes.at({N(x)}, {N(y)})") is JsonMap m && m.ContainsKey("r") ? Control.From(m) : null;
    /// <summary>What has the keyboard.</summary>
    public async Task<Control?> Focused() => await Ask("eyes.focused()") is JsonMap m ? Control.From(m) : null;
    public async Task Hover(double x, double y) => await Mouse("mouseMoved", x, y);

    static readonly string[] Set = ["date", "time", "datetime-local", "month", "week", "color", "range"];

    /// <summary>Types into a field that was clicked. Says "" or why not.</summary>
    /// <returns>Whether it may help to try once more: the page had put another field in its place, or lost the words.</returns>
    public async Task<(string Bad, bool Again)> Type(Control c, string text, bool add)
    {
        if (await Ask($"eyes.ready({c.Ref})") is not JsonMap m) return ("The field is gone.", true);
        if (m.Text("why") is { Length: > 0 }) return ("The field does not take the keyboard.", true);
        // A page can turn a harmless field into one for passwords while it is being clicked.
        if (m.Text("t") != c.Type) return ("The field changed. Nothing was typed.", false);
        if (Set.Contains(c.Type)) return (await Ask($"eyes.put({c.Ref}, {Json.Quote(text)})") is true ? "" : "The field did not take this value.", false);
        await Ask($"eyes.clear({c.Ref}, {(add ? "true" : "false")})");
        if (text.Length > 0) await page.Command("Input.insertText", new() { ["text"] = text });
        else if (!add) await Key("Backspace");
        await Task.Delay(60, stop);
        return await Kept(c.Ref, text) ? ("", false) : ("The page did not keep what was typed.", true);
    }

    /// <summary>The field that opened over this one when it was clicked, and has the keyboard now.</summary>
    public async Task<Control?> Instead(int r) => await Ask($"eyes.instead({r})") is JsonMap m ? Control.From(m) : null;

    /// <summary>Whether what was typed still stands in the field.</summary>
    public async Task<bool> Kept(int r, string text) => await Ask($"eyes.kept({r}, {Json.Quote(text)})") is true;

    static readonly Dictionary<string, int> Codes = new()
    {
        ["Enter"] = 13, ["Tab"] = 9, ["Escape"] = 27, ["Backspace"] = 8, ["Delete"] = 46, ["Space"] = 32, ["ArrowLeft"] = 37, ["ArrowUp"] = 38, ["ArrowRight"] = 39, ["ArrowDown"] = 40,
        ["PageUp"] = 33, ["PageDown"] = 34, ["End"] = 35, ["Home"] = 36,
    };

    /// <summary>Presses one key, like Escape, a or Ctrl+Shift+K. False when there is no such key.</summary>
    public async Task<bool> Key(string key)
    {
        var parts = key.Split('+');
        var name = key.EndsWith("++", StringComparison.Ordinal) || key == "+" ? "+" : parts[^1];
        var held = 0;
        foreach (var p in parts[..^1])
            if (p.Length > 0) held |= p switch { "Alt" => 1, "Ctrl" or "Control" => 2, "Shift" => 8, _ => 16 };
        if (held >= 16) return false;
        if (!Codes.TryGetValue(name, out var code))
        {
            if (name.Length != 1) return false;
            code = char.ToUpperInvariant(name[0]) is var u and (>= 'A' and <= 'Z' or >= '0' and <= '9') ? u : 0;
        }
        var text = name switch { "Enter" => "\r", "Space" => " ", { Length: 1 } => name, _ => "" };
        foreach (var type in (string[])["keyDown", "keyUp"])
            await page.Command("Input.dispatchKeyEvent", new()
            {
                ["type"] = type, ["key"] = name == "Space" ? " " : name, ["code"] = name.Length > 1 ? name : code is >= 'A' and <= 'Z' ? "Key" + (char)code : code is >= '0' and <= '9' ? "Digit" + (char)code : "",
                ["windowsVirtualKeyCode"] = code, ["modifiers"] = held, ["text"] = type == "keyDown" && (held & 3) == 0 ? text : "",
            });
        return true;
    }

    public async Task<bool> Choose(int r, string option) => await Ask($"eyes.choose({r}, {Json.Quote(option)})") is true;
    /// <summary>Marks a control, or with a place only that place.</summary>
    public async Task Point(int r, (double X, double Y)? at = null) => await Ask(at is { } p ? $"eyes.point({r}, {N(p.X)}, {N(p.Y)})" : $"eyes.point({r})");
    public async Task Unpoint() { if (!page.Gone && _world != 0) await Ask("eyes.unpoint()"); }
    public async Task<double> Scroll(double pages) => await Ask($"eyes.scroll({N(pages * .85)})") as double? ?? 0;
    /// <summary>Which loading of the page is there now.</summary>
    public async Task<string> Doc() => await Ask("eyes.doc") as string ?? "";

    /// <summary>A picture of what the window shows, or of one control, as JPEG. A picture costs by its size, so it is kept small.</summary>
    /// <returns>The picture, and how many of its points make one of the page.</returns>
    public async Task<(string Data, double Scale, double Left, double Top, int Wide, int High)> Picture(int r)
    {
        if (await Ask($"eyes.view({r})") is not JsonMap v || v.Number("w") < 1 || v.Number("h") < 1) return ("", 1, 0, 0, 0, 0);
        double w = v.Number("w"), h = v.Number("h"), dense = Math.Max(.1, v.Number("dense", 1));
        var scale = r > 0 ? Math.Min(2, 800 / Math.Max(w, h)) : Math.Min(1, 1000 / Math.Max(w, h));
        var a = Json.TryParse(await page.Command("Page.captureScreenshot", new()
        {
            ["format"] = "jpeg", ["quality"] = 60, ["optimizeForSpeed"] = true,
            ["clip"] = new JsonMap { ["x"] = v.Number("x") + v.Number("sx"), ["y"] = v.Number("y") + v.Number("sy"), ["width"] = w, ["height"] = h, ["scale"] = scale / dense },
        })) as JsonMap;
        return (a?.Text("data") ?? "", scale, v.Number("x"), v.Number("y"), (int)Math.Round(w * scale), (int)Math.Round(h * scale));
    }

    /// <summary>What a person sees around a control. See <see cref="Guard.Covers"/>.</summary>
    public async Task<Around> Around(int r) => await Ask($"eyes.around({r})") is JsonMap m ? new(Guard.Plain(m.Text("t")), [.. m.List("b").OfType<string>().Select(Guard.Plain)], m.Flag("sure")) : new("", [], false);

    // -- files ---------------------------------------------------------------------------------------------------------------

    /// <summary>Does a step after which the page may ask for a file. No window opens for that, but the engine's number of the field
    /// comes back, and whether it takes several. 0 when the page asked for none.</summary>
    /// <param name="wait">How many milliseconds the page has for it once the step is done.</param>
    public async Task<(int Field, bool Several)> Choosing(Func<Task> step, int wait)
    {
        await page.Command("Page.enable", []);
        await page.Command("Page.setInterceptFileChooserDialog", new() { ["enabled"] = true });
        using var over = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var asks = page.Next("Page.fileChooserOpened", over.Token);
        try
        {
            await step();
            if (!asks.IsCompleted) await Task.WhenAny(asks, Task.Delay(wait, stop));
            return asks.IsCompleted && Json.TryParse(await asks) is JsonMap m ? ((int)m.Number("backendNodeId"), m.Text("mode") == "selectMultiple") : (0, false);
        }
        finally
        {
            over.Cancel();
            if (!page.Gone) await page.Command("Page.setInterceptFileChooserDialog", new() { ["enabled"] = false });
        }
    }

    static JsonList List(IEnumerable<string> paths) { var l = new JsonList(); l.AddRange(paths); return l; }

    /// <summary>Gives files to the field the page asked for.</summary>
    public async Task<bool> Give(int field, IEnumerable<string> paths) => (await page.Command("DOM.setFileInputFiles", new() { ["files"] = List(paths), ["backendNodeId"] = (double)field })).Length > 0;

    /// <summary>Gives files to a field on the page. Says "" or why not.</summary>
    public async Task<string> Fill(int r, string[] paths)
    {
        if (await Ask($"eyes.takes({r})") is not string takes) return "The field is gone.";
        if (takes == "folder") return "That field takes a whole folder, and BeBrow gives single files only.";
        if (takes == "one" && paths.Length > 1) return "That field takes one file only.";
        // The files go to the element itself, so it is asked for as it is and not as a value.
        var a = Json.TryParse(await page.Command("Runtime.evaluate", new() { ["expression"] = $"eyes.element({r})", ["contextId"] = _world })) as JsonMap;
        if (a?.Map("result")?.Text("objectId") is not { Length: > 0 } id) return "The field is gone.";
        return (await page.Command("DOM.setFileInputFiles", new() { ["files"] = List(paths), ["objectId"] = id })).Length > 0 ? "" : "The field did not take the file.";
    }

    /// <summary>Waits until the page has loaded and stopped changing, or until patience runs out. A page whose text is still
    /// arriving gets more of it, as half a page is a wrong answer.</summary>
    public async Task Settle()
    {
        // The first page after a start can take long to begin at all.
        for (var i = 0; i < 300 && page.Loading && page.Url is "" or "about:blank" && !page.Gone; i++) await Task.Delay(100, stop);
        await Task.Delay(Math.Min(120, Patience), stop);
        var half = false;
        var idle = 0; // how long it only turned a wheel
        var bare = false; // only the menu is there so far
        for (var waited = 120; waited < (half || bare ? 3 * Patience : Patience); waited += 100)
        {
            if (page.Gone) throw new Ended("The tab was closed.");
            var m = await Ask("eyes.calm()") as JsonMap;
            if (!page.Loading && m is not null && m.Flag("ready") && m.Number("still") >= 300 && !(bare = m.Flag("bare")) && (!m.Flag("busy") || (idle += 100) > 2500)) return;
            half = m is not null && !m.Flag("ready") && m.Number("still") < 4000;
            await Task.Delay(100, stop);
        }
    }
}

/// <summary>Why a call cannot go on, in words for the app that made it.</summary>
public class Ended(string why) : Exception(why);

/// <summary>The control is not what it was a moment ago, and nothing was pressed.</summary>
public sealed class Changed() : Ended("The page changed before the click, so nothing was clicked.");
