using Bebrow.Kit;

namespace Bebrow;

/// <summary>Help with reading, with the keyboard, and small things to do with an address.</summary>
sealed unsafe partial class MainWindow
{
    bool Live => Current is { Page: { Gone: false }, Problem: null, Blank: false };

    /// <summary>Letters on everything that can be pressed, for people who do not use a mouse.</summary>
    public void ShowHints()
    {
        if (!Live) return;
        var t = Current!;
        Announce("Type the letters on a link or button to press it. Escape ends.");
        t.ShowHints(said =>
        {
            if (said == "none") Toast.Say("There is nothing to press in this part of the page");
            else if (said == "off") Toast.Say("This needs JavaScript, which is off for this site");
            else if (said.StartsWith("http", StringComparison.Ordinal)) NewTab(said, true, t);
        });
    }

    public void ToggleCaret()
    {
        if (!Live) return;
        Current!.ToggleCaret();
        Toast.Say(Current.Caret ? "Text cursor on. The arrow keys move through the page, with Shift they select." : "Text cursor off", Current.Caret ? "Turn off" : "", ToggleCaret);
    }

    // -- reading aloud ------------------------------------------------------------------------------------------------------------

    public void ReadAloud()
    {
        if (!Live) return;
        var t = Current!;
        if (t.Aloud) { t.Steer("stop"); return; }
        var held = false;
        void Bar() => Info.Ask($"Reading aloud: {Short(t.Label, 60)}", [(held ? "Go on" : "Pause", () => { held = !held; t.Steer("pause"); Bar(); }), ("Back", () => t.Steer("back")), ("Next", () => t.Steer("next")), ("Stop", () => t.Steer("stop"))], () => t.Steer("stop"));
        t.ReadAloud(said =>
        {
            if (Info.Visible && Info.Name.StartsWith("Reading aloud", StringComparison.Ordinal)) { Info.Hide(); ShowQuestion(); }
            if (said == "voice") Toast.Say("This computer has no voice for reading aloud. Windows adds them in its settings under Time and language, Speech.", "Open settings", () => Win.Open("ms-settings:speech"), 10);
            else if (said == "none") Toast.Say("This needs JavaScript, which is off for this site");
        });
        if (t.Aloud) Bar();
    }

    // -- headings ------------------------------------------------------------------------------------------------------------------------

    /// <summary>The headings of a page as a menu, to get to a part of it quickly.</summary>
    public void Headings()
    {
        if (!Live) return;
        var t = Current!;
        t.Outline(all =>
        {
            if (t != Current) return;
            if (all.Count == 0) { Toast.Say("This page has no headings"); return; }
            var top = all.Min(h => h.Level);
            Menu.Show(this, [.. all.Select((h, i) => new Item(new string(' ', Math.Min(h.Level - top, 5) * 4) + Short(h.Text, 70), () => t.GoToHeading(i)))], ToScreen(Area.Left + S(24), Area.Top + S(12)), true);
        });
    }

    // -- hiding things ----------------------------------------------------------------------------------------------------------------------

    /// <summary>Something on a page that the person does not want to see again.</summary>
    public void HideSomething()
    {
        if (!Live || !Current!.Web) return;
        var t = Current;
        Toast.Say("Click what should be hidden. Arrow up takes more, Escape ends.", seconds: 8);
        t.Pick(selector =>
        {
            Toast.Hide();
            if (selector.Length == 0 || t.Gone) return;
            var host = Settings.SiteKey(t.Host);
            var rule = $"{host}##{selector}";
            var s = Browser.Settings;
            s["own_rules"] = string.Join('\n', s.Text("own_rules").Split('\n', StringSplitOptions.RemoveEmptyEntries).Append(rule));
            t.HideNow(selector);
            Toast.Say($"Hidden on {host} from now on", "Undo", () =>
            {
                s["own_rules"] = string.Join('\n', s.Text("own_rules").Split('\n').Where(r => r != rule));
                t.Reload();
            }, 10);
        });
    }

    // -- addresses ------------------------------------------------------------------------------------------------------------------------------

    public void CopyClean(string url)
    {
        var clean = CleanLink.Of(url);
        Win.Copy(Hwnd, clean);
        Toast.Say(clean == url ? "Copied. There was nothing in it that follows you." : "Copied without the parts that follow you");
    }

    public const string LaterFolder = "Read later";

    /// <summary>Keeps a page for later, in a bookmark folder of its own. It leaves the folder when it is taken out there.</summary>
    public void ReadLater(string url, string title)
    {
        var lib = Browser.Library;
        if (lib.Bookmark(url) is { } has) { Toast.Say(has.Folder == LaterFolder ? "It is in “Read later” already" : "This page is bookmarked already"); return; }
        if (!lib.AddBookmark(url, title.Length > 0 ? title : Bebrow.Address.Display(url), LaterFolder)) return;
        Browser.MarksChanged();
        Toast.Say("Kept under “Read later”", "Undo", () => { lib.RemoveBookmark(url); Browser.MarksChanged(); });
    }

    /// <summary>Opens a page that was kept. It leaves the list, and one press keeps it there.</summary>
    public void OpenLater(Entry e)
    {
        OpenUrl(e.Url, Current is not { Blank: true });
        if (!Browser.Library.RemoveBookmark(e.Url)) return;
        Browser.MarksChanged();
        Toast.Say("Taken off the list", "Keep it", () => { Browser.Library.AddBookmark(e.Url, e.Title, LaterFolder); Browser.MarksChanged(); }, 8);
    }

    List<Item> LaterItems()
    {
        var all = Browser.Library.BookmarksInOrder().Where(e => e.Folder == LaterFolder).Reverse().Take(20).ToList();
        var items = new List<Item>();
        if (Current is { Web: true } t) { items.Add(new("Keep this page for later", () => ReadLater(t.Url, t.Label), "Ctrl+Shift+E")); items.Add(Item.Separator); }
        items.AddRange(all.Select(e => new Item(Short(e.Title, 60), () => OpenLater(e)) { Icon = "globe", Picture = Browser.Icons.Of(e.Url) }));
        if (all.Count == 0) items.Add(new("Nothing kept for later") { Enabled = false });
        return items;
    }

    /// <summary>The address as a picture that a phone can read. It is drawn here and goes nowhere.</summary>
    public void ShowQr()
    {
        if (Current is not { Web: true } t) return;
        if (Qr.Of(CleanLink.Of(t.Url)) is not { } code) { Toast.Say("This address is too long for a QR code"); return; }
        var d = new Dialog(this, "QR code") { WidthAt100 = 360 };
        d.Text(Short(t.Label, 80), Font.LargeStrong, 0);
        d.Text("Point a phone's camera at it to open the page there.", soft: true);
        d.Put(new QrPicture(code) { Name = $"QR code for {Bebrow.Address.Display(t.Url)}", Role = Role.Text }, 14, w => w);
        d.Button("Copy address", () => { d.Close(); CopyClean(t.Url); });
        d.Button("Close", d.Close, true);
        d.Show();
    }

    sealed class QrPicture(bool[,] code) : Element
    {
        public override void Paint(Canvas c, Palette p)
        {
            var n = code.GetLength(0);
            var each = Math.Max(1, Math.Min(Box.Width, Box.Height) / (n + 8)); // whole pixels, and the empty edge a reader needs
            var ground = Box.Middle(each * (n + 8), each * (n + 8));
            c.Fill(ground, 0xFFFFFFFF); // light behind dark in every look, or phones do not read it
            for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++)
                    if (code[y, x]) c.Fill(Rect.At(ground.Left + (x + 4) * each, ground.Top + (y + 4) * each, each, each), 0xFF000000);
        }
    }

    // -- sound --------------------------------------------------------------------------------------------------------------------------------------

    List<Item> Playing()
    {
        var items = new List<Item>();
        foreach (var t in Browser.Tabs.Where(t => t.Audible || t.Muted))
        {
            items.Add(new(Short(t.Label, 50), () => GoToTab(t)) { Icon = "sound", Picture = t.Icon });
            items.Add(new(t.Muted ? "Unmute" : "Mute", () => t.Mute(!t.Muted)));
        }
        return items;
    }
}

/// <summary>Every command of BeBrow by its name, with its shortcut beside it. For people who know what they want and not where it is.</summary>
sealed class CommandSearch : Flyout
{
    sealed class Row : Element
    {
        public Item Item = null!;
        public override void Paint(Canvas c, Palette p)
        {
            if (Selected) c.Round(Box, Sizes.Radius, p.Press, p.Contrast ? p.Ink : 0);
            else if (Hot) c.Round(Box, Sizes.Radius, p.Hover);
            if (Item.Checked == true) c.Icon("check", Rect.At(Box.Left + c.S(8), Box.Top, c.S(18), Box.Height), p.Soft, 14);
            c.Text(Name, new(Box.Left + c.S(32), Box.Top, Box.Right - c.S(110), Box.Bottom), Font.Normal, p.Ink);
            c.Text(Item.Keys, new(Box.Right - c.S(170), Box.Top, Box.Right - c.S(12), Box.Bottom), Font.Normal, p.Soft, Align.Right);
        }
    }

    readonly List<Item> _all;
    readonly TextBox _box;
    readonly Scroller _list;
    int _at;

    public CommandSearch(MainWindow w, Element from, List<Item> all) : base(w, from)
    {
        _all = all;
        Root.Name = "Find a command";
        _box = Root.Add(new TextBox("Find a command") { Hint = "Find a command or a shortcut" });
        _list = Root.Add(new Scroller("Commands"));
        _list.Place = (x, y, width) =>
        {
            foreach (var k in _list.Kids) { k.Box = Rect.At(x, y, width - (_list.Scrolls ? S(8) : 0), S(32)); y += S(33); }
            return y;
        };
        _box.Changed = _ => { _at = 0; Fill(); };
        _box.Entered = () => Use(_at);
        _box.Escaped = Close;
        _box.KeyFirst = vk =>
        {
            if (vk is not (0x28 or 0x26) || _list.Kids.Count == 0) return false;
            _at = (_at + (vk == 0x28 ? 1 : -1) + _list.Kids.Count) % _list.Kids.Count;
            Mark();
            _list.Reveal(_list.Kids[_at]);
            Announce(_list.Kids[_at].Name + (((Row)_list.Kids[_at]).Item.Keys is { Length: > 0 } k ? ", " + k : ""));
            return true;
        };
        Fill();
        Hang(S(480), S(62) + 12 * S(33) + S(8));
        Focus(_box);
    }

    void Fill()
    {
        var words = _box.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        _list.Clear();
        foreach (var i in _all.Where(i => words.All(t => i.Text.Contains(t, StringComparison.CurrentCultureIgnoreCase) || i.Keys.Contains(t, StringComparison.OrdinalIgnoreCase))))
        {
            var r = _list.Add(new Row { Item = i, Role = Role.ListItem, Name = i.Text, Status = i.Keys, Tip = "" });
            r.Clicked = () => Use(_list.Kids.IndexOf(r));
        }
        Mark();
        if (Hwnd != 0 && !Client.Empty) Arrange();
    }

    void Mark()
    {
        for (var i = 0; i < _list.Kids.Count; i++) _list.Kids[i].Selected = i == _at;
        Redraw();
    }

    void Use(int i)
    {
        if (i < 0 || i >= _list.Kids.Count) return;
        var run = ((Row)_list.Kids[i]).Item.Run;
        Close();
        if (run is not null) Later.Run(run);
    }

    protected override void Layout(int width, int height)
    {
        base.Layout(width, height);
        _box.Place(Canvas, Rect.At(S(10), S(10), width - S(20), S(34)));
        _list.Arrange(new(S(10), S(54), width - S(10), height - S(8)));
    }

    protected override void Draw(Rect area)
    {
        base.Draw(area);
        if (_list.Kids.Count == 0) Canvas.Text("No command matches.", new(S(20), S(54), Client.Right, S(94)), Font.Normal, Look.Soft);
    }
}
