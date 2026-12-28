using Bebrow.Kit;

namespace Bebrow;

/// <summary>One extension, as Bebrow keeps it.</summary>
sealed record Extension(string Id, string Name, bool On, string Folder, Manifest? About, bool Pinned)
{
    public string Page(string path) => $"chrome-extension://{Id}/{path}";
    /// <summary>Pressing its button shows something.</summary>
    public bool Opens => On && About is { Popup.Length: > 0 };

    Picture? _icon;
    bool _looked;
    public Picture? Icon
    {
        get
        {
            if (_looked) return _icon;
            _looked = true;
            if (About?.Icon(32) is { Length: > 0 } path)
                try { _icon = Picture.FromBytes(File.ReadAllBytes(path)); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return _icon;
        }
    }
}

/// <summary>Extensions: getting them, switching them, and what lies behind their buttons. WebView2 runs extensions but has
/// nothing to add or use them with, so all of that is here. Each one lies in a folder of its own that Bebrow keeps.</summary>
sealed class Extensions(Browser b)
{
    const string Store = "chromewebstore.google.com";
    const string Coming = "new-"; // folders of extensions the person has not said yes to

    string Folder => b.ExtensionsFolder;
    /// <summary>What the toolbar shows. Empty until the engine was asked.</summary>
    public IReadOnlyList<Extension> All { get; private set; } = [];

    /// <summary>The engine needs time for extensions at the start, so it is only told of them when there are some, or when
    /// somebody wants to get one from the store.</summary>
    public bool Wanted => b.Settings.On("use_extensions") || (Directory.Exists(Folder) && Directory.EnumerateDirectories(Folder).Any(d => !Path.GetFileName(d).StartsWith(Coming, StringComparison.Ordinal)));

    // -- what is known about each ---------------------------------------------------------------------------------------------

    // Which folder belongs to which extension. The engine does not tell. One from the store has no folder of Bebrow's.
    string Places => Path.Combine(Folder, "places.json");
    const string FromStore = "*";

    string? PlaceOf(string id)
    {
        if ((Files.ReadJson(Places) as JsonMap)?.Text(id) is not { Length: > 0 } name) return null;
        if (name != FromStore) return Path.Combine(Folder, name) is var at && Directory.Exists(at) ? at : null;
        var home = Path.Combine(b.Folder, "engine", "EBWebView", "Default", "Extensions", id);
        return Directory.Exists(home) ? Directory.EnumerateDirectories(home).Where(d => File.Exists(Path.Combine(d, "manifest.json"))).MaxBy(Directory.GetLastWriteTimeUtc) ?? home : home;
    }

    bool IsFromStore(string id) => (Files.ReadJson(Places) as JsonMap)?.Text(id) == FromStore;

    void Keep(string id, string? folder)
    {
        b.ExtensionsMoved();
        var all = Files.ReadJson(Places) as JsonMap ?? [];
        var was = all.Text(id);
        if (folder is null) all.Remove(id); else all[id] = folder == FromStore ? folder : Path.GetFileName(folder);
        Files.WriteJson(Places, all);
        if (folder is not null && was.Length > 0 && was != FromStore && was != all.Text(id)) Drop(Path.Combine(Folder, was)); // the version before
    }

    // Extensions that are switched off: id and name. WebView2 158 answers that it switched one off and leaves it running, so
    // Bebrow takes it out of the engine and puts it back from its own copy.
    string OffFile => Path.Combine(Folder, "off.json");
    JsonMap Off => Files.ReadJson(OffFile) as JsonMap ?? [];

    // Those with a button of their own in the toolbar, and where the others came from: folder, source and version.
    string PinsFile => Path.Combine(Folder, "pins.json");
    JsonMap Pins => Files.ReadJson(PinsFile) as JsonMap ?? [];
    string SourcesFile => Path.Combine(Folder, "sources.json");
    JsonMap Sources => Files.ReadJson(SourcesFile) as JsonMap ?? [];

    /// <summary>Asks the engine what it runs, and adds what is switched off.</summary>
    public void Look(Action<IReadOnlyList<Extension>>? then = null)
    {
        if (!b.Engine.Extensions) { All = []; then?.Invoke(All); return; }
        b.WithAnyPage(p => p.Extensions(got =>
        {
            var (off, pins) = (Off, Pins);
            var all = new List<Extension>();
            // The engine also names parts of its own, such as its PDF viewer. Those are not the person's.
            foreach (var (id, name, on) in got)
                if (PlaceOf(id) is { } at) all.Add(new(id, name, on, at, Manifest.Of(at), pins.Flag(id)));
            foreach (var (id, name) in off)
                if (!all.Any(x => x.Id == id) && PlaceOf(id) is { } at) all.Add(new(id, name as string ?? "", false, at, Manifest.Of(at), pins.Flag(id)));
            All = [.. all.OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)];
            foreach (var w in b.EachWindow) w.ExtensionsChanged();
            then?.Invoke(All);
        }));
    }

    void Changed() { Look(); b.Pages.Push("extensions"); }

    // -- for the settings page ------------------------------------------------------------------------------------------------------

    bool _fresh;
    internal JsonMap ForPage()
    {
        if (b.Engine.Extensions && !_fresh)
        {
            Look(_ => _fresh = true);
            if (!_fresh) return new() { ["waiting"] = true };
        }
        _fresh = false; // ask again next time
        var (sources, have) = (Sources, new HashSet<string>());
        var items = new JsonList();
        foreach (var x in All)
        {
            var from = sources.Map(Path.GetFileName(x.Folder));
            if (from is not null) have.Add(from.Text("key"));
            var rights = new JsonList();
            rights.AddRange(x.About?.Rights() ?? []);
            items.Add(new JsonMap
            {
                ["id"] = x.Id, ["name"] = x.Name, ["on"] = x.On, ["version"] = x.About?.Version ?? "", ["about"] = x.About?.About ?? "", ["rights"] = rights, ["pinned"] = x.Pinned,
                ["popup"] = x.Opens, ["options"] = x.On && x.About is { Options.Length: > 0 }, ["from"] = IsFromStore(x.Id) ? "Chrome Web Store" : from is not null ? "its maker" : "a file or folder",
                ["key"] = from?.Text("key") ?? "",
                ["update"] = from is not null && _newer.TryGetValue(from.Text("key"), out var v) && v != from.Text("version") ? v : "",
            });
        }
        var known = new JsonList();
        known.AddRange(KnownExtension.All.Where(k => !have.Contains(k.Key)).Select(k => new JsonMap { ["key"] = k.Key, ["name"] = k.Name, ["about"] = k.About, ["page"] = k.Page, ["busy"] = _getting.Contains(k.Key) }));
        return new() { ["items"] = items, ["known"] = known, ["checked"] = have.Count > 0 };
    }

    internal void Do(MainWindow w, JsonMap ask)
    {
        var id = ask.Text("id");
        var x = All.FirstOrDefault(e => e.Id == id);
        switch (ask.Text("act"))
        {
            case "file": AddFile(w); break;
            case "folder": AddFolder(w); break;
            case "store": OpenStore(w); break;
            case "known": if (KnownExtension.All.FirstOrDefault(k => k.Key == ask.Text("key")) is { } k) Get(w, k); break;
            case "check": Check(w); break;
            case "switch": Switch(id, ask.Text("name"), ask.Flag("on"), Changed); break;
            case "pin": Pin(id, ask.Flag("on")); break;
            case "remove": Remove(id); break;
            case "open": if (x is not null) w.OpenExtension(x); break;
            case "options": if (x is { On: true, About.Options.Length: > 0 }) w.NewTab(x.Page(x.About.Options)); break;
        }
    }

    // -- adding --------------------------------------------------------------------------------------------------------------------------

    void AddFolder(MainWindow w)
    {
        if (Shell.AskFolder(w.Hwnd, "Folder of the extension") is not { } from) return;
        if (!File.Exists(Path.Combine(from, "manifest.json"))) { w.Toast.Say("That folder holds no extension: there is no manifest.json in it", seconds: 8); return; }
        Prepare(w, Path.GetFileName(from), to => Package.Copy(from, to));
    }

    void AddFile(MainWindow w)
    {
        if (Shell.AskOpen(w.Hwnd, "Add an extension", ("Extension", "*.crx;*.zip")) is { } path) AddFile(w, path);
    }

    /// <summary>From a .crx or .zip file, also one that was dropped on the window.</summary>
    public void AddFile(MainWindow w, string path) => Prepare(w, Path.GetFileNameWithoutExtension(path), to => Package.Unpack(path, to));

    /// <summary>Unpacks beside the window, then asks the person with the extension's own words in view.</summary>
    void Prepare(MainWindow w, string label, Action<string> unpack, JsonMap? source = null, Action? over = null)
    {
        var at = Path.Combine(Folder, Coming + Guid.NewGuid().ToString("N")[..12]);
        Task.Run(() =>
        {
            var why = "";
            try { unpack(at); }
            catch (Package.Bad e) { why = e.Message; }
            catch (Net.Failed e) { why = e.Message; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { why = "the files could not be read or written"; }
            var about = why.Length == 0 ? Manifest.Of(at) : null;
            if (why.Length == 0 && about is null) why = "its manifest.json cannot be read";
            Later.Run(() =>
            {
                over?.Invoke();
                if (about is null) { Drop(at); w.Toast.Say($"{label} was not added: {why}", seconds: 10); return; }
                Ask(w, at, label, about, source);
            });
        });
    }

    void Ask(MainWindow w, string at, string label, Manifest m, JsonMap? source)
    {
        var name = m.Name == Path.GetFileName(at) ? label : m.Name;
        var d = new Dialog(w, "Add this extension?") { WidthAt100 = 480 };
        d.Text(m.Version.Length > 0 ? $"{name} {m.Version}" : name, Font.LargeStrong, 0);
        if (m.About.Length > 0) d.Text(m.About.Length > 300 ? m.About[..300] + "…" : m.About, soft: true);
        var rights = m.Rights();
        d.Text(rights.Count > 0 ? "It will be able to:" : "It asks for no special rights.", above: 14);
        foreach (var r in rights.Take(8)) d.Text("•  " + char.ToUpperInvariant(r[0]) + r[1..], above: 4);
        if (rights.Count > 8) d.Text($"•  and {rights.Count - 8} more", above: 4);
        d.Text(source is not null ? "It comes straight from its maker's page on GitHub. Bebrow did not check what it does." : "Add it only if you know who made it. Bebrow did not check what it does.", above: 14, soft: true);
        var said = false;
        d.Closed = () => { if (!said) Later.Run(() => { Drop(at); b.Pages.Push("extensions"); }); };
        d.Button("Cancel", d.Close);
        d.Button("Add", () => { said = true; d.Close(); Install(w, at, name, m, source); }, true);
        d.Show();
    }

    /// <summary>For the tests: adds a folder without asking.</summary>
    internal void Add(MainWindow w, string from, string name)
    {
        var at = Path.Combine(Folder, Coming + "test");
        Package.Copy(from, at);
        Install(w, at, name, Manifest.Of(at)!, null);
    }

    void Install(MainWindow w, string at, string name, Manifest m, JsonMap? source)
    {
        var plain = Downloads.SafeName(name);
        if (plain.StartsWith(Coming, StringComparison.Ordinal)) plain = "x" + plain;
        var to = Path.Combine(Folder, plain);
        for (var i = 2; Directory.Exists(to); i++) to = Path.Combine(Folder, $"{plain} {i}");
        try { Directory.Move(at, to); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Drop(at); w.Toast.Say("The extension's folder could not be written"); return; }
        if (source is not null)
        {
            var all = Sources;
            foreach (var gone in all.Keys.Where(f => !Directory.Exists(Path.Combine(Folder, f))).ToList()) all.Remove(gone);
            all[Path.GetFileName(to)] = source;
            Files.WriteJson(SourcesFile, all);
        }
        if (!b.Engine.Extensions)
        {
            // The engine has to be started with extensions switched on; the folder is added at that start.
            File.AppendAllLines(Path.Combine(Folder, "add.txt"), [to]);
            w.Info.Ask($"{name} starts working when Bebrow starts next time.", [("Later", w.Info.Hide), ("Restart now", () => b.Quit(true))], w.Info.Hide);
            return;
        }
        Load(to, m, said => w.Toast.Say(said.Length == 0 ? $"{name} was added. Its button is in the toolbar." : said, seconds: 8));
    }

    /// <summary>Gives a folder to the engine. The answer is empty when it worked.</summary>
    void Load(string folder, Manifest? m, Action<string>? done = null) => b.WithAnyPage(p => p.AddExtension(folder, (said, id) =>
    {
        if (id.Length > 0)
        {
            Keep(id, folder);
            var off = Off;
            if (off.Remove(id)) Files.WriteJson(OffFile, off);
        }
        else
        {
            Drop(folder);
            if (m is { Kind: < 3 }) said = "This extension was made for an older kind of browser (Manifest V2). The engine no longer runs those. Its maker may have a newer one.";
        }
        Changed();
        done?.Invoke(said);
    }));

    /// <summary>After a start: extensions that were waiting for it.</summary>
    public void AfterStart()
    {
        if (Directory.Exists(Folder)) foreach (var d in Directory.EnumerateDirectories(Folder, Coming + "*").ToList()) Drop(d);
        if (!b.Engine.Extensions) return;
        var note = Path.Combine(Folder, "add.txt");
        if (File.Exists(note))
        {
            var paths = File.ReadAllLines(note);
            File.Delete(note);
            foreach (var path in paths.Where(Directory.Exists)) Load(path, Manifest.Of(path), said => { if (said.Length > 0) b.Front?.Toast.Say(said, seconds: 8); });
        }
        Look();
        if (Sources.Count > 0 && b.Settings.On("check_updates")) Later.After(90_000, () => Check(null));
    }

    static void Drop(string folder)
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // -- from the makers themselves -------------------------------------------------------------------------------------------------

    readonly HashSet<string> _getting = [];
    readonly Dictionary<string, string> _newer = [];
    static string Agent => $"Bebrow/{Browser.Version} (extensions)";

    void Get(MainWindow w, KnownExtension k)
    {
        if (!_getting.Add(k.Key)) return;
        b.Pages.Push("extensions");
        var source = new JsonMap { ["key"] = k.Key };
        Prepare(w, k.Name, to =>
        {
            var (version, url, size) = k.Newest(Net.Text(k.Releases, Agent, 8 << 20)) ?? throw new Package.Bad("its maker has no finished file for it at the moment");
            source["version"] = version;
            Directory.CreateDirectory(Folder);
            var file = to + ".tmp";
            try
            {
                using (var f = File.Create(file)) Net.Fetch(url, f, Agent, Math.Clamp(size, 1, 200L << 20));
                Package.Unpack(file, to);
            }
            finally { File.Delete(file); }
        }, source, () => { _getting.Remove(k.Key); b.Pages.Push("extensions"); });
    }

    /// <summary>Looks for newer versions of those that came from their makers. Those from the store are the engine's business.</summary>
    void Check(MainWindow? w)
    {
        var have = Sources.Values.OfType<JsonMap>().Select(s => (Key: s.Text("key"), Version: s.Text("version"))).ToList();
        Task.Run(() =>
        {
            var found = new Dictionary<string, string>();
            var failed = "";
            foreach (var k in KnownExtension.All.Where(k => have.Any(h => h.Key == k.Key)))
                try { if (k.Newest(Net.Text(k.Releases, Agent, 8 << 20)) is { } n) found[k.Key] = n.Version; }
                catch (Net.Failed e) { failed = e.Message; }
            Later.Run(() =>
            {
                foreach (var (k, v) in found) _newer[k] = v;
                var n = have.Count(h => found.TryGetValue(h.Key, out var v) && v != h.Version);
                b.Pages.Push("extensions");
                w?.Toast.Say(failed.Length > 0 ? $"Could not look for updates: {failed}" : n == 0 ? "Your extensions are up to date" : $"{n} {(n == 1 ? "extension has" : "extensions have")} a newer version", seconds: 6);
            });
        });
    }

    // -- the store ------------------------------------------------------------------------------------------------------------------------

    void OpenStore(MainWindow w) => w.NewTab($"https://{Store}/");

    /// <summary>The page of a tab is there. In the store the person needs an engine that was started for extensions.</summary>
    public void Arrived(Tab t)
    {
        if (t.Host != Store || b.Engine.Extensions || t.Private || t != t.Window.Current || t.Window.Info.Visible) return;
        var w = t.Window;
        w.Info.Ask("To add extensions here, Bebrow has to start once with extensions switched on. Your tabs come back.", [("Not now", w.Info.Hide), ("Restart now", () => { b.Settings["use_extensions"] = true; b.Quit(true); })], w.Info.Hide);
    }

    /// <summary>The store's own Add button works in WebView2: the engine asks, checks and installs by itself. All that Bebrow
    /// has to do is to leave the file alone, and to see afterwards what came.</summary>
    public bool TakenByEngine(Tab t, string url)
    {
        if (t.Private || !b.Engine.Extensions || t.Host != Store || !Address.Host(url).EndsWith(".googleusercontent.com", StringComparison.Ordinal) && !Address.Host(url).EndsWith(".google.com", StringComparison.Ordinal)) return false;
        Watch(t.Window);
        return true;
    }

    Later.Timer? _watch;
    void Watch(MainWindow w)
    {
        _watch?.Dispose();
        b.WithAnyPage(p => p.Extensions(before =>
        {
            var had = before.Select(x => x.Id).ToHashSet();
            var until = Clock.Now + 180;
            _watch = Later.Every(1500, () =>
            {
                if (Clock.Now > until || b.Quitting) { _watch?.Dispose(); return; }
                b.WithAnyPage(q => q.Extensions(now =>
                {
                    foreach (var (id, name, _) in now.Where(x => had.Add(x.Id)))
                    {
                        Keep(id, FromStore);
                        until = 0;
                        Changed();
                        w.Toast.Say($"{name} was added. Its button is in the toolbar.", seconds: 8);
                    }
                }));
            });
        }));
    }

    // -- switching and removing ---------------------------------------------------------------------------------------------------------

    internal void Switch(string id, string name, bool on, Action? done = null)
    {
        var off = Off;
        if (on)
        {
            if (PlaceOf(id) is not { } at || !off.Remove(id)) { done?.Invoke(); return; }
            Files.WriteJson(OffFile, off);
            b.WithAnyPage(p => p.AddExtension(at, (said, now) =>
            {
                if (now.Length > 0) Keep(now, at);
                else { off[id] = name; Files.WriteJson(OffFile, off); b.Front?.Toast.Say(said, seconds: 8); }
                done?.Invoke();
            }));
            return;
        }
        if (IsFromStore(id) && PlaceOf(id) is { } theirs)
        {
            // Out of the engine means gone from its folder, so keep a copy to put back.
            var to = Path.Combine(Folder, $"store {id}");
            try { Drop(to); Package.Copy(theirs, to); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { b.Front?.Toast.Say("The extension could not be switched off: its files could not be copied", seconds: 8); done?.Invoke(); return; }
            Keep(id, to);
        }
        off[id] = name;
        Files.WriteJson(OffFile, off);
        b.WithAnyPage(p => p.RemoveExtension(id, () => { b.ExtensionsMoved(); done?.Invoke(); }));
    }

    public void Pin(string id, bool on)
    {
        var pins = Pins;
        if (on) pins[id] = true; else pins.Remove(id);
        Files.WriteJson(PinsFile, pins);
        Changed();
    }

    internal void Remove(string id)
    {
        b.WithAnyPage(p => p.RemoveExtension(id, () =>
        {
            if (!IsFromStore(id) && PlaceOf(id) is { } at) Drop(at);
            Keep(id, null);
            foreach (var (file, map) in ((string, JsonMap)[])[(OffFile, Off), (PinsFile, Pins)])
                if (map.Remove(id)) Files.WriteJson(file, map);
            Changed();
        }));
    }
}
