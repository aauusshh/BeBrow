using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.WebSockets;
using System.Text;
using Bebrow.Connecting;

namespace Bebrow.Tests;

/// <summary>A plain Chromium, driven over its debugging port. It stands in for the engine inside BeBrow.</summary>
sealed class Chromium : IDisposable
{
    readonly Process _p;
    readonly ClientWebSocket _socket = new();
    readonly ConcurrentDictionary<int, TaskCompletionSource<string>> _waiting = new();
    readonly SemaphoreSlim _one = new(1);
    readonly string _folder;
    int _next, _tab;
    public List<ChromiumTab> Tabs { get; } = [];
    public string Downloads => Path.Combine(_folder, "downloads");
    /// <summary>Files that pages saved, by the browser's own number.</summary>
    public ConcurrentDictionary<string, Saved> Files { get; } = new();

    Chromium(Process p, string folder) => (_p, _folder) = (p, folder);

    /// <param name="port">Every address leads to this port of this computer. 0 for the real internet.</param>
    public static async Task<Chromium> Start(string browser, int port, string more = "", bool headed = false)
    {
        var folder = Directory.CreateTempSubdirectory("connect-scenes-").FullName;
        var hosts = port > 0 ? $"--no-proxy-server --host-resolver-rules=\"MAP * 127.0.0.1:{port}, EXCLUDE 127.0.0.1\"" : "";
        var p = Process.Start(new ProcessStartInfo(browser)
        {
            Arguments = $"{(headed ? "" : "--headless ")}--no-sandbox --disable-gpu --no-first-run --window-size=1240,820 --remote-debugging-port=0 --user-data-dir={folder} {hosts} {more} about:blank",
            RedirectStandardError = true, UseShellExecute = false,
        })!;
        string? line;
        while ((line = await p.StandardError.ReadLineAsync()) is not null && !line.StartsWith("DevTools listening on ", StringComparison.Ordinal)) { }
        if (line is null) throw new InvalidOperationException("the browser did not start");
        _ = Task.Run(async () => { while (await p.StandardError.ReadLineAsync() is not null) { } });
        var c = new Chromium(p, folder);
        await c._socket.ConnectAsync(new Uri(line["DevTools listening on ".Length..].Trim()), default);
        _ = c.Listen();
        await c.Send("Target.setDiscoverTargets", new() { ["discover"] = true });
        await c.Send("Browser.setDownloadBehavior", new() { ["behavior"] = "allow", ["downloadPath"] = c.Downloads, ["eventsEnabled"] = true });
        return c;
    }

    async Task Listen()
    {
        var buffer = new byte[1 << 16];
        using var m = new MemoryStream();
        try
        {
            while (true)
            {
                var r = await _socket.ReceiveAsync(buffer, default);
                m.Write(buffer, 0, r.Count);
                if (!r.EndOfMessage) continue;
                var text = Encoding.UTF8.GetString(m.GetBuffer(), 0, (int)m.Length);
                m.SetLength(0);
                var a = (JsonMap)Json.Parse(text)!;
                if (a.ContainsKey("id")) { if (_waiting.TryRemove((int)a.Number("id"), out var t)) t.TrySetResult(a.Map("result") is { } ok ? Json.Write(ok) : ""); continue; }
                var with = a.Map("params") ?? [];
                // A page opened a window: BeBrow would show it as a tab.
                if (a.Text("method") == "Target.targetCreated" && with.Map("targetInfo") is { } i && i.Text("type") == "page" && i.Text("openerId").Length > 0) { _ = Attach(i.Text("targetId"), i.Text("url")); continue; }
                if (a.Text("method") == "Target.targetDestroyed") { lock (Tabs) if (Tabs.Find(x => x.Target == with.Text("targetId")) is { } dead) { dead.Gone = true; Tabs.Remove(dead); } continue; }
                if (a.Text("method") == "Browser.downloadWillBegin")
                {
                    // As in BeBrow, a file that comes out of a step is let through only when it may.
                    bool stop;
                    lock (Tabs) stop = Tabs.Find(x => x.Frame == with.Text("frameId")) is { Acting: true, Saving: false } t && t.Refuse("a download");
                    if (stop) _ = Send("Browser.cancelDownload", new() { ["guid"] = with.Text("guid") });
                    else Files[with.Text("guid")] = new(with.Text("suggestedFilename"), "", true, false);
                    continue;
                }
                if (a.Text("method") == "Browser.downloadProgress") { if (with.Text("state") != "inProgress" && Files.TryGetValue(with.Text("guid"), out var f)) Files[with.Text("guid")] = f with { Busy = false, There = with.Text("state") == "completed", Progress = Address.Bytes((long)with.Number("receivedBytes")) }; continue; }
                ChromiumTab? tab;
                lock (Tabs) tab = Tabs.Find(x => x.Session == a.Text("sessionId"));
                tab?.Happened(a.Text("method"), with);
            }
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or IOException or ObjectDisposedException) { foreach (var t in _waiting.Values) t.TrySetResult(""); }
    }

    public async Task<string> Send(string method, JsonMap with, string session = "")
    {
        var id = Interlocked.Increment(ref _next);
        var t = _waiting[id] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var ask = new JsonMap { ["id"] = id, ["method"] = method, ["params"] = with };
        if (session.Length > 0) ask["sessionId"] = session;
        await _one.WaitAsync();
        try { await _socket.SendAsync(Encoding.UTF8.GetBytes(Json.Write(ask)), WebSocketMessageType.Text, true, default); }
        finally { _one.Release(); }
        return await Task.WhenAny(t.Task, Task.Delay(20_000)) == t.Task ? t.Task.Result : "";
    }

    /// <summary>For the next scene, tabs are numbered from 1 again.</summary>
    public void CountAnew() => _tab = 0;

    public async Task<ChromiumTab> New() => await Attach(((JsonMap)Json.Parse(await Send("Target.createTarget", new() { ["url"] = "about:blank" }))!).Text("targetId"), "about:blank");

    async Task<ChromiumTab> Attach(string target, string url)
    {
        ChromiumTab tab;
        lock (Tabs)
        {
            if (Tabs.Find(t => t.Target == target) is { } known) return known;
            Tabs.Add(tab = new(this, ++_tab, target) { Url = url });
        }
        tab.Session = ((JsonMap)Json.Parse(await Send("Target.attachToTarget", new() { ["targetId"] = target, ["flatten"] = true }))!).Text("sessionId");
        await tab.Command("Page.enable", []);
        await tab.Command("Emulation.setFocusEmulationEnabled", new() { ["enabled"] = true });
        if (Json.TryParse(await tab.Command("Page.getFrameTree", [])) is JsonMap f && f.Map("frameTree")?.Map("frame") is { } frame) { tab.Frame = frame.Text("id"); if (frame.Text("url") is { Length: > 0 } now) tab.Url = now + frame.Text("urlFragment"); }
        tab.Named();
        return tab;
    }

    public void Dispose()
    {
        try { _p.Kill(true); _p.WaitForExit(3000); } catch (InvalidOperationException) { }
        _socket.Dispose();
        try { Directory.Delete(_folder, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

sealed class ChromiumTab(Chromium browser, int id, string target) : ITab
{
    public int Id => id;
    public string Target => target;
    public string Session = "", Frame = "";
    public string Url { get; set; } = "";
    public string Title { get; private set; } = "";
    public bool Shown { get; set; } = true;
    public bool Loading { get; private set; }
    public bool Gone { get; set; }
    public bool Acting { get; set; }
    public bool Saving { get; set; }
    public Func<string, bool>? Agrees { get; set; }
    readonly List<string> _refused = [];
    public bool Refuse(string what) { _refused.Add(what); return true; }
    public string Refused() { var all = string.Join(" and ", _refused); _refused.Clear(); return all; }
    readonly Dictionary<string, TaskCompletionSource<string>> _next = [];
    public async Task<string> Next(string method, CancellationToken stop)
    {
        var t = _next[method] = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using var end = stop.Register(() => t.TrySetResult(""));
        return await t.Task;
    }
    bool _stays;
    readonly List<string> _heard = [];
    public bool Stays() { var stays = _stays; _stays = false; return stays; }
    public string Heard() { var said = string.Join(" ", _heard); _heard.Clear(); return said; }
    public string Trouble { get; private set; } = "";
    /// <summary>What the page's own messages are answered with.</summary>
    public List<string> Messages { get; } = [];

    public void Named() => _ = Task.Run(async () => Title = await Stage.Run(this, "document.title") as string ?? "");

    public void Happened(string what, JsonMap with)
    {
        if (_next.TryGetValue(what, out var waits)) waits.TrySetResult(Json.Write(with));
        switch (what)
        {
            case "Page.frameNavigated" when with.Map("frame") is { } f && !f.ContainsKey("parentId"): Url = f.Text("url") + f.Text("urlFragment"); Trouble = f.Text("unreachableUrl").Length > 0 ? "This page could not be reached." : ""; break;
            case "Page.navigatedWithinDocument" when with.Text("frameId") == Frame: Url = with.Text("url"); break;
            case "Page.frameStartedLoading" when with.Text("frameId") == Frame: Loading = true; break;
            case "Page.frameStoppedLoading" when with.Text("frameId") == Frame: Loading = false; Named(); break;
            case "Page.javascriptDialogOpening":
                if (with.Text("type") == "beforeunload") { _stays = true; Loading = false; } else if (with.Text("type") == "alert") _heard.Add(with.Text("message"));
                Messages.Add(with.Text("message")); _ = Command("Page.handleJavaScriptDialog", new() { ["accept"] = with.Text("type") == "confirm" && Acting && Agrees?.Invoke(with.Text("message")) == true }); break;
        }
    }

    public Task<string> Command(string method, JsonMap with) => browser.Send(method, with, Session);
    public void Go(string url) { Loading = true; _ = Command("Page.navigate", new() { ["url"] = url }); }
    public bool Turn(string way) { if (way == "reload") Loading = true; _ = Command("Runtime.evaluate", new() { ["expression"] = way == "reload" ? "location.reload()" : $"history.{way}()" }); return true; }
}

/// <summary>The app's tabs in a plain Chromium.</summary>
sealed class ChromiumRoom(Chromium browser) : Stage
{
    readonly List<int> _taken = [];
    ITab? _front;

    public override IReadOnlyList<Saved> Files => [.. browser.Files.Values];
    public override void Told() { foreach (var (id, f) in browser.Files) if (!f.Busy) browser.Files.TryRemove(id, out _); }
    // A plain Chromium does not let a download wait, so this part is played in BeBrow's own window only.
    public override string Waiting => "";
    public override void Save(bool yes) { }

    public override IReadOnlyList<ITab> Tabs { get { lock (browser.Tabs) return [.. browser.Tabs.Where(t => t != Person || _taken.Contains(t.Id))]; } }
    public override ITab? Current => _front is { Gone: false } ? _front : Tabs.LastOrDefault();
    public override int Others => Person is { } p && !_taken.Contains(p.Id) ? 1 : 0;
    public override ITab New() => _front = browser.New().Result;
    public override bool Show(ITab tab) { _front = tab; _ = browser.Send("Target.activateTarget", new() { ["targetId"] = ((ChromiumTab)tab).Target }); return ((ChromiumTab)tab).Shown; }
    public override void Close(ITab tab) { ((ChromiumTab)tab).Gone = true; lock (browser.Tabs) browser.Tabs.Remove((ChromiumTab)tab); if (_front == tab) _front = null; _ = browser.Send("Target.closeTarget", new() { ["targetId"] = ((ChromiumTab)tab).Target }); }
    public override ITab Take(ITab tab) { _taken.Add(tab.Id); return _front = tab; }
    public override async Task<ITab> ForThePerson(string url) { var t = await browser.New(); Person = t; await Open(t, url); return t; }
}
