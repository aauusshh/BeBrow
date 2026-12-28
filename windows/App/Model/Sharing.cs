using Bebrow.Kit;

namespace Bebrow;

/// <summary>The same bookmarks on several computers, through a folder that they all see: one that OneDrive, Dropbox or Syncthing
/// copies, a network drive, or a USB stick. Off until a folder is chosen, and then a look once a minute.</summary>
sealed class Sharing
{
    readonly Browser _b;
    readonly Later.Calm _soon;
    readonly Dictionary<string, (long Size, DateTime Time, Computer? Read)> _read = []; // only used by the one look under way
    Later.Timer? _timer;
    Computer _me = new();
    HashSet<string> _seen = new(StringComparer.Ordinal);
    volatile string _folder = "";
    string _told = "", _toldTabs = "";
    double _wrote, _tabsAt = double.MinValue;
    bool _joined, _loaded, _busy, _again, _asked, _sure;

    public List<Computer> Others { get; private set; } = [];
    public string Status { get; private set; } = "";
    public bool On => _folder.Length > 0;
    public string Name => _b.Settings.Text("share_name") is { Length: > 0 } n ? Share.Tidy(n, 40) : Environment.MachineName + (Profiles.Mine.Length > 0 ? $" ({Profiles.Mine})" : "");

    public Sharing(Browser b) => (_b, _soon) = (b, new(2000, () => Look()));

    string StateFile => Path.Combine(_b.Folder, "share.json");

    /// <summary>Called once the window is there, and whenever the folder, the name or the switch for the tabs changed.</summary>
    public void Start()
    {
        var folder = _b.Settings.Text("share_folder");
        if (folder.Length == 0 && !On) return;
        Load();
        if (folder != _folder)
        {
            // What this computer told the others does not stay behind in a folder it no longer uses.
            // And another folder may belong to other computers, whose removals must not count against these bookmarks.
            var left = _folder;
            (_folder, _told, _toldTabs, Others) = (folder, "", "", []);
            if (left.Length > 0) { RemoveFile(left, _me.Id); _joined = false; _me.Marks.Clear(); _me.Sent.Clear(); }
            _read.Clear();
            _timer?.Dispose();
            _timer = null;
            if (On) _timer = Later.Every(60_000, () => Look());
            if (!On) Note();
            Say(On ? "Looking into the folder…" : "");
        }
        if (On) Look();
    }

    /// <summary>Something changed here. The others hear of it a moment later.</summary>
    public void Soon() { if (On && !_b.Quitting) _soon.Ask(true); }

    void Load()
    {
        if (_loaded) return;
        _loaded = true;
        var s = Files.ReadJson(StateFile) as JsonMap;
        if (Computer.Read(s?.Map("computer")) is { } me)
        {
            _me = me;
            _seen = [.. s!.List("seen").OfType<string>()];
            _wrote = s.Number("wrote");
            _joined = s.Text("folder") == _b.Settings.Text("share_folder");
            if (!_joined) _me.Marks.Clear();
        }
        else _me.Id = Share.NewId();
    }

    void Say(string status)
    {
        if (Status == status) return;
        Status = status;
        _b.Pages.Push("share");
    }

    // -- looking ------------------------------------------------------------------------------------------------------------

    public void Look()
    {
        if (!On || _b.Quitting) return;
        if (_busy) { _again = true; return; }
        _busy = true;
        var folder = _folder;
        Task.Run(() =>
        {
            List<Computer>? found = null;
            try { if (Directory.Exists(folder)) found = Read(folder); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            Later.Run(() =>
            {
                _busy = false;
                if (_b.Quitting) return;
                if (folder != _folder) { Look(); return; }
                if (found is null) Say("The folder is not there at the moment. Bebrow looks again in a minute.");
                else Merge(found);
                if (!_again) return;
                _again = false;
                Look();
            });
        });
    }

    /// <summary>Reads the files in the folder, each only when it has changed.</summary>
    List<Computer> Read(string folder)
    {
        var all = new List<Computer>();
        var there = new HashSet<string>();
        foreach (var f in new DirectoryInfo(folder).EnumerateFiles("Bebrow on *.json").Take(200))
        {
            if (f.Length > 20 << 20) continue;
            there.Add(f.Name);
            if (!_read.TryGetValue(f.Name, out var was) || was.Size != f.Length || was.Time != f.LastWriteTimeUtc || was.Read is null)
                _read[f.Name] = was = (f.Length, f.LastWriteTimeUtc, Computer.Read(Files.ReadJson(f.FullName)));
            if (was.Read is not null) all.Add(was.Read);
        }
        foreach (var name in _read.Keys.Where(n => !there.Contains(n)).ToList()) _read.Remove(name);
        return all;
    }

    void Merge(List<Computer> found)
    {
        // A data folder that was copied to a second computer brings its number along. Then this one takes a new number.
        if (found.Any(c => c.Id == _me.Id && c.When > _wrote + 1)) (_me.Id, _me.Sent, _told) = (Share.NewId(), [], "");
        var others = Share.Newest(found, _me.Id);
        var lib = _b.Library;
        if (lib.OnlyInMemory) { Say("The bookmarks cannot be read at the moment, so nothing is compared."); return; }
        var now = Library.Now;
        var known = new Dictionary<string, Mark>(_me.Marks, StringComparer.Ordinal);
        var here = lib.BookmarksInOrder();
        if (!_joined) Share.Join(known, here, others, now);
        else if (!_sure && Share.ManyGone(known, here)) { AskAboutMany(Share.Gone(known, here)); return; }
        else Share.Notice(known, here, now);
        Share.Take(known, others);
        var (add, change, remove) = Share.Steps(known, here);
        try
        {
            if (add.Count > 0) lib.ImportBookmarks(add);
            // Only when every step has worked is it known from now on. Otherwise what is missing here would look like something removed.
            foreach (var e in change) if (!lib.EditBookmark(e.Url, e.Title, e.Folder)) return;
            foreach (var u in remove) if (!lib.RemoveBookmark(u)) return;
        }
        catch (SqliteException) { Say("The bookmarks could not be saved. The disk may be full."); return; }
        (_me.Marks, _joined, _sure, Others) = (known, true, false, others);
        if (add.Count + change.Count + remove.Count > 0) _b.MarksChanged();
        Tell();
        Say(others.Count == 0 ? "No other computer has written into this folder yet." : $"Last looked at {DateTime.Now:HH:mm}.");
        Receive(now);
        _b.Pages.Push("share");
    }

    /// <summary>A damaged file or a copy from long ago looks like many bookmarks removed at once. That must not go to all computers unasked.</summary>
    void AskAboutMany(int gone)
    {
        Say($"{gone} bookmarks are gone on this computer. Bebrow asks before it removes them on the others.");
        if (_asked || _b.Windows.FirstOrDefault(w => w.Kept) is not { } w) return;
        _asked = true;
        w.Info.Ask($"{gone} bookmarks are gone on this computer. Should they go on your other computers too?",
        [
            ("Bring them back here", () => { w.Info.Hide(); _asked = false; BringBack(); }),
            ("Remove them everywhere", () => { w.Info.Hide(); _asked = false; _sure = true; Look(); }),
        ]);
    }

    void BringBack()
    {
        try { _b.Library.ImportBookmarks(Share.Steps(_me.Marks, _b.Library.BookmarksInOrder()).Add); }
        catch (SqliteException) { _b.Front?.Toast.Say("The bookmarks could not be saved. The disk may be full."); return; }
        _b.MarksChanged();
        Look();
    }

    // -- telling the others -----------------------------------------------------------------------------------------------------

    /// <summary>Writes this computer's file when something in it has changed. Tabs alone wait for five minutes, or each one that is
    /// opened would have the folder copied again.</summary>
    void Tell(bool atOnce = false)
    {
        var old = _me.Name;
        _me.Name = Name;
        _me.Sent = Share.Kept(_me.Sent, Library.Now);
        _me.When = 0;
        _me.Tabs = [];
        var now = Json.Write(_me.ToJson());
        if (_b.Settings.On("share_tabs"))
            _me.Tabs = [.. _b.EachWindow.Where(w => w.Kept).SelectMany(w => w.Tabs).Where(t => Share.IsPage(t.Url)).Take(Share.MostTabs).Select(t => new Entry(t.Url, Share.Tidy(t.Label, 500), 0))];
        var tabs = string.Join('\n', _me.Tabs.Select(t => t.Url + " " + t.Title));
        if (now == _told && (tabs == _toldTabs || (!atOnce && Clock.Now - _tabsAt < 300))) return;
        _me.When = _wrote = Library.Now;
        // First noted here, then told: a file that is newer than this note is not by this computer.
        if (!Note()) return;
        (_told, _toldTabs, _tabsAt) = (now, tabs, Clock.Now);
        var (name0, folder, id, name, data) = (_me.Name, _folder, _me.Id, Share.FileName(_me.Name, _me.Id), _me.ToJson());
        var write = Task.Run(() =>
        {
            try
            {
                if (!Directory.Exists(folder)) throw new DirectoryNotFoundException();
                Files.WriteJson(Path.Combine(folder, name), data);
                if (folder != _folder) RemoveFile(folder, id); // left while this was being written
                else if (old != name0) RemoveFile(folder, id, name);
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        });
        if (atOnce) { write.Wait(2000); return; }
        write.ContinueWith(done => { if (!done.Result) Later.Run(() => { _told = ""; Say("The folder cannot be written to. Bebrow tries again in a minute."); }); }, TaskScheduler.Default);
    }

    bool Note()
    {
        try
        {
            JsonList seen = [.. _seen.TakeLast(1000)];
            Files.WriteJson(StateFile, new JsonMap { ["computer"] = _me.ToJson(), ["seen"] = seen, ["wrote"] = _wrote, ["folder"] = _folder });
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say("The bookmarks cannot be compared, because the disk is full."); return false; }
    }

    /// <summary>Removes the files of one computer from the folder, but for the one with this name.</summary>
    static void RemoveFile(string folder, string id, string but = "")
    {
        foreach (var wait in (int[])[20, 50, 100, 200, 0]) // the service that copies the folder may hold a file for a moment
        {
            try
            {
                foreach (var f in Directory.EnumerateFiles(folder, $"Bebrow on *({id}).json").ToList())
                    if (Path.GetFileName(f) != but) File.Delete(f);
                return;
            }
            catch (DirectoryNotFoundException) { return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(wait); }
        }
    }

    /// <summary>Bebrow closes: the last changes and the tabs as they are now.</summary>
    public void End()
    {
        if (!On || !_joined || _me.Id.Length == 0) return;
        var here = _b.Library.BookmarksInOrder();
        if (!_b.Library.OnlyInMemory && !Share.ManyGone(_me.Marks, here)) Share.Notice(_me.Marks, here, Library.Now);
        Tell(true);
    }

    // -- one page to another computer ---------------------------------------------------------------------------------------------

    public void Send(Computer to, string url, string title, MainWindow w)
    {
        if (!Share.IsPage(url)) return;
        _me.Sent.Add(new(Share.NewId(), to.Id, url, Share.Tidy(title, 500), Library.Now));
        Look();
        w.Toast.Say($"On its way to {to.Name}. It shows there once the folder has been copied.");
    }

    /// <summary>What the others have sent here during the last month, newest first.</summary>
    public List<(Computer From, Sent Page)> Received => [.. Share.Arrived(Others, _me.Id, [], Library.Now).AsEnumerable().Reverse()];

    void Receive(double now)
    {
        var fresh = Share.Arrived(Others, _me.Id, _seen, now);
        if (fresh.Count == 0 || _b.Windows.FirstOrDefault(w => w is { Kept: true, Active: true }) is not { Info.Visible: false } w) return; // wait until somebody is there and no other question is open
        foreach (var x in fresh) _seen.Add(x.Page.Key);
        if (!Note()) return;
        var from = string.Join(" and ", fresh.Select(x => x.From.Name).Distinct());
        // The address is shown, because the title is whatever the page calls itself.
        var what = fresh.Count > 1 ? $"{from} sent {fresh.Count} pages here." : $"{from} sent this page: {(fresh[0].Page.Title.Length > 0 ? fresh[0].Page.Title + ", " : "")}{Address.ShownHost(Address.Host(fresh[0].Page.Url))}";
        w.Info.Ask(what, [("Not now", w.Info.Hide), (fresh.Count > 1 ? "Open all" : "Open", () => { w.Info.Hide(); foreach (var x in fresh) w.NewTab(x.Page.Url); })]);
    }

    // -- for the settings -----------------------------------------------------------------------------------------------------------

    /// <summary>A computer that is no longer used. Its bookmarks have been taken over long ago, so only its file goes.</summary>
    public void Forget(string id)
    {
        if (!On || !Share.IsId(id) || id == _me.Id) return;
        RemoveFile(_folder, id);
        Others = [.. Others.Where(o => o.Id != id)];
        _b.Pages.Push("share");
        Soon();
    }

    public JsonMap ForPage()
    {
        JsonList others = [.. Others.Select(o => new JsonMap { ["id"] = o.Id, ["name"] = o.Name, ["when"] = o.When, ["bookmarks"] = (double)o.Marks.Count(m => !m.Value.Gone), ["tabs"] = (double)o.Tabs.Count })];
        return new() { ["folder"] = _folder, ["name"] = Name, ["status"] = Status, ["others"] = others };
    }
}
