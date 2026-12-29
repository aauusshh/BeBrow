using Bebrow.Kit;

namespace Bebrow;

/// <summary>A panel that hangs from a toolbar button and closes when anything else is clicked.</summary>
abstract class Flyout : Floating
{
    protected readonly MainWindow W;
    readonly Element _from;
    bool _closing;

    protected Flyout(MainWindow w, Element from) : base(w, true)
    {
        (W, _from) = (w, from);
        from.Expanded = true;
        from.Redraw();
    }

    protected void Hang(int width, int height)
    {
        var b = W.ToScreen(_from.Box);
        ShowAt(b.Right - width, b.Bottom + S(4), width, height, true);
    }

    protected override nint On(uint m, nuint w, nint l)
    {
        if (m == 0x0006 && (w & 0xFFFF) == 0 && Menu.Open is null) Later.Run(() => { if (Menu.Open is null) Close(); });
        return base.On(m, w, l);
    }

    public override bool Key(int vk)
    {
        if (vk == 0x1B) { Close(); return true; }
        return base.Key(vk);
    }

    public override bool Shortcut(int vk) => W.Shortcut(vk);

    public override void Close()
    {
        if (_closing) return;
        _closing = true;
        _from.Expanded = false;
        _from.Redraw();
        W.FlyoutClosed(this);
        base.Close();
    }
}

/// <summary>The choice of how many tabs may be live at once, the same in the list of costs and at the first start.</summary>
static class LiveTabs
{
    static readonly int[] Numbers = [5, 10, 20, 30, 50];

    /// <summary>Words for what is chosen.</summary>
    public static string Chosen(Settings s) => s.Text("live_tabs") switch { "all" => "No limit", "number" => Tabs(s.LiveLimit), _ => $"Fits this computer: {Settings.FitsHere}" };

    static string Tabs(int n) => n == 1 ? "1 tab" : $"{n} tabs";

    public static List<Item> Items(MainWindow w, Action changed)
    {
        var s = w.Browser.Settings;
        var mode = s.Text("live_tabs");
        void Choose(string name, object value) { s[name] = value; changed(); }
        List<Item> items = [new(Chosen(new Settings()), () => Choose("live_tabs", "auto")) { Checked = mode == "auto" }, Item.Separator];
        foreach (var n in Numbers.Append(mode == "number" ? s.LiveLimit : 5).Distinct().Order())
            items.Add(new(Tabs(n), () => Choose("live_tab_limit", (double)n)) { Checked = mode == "number" && n == s.LiveLimit });
        items.Add(new("No limit", () => Choose("live_tabs", "all")) { Checked = mode == "all" });
        items.Add(Item.Separator);
        items.Add(new("Another number, and when tabs sleep…", () => w.OpenInternal("settings/tabs")));
        return items;
    }

    public static TextButton Button(MainWindow w, Action changed)
    {
        TextButton b = null!;
        b = new(Chosen(w.Browser.Settings), () => Menu.Under(b, Items(w, () => { b.Name = Chosen(w.Browser.Settings); changed(); }), true))
        {
            Drops = true,
            Tip = "How many tabs may stay in memory at once. You can open as many as you like: beyond this number, the ones used longest ago go to sleep",
        };
        return b;
    }
}

/// <summary>What each tab costs, most expensive first, with everything else the browser needs under a rule.</summary>
sealed class CostFlyout : Flyout
{
    sealed class Row : Element
    {
        public Tab? Tab;
        public string Left = "", Memory = "", Cpu = "";
        public double Share;
        public readonly IconButton? Sleep;
        public Row(CostFlyout f, Tab? t)
        {
            Tab = t;
            if (t is null) return;
            Sleep = Add(new IconButton("moon", "Put to sleep", "", () => { f.W.SleepOne(t); }) { Size = 14, Quiet = true, Focusable = false });
        }

        public override void Paint(Canvas c, Palette p)
        {
            var within = Tab is not null && Surface!.HotElement is { } h && (h == this || h.Parent == this);
            if (within) c.Round(Box, Sizes.Radius, p.Hover);
            var x = Box.Left + c.S(10);
            if (Tab is not null)
            {
                var icon = Rect.At(x, Box.Top + (Box.Height - c.S(16)) / 2, c.S(16), c.S(16));
                if (Tab.Icon is { } i) c.Image(i, icon, !Tab.Awake); else c.Icon("globe", icon, p.Soft, 16);
                x += c.S(26);
            }
            var right = Box.Right - c.S(10);
            c.Text(Memory, new(right - c.S(70), Box.Top, right, Box.Bottom), Font.Normal, p.Ink, Align.Right);
            c.Text(Cpu, new(right - c.S(142), Box.Top, right - c.S(76), Box.Bottom), Font.Small, p.Soft, Align.Right);
            c.Text(Left, new(x, Box.Top, right - (Sleep is { Visible: true } ? c.S(178) : Cpu.Length > 0 ? c.S(148) : c.S(80)), Box.Bottom), Font.Normal, Tab is null ? p.Soft : p.Ink);
            if (Share > 0)
            {
                var line = Rect.At(x, Box.Bottom - c.S(4), Math.Max(c.S(3), (int)((right - x) * Share)), Math.Max(2, c.S(2)));
                c.Round(line, 1, Tab == (Surface as CostFlyout)!.W.Current ? p.Accent : p.Meter);
            }
            PaintFocus(c, p);
        }
    }

    readonly Scroller _list;
    readonly Label _title, _asleep, _present;
    readonly TextButton _all;
    readonly List<Row> _under = [];
    readonly Label _total, _totalFigure, _live;
    readonly TextButton _limit;
    readonly CheckBox _limitNote;

    public CostFlyout(MainWindow w, Element from) : base(w, from)
    {
        Root.Name = "What tabs cost";
        _title = Root.Add(new Label("What tabs cost", Font.LargeStrong));
        _list = Root.Add(new Scroller("Tabs by memory"));
        _list.Roving = _list.RovingDown = true;
        _list.Place = (x, y, width) =>
        {
            foreach (var k in _list.Kids)
            {
                k.Box = Rect.At(x, y, width - (_list.Scrolls ? S(8) : 0), S(36));
                if (k is Row { Sleep: { } s }) s.Box = Rect.At(k.Box.Right - S(182), y + S(4), S(28), S(28));
                y += S(38);
            }
            return y;
        };
        foreach (var name in (string[])["BeBrow itself", "Shared by all pages", "Pages just left, and background work"]) _under.Add(Root.Add(new Row(this, null) { Left = name }));
        _total = Root.Add(new Label("In all", Font.Strong));
        _totalFigure = Root.Add(new Label("", Font.Strong) { Align = Align.Right });
        _asleep = Root.Add(new Label("", soft: true) { Wrap = true });
        _present = Root.Add(new Label("", Font.Small, true) { Wrap = true });
        _live = Root.Add(new Label("Tabs kept live"));
        _limit = Root.Add(LiveTabs.Button(w, Refresh));
        _all = Root.Add(new TextButton("Sleep all other tabs", () => { w.SleepOthers(); }));
        _limitNote = Root.Add(new CheckBox("Show on each tab", w.Browser.Settings.On("show_tab_cost"), on => w.Browser.Settings["show_tab_cost"] = on));
        Refresh();
        var n = Math.Clamp(_list.Kids.Count, 1, 9);
        Hang(S(420), S(56) + n * S(38) + S(12) + (_under[2].Visible ? 3 : 2) * S(30) + S(38) + S(108) + S(36));
        Focus(_list.Kids.FirstOrDefault() ?? _all, false);
        w.Browser.Manager.Measure(Refresh);
    }

    public void Refresh()
    {
        if (Hwnd == 0 && _list.Kids.Count > 0) return;
        var m = W.Browser.Manager;
        var s = m.Snapshot;
        var tabs = W.Browser.Tabs.Where(t => !t.Blank).OrderByDescending(t => t.Cost.Memory).ThenBy(t => t.Label).ToList();
        var most = Math.Max(1, tabs.Select(t => t.Cost.Memory).DefaultIfEmpty(1).Max());
        var focused = (FocusElement as Row)?.Tab;
        if (!tabs.SequenceEqual(_list.Kids.OfType<Row>().Select(r => r.Tab!)))
        {
            _list.Clear();
            foreach (var t in tabs)
            {
                var r = _list.Add(new Row(this, t) { Role = Role.ListItem, Focusable = true });
                r.Clicked = () => { Close(); W.GoToTab(t); };
                r.MenuAsked = at => { if (!t.InSide) W.TabMenu(t, at); else if (t.Window.Sidebar.For(t) is { } i) Menu.Show(W, t.Window.Sidebar.ItemMenu(i), at); };
            }
            if (focused is not null && _list.Kids.OfType<Row>().FirstOrDefault(r => r.Tab == focused) is { } again) Focus(again, ShowsFocus);
        }
        foreach (var r in _list.Kids.OfType<Row>())
        {
            var t = r.Tab!;
            r.Left = t.InSide ? $"{t.Label} (sidebar)" : t.Label;
            r.Memory = !t.Awake ? "asleep" : t.Cost.Memory > 0 ? Address.Bytes(t.Cost.Memory) : "";
            r.Cpu = t.Level == Level.Frozen ? "paused" : t.Awake && t.Cost.Cpu >= 1 ? $"CPU {t.Cost.Cpu:0}%" : "";
            r.Share = t.Awake ? t.Cost.Memory / (double)most * (t.Cost.Memory > 0 ? 1 : 0) : 0;
            r.Name = $"{r.Left}, {r.Memory}{(r.Cpu.Length > 0 ? ", " + r.Cpu : "")}";
            r.Tip = W.Describe(t);
            r.Sleep!.Visible = t.Awake && !t.Visible;
        }
        (_under[0].Memory, _under[0].Cpu) = (Address.Bytes(s.Core.Memory), "");
        (_under[1].Memory, _under[1].Cpu) = (Address.Bytes(s.Helpers.Memory), "");
        (_under[2].Memory, _under[2].Cpu, _under[2].Visible) = (Address.Bytes(s.Idle.Memory), "", s.Idle.Memory > 1 << 20);
        _under[2].Tip = "Sites may leave a worker running for a while after their page is gone";
        foreach (var u in _under) (u.Name, u.Role) = ($"{u.Left}, {u.Memory}", Role.Text);
        _under[1].Tip = "The engine's main, graphics, network and sound processes";
        _totalFigure.Name = Address.Bytes(s.Total);
        // People compare the figure with the Task Manager, which counts something else.
        _present.Name = s.Present > 0 ? $"The Task Manager shows about {Address.Bytes(s.Present)} for all of this together, because it leaves out what Windows has moved out of memory." : "";
        var asleep = tabs.Count(t => !t.Awake);
        _asleep.Name = asleep == 0 ? "" : m.GivenBack > 0 ? $"{asleep} asleep, about {Address.Bytes(m.GivenBack)} given back" : $"{asleep} asleep";
        _live.Name = m.Rules.LiveLimit < W.Browser.Settings.LiveLimit ? $"Tabs kept live, {m.Rules.LiveLimit} on battery" : "Tabs kept live";
        _limit.Name = LiveTabs.Chosen(W.Browser.Settings);
        _limit.Enabled = W.Browser.Settings.On("sleep_enabled");
        _all.Enabled = tabs.Any(t => t.Awake && !t.Visible);
        if (Hwnd != 0 && !Client.Empty) Arrange();
    }

    protected override void Layout(int width, int height)
    {
        base.Layout(width, height);
        int m = S(14), y = height - S(14) - S(32);
        _all.Box = Rect.At(m, y, _all.Wants(Canvas), S(32));
        var boxW = S(30) + Canvas.Measure(_limitNote.Name, Font.Normal) + S(4);
        _limitNote.Box = Rect.At(width - m - boxW, y + S(4), boxW, S(24));
        y -= S(44);
        var limitW = _limit.Wants(Canvas);
        _limit.Box = Rect.At(width - m - limitW, y, limitW, S(32));
        _live.Box = Rect.At(m + S(10), y, width - 2 * m - S(18) - limitW, S(32));
        y -= S(38);
        _present.Box = Rect.At(m + S(10), y, width - 2 * m - S(20), S(34));
        y -= S(36);
        _total.Box = Rect.At(m + S(10), y, S(60), S(30));
        _totalFigure.Box = Rect.At(width - m - S(110), y, S(100), S(30));
        _asleep.Box = Rect.At(m + S(70), y + S(7), width - 2 * m - S(180), S(20));
        y -= S(8);
        for (var i = _under.Count - 1; i >= 0; i--)
        {
            if (!_under[i].Visible) continue;
            y -= S(28);
            _under[i].Box = Rect.At(m, y, width - 2 * m, S(28));
        }
        _title.Box = Rect.At(m + S(10), S(12), width - 2 * m, S(28));
        _list.Arrange(new(m, S(46), width - m, y - S(10)));
    }

    protected override void Draw(Rect area)
    {
        base.Draw(area);
        Canvas.Fill(new(S(24), _under[0].Box.Top - S(5), Client.Right - S(24), _under[0].Box.Top - S(5) + 1), Look.Line);
        Canvas.Fill(new(S(24), _total.Box.Top - S(3), Client.Right - S(24), _total.Box.Top - S(3) + 1), Look.Line);
        if (_list.Kids.Count == 0) Canvas.Text("No pages are open.", _list.Box, Font.Normal, Look.Soft, Align.Center);
    }
}

/// <summary>The newest downloads. The page with all of them is one click away.</summary>
sealed class DownloadsFlyout : Flyout
{
    sealed class Row : Element
    {
        public Download D = null!;
        public readonly List<IconButton> Buttons = [];
        public override void Paint(Canvas c, Palette p)
        {
            if (Hot || Buttons.Any(b => b.Hot)) c.Round(Box, Sizes.Radius, p.Hover);
            c.Icon("document", Rect.At(Box.Left + c.S(10), Box.Top, c.S(20), Box.Height), D.Exists || D.Active ? p.Soft : p.Faint, 18);
            var x = Box.Left + c.S(42);
            var right = Box.Right - c.S(8) - Buttons.Count(b => b.Visible) * c.S(32);
            c.Text(D.Name, new(x, Box.Top + c.S(7), right, Box.Top + c.S(27)), Font.Normal, D.Exists || D.Active ? p.Ink : p.Soft);
            c.Text(D.Progress, new(x, Box.Top + c.S(26), right, Box.Top + c.S(44)), Font.Small, D.State == "failed" ? p.Danger : p.Soft);
            if (D.Active && D.Size > 0)
            {
                var line = new Rect(x, Box.Bottom - c.S(6), right, Box.Bottom - c.S(4));
                c.Fill(line, p.Line);
                line.Right = x + (int)((right - x) * Math.Min(1, D.Received / (double)D.Size));
                c.Fill(line, D.State == "paused" ? p.Meter : p.Accent);
            }
            PaintFocus(c, p);
        }
    }

    readonly Label _title, _empty;
    readonly Element _list;
    readonly TextButton _all, _folder;

    public DownloadsFlyout(MainWindow w, Element from) : base(w, from)
    {
        Root.Name = "Downloads";
        _title = Root.Add(new Label("Downloads", Font.LargeStrong));
        _list = Root.Add(new Element { Role = Role.List, Name = "Downloads", Tip = "", Roving = true, RovingDown = true });
        _empty = Root.Add(new Label("Files you download will be listed here.", soft: true));
        _all = Root.Add(new TextButton("All downloads", () => { Close(); w.OpenInternal("downloads"); }));
        _folder = Root.Add(new TextButton("Open folder", () => { Close(); Win.Open(w.Browser.Downloads.Folder); }));
        Refresh();
        Hang(S(400), S(46) + Math.Max(1, _list.Kids.Count) * S(54) + S(60));
        Focus(_list.Kids.FirstOrDefault() ?? _all, false);
    }

    public void Refresh()
    {
        var items = W.Browser.Downloads.Items.Take(6).ToList();
        if (!items.SequenceEqual(_list.Kids.Cast<Row>().Select(r => r.D)))
        {
            var before = _list.Kids.Count;
            _list.Clear();
            foreach (var d in items)
            {
                var r = _list.Add(new Row { D = d, Role = Role.ListItem, Focusable = true, Tip = "" });
                r.Clicked = () => { if (d.Exists) { Close(); W.OpenDownload(d); } };
                r.MenuAsked = at => W.DownloadMenu(d, at);
                r.Buttons.Add(r.Add(new IconButton("folder", "Show in folder", "", () => Shell.ShowInFolder(d.Path)) { Size = 16, Quiet = true, Focusable = false }));
                r.Buttons.Add(r.Add(new IconButton("pause", "Pause", "", () => W.Browser.Downloads.TogglePause(d)) { Size = 16, Quiet = true, Focusable = false }));
                r.Buttons.Add(r.Add(new IconButton("close", "Cancel", "", () => W.Browser.Downloads.Cancel(d)) { Size = 12, Quiet = true, Focusable = false }));
            }
            if (before > 0 && before != items.Count && Hwnd != 0) Hang(S(400), S(46) + Math.Max(1, _list.Kids.Count) * S(54) + S(60));
        }
        foreach (Row r in _list.Kids)
        {
            r.Name = $"{r.D.Name}, {r.D.Progress}";
            r.Buttons[0].Visible = r.D.Exists;
            r.Buttons[1].Visible = r.Buttons[2].Visible = r.D.Active;
            (r.Buttons[1].Icon, r.Buttons[1].Name) = r.D.State == "paused" ? ("download", "Resume") : ("pause", "Pause");
        }
        _empty.Visible = _list.Kids.Count == 0;
        if (Hwnd != 0 && !Client.Empty) Arrange();
    }

    protected override void Layout(int width, int height)
    {
        base.Layout(width, height);
        int m = S(12), y = S(46);
        _title.Box = Rect.At(m + S(10), S(10), width - 2 * m, S(28));
        _empty.Box = Rect.At(m + S(10), y, width - 2 * m, S(40));
        _list.Box = new(m, y, width - m, y + _list.Kids.Count * S(54));
        foreach (Row r in _list.Kids)
        {
            r.Box = Rect.At(m, y, width - 2 * m, S(52));
            var x = r.Box.Right - S(6);
            foreach (var b in r.Buttons.Where(b => b.Visible).Reverse())
            {
                x -= S(32);
                b.Box = Rect.At(x, y + S(11), S(30), S(30));
            }
            y += S(54);
        }
        _all.Box = Rect.At(m + S(4), height - S(12) - S(32), _all.Wants(Canvas), S(32));
        _folder.Box = Rect.At(_all.Box.Right + S(8), height - S(12) - S(32), _folder.Wants(Canvas), S(32));
    }
}

/// <summary>Finds an open tab by its title or address, in all windows of the same kind.</summary>
sealed class TabSearch : Flyout
{
    sealed class Row : Element
    {
        public Tab Tab = null!;
        public override void Paint(Canvas c, Palette p)
        {
            if (Selected) c.Round(Box, Sizes.Radius, p.Press, p.Contrast ? p.Ink : 0);
            else if (Hot) c.Round(Box, Sizes.Radius, p.Hover);
            var icon = Rect.At(Box.Left + c.S(10), Box.Top + (Box.Height - c.S(16)) / 2, c.S(16), c.S(16));
            if (Tab.Icon is { } i) c.Image(i, icon, !Tab.Awake); else c.Icon("globe", icon, p.Soft, 16);
            var right = Box.Right - c.S(10);
            if (!Tab.Awake && !Tab.Blank) { c.Icon("moon", Rect.At(right - c.S(16), Box.Top, c.S(16), Box.Height), p.Soft, 14); right -= c.S(24); }
            var host = Address.ShownHost(Tab.Host);
            var w = Math.Min(c.Measure(host, Font.Small), Box.Width / 3);
            c.Text(host, new(right - w - 1, Box.Top, right, Box.Bottom), Font.Small, p.Soft, Align.Right);
            c.Text(Tab.Label, new(icon.Right + c.S(10), Box.Top, right - w - c.S(12), Box.Bottom), Font.Normal, p.Ink);
        }
    }

    readonly TextBox _box;
    readonly Scroller _list;
    int _at;

    public TabSearch(MainWindow w, Element from) : base(w, from)
    {
        Root.Name = "Search open tabs";
        _box = Root.Add(new TextBox("Search open tabs") { Hint = "Search open tabs" });
        _list = Root.Add(new Scroller("Open tabs"));
        _list.Place = (x, y, width) =>
        {
            foreach (var k in _list.Kids) { k.Box = Rect.At(x, y, width - (_list.Scrolls ? S(8) : 0), S(34)); y += S(36); }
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
            Announce(_list.Kids[_at].Name);
            return true;
        };
        Fill();
        Hang(S(460), S(62) + Math.Clamp(_list.Kids.Count, 2, 10) * S(36) + S(8));
        Focus(_box);
    }

    void Fill()
    {
        var t = _box.Text.Trim();
        _list.Clear();
        foreach (var tab in W.Browser.Tabs.Where(x => x.Private == W.Private && !x.Blank && !x.InSide && (t.Length == 0 || x.Label.Contains(t, StringComparison.OrdinalIgnoreCase) || x.Url.Contains(t, StringComparison.OrdinalIgnoreCase))).OrderByDescending(x => x.LastActive))
        {
            var r = _list.Add(new Row { Tab = tab, Role = Role.ListItem, Name = tab.Label, Tip = "" });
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
        var t = ((Row)_list.Kids[i]).Tab;
        Close();
        W.GoToTab(t);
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
        if (_list.Kids.Count == 0) Canvas.Text("No open tab matches.", new(S(20), S(54), Client.Right, S(94)), Font.Normal, Look.Soft);
    }
}
