using Bebrow.Kit;

namespace Bebrow;

/// <summary>One tab in the strip. Under its title runs a thin line, as long as its share of memory. That line and the
/// figure beside the title are the one thing about Bebrow meant to be remembered; the rest stays plain.</summary>
sealed class TabElement : Element
{
    readonly Strip _strip;
    readonly IconButton _close, _sound;
    public Tab Tab { get; }

    public TabElement(Strip strip, Tab tab)
    {
        (_strip, Tab) = (strip, tab);
        (Role, Focusable, Tip) = (Role.Tab, true, "");
        _close = Add(new IconButton("close", "Close tab", "", () => strip.Window.AskClose(tab)) { Focusable = false, Size = 12, Quiet = true, Keys = "Ctrl+W" });
        _sound = Add(new IconButton("sound", "Mute", "", () => tab.Mute(!tab.Muted)) { Focusable = false, Size = 14, Quiet = true });
        Clicked = () => strip.Window.ShowTab(tab);
        MiddleClicked = () => strip.Window.AskClose(tab);
        MenuAsked = at => strip.Window.TabMenu(tab, at);
    }

    bool Narrow => Box.Width < Surface!.S(64);

    public void Refresh()
    {
        Name = Tab.Label;
        Selected = Tab == _strip.Window.Current;
        Status = Tab.Blank ? "" : !Tab.Awake ? "asleep" : Tab.Cost.Memory > 0 ? Address.Bytes(Tab.Cost.Memory) + (Tab.Level == Level.Frozen ? ", paused" : "") : "";
        if (Tab.Pinned) Status = Status.Length > 0 ? "pinned, " + Status : "pinned";
        if (Tab.Group is { } g) Status = Status.Length > 0 ? $"in {g.Label}, {Status}" : $"in {g.Label}";
        if (Tab.Partner is not null) Status = Status.Length > 0 ? "side by side, " + Status : "side by side";
        Tip = _strip.Window.Describe(Tab);
        var sound = Tab.Audible || Tab.Muted;
        _sound.Visible = sound && !Narrow;
        if (sound) (_sound.Icon, _sound.Name) = Tab.Muted ? ("mute", "Unmute") : ("sound", "Mute");
        Arrange();
    }

    public void Arrange()
    {
        if (Surface is not { } s || Box.Empty) return;
        var mid = Box.Top + (Box.Height - s.S(22)) / 2;
        var within = s.HotElement is { } h && (h == this || h.Parent == this);
        _close.Visible = !Tab.Pinned && !Narrow && (Selected || within);
        _close.Box = Rect.At(Box.Right - s.S(28), mid, s.S(22), s.S(22));
        _sound.Box = Rect.At(Box.Left + s.S(32), mid, s.S(20), s.S(22));
    }

    public override void HotChanged(bool on)
    {
        Arrange();
        base.HotChanged(on);
    }

    public override void Paint(Canvas c, Palette p)
    {
        Arrange();
        var side = _strip.Side;
        var active = Selected;
        var within = Surface!.HotElement is { } h && (h == this || h.Parent == this);
        if (active) c.Round(side ? Box : new(Box.Left, Box.Top, Box.Right, Box.Bottom), side ? Sizes.Radius : 6, p.Surface, topOnly: !side);
        if (active && p.Contrast) c.Round(side ? Box : new(Box.Left, Box.Top + 1, Box.Right, Box.Bottom), side ? Sizes.Radius : 6, 0, p.Ink, 1, topOnly: !side);
        // The one that is shown beside it belongs to the same sheet.
        if (!active && _strip.Window.Beside == Tab) c.Round(side ? Box : new(Box.Left, Box.Top + c.S(3), Box.Right, Box.Bottom), side ? Sizes.Radius : 6, p.Surface, p.Contrast ? p.Ink : 0, topOnly: !side);
        else if (!active && within) c.Round(side ? Box : Box.Shrink(c.S(1), c.S(2)), Sizes.Radius, p.Hover);

        var asleep = !Tab.Awake && !Tab.Blank && !Tab.Making && Tab.Problem is null;
        var icon = Rect.At(Box.Left + (Tab.Pinned || Narrow ? (Box.Width - c.S(16)) / 2 : c.S(10)), Box.Top + (Box.Height - c.S(16)) / 2, c.S(16), c.S(16));
        if (Tab.Moving) Spinner(c, icon, p.Accent);
        else if (Tab.Problem is not null) c.Icon("warning", icon, p.Warn, 16);
        else if (Tab.Icon is { } picture) c.Image(picture, icon, asleep);
        else c.Icon(Tab.Internal ? Tab.Url.Contains("settings") ? "settings" : Tab.Url.Contains("history") ? "history" : Tab.Url.Contains("bookmarks") ? "bookmarks" : "download" : Tab.Blank ? "add" : "globe", icon, asleep ? p.Faint : p.Soft, 16);

        if (!Tab.Pinned && !Narrow)
        {
            var left = icon.Right + c.S(8) + (_sound.Visible ? c.S(22) : 0);
            var right = Box.Right - c.S(10) - (_close.Visible ? c.S(22) : 0);
            var figure = _strip.ShowCost && !Tab.Blank ? asleep ? "" : Figure(Tab.Cost.Memory) : "";
            if (_close.Visible && !active) figure = "";
            if (asleep && !_close.Visible && Box.Width >= c.S(104)) // on a small tab the name matters more, and it is grey already
            {
                c.Icon("moon", Rect.At(right - c.S(16), Box.Top, c.S(16), Box.Height), p.Soft, 14);
                right -= c.S(20);
            }
            else if (figure.Length > 0 && Box.Width >= c.S(104))
            {
                var w = c.Measure(figure, Font.Small);
                c.Text(figure, new(right - w, Box.Top, right, Box.Bottom), Font.Small, p.Soft, Align.Right);
                right -= w + c.S(8);
            }
            c.Text(Tab.Label, new(left, Box.Top, right, Box.Bottom), Font.Normal, asleep ? p.Soft : p.Ink);
        }

        // The line. Every tab is measured with the same ruler, so the lines can be compared at a glance.
        if (_strip.ShowCost && Tab.Awake && Tab.Cost.Memory > 0 && !Tab.Blank)
        {
            var room = Box.Width - c.S(20);
            var length = Math.Max(c.S(4), (int)Math.Min(room, room * (double)Tab.Cost.Memory / _strip.Longest));
            var thick = Math.Max(2, c.S(2));
            var y = side ? Box.Bottom - thick - c.S(1) : Box.Bottom - thick - (active ? c.S(3) : c.S(2));
            c.Round(Rect.At(Box.Left + c.S(10), y, length, thick), 1, active ? p.Accent : Tab.BusySince is not null ? p.Warn : p.Meter);
        }
        if (Tab.Group is { } g) c.Fill(side ? Rect.At(Box.Left - c.S(6), Box.Top, c.S(3), Box.Height + c.S(2)) : Rect.At(Box.Left, Box.Top - c.S(3), Box.Width, Math.Max(2, c.S(2))), p.Contrast ? p.Ink : g.Fill);
        PaintFocus(c, p, side ? Sizes.Radius : 6, 1);
    }

    public static string Figure(long bytes) => bytes <= 0 ? "" : bytes < 1000L << 20 ? (bytes >> 20).ToString(System.Globalization.CultureInfo.InvariantCulture) : (bytes / (double)(1L << 30)).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " GB";

    void Spinner(Canvas c, Rect r, uint color)
    {
        c.Arc(r.Shrink(c.S(1), c.S(1)), _strip.Turn, 270, color, Math.Max(1.5f, 1.5f * c.Scale));
    }

    // -- dragging ----------------------------------------------------------------------------------------------------

    int _fromX, _fromY;
    bool _dragging;

    public override void Pressed(int x, int y)
    {
        (_fromX, _fromY, _dragging) = (x, y, false);
        _strip.Window.ShowTab(Tab);
    }

    public override void Dragged(int x, int y)
    {
        var far = Surface!.S(6);
        if (!_dragging && Math.Abs(x - _fromX) < far && Math.Abs(y - _fromY) < far) return;
        _dragging = true;
        _strip.DragTo(this, x, y);
    }

    public override bool Released(int x, int y)
    {
        if (!_dragging) return true; // the tab was shown on the way down already
        _dragging = false;
        if (x >= 0 && _strip.IsFarOut(x, y)) _strip.Window.MoveOut(Tab);
        return true;
    }

    public override void DoubleClicked(int x, int y) { }

    public override bool Key(int vk)
    {
        if (vk == 0x2E) { _strip.Window.AskClose(Tab); return true; }
        if (Win.Ctrl && Win.Shift && vk is 0x25 or 0x26 or 0x27 or 0x28)
        {
            _strip.Window.MoveTab(Tab, _strip.Window.Tabs.IndexOf(Tab) + (vk is 0x25 or 0x26 ? -1 : 1));
            return true;
        }
        return false;
    }
}

/// <summary>The name of a group, before its tabs. A press closes the group up or opens it.</summary>
sealed class GroupElement : Element
{
    readonly Strip _strip;
    public TabGroup Group { get; }

    public GroupElement(Strip strip, TabGroup g)
    {
        (_strip, Group) = (strip, g);
        (Role, Focusable) = (Role.Button, true);
        Clicked = () => strip.Window.Toggle(g);
        MenuAsked = at => strip.Window.GroupMenu(g, at);
        Refresh();
    }

    public void Refresh()
    {
        var n = _strip.Window.Of(Group).Count;
        (Name, Expanded, Status) = (Group.Label, !Group.Closed, n == 1 ? "1 tab" : $"{n} tabs");
        Tip = $"{Group.Label}: {Status}. Click to {(Group.Closed ? "open" : "close up")}, right-click for more";
    }

    string Shown => Group.Closed ? $"{Group.Label} {_strip.Window.Of(Group).Count}" : Group.Name;
    public int Wants(Canvas c) => Shown.Length == 0 ? c.S(22) : Math.Min(c.S(150), c.Measure(Shown, Font.Small) + c.S(18));

    public override void Paint(Canvas c, Palette p)
    {
        var r = _strip.Side ? Box : new(Box.Left + c.S(2), Box.Top + c.S(6), Box.Right - c.S(2), Box.Bottom - c.S(6));
        if (!_strip.Side && Shown.Length == 0) r = r.Middle(c.S(12), c.S(12));
        c.Round(r, Sizes.Radius, p.Contrast ? p.Surface : Group.Fill, p.Contrast ? p.Ink : 0);
        if (Hot || Down) c.Round(r, Sizes.Radius, 0x26FFFFFF);
        var ink = p.Contrast ? p.Ink : 0xFFFFFFFF;
        if (_strip.Side)
        {
            c.Icon(Group.Closed ? "chevron-right" : "chevron-down", Rect.At(r.Right - c.S(26), r.Top, c.S(18), r.Height), ink, 12);
            c.Text(Group.Closed ? Shown : Group.Label, new(r.Left + c.S(10), r.Top, r.Right - c.S(30), r.Bottom), Font.Normal, ink);
        }
        else c.Text(Shown, r.Shrink(c.S(4), 0), Font.Small, ink, Align.Center);
        if (Focused) c.Round(r.Shrink(-c.S(2), -c.S(2)), Sizes.Radius + 2, 0, p.Ink, 2);
    }

    public override bool Key(int vk)
    {
        if (!Win.Ctrl || !Win.Shift || vk is not (0x25 or 0x26 or 0x27 or 0x28)) return false;
        _strip.Window.MoveGroup(Group, vk is 0x25 or 0x26 ? -1 : 1);
        if (_strip.For(Group) is { } now) Surface?.Focus(now);
        return true;
    }
}

/// <summary>All tabs, along the top or down the side.</summary>
sealed class Strip : Element
{
    public MainWindow Window { get; }
    public bool Side { get; set; }
    public bool ShowCost { get; set; } = true;
    /// <summary>The memory that fills a tab's whole line.</summary>
    public long Longest { get; private set; } = 512L << 20;
    public float Turn { get; private set; }
    readonly IconButton _new, _all;
    readonly Scroller _side;
    Later.Timer? _spin;
    int _firstShown;

    public Strip(MainWindow w)
    {
        Window = w;
        (Role, Name, Tip, Roving) = (Role.TabList, "Tabs", "", true);
        _side = new Scroller("Tabs", Role.Pane) { Visible = false };
        _new = new IconButton("add", "New tab", "Ctrl+T", () => w.NewTab());
        w.Root.Add(_new);
        _all = new IconButton("chevron-down", "All tabs", "Ctrl+Shift+A", w.SearchTabs) { Visible = false };
        w.Root.Add(_all);
    }

    public IconButton NewButton => _new;
    /// <summary>Shown while there are more tabs than the row can hold.</summary>
    public IconButton AllButton => _all;
    IEnumerable<TabElement> Elements => (Side ? _side.Kids : Kids).OfType<TabElement>();

    IEnumerable<GroupElement> Names => (Side ? _side.Kids : Kids).OfType<GroupElement>();
    public GroupElement? For(TabGroup g) => Names.FirstOrDefault(n => n.Group == g);

    /// <summary>The tabs that can be seen now, in their order.</summary>
    public IEnumerable<TabElement> Shown => Elements.Where(e => !e.Box.Empty);

    /// <summary>Brings the elements in line with the tabs, keeping those that stay.</summary>
    public void Sync()
    {
        var holder = (Element)(Side ? _side : this);
        if (Side && _side.Parent is null) { Clear(); Add(_side); _side.Visible = true; }
        if (!Side && _side.Parent is not null) { _side.Clear(); Remove(_side); }
        var have = Elements.ToDictionary(e => e.Tab);
        // What the strip shows, in its order: each tab, and before the first one of a group the group's name.
        var want = new List<object>();
        foreach (var t in Window.Tabs)
        {
            if (t.Group is { } g && !want.Contains(g)) want.Add(g);
            want.Add(t);
        }
        var same = holder.Kids.Select(k => k is TabElement e ? e.Tab : k is GroupElement n ? (object)n.Group : k).Where(o => o is Tab or TabGroup).SequenceEqual(want);
        if (!same)
        {
            foreach (var (t, e) in have) if (!Window.Tabs.Contains(t)) holder.Remove(e);
            var names = Names.ToDictionary(n => n.Group);
            foreach (var (g, n) in names) if (!want.Contains(g)) holder.Remove(n);
            holder.Kids.RemoveAll(k => k is TabElement or GroupElement);
            foreach (var o in want)
                if (o is Tab t) { if (have.TryGetValue(t, out var e)) holder.Kids.Add(e); else holder.Add(new TabElement(this, t)); }
                else if (o is TabGroup g) { if (names.TryGetValue(g, out var n)) holder.Kids.Add(n); else holder.Add(new GroupElement(this, g)); }
        }
        RovingDown = Side;
        Place();
        Update();
        if (!same) Surface?.Told(this, What.Structure);
    }

    public void Update()
    {
        Longest = Math.Max(512L << 20, Window.Tabs.Select(t => t.Cost.Memory).DefaultIfEmpty().Max());
        foreach (var e in Elements) e.Refresh();
        foreach (var n in Names) n.Refresh();
        // Where movement is not wanted, the sign for loading stands still.
        var spinning = Window.Tabs.Any(t => t.Moving) && Win.Animates && !Window.Browser.Settings.On("less_motion");
        if (spinning && _spin is not { Active: true }) _spin = Later.Every(50, Spin);
        else if (!spinning) _spin?.Dispose();
        Redraw();
    }

    void Spin()
    {
        if (Surface is not { Hwnd: not 0 } s) { _spin?.Dispose(); return; }
        Turn = (Turn + 24) % 360;
        foreach (var e in Elements.Where(e => e.Tab.Moving)) s.Redraw(e.Box);
    }

    public TabElement? For(Tab t) => Elements.FirstOrDefault(e => e.Tab == t);

    public void Place()
    {
        if (Surface is not { } s || Box.Empty) return;
        if (Side)
        {
            _all.Visible = false;
            _side.Place = (x, y, w) =>
            {
                foreach (var e in _side.Kids)
                {
                    var inside = e is TabElement { Tab.Group: not null } ? s.S(10) : 0;
                    if (e is TabElement { Tab.Group.Closed: true }) { e.Box = default; continue; }
                    var high = e is GroupElement ? s.S(26) : s.S(34);
                    e.Box = Rect.At(x + inside, y, w - inside - (_side.Scrolls ? s.S(6) : 0), high);
                    y += high + s.S(2);
                }
                return y;
            };
            _side.Arrange(Box);
            if (Window.Current is { } cur && For(cur) is { } shown) _side.Reveal(shown);
            return;
        }
        foreach (var e in Elements) e.Box = default;
        var tabs = Elements.Where(e => e.Tab.Group is not { Closed: true }).ToList();
        var pinned = tabs.Count(t => t.Tab.Pinned);
        var names = Names.ToDictionary(n => n.Group, n => Math.Min(n.Wants(s.Canvas), Box.Width / 5));
        var room = Box.Width - s.S(38) - Math.Min(names.Values.Sum(), Box.Width / 2); // the button for a new tab
        int pin = s.S(40), most = s.S(240), least = s.S(34);
        var others = tabs.Count - pinned;
        _all.Visible = others * least > room - pinned * pin;
        if (_all.Visible) room -= s.S(34);
        var each = others == 0 ? most : Math.Clamp((room - pinned * pin) / others, least, most);
        var fits = others == 0 ? tabs.Count : Math.Max(1, (room - pinned * pin) / each);
        // With more tabs than fit, show those around the current one.
        var at = Window.Current is { } c ? tabs.FindIndex(t => t.Tab == c) - pinned : 0;
        if (fits >= others) _firstShown = 0;
        else if (at >= 0) _firstShown = Math.Clamp(at < _firstShown ? at : at >= _firstShown + fits ? at - fits + 1 : _firstShown, 0, others - fits);
        var x = Box.Left;
        var end = Box.Right - s.S(38) - (_all.Visible ? s.S(34) : 0);
        var at_ = 0;
        foreach (var k in Kids)
        {
            // The name of a group stands where its tabs are, also when those are out of sight.
            var inView = at_ < pinned || (at_ - pinned >= _firstShown && at_ - pinned < _firstShown + fits);
            if (k is GroupElement n)
            {
                var wide = names[n.Group];
                n.Box = (inView || at_ >= tabs.Count && _firstShown + fits >= others) && x + wide <= end ? Rect.At(x, Box.Top, wide, Box.Height) : default;
                x += n.Box.Width;
            }
            else if (k is TabElement { Tab.Group: not { Closed: true } } e)
            {
                var w = e.Tab.Pinned ? pin : each;
                if (inView) { e.Box = Rect.At(x, Box.Top, w, Box.Height); x += w; }
                at_++;
            }
        }
        _new.Box = Rect.At(x + s.S(4), Box.Top + (Box.Height - s.S(28)) / 2, s.S(30), s.S(28));
        _all.Box = Rect.At(_new.Box.Right + s.S(2), _new.Box.Top, s.S(30), s.S(28));
        if (_all.Visible) _all.Name = $"All {Window.Tabs.Count} tabs";
    }

    public override bool Wheel(int steps)
    {
        if (Side) return base.Wheel(steps);
        Window.StepTab(steps > 0 ? -1 : 1);
        return true;
    }

    public void DragTo(TabElement e, int x, int y)
    {
        var all = Elements.ToList();
        var to = all.FindIndex(o => !o.Box.Empty && (Side ? y < o.Box.Bottom : x < o.Box.Right));
        if (to < 0) to = all.Count - 1;
        var from = all.IndexOf(e);
        if (to == from) return;
        // Only past the middle of the neighbour, or two tabs of different widths would flicker.
        var over = all[to].Box;
        var middle = Side ? (over.Top + over.Bottom) / 2 : (over.Left + over.Right) / 2;
        if (to > from ? (Side ? y : x) < middle : (Side ? y : x) > middle) return;
        Window.MoveTab(e.Tab, to);
    }

    public bool IsFarOut(int x, int y)
    {
        var far = Surface!.S(56);
        return Window.Tabs.Count > 1 && (Side ? x > Box.Right + far || x < Box.Left - far : y > Box.Bottom + far || y < Box.Top - far);
    }

    public override void Paint(Canvas c, Palette p)
    {
        if (Side) return;
        // Thin lines between tabs that lie side by side without a background of their own.
        TabElement? before = null;
        foreach (var e in Elements.Where(e => !e.Box.Empty))
        {
            if (before is not null && before.Box.Right == e.Box.Left && !before.Selected && before.Tab.Partner != e.Tab && !e.Selected && !before.Hot && !e.Hot) c.Fill(Rect.At(e.Box.Left, e.Box.Top + c.S(9), 1, e.Box.Height - c.S(18)), p.Line);
            before = e;
        }
    }
}
