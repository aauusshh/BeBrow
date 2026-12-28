using System.Text;
using Bebrow.Kit;

namespace Bebrow;

/// <summary>bebrow://settings, history, bookmarks and downloads. The pages are built into the program. Only a tab that
/// Bebrow itself opened there may ask anything, and web pages can neither open nor read them.</summary>
sealed class InternalPages(Browser b)
{
    const string Common = "X-Content-Type-Options: nosniff\r\nCache-Control: no-store\r\n";
    static byte[]? _icons;

    static Request Page(byte[] body, string type) => new() { Body = body, Status = 200, Headers = $"Content-Type: {type}\r\n{Common}" };

    public Request Serve(Tab tab, string url, string body)
    {
        var path = Address.Split(url).Rest.Split('?', '#')[0];
        switch (path)
        {
            case "/page.css": return Page(Built.Bytes("page.css"), "text/css; charset=utf-8");
            case "/tokens.css": return Page(Built.Bytes("tokens.css"), "text/css; charset=utf-8");
            case "/page.js": return Page(Built.Bytes("page.js.internal"), "text/javascript; charset=utf-8");
            case "/icons.js": return Page(_icons ??= [.. "const ICONS="u8, .. Built.Bytes("icons.json")], "text/javascript; charset=utf-8");
            case "/logo.svg": return Page(Built.Bytes("logo.svg"), "image/svg+xml");
            case "/api":
                if (!tab.Internal || Json.TryParse(body) is not JsonMap ask) return Page("{}"u8.ToArray(), "application/json");
                return Page(Encoding.UTF8.GetBytes(Json.Write(Answer(tab, ask))), "application/json");
            default: return Page(Built.Bytes("index.html"), "text/html; charset=utf-8");
        }
    }

    // -- telling the pages that something changed -------------------------------------------------------------------------

    public void Push(string kind, object? value = null)
    {
        foreach (var t in b.Tabs.Where(t => t.Internal && t.Page is { Gone: false } && t.Level == Level.Live)) t.Page!.Run($"window.bebrowPush?.({Json.Quote(kind)},{Json.Write(value)})");
    }

    public void SettingChanged(string name) { if (name is not ("custom_search_url")) Push("settings"); }
    public void LookChanged() { }

    // -- answers -----------------------------------------------------------------------------------------------------------------

    static readonly JsonMap Fine = new() { ["ok"] = true };
    static JsonMap Say(string text, bool bad = false) => new() { ["said"] = text, ["bad"] = bad };

    object? Answer(Tab tab, JsonMap ask)
    {
        var w = tab.Window;
        var url = ask.Text("url");
        switch (ask.Text("do"))
        {
            case "settings": return Settings();
            case "set":
                if (Bebrow.Settings.Known(ask.Text("name")) && ask.TryGetValue("value", out var v) && v is not null) b.Settings[ask.Text("name")] = v;
                return Fine;
            case "forgetSite": b.Settings.ForgetSite(ask.Text("host")); return Fine;
            case "pickFolder": return Pick(w);
            case "openFolder": Win.Open(ask.Text("what") == "downloads" ? b.Downloads.Folder : b.Folder); return Fine;
            case "updateLists":
                b.Lists.StatusChanged = () => Push("lists", b.Lists.Status);
                b.Lists.UpdateNow();
                return Fine;
            case "clear":
                b.ClearData(ask.Flag("history"), ask.Flag("cookies"), ask.Flag("cache"), ask.Flag("passwords"), ask.Number("since") is > 0 and var s ? Library.Now - s : 0, all => Push("cleared", all));
                return Fine;
            case "default": Registration.OpenDefaultSettings(w); return Fine;
            case "pin": Pinning.Ask(w, _ => { }); return Fine;
            case "restart": Later.Run(() => b.Quit(true)); return Fine;
            case "checkUpdate": Updates.Check(true); return Fine;
            case "installUpdate": Later.Run(() => Updates.Install(w)); return Fine;
            case "remove": Later.Run(() => Registration.OpenRemover(w)); return Fine;
            case "open":
                Later.Run(() => { if (url.StartsWith("bebrow://", StringComparison.Ordinal)) w.OpenInternal(url["bebrow://".Length..]); else if (IsPage(url)) { if (ask.Flag("background")) w.NewTab(url, true, tab); else w.OpenUrl(url); } });
                return Fine;

            case "history": return List(b.Library.History(ask.Text("search"), (int)Math.Clamp(ask.Number("limit", 200), 1, 20000)));
            case "forget": if (!b.ForgetPage(url)) w.Toast.Say("The page could not be removed. The disk may be full."); return Fine;
            case "bookmarks": return List(b.Library.Bookmarks(ask.Text("search")));
            case "removeBookmark": b.Library.RemoveBookmark(url); foreach (var x in b.EachWindow) x.MarksChanged(); return Fine;
            case "editBookmark": Later.Run(() => EditBookmark.Ask(w, url)); return Fine;
            case "icons": return b.Icons.Data((ask.List("hosts") ?? []).OfType<string>());
            case "importBookmarks": Later.Run(() => BringOver.Ask(w)); return Fine;
            case "exportBookmarks": return Export(w);

            case "downloads": return DownloadList();
            case "download": Act(w, ask); return Fine;
            case "clearDownloads": b.Downloads.Clear(); return Fine;

            case "connect": return b.Connections.State();
            case "forgetApp": Later.Run(() => b.Connections.Forget(ask.Text("key"))); return Fine;
            case "copyForApp": Win.Copy(w.Hwnd, ask.Text("what") == "command" ? Setup.Program : Setup.Entry); return Fine;
            case "addToApp":
                Later.Run(() => { if (Setup.Add(ask.Text("app"), ask.Flag("folder")) is { Length: > 0 } wrong) w.Info.Ask(wrong, [("Close message", w.Info.Hide)]); });
                return Fine;

            case "extensions": return Extensions();
            case "addExtension": return AddExtension(w);
            case "extension": Extension(ask); return Fine;
            case "extensionPage": if (PageOf(ask.Text("id"), ask.Flag("options")) is { } p) w.NewTab(p); return Fine;
        }
        return Fine;
    }

    static bool IsPage(string url) => url.StartsWith("http://", StringComparison.Ordinal) || url.StartsWith("https://", StringComparison.Ordinal) || url.StartsWith("file://", StringComparison.Ordinal);

    static JsonList List(IEnumerable<Entry> entries)
    {
        var l = new JsonList();
        l.AddRange(entries.Select(e => new JsonMap { ["url"] = e.Url, ["title"] = e.Title, ["shown"] = Address.Display(e.Url), ["host"] = Address.Host(e.Url), ["when"] = e.When, ["folder"] = e.Folder }));
        return l;
    }

    JsonMap Settings()
    {
        var values = new JsonMap();
        foreach (var n in Bebrow.Settings.Names) values[n] = b.Settings[n];
        var engines = new JsonList();
        engines.AddRange(Bebrow.Settings.SearchEngines.Select(e => new JsonList { e.Key, e.Name }));
        var lists = new JsonList();
        lists.AddRange(Blocker.Sources.Where(s => s.Key != "cookies" || b.Settings.On("block_cookie_notices")).Select(s => new JsonList { s.Title, b.Lists.VersionOf(s.Key) }));
        var when = b.Lists.LastUpdate;
        return new()
        {
            ["values"] = values, ["engines"] = engines, ["sites"] = b.Settings.SitesJson(),
            ["info"] = new JsonMap
            {
                ["platform"] = "windows", ["version"] = Browser.Version, ["engine"] = $"WebView2 Runtime {b.Engine.Version}. Windows keeps it up to date.", ["engineWaiting"] = b.EngineUpdated,
                ["downloads"] = b.Downloads.Folder, ["folder"] = b.Folder, ["rules"] = (double)b.Blocker.Rules, ["lists"] = lists,
                ["listState"] = b.Lists.Status.Length > 0 ? b.Lists.Status : when > 0 ? $"Last updated {DateTimeOffset.FromUnixTimeSeconds((long)when).ToLocalTime():d MMM yyyy, HH:mm}" : "Using the lists that came with Bebrow",
                ["smartscreen"] = true, ["passwords"] = true, ["extensions"] = true, ["canDefault"] = Registration.Installed, ["isDefault"] = Registration.IsDefault, ["canPin"] = Pinning.Possible,
                ["canUpdate"] = Updates.Possible, ["updateState"] = Updates.Status, ["updateReady"] = Updates.Ready, ["canRemove"] = Registration.Remover is not null,
                ["fits"] = (double)Bebrow.Settings.FitsHere, ["gigabytes"] = (double)Bebrow.Settings.InstalledGigabytes, ["liveCost"] = b.Manager.LiveCost is > 0 and var each ? Address.Bytes(each) : "",
            },
        };
    }

    static JsonMap Pick(MainWindow w)
    {
        // The page waits for the answer, and the file window runs its own loop, so tell the page afterwards.
        Later.Run(() =>
        {
            if (Shell.AskFolder(w.Hwnd, "Download folder", w.Browser.Downloads.Folder) is { } f) w.Browser.Settings["download_dir"] = f;
        });
        return Fine;
    }

    public void ImportFile(MainWindow w)
    {
        Later.Run(() =>
        {
            if (Shell.AskOpen(w.Hwnd, "Import bookmarks", ("Bookmarks file", "*.html;*.htm")) is not { } path) return;
            try
            {
                var n = b.Library.ImportBookmarks(BookmarksFile.Read(File.ReadAllText(path), Library.Now));
                w.Toast.Say(n == 0 ? "No new bookmarks in that file" : $"{n} {(n == 1 ? "bookmark" : "bookmarks")} added");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { w.Toast.Say("That file could not be read"); }
            catch (SqliteException) { w.Toast.Say("The bookmarks could not be saved. The disk may be full."); }
            b.MarksChanged();
        });
    }

    JsonMap Export(MainWindow w)
    {
        Later.Run(() =>
        {
            if (Shell.AskSave(w.Hwnd, "Export bookmarks", b.Downloads.Folder, "Bebrow bookmarks.html", ("Bookmarks file", "*.html")) is not { } path) return;
            try
            {
                File.WriteAllText(path, BookmarksFile.Write(b.Library.Bookmarks()));
                w.Toast.Say($"Saved {Path.GetFileName(path)}", "Show in folder", () => Shell.ShowInFolder(path));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { w.Toast.Say("The file could not be written"); }
        });
        return Fine;
    }

    JsonList DownloadList()
    {
        var l = new JsonList();
        var items = b.Downloads.Items;
        for (var i = 0; i < items.Count; i++)
        {
            var d = items[i];
            l.Add(new JsonMap
            {
                ["id"] = (double)i, ["name"] = d.Name, ["progress"] = d.Progress, ["state"] = d.State, ["active"] = d.Active, ["exists"] = d.Exists, ["size"] = (double)d.Size, ["received"] = (double)d.Received,
                ["from"] = Address.ShownHost(Address.Host(d.Url)),
            });
        }
        return l;
    }

    void Act(MainWindow w, JsonMap ask)
    {
        var i = (int)ask.Number("id", -1);
        if (i < 0 || i >= b.Downloads.Items.Count) return;
        var d = b.Downloads.Items[i];
        switch (ask.Text("act"))
        {
            case "open": Later.Run(() => w.OpenDownload(d)); break;
            case "folder": Shell.ShowInFolder(d.Path); break;
            case "pause": b.Downloads.TogglePause(d); break;
            case "cancel": b.Downloads.Cancel(d); break;
            case "remove": b.Downloads.Forget(d); break;
            case "again": Later.Run(() => w.NewTab(d.Url)); break;
        }
    }

    // -- extensions -----------------------------------------------------------------------------------------------------------------------

    List<(string Id, string Name, bool On)>? _extensions;

    internal JsonMap Extensions()
    {
        if (!b.Engine.Extensions) return new() { ["items"] = new JsonList() };
        if (_extensions is not { } all)
        {
            b.WithAnyPage(p => p.Extensions(got => _extensions = got));
            return new() { ["waiting"] = true };
        }
        _extensions = null; // ask again next time
        var l = new JsonList();
        // The engine also names parts of its own, such as its PDF viewer. Those are not the person's.
        l.AddRange(all.Where(x => PlaceOf(x.Id) is not null).Select(x => new JsonMap { ["id"] = x.Id, ["name"] = x.Name, ["on"] = x.On, ["options"] = x.On && PageOf(x.Id, true) is not null, ["popup"] = x.On && PageOf(x.Id, false) is not null }));
        l.AddRange(Off.Where(x => PlaceOf(x.Key) is not null && !all.Any(y => y.Id == x.Key)).Select(x => new JsonMap { ["id"] = x.Key, ["name"] = x.Value as string ?? "", ["on"] = false }));
        return new() { ["items"] = l };
    }

    // Which copy belongs to which extension. The engine does not tell.
    string Places => Path.Combine(b.ExtensionsFolder, "places.json");
    string? PlaceOf(string id) => (Files.ReadJson(Places) as JsonMap)?.Text(id) is { Length: > 0 } name && Path.Combine(b.ExtensionsFolder, name) is var at && Directory.Exists(at) ? at : null;

    void Keep(string id, string? folder)
    {
        b.ExtensionsMoved();
        var all = Files.ReadJson(Places) as JsonMap ?? [];
        if (folder is null) all.Remove(id); else all[id] = Path.GetFileName(folder);
        Files.WriteJson(Places, all);
    }

    // Extensions that are switched off: id and name. WebView2 158 answers that it switched one off and leaves it running, so
    // Bebrow takes it out of the engine and puts it back from its own copy.
    string OffFile => Path.Combine(b.ExtensionsFolder, "off.json");
    JsonMap Off => Files.ReadJson(OffFile) as JsonMap ?? [];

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
        off[id] = name;
        Files.WriteJson(OffFile, off);
        b.WithAnyPage(p => p.RemoveExtension(id, () => { b.ExtensionsMoved(); done?.Invoke(); }));
    }

    /// <summary>WebView2 has no toolbar for extensions. The window behind such a button, and the options, open as a tab instead.</summary>
    string? PageOf(string id, bool options)
    {
        if (PlaceOf(id) is not { } at || Files.ReadJson(Path.Combine(at, "manifest.json")) is not JsonMap m) return null;
        var page = options ? m.Map("options_ui")?.Text("page") is { Length: > 0 } p ? p : m.Text("options_page") : (m.Map("action") ?? m.Map("browser_action"))?.Text("default_popup") ?? "";
        return page.Length == 0 ? null : $"chrome-extension://{id}/{page.TrimStart('/')}";
    }

    JsonMap AddExtension(MainWindow w)
    {
        Later.Run(() =>
        {
            if (Shell.AskFolder(w.Hwnd, "Folder of the extension") is not { } from) return;
            if (!File.Exists(Path.Combine(from, "manifest.json"))) { w.Toast.Say("That folder holds no extension: there is no manifest.json in it", seconds: 8); return; }
            var name = Files.ReadJson(Path.Combine(from, "manifest.json")) is JsonMap m && m.Text("name") is { Length: > 0 } n && !n.StartsWith("__", StringComparison.Ordinal) ? n : Path.GetFileName(from);
            Dialog.Ask(w, "Add this extension?", $"“{name}” may be able to read and change the pages you visit.", "Add it only if you know who made it. Bebrow keeps a copy of its folder.", [("Cancel", null), ("Add", () => Add(w, from, name))]);
        });
        return Fine;
    }

    internal void Add(MainWindow w, string from, string name)
    {
        var to = Path.Combine(b.ExtensionsFolder, Downloads.SafeName(Path.GetFileName(from)));
        for (var i = 2; Directory.Exists(to); i++) to = Path.Combine(b.ExtensionsFolder, $"{Downloads.SafeName(Path.GetFileName(from))} {i}");
        try
        {
            foreach (var f in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
            {
                var t = Path.Combine(to, Path.GetRelativePath(from, f));
                Directory.CreateDirectory(Path.GetDirectoryName(t)!);
                File.Copy(f, t);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { w.Toast.Say("The folder could not be copied"); return; }
        if (b.Engine.Extensions) b.WithAnyPage(p => p.AddExtension(to, (said, id) =>
        {
            if (id.Length > 0) Keep(id, to);
            w.Toast.Say(said.Length == 0 ? $"{name} was added" : said, seconds: 8);
            if (said.Length > 0) Drop(to);
        }));
        else
        {
            // The engine has to be started with extensions switched on; the copy is added at that start.
            File.WriteAllText(Path.Combine(b.ExtensionsFolder, "add.txt"), to);
            w.Info.Ask($"{name} starts working when Bebrow starts next time.", [("Later", w.Info.Hide), ("Restart now", () => b.Quit(true))], w.Info.Hide);
        }
    }

    /// <summary>After a start: extensions that were waiting for it.</summary>
    public void AddWaiting()
    {
        var note = Path.Combine(b.ExtensionsFolder, "add.txt");
        if (!b.Engine.Extensions || !File.Exists(note)) return;
        var path = File.ReadAllText(note);
        File.Delete(note);
        if (Directory.Exists(path)) b.WithAnyPage(p => p.AddExtension(path, (said, id) => { if (id.Length > 0) Keep(id, path); if (said.Length > 0) { Drop(path); b.Front?.Toast.Say(said, seconds: 8); } }));
    }

    static void Drop(string folder)
    {
        try { Directory.Delete(folder, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    void Extension(JsonMap ask)
    {
        var id = ask.Text("id");
        if (ask.Flag("remove")) Remove(id); else Switch(id, ask.Text("name"), ask.Flag("on"), () => Push("extensions"));
    }

    internal void Remove(string id)
    {
        b.WithAnyPage(p => p.RemoveExtension(id, () =>
        {
            if (PlaceOf(id) is { } at) Drop(at);
            Keep(id, null);
            var off = Off;
            if (off.Remove(id)) Files.WriteJson(OffFile, off);
        }));
    }
}
