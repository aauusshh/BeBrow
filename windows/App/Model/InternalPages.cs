using System.Text;
using Bebrow.Kit;

namespace Bebrow;

/// <summary>bebrow://settings, history, bookmarks and downloads. The pages are built into the program. Only a tab that
/// BeBrow itself opened there may ask anything, and web pages can neither open nor read them.</summary>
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
            case "forgetRight": b.Settings.SetRight(ask.Text("origin"), ask.Text("right"), null); return Fine;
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
            case "removeBookmark": b.Library.RemoveBookmark(url); foreach (var x in b.EachWindow) x.MarksChanged(); b.Sharing.Soon(); return Fine;
            case "editBookmark": Later.Run(() => EditBookmark.Ask(w, url)); return Fine;
            case "icons": return b.Icons.Data((ask.List("hosts") ?? []).OfType<string>());
            case "importBookmarks": Later.Run(() => BringOver.Ask(w)); return Fine;
            case "exportBookmarks": return Export(w);

            case "downloads": return DownloadList();
            case "download": Act(w, ask); return Fine;
            case "clearDownloads": b.Downloads.Clear(); return Fine;

            case "keys": return KeysDo(ask);
            case "share": return ShareDo(w, ask);
            case "extensions": return b.Extensions.ForPage();
            case "extension": Later.Run(() => b.Extensions.Do(w, ask)); return Fine;
            case "connect": return b.Connections.State();
            case "forgetApp": Later.Run(() => b.Connections.Forget(ask.Text("key"))); return Fine;
            case "trustApp": Later.Run(() => b.Connections.Let(ask.Text("key"), ask.Text("trust"))); return Fine;
            case "appFolder":
                Later.Run(() => { if (ask.Flag("none")) b.Connections.Folder = ""; else b.Connections.ChooseFolder(w.Hwnd); });
                return Fine;
            case "forgetAppSite": Later.Run(() => b.Connections.ForgetSite(ask.Text("key"), ask.Text("site"))); return Fine;
            case "copyForApp": Win.Copy(w.Hwnd, ask.Text("what") == "command" ? Setup.Program : Setup.Entry); return Fine;
            case "addToApp":
                Later.Run(() => { if (Setup.Add(ask.Text("app"), ask.Flag("folder")) is { Length: > 0 } wrong) w.Info.Ask(wrong, [("Close message", w.Info.Hide)]); });
                return Fine;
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
        lists.AddRange(Blocker.Sources.Where(s => s.Key != "cookies" || b.Settings.Text("cookie_notices") == "hide").Select(s => new JsonList { s.Title, b.Lists.VersionOf(s.Key) }));
        var when = b.Lists.LastUpdate;
        return new()
        {
            ["values"] = values, ["engines"] = engines, ["sites"] = b.Settings.SitesJson(), ["permissions"] = b.Settings.RightsJson(),
            ["info"] = new JsonMap
            {
                ["platform"] = "windows", ["version"] = Browser.Version, ["engine"] = $"WebView2 Runtime {b.Engine.Version}. Windows keeps it up to date.", ["engineWaiting"] = b.EngineUpdated,
                ["downloads"] = b.Downloads.Folder, ["folder"] = b.Folder, ["rules"] = (double)b.Blocker.Rules, ["lists"] = lists,
                ["listState"] = b.Lists.Status.Length > 0 ? b.Lists.Status : when > 0 ? $"Last updated {DateTimeOffset.FromUnixTimeSeconds((long)when).ToLocalTime():d MMM yyyy, HH:mm}" : "Using the lists that came with BeBrow",
                ["smartscreen"] = true, ["passwords"] = true, ["extensions"] = true, ["canDefault"] = Registration.Installed, ["isDefault"] = Registration.IsDefault, ["canPin"] = Pinning.Possible,
                ["canUpdate"] = Updates.Possible, ["updateState"] = Updates.Status, ["updateReady"] = Updates.Ready, ["updateBusy"] = Updates.Busy, ["page"] = Updates.Page, ["news"] = Updates.News, ["canRemove"] = Registration.Remover is not null,
                ["fits"] = (double)Bebrow.Settings.FitsHere, ["gigabytes"] = (double)Bebrow.Settings.InstalledGigabytes, ["liveCost"] = b.Manager.LiveCost is > 0 and var each ? Address.Bytes(each) : "",
            },
        };
    }

    /// <summary>The page of shortcuts. While it waits for keys, every shortcut comes here in place of doing what it does.</summary>
    JsonMap KeysDo(JsonMap ask)
    {
        var id = ask.Text("id");
        switch (ask.Text("act"))
        {
            case "listen":
                b.KeysWanted = keys =>
                {
                    b.KeysWanted = null;
                    if (Shortcuts.Problem(keys) is { } why) { Push("keys", why); return; }
                    var had = b.Keys.Of(keys);
                    b.Settings["own_keys"] = b.Keys.With(id, keys);
                    Push("keys", had is not null && had != id ? $"{keys} did “{b.Keys.All.First(c => c.Id == had).Name}” before." : "");
                };
                break;
            case "stop": b.KeysWanted = null; break;
            case "none": b.Settings["own_keys"] = b.Keys.With(id, ""); break;
            case "usual": b.Settings["own_keys"] = b.Keys.With(id, null); break;
            case "allUsual": b.Settings["own_keys"] = ""; break;
        }
        JsonList all = [.. b.Keys.All.Select(c => new JsonMap { ["id"] = c.Id, ["name"] = c.Name, ["keys"] = b.Keys.For(c.Id), ["changed"] = b.Keys.Changed(c.Id) })];
        return new() { ["all"] = all };
    }

    JsonMap ShareDo(MainWindow w, JsonMap ask)
    {
        switch (ask.Text("act"))
        {
            case "pick":
                Later.Run(() => { if (Shell.AskFolder(w.Hwnd, "A folder that all your computers see", b.Settings.Text("share_folder")) is { } f) b.Settings["share_folder"] = f; });
                break;
            case "stop": b.Settings["share_folder"] = ""; break;
            case "look": b.Sharing.Look(); break;
            case "forget": b.Sharing.Forget(ask.Text("id")); break;
        }
        return b.Sharing.ForPage();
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
            if (Shell.AskSave(w.Hwnd, "Export bookmarks", b.Downloads.Folder, "BeBrow bookmarks.html", ("Bookmarks file", "*.html")) is not { } path) return;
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
}
