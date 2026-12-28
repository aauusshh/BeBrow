using System.Reflection;
using Bebrow.Kit;
using WebView2;

namespace Bebrow;

/// <summary>Everything the windows share: settings, storage, blocking, the engine, sleep and downloads.</summary>
sealed class Browser
{
    public static string Version { get; } = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.2.0";
    /// <summary>The program that runs now.</summary>
    public static Browser Me { get; private set; } = null!;

    public string Folder { get; }
    public Settings Settings { get; }
    public Engine Engine { get; }
    public Blocker Blocker { get; } = new();
    public Manager Manager { get; }
    public Downloads Downloads { get; }
    public LitePictures Lite { get; }
    public ListUpdater Lists { get; }
    public InternalPages Pages { get; }
    public Connections Connections { get; }
    public SessionStore Session { get; }
    public List<MainWindow> Windows { get; } = [];
    public int BlockedTotal;
    public bool Quitting { get; private set; }
    /// <summary>A newer engine is installed and waits for a restart.</summary>
    public bool EngineUpdated { get; private set; }

    /// <summary>What happens after the last window has closed.</summary>
    public Action Ended = () => Win.PostQuitMessage(0);

    readonly Dictionary<(string, COREWEBVIEW2_PERMISSION_KIND), bool> _granted = [];
    readonly Later.Calm _save, _saveSettings;
    Library? _library;
    int _lost;

    /// <summary>History, bookmarks and the list of downloads. Opened when first needed.</summary>
    public Library Library => _library ??= new(Path.Combine(Folder, "library.db"), CannotSave);
    /// <summary>It was opened, so asking it something takes no time.</summary>
    public bool LibraryReady => _library is not null;
    public Icons Icons { get; }

    /// <returns>False when the page is still in the history on the disk.</returns>
    public bool ForgetPage(string url)
    {
        Icons.Forget();
        return Library.ForgetPage(url);
    }

    /// <summary>A bookmark was added, changed, moved or removed.</summary>
    public void MarksChanged()
    {
        foreach (var w in EachWindow) w.MarksChanged();
        Pages.Push("bookmarks");
    }

    public Browser(string folder)
    {
        Me = this;
        Icons = new(this);
        Folder = folder;
        Directory.CreateDirectory(folder);
        Settings = new(Path.Combine(folder, "settings.json"));
        Engine = new(Path.Combine(folder, "engine"));
        Session = new(Path.Combine(folder, "session"));
        var files = new FilterFiles(Path.Combine(AppContext.BaseDirectory, "lists"), Path.Combine(folder, "filters"));
        Lists = new(this, files, Path.Combine(folder, "filters"));
        Manager = new(this);
        Downloads = new(this);
        Lite = new(this);
        Pages = new(this);
        Connections = new(this);
        _save = new(1500, SaveSession);
        _saveSettings = new(800, () => Keep(Settings.Save));
        Settings.Changed += OnSetting;
        Settings.SiteChanged += (_, _) => _saveSettings.Ask();
        Engine.Failed = hr => { foreach (var w in EachWindow) w.EngineFailed(hr); };
        Engine.NewVersion = () =>
        {
            EngineUpdated = true;
            foreach (var w in EachWindow) w.EngineUpdated();
        };
    }

    public void Later(Action a) => Kit.Later.Run(a);

    // -- tabs -------------------------------------------------------------------------------------------------

    /// <summary>Every tab. Calls into the engine let Windows deliver messages, so tabs and windows can come and go
    /// while somebody goes through them. Those that are gone are left out.</summary>
    public IEnumerable<Tab> Tabs
    {
        get
        {
            foreach (var w in EachWindow)
                foreach (var t in w.Tabs.ToArray())
                    if (w.Tabs.Contains(t)) yield return t;
        }
    }

    /// <summary>Like <see cref="Tabs"/>, for windows.</summary>
    public IEnumerable<MainWindow> EachWindow
    {
        get
        {
            foreach (var w in Windows.ToArray())
                if (Windows.Contains(w)) yield return w;
        }
    }

    /// <summary>What the person answered to a site's question. Kept until Bebrow closes.</summary>
    public bool? Granted(string origin, COREWEBVIEW2_PERMISSION_KIND kind) => _granted.TryGetValue((origin, kind), out var yes) ? yes : null;
    public void Grant(string origin, COREWEBVIEW2_PERMISSION_KIND kind, bool yes) => _granted[(origin, kind)] = yes;
    public void Forget(string origin, COREWEBVIEW2_PERMISSION_KIND kind) => _granted.Remove((origin, kind));
    public IEnumerable<(COREWEBVIEW2_PERMISSION_KIND Kind, bool Yes)> GrantedTo(string origin) => _granted.Where(g => g.Key.Item1 == origin).Select(g => (g.Key.Item2, g.Value));

    /// <summary>A message from a page's script: Bebrow's own pages, or the picture buttons of lite mode.</summary>
    public void PageMessage(Tab tab, string json, string key)
    {
        if (Json.TryParse(json) is JsonMap m && m.Text("key") == key && m.Text("show") is { Length: > 0 } url) tab.ShowPicture(url);
    }

    public void PageDone(Tab t)
    {
        t.Window.PageDone(t);
        if (Manager.Blind) Manager.Measure();
        if (_spelling || !Settings.On("spellcheck")) return;
        _spelling = true;
        Kit.Later.After(300, WakeSpelling);
    }

    bool _spelling;
    /// <summary>The spell checker answers from now on.</summary>
    public bool SpellingAwake { get; private set; }

    /// <summary>WebView2 158 starts its spell checker when the first text is typed, and the page process that asked for it then
    /// goes without for as long as it lives. So a page nobody sees types the first word and goes away again.</summary>
    void WakeSpelling()
    {
        if (Windows.FirstOrDefault() is not { Hwnd: not 0 } w) return;
        Engine.MakePage(w.Hwnd, false, 0xFFFFFFFF, p =>
        {
            if (p is null) return;
            p.Loading = () => Kit.Later.After(100, () =>
            {
                if (p.Gone) return;
                p.Run("t.focus()", _ => p.Command("Input.insertText", "{\"text\":\"wrod \"}"));
                Kit.Later.After(1000, () => { p.Dispose(); SpellingAwake = true; });
            });
            p.Go("data:text/html,<textarea id=t spellcheck=true></textarea>");
        });
    }

    // -- windows and sessions ------------------------------------------------------------------------------------

    /// <param name="quiet">Without taking the keyboard from the program the person is in.</param>
    public MainWindow NewWindow(bool isPrivate = false, IEnumerable<string>? urls = null, bool blank = true, JsonMap? place = null, bool quiet = false)
    {
        var w = new MainWindow(this, isPrivate, place);
        Windows.Add(w);
        foreach (var u in urls ?? []) w.NewTab(u);
        if (w.Tabs.Count == 0 && blank) w.NewTab();
        w.Appear(place?.Flag("maximized") == true, quiet);
        return w;
    }

    public MainWindow? Front => Windows.FirstOrDefault(w => w.Active) ?? Windows.FirstOrDefault();

    /// <summary>Keeps the last window's tabs in the saved session; a window closed earlier is really closed.</summary>
    public void WindowClosing(MainWindow w)
    {
        // A window that belongs to a connected app is not one of the person's: it is not kept for the next start.
        var lent = w.Guest is not null;
        var ordinary = Windows.Count(x => !x.Private && x.Guest is null);
        var last = Windows.Count == 1;
        if (!lent && (last || (!w.Private && ordinary == 1))) SaveSession();
        if (last) { Quit(); return; }
        foreach (var g in Connections.Guests.ToArray()) g.Closing(w);
        Windows.Remove(w);
        w.Dismantle();
        if (w.Private && !Windows.Any(x => x.Private)) Downloads.DropPrivate();
        if (!lent && !(ordinary == 1 && !w.Private)) SaveSoon();
    }

    public void SaveSoon()
    {
        if (!Quitting) _save.Ask();
    }

    public void SaveSession()
    {
        var all = new JsonList();
        foreach (var w in EachWindow.Where(w => !w.Private && w.Guest is null))
            if (w.ToJson() is { } m && m.List("tabs").Count > 0) all.Add(m);
        // Only a connected app's window is left: what was saved when the last of the person's own closed still counts.
        if (all.Count == 0 && Windows.Any(w => w.Guest is not null)) return;
        Keep(() => Session.Save(all));
    }

    // -- when nothing can be written ------------------------------------------------------------------------------

    bool _cannotSave;

    /// <summary>Writes a file of Bebrow's. A full disk must not stop anything, least of all closing the window, but the
    /// person hears of it.</summary>
    void Keep(Action write)
    {
        try { write(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { CannotSave(e); }
    }

    void CannotSave(Exception e)
    {
        Program.Log(e);
        if (_cannotSave || Quitting) return;
        _cannotSave = true;
        Kit.Later.Run(() => Front?.CannotSave());
        Kit.Later.After(20_000, TryAgainLater);
    }

    void TryAgainLater()
    {
        if (!_cannotSave || Quitting) return;
        SaveAgain();
        if (_cannotSave) Kit.Later.After(20_000, TryAgainLater);
    }

    /// <summary>Is there room again? Then everything that waited is written.</summary>
    public bool SaveAgain()
    {
        if (Quitting) return false;
        var probe = Path.Combine(Folder, "room.tmp");
        try
        {
            File.WriteAllBytes(probe, new byte[1 << 18]);
            File.Delete(probe);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(probe); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
            return false;
        }
        _cannotSave = false;
        if (_library is { OnlyInMemory: true }) { _library.Dispose(); _library = null; }
        SaveSession();
        Keep(Settings.Save);
        if (!_cannotSave) foreach (var w in EachWindow) w.CanSaveAgain();
        return !_cannotSave;
    }

    /// <summary>Opens windows for a saved session. Only the tab in front loads its page.</summary>
    public int Restore(JsonMap data)
    {
        var n = 0;
        foreach (var saved in data.List("windows").OfType<JsonMap>())
        {
            var tabs = saved.List("tabs").OfType<JsonMap>().Where(t => t.Text("url").Length > 0).ToList();
            if (tabs.Count == 0) continue;
            var w = new MainWindow(this, false, saved);
            Windows.Add(w);
            foreach (var t in tabs) w.RestoreTab(t);
            n += tabs.Count;
            var at = (int)saved.Number("current");
            w.Appear(saved.Flag("maximized"));
            w.ShowTab(w.Tabs[at >= 0 && at < w.Tabs.Count ? at : 0]);
        }
        return n;
    }

    public void Start(IReadOnlyList<string> urls, bool isPrivate)
    {
        var crashed = Session.Begin();
        var restored = 0;
        if (!isPrivate && (crashed || Settings.Text("startup") == "restore") && Session.Load() is { } data) restored = Restore(data);
        if (isPrivate) NewWindow(true, urls);
        else if (Windows.Count == 0) NewWindow(false, urls);
        else foreach (var u in urls) Windows[0].NewTab(u);
        Trace.Mark("window shown");
        ExtensionsMoved();
        Engine.Start(Settings, HasExtensions);
        if (crashed && restored > 0) Windows[0].Info.Ask($"Bebrow did not close properly last time. Your {restored} {(restored > 1 ? "tabs are" : "tab is")} back.", [("Close message", () => Windows[0].Info.Hide())]);
        // Everything else waits until the window has been drawn.
        Kit.Later.Run(() =>
        {
            if (Settings.On("bookmarks_bar")) foreach (var w in EachWindow) w.Marks.Refresh();
            Lists.Load();
            Trace.Mark("lists ready");
            Manager.Start();
            Kit.Later.After(300, () =>
            {
                Keep(Session.KeepCopy);
                Downloads.Load();
                Lists.Start();
                Updates.Start(this);
                Connections.SettingChanged();
                Engine.When(Pages.AddWaiting);
                foreach (var w in EachWindow) w.Settled();
            });
        });
        Manager.Nudge();
    }

    double _extensionsMoved = double.MinValue;
    /// <summary>An extension was added, switched or started with the engine. While it sets up its rules, the engine cuts off
    /// pages that are on their way.</summary>
    public void ExtensionsMoved() { if (HasExtensions) _extensionsMoved = Clock.Now; }
    public bool ExtensionsJustMoved => Clock.Now - _extensionsMoved < 15;

    /// <summary>Extensions cost time at the start, so the engine is only told about them when there are some.</summary>
    public string ExtensionsFolder => Path.Combine(Folder, "extensions");
    bool HasExtensions => Directory.Exists(ExtensionsFolder) && Directory.EnumerateDirectories(ExtensionsFolder).Any();

    /// <summary>The engine's main process ended. Every page went with it. Start it again and bring back the page in front.</summary>
    public void EngineLost()
    {
        if (Quitting) return;
        Kit.Later.Run(() =>
        {
            if (!Engine.Ready) return;
            Engine.Reset();
            Downloads.DropPages();
            _helper?.Dispose();
            _helper = null;
            _forHelper.Clear();
            foreach (var t in Tabs.ToArray()) t.EngineGone();
            if (++_lost > 3) { foreach (var w in EachWindow) w.EngineFailed(0); return; }
            Kit.Later.After(60_000, () => _lost = 0);
            StartAgain(20);
        });
    }

    /// <summary>What is left of the old engine holds on to its files for a moment. A new one that starts in that moment never
    /// gets a page loaded.</summary>
    void StartAgain(int tries)
    {
        if (Quitting) return;
        if (tries > 0 && Engine.Left > 0) { Kit.Later.After(100, () => StartAgain(tries - 1)); return; }
        ExtensionsMoved();
        Engine.Start(Settings, HasExtensions);
        foreach (var w in EachWindow) { if (w.Current is { } t) w.ShowTab(t); w.Toast.Say("The page engine stopped and was started again."); }
    }

    /// <summary>Counts the wishes from outside. Whoever asks something before closing looks at it again afterwards.</summary>
    public int Wishes { get; private set; }
    int _wishesOpen;
    /// <summary>A second start or a link has been accepted and is not open yet. Closing now would lose it.</summary>
    public bool Expected => _wishesOpen > 0;

    /// <summary>A second start of Bebrow, or a link in another program.</summary>
    public void FromOutside(IReadOnlyList<string> urls, bool isPrivate)
    {
        Wishes++;
        _wishesOpen++;
        Kit.Later.Run(() => { _wishesOpen--; if (!Quitting) OpenFromOutside(urls, isPrivate); });
    }

    public void OpenFromOutside(IReadOnlyList<string> urls, bool isPrivate)
    {
        var w = Windows.FirstOrDefault(x => x.Private == isPrivate && x.Active) ?? Windows.FirstOrDefault(x => x.Private == isPrivate);
        if (w is null) { NewWindow(isPrivate, urls).Raise(); return; }
        foreach (var u in urls)
            if (w.Current is { Blank: true }) w.OpenUrl(u); else w.NewTab(u);
        if (urls.Count == 0) w.NewTab();
        w.Raise();
    }

    // -- choices --------------------------------------------------------------------------------------------------------

    void OnSetting(string name)
    {
        _saveSettings.Ask();
        if (name is "block_cookie_notices")
        {
            Lists.Load();
            if (Settings.On(name)) Lists.UpdateNow();
        }
        else if (name is "live_tab_limit" or "live_tabs" or "sleep_enabled" or "freeze_minutes" or "discard_minutes" or "memory_budget_mb" or "battery_mode") Manager.Nudge();
        else if (name is "save_passwords" or "save_addresses")
            foreach (var t in Tabs) t.Page?.Saves(Settings.On("save_passwords"), Settings.On("save_addresses"));
        else if (name is "smartscreen")
            foreach (var p in Tabs.Select(t => t.Page).OfType<Page>()) p.Reputation = Settings.On(name);
        else if (name is "connect_on") Connections.SettingChanged();
        else if (name is "theme")
            foreach (var t in Tabs) t.Page?.Scheme(Settings.Text("theme"));
        foreach (var w in EachWindow) w.SettingChanged(name);
        Pages.SettingChanged(name);
    }

    /// <summary>The look for the interface, from the setting or from Windows.</summary>
    public Palette Look(bool isPrivate)
    {
        var dark = Settings.Text("theme") switch { "light" => false, "dark" => true, _ => Win.SystemIsDark };
        var p = Palette.OfSystem(dark);
        return isPrivate && !p.Contrast ? p with { Frame = p.Private } : p;
    }

    public void ClearData(bool history, bool cookies, bool cache, bool passwords, double since, Action<bool> done)
    {
        var all = true;
        if (history)
        {
            all = Library.ClearHistory(since) & Library.ClearDownloads();
            Icons.Forget();
            Downloads.Clear();
            if (since == 0)
            {
                Session.Forget();
                foreach (var w in EachWindow) w.Closed.Clear();
            }
        }
        if (!cookies && !cache && !passwords && !history) { done(all); return; }
        WithAnyPage(p => p.ClearData(cookies, cache, passwords, since, () => done(all)));
    }

    /// <summary>For things that belong to the profile and not to one tab. WebView2 reaches those through a page.</summary>
    public void WithAnyPage(Action<Page> use)
    {
        if (Tabs.FirstOrDefault(t => t.Page is { Gone: false, Private: false })?.Page is { } p) { use(p); return; }
        if (_helper is { Gone: false } h) { Use(h); return; }
        if (Windows.FirstOrDefault() is not { } w) return;
        _forHelper.Add(use);
        if (_forHelper.Count > 1) return; // on its way
        Engine.MakePage(w.Hwnd, false, 0xFFFFFFFF, made =>
        {
            var all = _forHelper.ToArray();
            _forHelper.Clear();
            if (made is null) return;
            made.Visible = false;
            _helper = made;
            foreach (var a in all) { use = a; Use(made); }
        });

        void Use(Page p)
        {
            use(p);
            var turn = ++_helperTurn;
            Kit.Later.After(5000, () => { if (turn == _helperTurn) { _helper?.Dispose(); _helper = null; } });
        }
    }

    // A page that nobody sees, for when no tab has one. It goes a few seconds after its last use.
    Page? _helper;
    int _helperTurn;
    readonly List<Action<Page>> _forHelper = [];

    // -- the end ------------------------------------------------------------------------------------------------------------

    public void Quit(bool restart = false)
    {
        if (Quitting) return;
        SaveSession();
        Quitting = true;
        Connections.Shut();
        _save.Cancel();
        Downloads.DropPages();
        _helper?.Dispose();
        _helper = null;
        foreach (var w in Windows.ToArray()) w.Dismantle();
        Windows.Clear();
        Keep(Settings.Save);
        Session.End();
        _library?.Dispose();
        _library = null;
        if (restart) Program.RestartAfterExit();
        Ended();
    }
}
