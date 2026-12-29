using Bebrow.Install;
using Bebrow.Kit;

namespace Bebrow.Remove;

/// <summary>The remover's one window: choose, see the list, confirm, watch, read the report.</summary>
sealed class RemoveWindow : Dialog
{
    public const string Class = "BebrowRemover";
    protected override string ClassName => Class;

    readonly Places _at;
    readonly bool _uninstall;
    Removal _r;
    bool _working, _done;
    public Action? Ended;
    public Removal Removal => _r;

    /// <summary>One line of the list: a heading, or a thing with its place and size.</summary>
    sealed class Row : Element
    {
        public string Right = "", Under = "", Whole = "";
        public bool Heading, Stays;
        public override void Paint(Canvas c, Palette p)
        {
            var right = c.Measure(Right, Heading ? Font.Strong : Font.Normal) + c.S(4);
            var text = new Rect(Box.Left + c.S(Heading ? 10 : 22), Box.Top, Box.Right - c.S(12), Box.Bottom);
            if (Heading)
            {
                var line = c.LineHeight(Font.Strong);
                var top = Under.Length > 0 ? text.Top + c.S(8) : text.Top + (text.Height - line) / 2 + c.S(2);
                c.Text(Name, new(text.Left, top, text.Right - right, top + line), Font.Strong, p.Ink);
                c.Text(Right, new(text.Left, top, text.Right, top + line), Font.Strong, p.Ink, Align.Right);
                if (Under.Length > 0) c.Paragraph(Under, new(text.Left, top + line + c.S(2), text.Right, Box.Bottom), Font.Small, p.Soft);
                return;
            }
            c.Text(Right, text, Font.Normal, p.Soft, Align.Right);
            var room = new Rect(text.Left, text.Top, text.Right - right - c.S(8), text.Bottom);
            if (Whole.Length > 0) Tip = c.Measure(Name, Font.Normal) > room.Width ? Whole : "";
            c.Path(Name, room, Font.Normal, Stays ? p.Soft : p.Ink);
            PaintFocus(c, p);
        }
    }

    public RemoveWindow(bool uninstall, Places at) : base(null, uninstall ? "Uninstall BeBrow" : "Remove BeBrow completely", Palette.OfSystem(Win.SystemIsDark))
    {
        (_uninstall, _at) = (uninstall, at);
        WidthAt100 = 620;
        Minimizes = true;
        _r = new(at, false);
        Dismissed = Leave;
        Closed = () => { if (_done) _r.RemoveSelfAfterwards(); Ended?.Invoke(); };
        if (uninstall) Choose(); else List();
    }

    void Leave() { if (!_working) Close(); }

    void Fresh()
    {
        ClearContents();
        WidthAt100 = 620;
    }

    void Ready()
    {
        if (Hwnd == 0) return;
        Fit(true);
        FocusFirst();
        Redraw();
    }

    // -- 1: what should happen to the browsing data -----------------------------------------------------------------------

    void Choose()
    {
        Fresh();
        WidthAt100 = 500;
        Text("Uninstall BeBrow", Font.LargeStrong, 0);
        Text("What should happen to your bookmarks, history, passwords, settings and open tabs?");
        var keep = true;
        Put(new RadioButton("Keep my browsing data", true, () => keep = true) { Note = "Only the program goes. Install BeBrow again and everything is back." }, 16);
        Put(new RadioButton("Remove everything", false, () => keep = false) { Note = "Nothing of BeBrow stays on this computer. You see the whole list first." }, 12);
        Button("Cancel", Leave);
        Button("Next", () => { _r = new(_at, keep); List(); }, true);
        Ready();
    }

    // -- 2: the list, and the confirmation ------------------------------------------------------------------------------------

    static List<string>? _guesses;

    void List()
    {
        _r.Look();
        Fresh();
        var nothing = _r.Count == 0;
        Text(nothing ? "Nothing of BeBrow was found" : _r.KeepData ? "This will be removed" : "BeBrow will be removed completely", Font.LargeStrong, 0);
        if (!nothing) Text(_r.KeepData ? "Your browsing data stays." : "This cannot be undone. Nothing is deleted until you press the button below.");

        var list = Put(new Scroller("What will be removed") { Roving = true, RovingDown = true }, 14, _ => S(nothing ? 60 : 300));
        foreach (var g in _r.Groups)
        {
            list.Add(new Row { Name = g.Title, Right = g.Size > 0 ? Address.Bytes(g.Size) : "", Under = g.Note, Heading = true });
            foreach (var t in g.Things) list.Add(new Row { Name = t.Where, Right = t.Size > 0 ? Address.Bytes(t.Size) : t.What == "Folder" ? "empty" : "", Role = Role.ListItem, Focusable = true, Whole = t.Where, Tip = "" });
        }
        if (_r.Others.Count > 0)
        {
            list.Add(new Row { Name = "Not BeBrow's, so it stays", Under = "These lie in BeBrow's folders but were not put there by BeBrow. The folders stay with them.", Heading = true });
            foreach (var o in _r.Others) list.Add(new Row { Name = o, Stays = true, Role = Role.ListItem, Focusable = true, Whole = o, Tip = "" });
        }
        if (nothing) list.Add(new Row { Name = "This account has no BeBrow program folder, shortcuts, registry entries or data.", Heading = false });
        list.Place = (x, y, w) =>
        {
            w -= list.Scrolls ? S(8) : 0;
            foreach (var r in list.Kids.OfType<Row>())
            {
                var h = !r.Heading ? S(26) : r.Under.Length == 0 ? S(36) : S(12) + Canvas.LineHeight(Font.Strong) + Canvas.Paragraph(r.Under, Rect.At(0, 0, w - S(22), 9999), Font.Small, 0, false) + S(6);
                r.Box = Rect.At(x, y, w, h);
                y += h;
            }
            return y;
        };

        if (!_r.KeepData)
        {
            Text("Not touched: files you downloaded or saved, Python and pip's cache, the WebView2 Runtime and anything else that other programs may use, and anything on GitHub.", above: 12, soft: true);
            OldFolder();
            Button("Export bookmarks…", Export, left: true).Enabled = File.Exists(Path.Combine(_at.Data, "library.db")) || File.Exists(Path.Combine(_at.OldData, "library.db"));
        }
        Button(nothing ? "Close" : "Cancel", Leave);
        if (!nothing) Button(_r.KeepData ? "Uninstall" : "Remove everything", CloseBebrowFirst, false, true);
        Ready();
    }

    /// <summary>Version 0.1 was a folder that people unpacked themselves, so only they can say which one it is.</summary>
    void OldFolder()
    {
        if (_r.OldProgram is { } set)
        {
            Put(new CheckBox("Also remove the program folder of version 0.1", true, on => { if (!on) { _r.Forget(); List(); } }) { Note = set }, 12);
            return;
        }
        _guesses ??= Removal.FindOldPrograms();
        foreach (var g in _guesses.Take(3))
            Put(new CheckBox("Also remove this program folder of version 0.1", false, on => { if (on) Take(g); }) { Note = g }, 12);
        Put(new TextButton(_guesses.Count > 0 ? "Choose another folder of version 0.1…" : "Did you use version 0.1? Choose its folder…", () =>
        {
            if (Shell.AskFolder(Hwnd, "The folder of BeBrow 0.1") is { } f) Take(f);
        }) { Plain = true }, 4);
    }

    /// <summary>Also for the tests, which cannot use Windows' own folder window.</summary>
    public void Take(string folder)
    {
        if (_r.Confirm(folder) is { Length: > 0 } why) { Tell(this, "Remove BeBrow", why); return; }
        List();
    }

    void Export()
    {
        if (Shell.AskSave(Hwnd, "Export bookmarks", Shell.DownloadsFolder, "BeBrow bookmarks.html", ("Bookmarks file", "*.html")) is { } to) ExportTo(to);
    }

    public void ExportTo(string path)
    {
        var from = File.Exists(Path.Combine(_at.Data, "library.db")) ? _at.Data : _at.OldData;
        // From a copy, so that looking changes nothing.
        var copy = Path.Combine(Path.GetTempPath(), $"bebrow-export-{Environment.ProcessId}.db");
        try
        {
            foreach (var x in (string[])["", "-wal"]) if (File.Exists(Path.Combine(from, "library.db" + x))) File.Copy(Path.Combine(from, "library.db" + x), copy + x, true);
            int n;
            using (var lib = new Library(copy))
            {
                var all = lib.Bookmarks();
                n = all.Count;
                File.WriteAllText(path, BookmarksFile.Write(all));
            }
            Tell(this, "Export bookmarks", $"{n} {(n == 1 ? "bookmark was" : "bookmarks were")} saved", path + "\n\nEvery browser can import this file.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SqliteException) { Tell(this, "Export bookmarks", "The bookmarks could not be saved", e.Message); }
        finally { foreach (var x in (string[])["", "-wal", "-shm", "-journal"]) try { File.Delete(copy + x); } catch (IOException) { } }
    }

    // -- 3: BeBrow has to be closed ----------------------------------------------------------------------------------------------

    void CloseBebrowFirst()
    {
        var still = _r.StillRunning();
        if (still.Count == 0) { Work(); return; }
        if (!Running.Open(still)) { Closing(); return; }
        Fresh();
        WidthAt100 = 460;
        Text("BeBrow is open", Font.LargeStrong, 0);
        Text("It has to be closed before it can be removed. Text you typed on a page and did not send is lost.");
        Button("Cancel", Leave);
        Button("Close BeBrow and go on", Closing, true);
        Ready();
    }

    void Closing()
    {
        Fresh();
        WidthAt100 = 460;
        Text("Closing BeBrow…", Font.LargeStrong, 0);
        Text("This takes a few seconds.", soft: true);
        Ready();
        Running.AskToClose(_r.StillRunning());
        var tries = 0;
        void Look()
        {
            if (Hwnd == 0) return;
            if (_r.StillRunning().Count == 0) { Work(); return; }
            if (++tries < 40) { Later.After(250, Look); return; }
            Fresh();
            WidthAt100 = 460;
            Text("BeBrow does not close", Font.LargeStrong, 0);
            Text("It does not answer. You can end it, or leave everything as it is.");
            Button("Cancel", Leave);
            Button("End BeBrow", () => { Running.End(_r.StillRunning()); tries = 30; Look(); }, false, true);
            Ready();
        }
        Later.After(250, Look);
    }

    // -- 4: deleting ------------------------------------------------------------------------------------------------------------------

    sealed class Bar : Element
    {
        public double Part;
        public override void Paint(Canvas c, Palette p)
        {
            c.Round(Box, 1, p.Line);
            c.Round(Rect.At(Box.Left, Box.Top, Math.Max(Box.Height, (int)(Box.Width * Math.Clamp(Part, 0, 1))), Box.Height), 1, p.Accent);
        }
    }

    void Work()
    {
        _working = true;
        _r.Look(); // things may have changed since the list was shown, but only names on BeBrow's list can go
        Fresh();
        WidthAt100 = 460;
        Text("Removing BeBrow…", Font.LargeStrong, 0);
        var bar = Put(new Bar { Name = "Progress" }, 16, _ => Math.Max(3, S(3)));
        var now = Text(" ", soft: true, above: 10);
        now.Wrap = false;
        Ready();
        var total = Math.Max(1, _r.Groups.Sum(g => g.Things.Count));
        var done = 0;
        Task.Run(() =>
        {
            Exception? wrong = null;
            Win.OleInitialize(0);
            try { _r.Run(path => { done++; Later.Run(() => { if (Hwnd == 0) return; bar.Part = done / (double)total; now.Name = Path.GetFileName(path); Redraw(); }); }); }
            catch (Exception e) { wrong = e; }
            Later.Run(() =>
            {
                _working = false;
                if (wrong is not null) _r.Eraser.Left.Add(("", "The removal stopped: " + wrong.Message));
                Finish();
            });
        });
    }

    // -- 5: the report --------------------------------------------------------------------------------------------------------------------

    void Finish()
    {
        _done = true;
        Fresh();
        WidthAt100 = 560;
        var e = _r.Eraser;
        var all = e.Left.Count == 0;
        Text(all ? "BeBrow has been removed" : "BeBrow was removed, but not all of it", Font.LargeStrong, 0);
        Text($"{e.Files:N0} files ({Address.Bytes(e.Bytes)}) and {e.Gone.Count(g => g.StartsWith("HKEY", StringComparison.Ordinal))} registry entries were deleted. This program deletes itself when you close the window.");
        if (e.Left.Count + _r.Others.Count > 0)
        {
            var list = Put(new Scroller("What is still there") { Roving = true, RovingDown = true }, 14, _ => S(Math.Min(220, 40 + 44 * (e.Left.Count + _r.Others.Count))));
            if (e.Left.Count > 0) list.Add(new Row { Name = "Could not be deleted", Heading = true });
            foreach (var (path, why) in e.Left) list.Add(new Row { Name = path, Right = why, Role = Role.ListItem, Focusable = true, Whole = $"{path}: {why}", Tip = "" });
            if (_r.Others.Count > 0) list.Add(new Row { Name = "Not BeBrow's, so it stayed", Heading = true });
            foreach (var o in _r.Others) list.Add(new Row { Name = o, Stays = true, Role = Role.ListItem, Focusable = true, Whole = o, Tip = "" });
            list.Place = (x, y, w) => { foreach (var r in list.Kids) { r.Box = Rect.At(x, y, w - (list.Scrolls ? S(8) : 0), S(((Row)r).Heading ? 36 : 26)); y += r.Box.Height; } return y; };
        }
        if (_r.StillPinned) Text("BeBrow's icon is still on the taskbar, because Windows lets only you remove it. Right-click it and choose “Unpin from taskbar”.", above: 14);
        foreach (var n in _r.Notes) Text(n, above: 12);
        if (!_r.KeepData) Text("Windows itself keeps short notes about programs that ran on this computer. Only an administrator can clear those. They hold nothing about what you browsed.", soft: true, above: 12);
        Button("Copy report", () => Win.Copy(Hwnd, _r.Report()), left: true);
        if (!all) Button("Try again", () => { _done = false; CloseBebrowFirst(); });
        Button("Close", Leave, true);
        Ready();
        Announce(all ? "BeBrow has been removed" : "BeBrow was removed, but not all of it");
    }
}
