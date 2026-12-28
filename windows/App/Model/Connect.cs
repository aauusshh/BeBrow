using System.IO.Pipes;
using Bebrow.Connecting;
using Bebrow.Kit;

namespace Bebrow;

/// <summary>AI apps on this computer that use Bebrow, such as the Claude app. Nothing listens until somebody has switched it on
/// in the settings, and each program is asked about once.</summary>
sealed class Connections(Browser b)
{
    static Guard? _guard;
    /// <summary>The rules are read the first time an app connects.</summary>
    public static Guard Guard => _guard ??= new(new(Built.Text("connect.json")));
    public static string Script => Built.Text("eyes.js");

    /// <summary>Always at the same place, whatever folder Bebrow's data is in, because that is where the apps look.</summary>
    public static string File => Path.Combine(Files.Data, "connect.json");

    CancellationTokenSource? _open;
    readonly List<Guest> _guests = [];
    int _tabs;

    public Browser Browser => b;
    public bool Open => _open is not null;
    public IReadOnlyList<Guest> Guests => _guests;
    public int NextTab() => ++_tabs;

    public void SettingChanged()
    {
        if (b.Settings.On("connect_on") == Open) return;
        if (Open) Shut(); else Begin();
    }

    void Begin()
    {
        var door = Door.New(@"\\.\pipe\bebrow-");
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(File)!);
            System.IO.File.WriteAllText(File, door.Write());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Program.Log(e); return; }
        _open = new();
        var stop = _open.Token;
        Task.Run(() => Listen(door, stop));
    }

    public void Shut()
    {
        if (_open is null) return;
        _open.Cancel();
        _open = null;
        try { System.IO.File.Delete(File); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        foreach (var g in _guests.ToArray()) g.Leave();
        _guests.Clear();
        Told();
    }

    /// <summary>One pipe waits at any time. Only programs of this Windows account can open it.</summary>
    async Task Listen(Door door, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                pipe = new(door.Pipe[@"\\.\pipe\".Length..], PipeDirection.InOut, 32, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(stop);
                var pid = Win32.Client(pipe.SafePipeHandle.DangerousGetHandle());
                if (pid == 0) { pipe.Dispose(); continue; }
                _ = Welcome(pipe, door.Secret, pid, stop);
            }
            catch (OperationCanceledException) { pipe?.Dispose(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { pipe?.Dispose(); await Task.Delay(500, CancellationToken.None); }
        }
    }

    async Task Welcome(NamedPipeServerStream pipe, string secret, int pid, CancellationToken stop)
    {
        Guest? guest = null;
        await Line.Serve(pipe, secret, name =>
        {
            var who = Caller.Of(pid);
            guest = new(this, who, name);
            Later.Run(() => { if (!stop.IsCancellationRequested) { _guests.Add(guest); Told(); } });
            return guest.Call;
        }, stop);
        if (guest is not null) Later.Run(() => { guest.Leave(); _guests.Remove(guest); Told(); });
    }

    public void Told() => b.Pages.Push("connect", State());

    /// <summary>The other side: from a program that an app started to the Bebrow that is running.</summary>
    public static async Task<(Stream, string)> Enter()
    {
        if (Door.Read(await System.IO.File.ReadAllTextAsync(File)) is not { } door) throw new IOException("no door");
        var pipe = new NamedPipeClientStream(".", door.Pipe[(door.Pipe.LastIndexOf('\\') + 1)..], PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(3000);
        return (pipe, door.Secret);
    }

    // -- which programs may ------------------------------------------------------------------------------------------------------

    /// <summary>Programs the person said yes to.</summary>
    public List<(string Key, string Name, string Maker)> Allowed =>
        [.. (Json.TryParse(b.Settings.Text("connect_apps")) as JsonList ?? []).OfType<JsonMap>().Where(m => m.Text("key").Length > 0).Select(m => (m.Text("key"), m.Text("name"), m.Text("maker")))];

    void Keep(IEnumerable<(string Key, string Name, string Maker)> all)
    {
        var l = new JsonList();
        foreach (var (key, name, maker) in all) l.Add(new JsonMap { ["key"] = key, ["name"] = name, ["maker"] = maker });
        b.Settings["connect_apps"] = l.Count == 0 ? "" : Json.Write(l);
        Told();
    }

    public void Allow(Caller c) => Keep(Allowed.Where(a => a.Key != c.Key).Append((c.Key, c.Name, c.Maker)));

    /// <summary>Takes a yes back. What the program is doing ends.</summary>
    public void Forget(string key)
    {
        Keep(Allowed.Where(a => a.Key != key));
        foreach (var g in _guests.Where(g => g.Who.Key == key).ToArray()) g.ThrowOut();
    }

    public JsonMap State()
    {
        var apps = new JsonList();
        foreach (var (key, name, maker) in Allowed) apps.Add(new JsonMap { ["key"] = key, ["name"] = name, ["maker"] = maker, ["here"] = _guests.Any(g => g.Who.Key == key && g.In) });
        return new() { ["apps"] = apps, ["program"] = Environment.ProcessPath ?? "", ["on"] = Open };
    }

    // -- the extension for the Claude app ------------------------------------------------------------------------------------------

    /// <summary>Puts the extension into Bebrow's data folder and opens it. The Claude app then asks whether to install it.</summary>
    /// <returns>What went wrong, or "".</returns>
    public static string GiveExtension(bool open)
    {
        var path = Path.Combine(Files.Data, Package.Name);
        try
        {
            Directory.CreateDirectory(Files.Data);
            System.IO.File.WriteAllBytes(path, Package.Make(n => Built.Bytes("connect/" + n), Browser.Version));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Program.Log(e); return "The file could not be written."; }
        if (open && Shell.ProgramFor(".mcpb") is { Length: > 0 }) { Win.Open(path); return ""; }
        Shell.ShowInFolder(path);
        return open ? "No program on this computer opens such files yet. Install the Claude app first, then press this again. The file lies in the window that just opened." : "";
    }
}

/// <summary>One connected app: its window in Bebrow, its tabs, and the question that waits for the person.</summary>
sealed class Guest : IRoom
{
    readonly Connections _all;
    readonly Worker _worker;
    readonly List<GuestTab> _tabs = [];
    TaskCompletionSource<string>? _answer;
    double _refused = double.MinValue;
    bool _gone, _admitted;

    public Caller Who { get; }
    public string Name => Who.Name;
    /// <summary>What it calls itself. Shown in small, because anybody can say anything.</summary>
    public string Says { get; }
    public MainWindow? Window { get; private set; }
    public string Doing { get; private set; } = "";
    public Card? Card { get; private set; }
    /// <summary>Where the card is shown.</summary>
    public MainWindow? CardWindow { get; private set; }
    public bool Stopped => _worker.Stopped;
    /// <summary>The person said yes to this program.</summary>
    public bool In => _admitted;

    public Guest(Connections all, Caller who, string says)
    {
        (_all, Who, Says) = (all, who, says);
        // The Claude app waits four minutes for an answer. Some others give up after one.
        _worker = new(Connections.Guard, this, Connections.Script, who.Name) { Patience = TimeSpan.FromSeconds(says.Contains("claude", StringComparison.OrdinalIgnoreCase) ? 170 : 45) };
    }

    Browser B => _all.Browser;

    /// <summary>From the pipe, on any thread. The work itself is done on the window's thread.</summary>
    public Task<Reply> Call(string tool, JsonMap with, CancellationToken stop)
    {
        var done = new TaskCompletionSource<Reply>(TaskCreationOptions.RunContinuationsAsynchronously);
        Later.Run(() => OnWindow.In(async () =>
        {
            try { done.TrySetResult(_gone ? new("Bebrow ended this connection.", Failed: true) : await _worker.Call(tool, with, stop)); }
            catch (OperationCanceledException) { done.TrySetCanceled(CancellationToken.None); }
            catch (Exception e) { Program.Log(e); done.TrySetResult(new("Something went wrong inside Bebrow. Try again.", Failed: true)); }
        }));
        return done.Task;
    }

    // -- stopping ---------------------------------------------------------------------------------------------------------------

    public void Stop() { _worker.Stop(); Doing = ""; Told(); }
    public void GoOn() { _worker.GoOn(); Told(); }

    /// <summary>The app is gone, or connected apps were switched off. Its window and its pages stay, as the person's.</summary>
    public void Leave()
    {
        if (_gone) return;
        _gone = true;
        _worker.Stop();
        Answer(Card.No);
        foreach (var t in _tabs.ToArray()) t.Release();
        _tabs.Clear();
        var w = Window;
        Window = null;
        if (w is not null) w.Guest = null;
        Told();
    }

    /// <summary>The person took the permission back.</summary>
    public void ThrowOut()
    {
        _admitted = false;
        _refused = Clock.Now;
        _worker.Forget();
        Answer(Card.No);
        foreach (var t in _tabs.ToArray()) t.Release();
        _tabs.Clear();
        if (Window is { } w) w.Guest = null;
        Window = null;
        Told();
    }

    /// <summary>A window is closing.</summary>
    public void Closing(MainWindow w)
    {
        if (w == CardWindow) Answer(Card.No);
        _tabs.RemoveAll(t => t.Tab.Window == w);
        if (w != Window) return;
        Window = null;
        w.Guest = null;
        _worker.Forget();
    }

    void Told() { foreach (var w in B.EachWindow) w.GuestChanged(); }

    // -- what the worker needs ----------------------------------------------------------------------------------------------------

    void Sweep() { foreach (var t in _tabs.Where(t => t.Tab.Gone).ToArray()) _tabs.Remove(t); }

    public IReadOnlyList<ITab> Tabs { get { Sweep(); return _tabs; } }
    public ITab? Current { get { Sweep(); return _tabs.FirstOrDefault(t => t == _last) ?? _tabs.LastOrDefault(); } }
    GuestTab? _last;
    public int Others { get { Sweep(); return B.Tabs.Count(t => !t.Private && !t.Blank && t.Guest != this); } }

    /// <summary>The page belongs to this app now, also one that a page of its own opened.</summary>
    public GuestTab Adopt(Tab t)
    {
        if (_tabs.Find(x => x.Tab == t) is { } known) return known;
        t.Guest = this;
        var g = new GuestTab(t, _all.NextTab());
        _tabs.Add(g);
        Told();
        return g;
    }

    public ITab New()
    {
        if (Window is null)
        {
            Window = B.NewWindow(blank: false, quiet: true);
            Window.Guest = this;
        }
        return _last = Adopt(Window.NewTab(quiet: true));
    }

    public bool Show(ITab tab)
    {
        var t = ((GuestTab)tab).Tab;
        _last = (GuestTab)tab;
        // In the person's own window nothing is moved to the front.
        if (t.Window != Window && t.Window.Current != t) return false;
        if (t.Window.Current != t) t.Window.ShowTab(t);
        t.Window.Unfold();
        return true;
    }

    public void Close(ITab tab)
    {
        var t = ((GuestTab)tab).Tab;
        _tabs.Remove((GuestTab)tab);
        t.Window.CloseTab(t);
    }

    /// <summary>The page in front in the window the person used last.</summary>
    public ITab? Theirs => B.Windows.FirstOrDefault(w => !w.Private && w.Guest is null) is { Current: { Web: true, Page: not null, Problem: null } t } && t.Guest is null ? new GuestTab(t, 0) : null;

    public ITab Take(ITab tab) => _last = Adopt(((GuestTab)tab).Tab);

    public async Task<string> Admit(CancellationToken stop)
    {
        if (_admitted) return "";
        if (Who.Lasting && _all.Allowed.Any(a => a.Key == Who.Key)) { _admitted = true; _all.Told(); return ""; }
        if (Clock.Now - _refused < 600) return "The person does not let this app use Bebrow. They can change their mind in Bebrow's settings, under Connected apps.";
        var answer = await Ask(new($"Let {Name} use Bebrow?", Who.About, "It gets a window of its own, where it reads pages and clicks with your sign-ins. It cannot see your other tabs. You can stop it at any time.", (Card.Yes, "Allow"), (Card.No, "Not now")), stop);
        stop.ThrowIfCancellationRequested();
        if (answer != Card.Yes) { _refused = Clock.Now; return "The person does not want this app to use Bebrow now."; }
        _admitted = true;
        if (Who.Lasting) _all.Allow(Who); else _all.Told();
        return "";
    }

    public async Task<string> Ask(Card card, CancellationToken stop)
    {
        var tab = card.Tab > 0 ? _tabs.Find(t => t.Id == card.Tab)?.Tab : null;
        var w = tab?.Window ?? Window ?? B.Windows.FirstOrDefault(x => !x.Private) ?? B.Front;
        if (w is null) return Card.No;
        if (tab is not null && w.Current != tab) w.ShowTab(tab);
        (Card, CardWindow) = (card, w);
        _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Told();
        w.Unfold();
        w.GuestAsks();
        using var end = stop.Register(() => Later.Run(() => Answer(Card.No)));
        return await _answer.Task;
    }

    /// <summary>The person pressed a button of the card.</summary>
    public void Answer(string id)
    {
        if (Card is null) return;
        (Card, CardWindow) = (null, null);
        _answer?.TrySetResult(id);
        Told();
    }

    public void Say(string text) { Doing = text; Told(); }
}

/// <summary>A tab, as a connected app gets it.</summary>
sealed class GuestTab(Tab tab, int id) : ITab
{
    Page? _awake;

    public Tab Tab => tab;
    public int Id => id;
    public string Title => tab.Label;
    public bool Shown => tab.Window.Current == tab;
    public string Url => tab.Page is { Gone: false } p ? p.Source : "";
    public bool Loading => tab.Loading || tab.Making;
    public bool Gone => tab.Gone || (tab.Page is null && !tab.Making && !tab.Blank);
    public string Trouble => tab.Problem?.Title ?? "";
    public bool Acting { get => tab.GuestActs; set => tab.GuestActs = value; }

    public string Refused()
    {
        var r = string.Join(" and ", tab.GuestRefused);
        tab.GuestRefused.Clear();
        return r;
    }

    public Task<string> Command(string method, JsonMap with)
    {
        var t = new TaskCompletionSource<string>();
        if (tab.Page is not { Gone: false } p) return Task.FromResult("");
        if (_awake != p)
        {
            // The person works in another window, over this one. The page is to go on as if it were in front.
            _awake = p;
            p.Command("Emulation.setFocusEmulationEnabled", "{\"enabled\":true}", _ => { });
        }
        // A page that shows a message, or that is busy, answers late or never.
        var patience = Later.After(15_000, () => t.TrySetResult(""));
        p.Command(method, Json.Write(with), r => { patience.Dispose(); t.TrySetResult(r); });
        return t.Task;
    }

    public void Go(string url) => tab.Load(url);

    public bool Turn(string way)
    {
        if (way == "reload") { tab.Reload(); return true; }
        if (way == "back" ? !tab.CanBack : !tab.CanForward) return false;
        if (way == "back") tab.Back(); else tab.Forward();
        return true;
    }

    public void Release()
    {
        (tab.Guest, tab.GuestActs) = (null, false);
        if (_awake is { Gone: false } p) p.Command("Emulation.setFocusEmulationEnabled", "{\"enabled\":false}", _ => { });
        _awake = null;
    }
}

/// <summary>Lets what waits go on where it began: on the window's thread.</summary>
sealed class OnWindow : SynchronizationContext
{
    static readonly OnWindow Me = new();
    public override void Post(SendOrPostCallback d, object? state) => Later.Run(() => In(() => d(state)));
    public override void Send(SendOrPostCallback d, object? state) => d(state);
    public override SynchronizationContext CreateCopy() => this;

    public static void In(Action a)
    {
        var was = Current;
        SetSynchronizationContext(Me);
        try { a(); }
        finally { SetSynchronizationContext(was); }
    }
}
