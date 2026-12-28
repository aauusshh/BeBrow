namespace Bebrow.Kit;

/// <summary>One line of a menu.</summary>
public sealed class Item(string text, Action? run = null, string keys = "")
{
    public string Text = text, Keys = Element.KeysShown(keys);
    public Action? Run = run;
    public string? Icon;
    /// <summary>In place of the icon, such as the picture of a site.</summary>
    public Picture? Picture;
    /// <summary>What the middle button does, when that is something else.</summary>
    public Action? Middle;
    public bool Enabled = true, Line, Danger;
    public bool? Checked;
    /// <summary>What it is about is another thing each time, such as a closed tab, so it is no command that people look for.</summary>
    public bool Changing;
    /// <summary>The menu that opens beside it. Filled only when it opens.</summary>
    public Func<List<Item>>? Sub;
    /// <summary>A row of small buttons instead of a line of text, such as the zoom.</summary>
    public Func<Element>? Row;

    public static Item Separator => new("") { Line = true };
}

/// <summary>A menu in the look of the window. It stays inside the screen, scrolls when it is too long, and does
/// everything from the keyboard: arrows, Enter, Escape, Home, End and the first letter.</summary>
public sealed unsafe class Menu : Floating
{
    readonly Menu? _above;
    readonly Action? _closed;
    readonly Scroller _list;
    Menu? _below;
    MenuRow? _openRow;
    bool _closing;

    /// <summary>The first menu that is open, if any.</summary>
    public static Menu? Open { get; private set; }

    public static Menu Show(Surface owner, List<Item> items, Point at, bool byKeyboard = false, Action? closed = null, int alignRight = 0)
    {
        Open?.CloseAll();
        return Open = new Menu(owner, null, items, at, byKeyboard, closed, alignRight);
    }

    /// <summary>Under a button, and on the button's other side when there is no room.</summary>
    public static Menu Under(Element button, List<Item> items, bool right = false)
    {
        var s = button.Surface!;
        var box = s.ToScreen(button.Box);
        var by = s.ShowsFocus && s.FocusElement == button;
        button.Expanded = true;
        button.Redraw();
        s.Told(button, What.Expanded);
        return Show(s, items, new() { X = box.Left, Y = box.Bottom + s.S(4) }, by, () =>
        {
            button.Expanded = false;
            button.Redraw();
        }, right ? box.Right : 0);
    }

    Menu(Surface owner, Menu? above, List<Item> items, Point at, bool byKeyboard, Action? closed, int alignRight, int leftSide = 0) : base(owner, true)
    {
        (_above, _closed) = (above, closed);
        fixed (Point* p = &_rest) Win.GetCursorPos(p);
        NoTips = true;
        Canvas.Resize(1, 1, Dpi / 96f);
        Root.Role = Role.Menu;
        Root.Roving = Root.RovingDown = true;
        _list = Root.Add(new Scroller("", Role.Pane));
        var icons = items.Any(i => i.Icon is not null || i.Checked is not null);
        int text = 0, keys = 0, h = 0;
        foreach (var i in items)
        {
            if (i.Row is { } make)
            {
                var row = make();
                _list.Add(row);
                h += S(Sizes.Row);
                continue;
            }
            var e = _list.Add(new MenuRow(i, icons));
            if (i.Line) { h += S(9); continue; }
            text = Math.Max(text, Canvas.Measure(i.Text, Font.Normal));
            keys = Math.Max(keys, i.Sub is not null ? S(12) : Canvas.Measure(i.Keys, Font.Normal));
            h += S(Sizes.Row);
            e.Clicked = () => Choose(e);
            if (i.Middle is { } middle) e.MiddleClicked = () => { CloseAll(); Later.Run(middle); };
        }
        var w = Math.Clamp(S(icons ? 44 : 16) + text + S(28) + keys + S(16), S(200), S(480));
        _list.Place = (x, y, width) =>
        {
            foreach (var k in _list.Kids)
            {
                var high = k is MenuRow { Item.Line: true } ? S(9) : S(Sizes.Row);
                k.Box = Rect.At(x, y, width, high);
                if (k is not MenuRow) k.Moved(-1, -1);
                y += high;
            }
            return y;
        };
        h += S(8);
        var work = WorkArea(Rect.At(at.X, at.Y, 1, 1));
        h = Math.Min(h, work.Height - S(16));
        if (alignRight > 0) at.X = alignRight - w;
        if (leftSide > 0 && at.X + w > work.Right) at.X = leftSide - w;
        if (at.Y + h > work.Bottom && above is null && alignRight == 0) at.Y = Math.Max(work.Top, at.Y - h);
        ShowAt(at.X, at.Y, w, h, true);
        Win.SetForegroundWindow(Hwnd);
        if (byKeyboard) Focus(First());
        else Told(Root, What.Structure);
    }

    /// <summary>The menu that is open beside this one.</summary>
    public Menu? Below => _below;

    Element? First() => _list.All.FirstOrDefault(e => e.Focusable && e.Enabled);

    protected override void Layout(int width, int height)
    {
        base.Layout(width, height);
        _list.Arrange(new(S(4), S(4), width - S(4), height - S(4)));
    }

    void Choose(MenuRow row)
    {
        if (!row.Item.Enabled) return;
        if (row.Item.Sub is not null) { OpenBelow(row, ShowsFocus); return; }
        CloseAll();
        // After the window is gone, so that the action starts from the window underneath.
        if (row.Item.Run is { } run) Later.Run(run);
    }

    void OpenBelow(MenuRow row, bool byKeyboard)
    {
        if (_openRow == row && _below is not null) return;
        _below?.CloseThis();
        _openRow = row;
        row.Expanded = true;
        var box = ToScreen(row.Box);
        _below = new Menu(this, this, row.Item.Sub!(), new() { X = box.Right + S(2), Y = box.Top - S(4) }, byKeyboard, null, 0, box.Left);
    }

    protected override void Painted() { }

    internal void Over(MenuRow row)
    {
        if (row.Item.Sub is not null) Later.After(180, () => { if (Hwnd != 0 && HotElement == row) OpenBelow(row, false); });
        else if (_below is not null) Later.After(180, () => { if (Hwnd != 0 && HotElement is MenuRow r && r != _openRow) { _below?.CloseThis(); Win.SetForegroundWindow(Hwnd); } });
    }

    public override bool Key(int vk)
    {
        if (vk == 0x1B) { if (_above is null) CloseAll(); else CloseThis(); return true; }
        if (vk is 0x12 or 0x79) { CloseAll(); return true; }
        if (vk == 0x25 && _above is not null) { CloseThis(); return true; }
        if (vk == 0x27 && FocusElement is MenuRow { Item.Sub: not null } sub) { OpenBelow(sub, true); return true; }
        if (vk is 0x28 or 0x26 or 0x24 or 0x23)
        {
            var all = _list.All.Where(e => e.Focusable && e.Enabled && e is MenuRow).ToList();
            if (all.Count == 0) return true;
            var i = FocusElement is null ? -1 : all.IndexOf(FocusElement);
            Focus(all[vk switch { 0x28 => (i + 1) % all.Count, 0x26 => i <= 0 ? all.Count - 1 : i - 1, 0x24 => 0, _ => all.Count - 1 }]);
            return true;
        }
        if (vk is >= 'A' and <= 'Z' or >= '0' and <= '9' && !Win.Ctrl)
        {
            var all = _list.Kids.OfType<MenuRow>().Where(r => r.Enabled && r.Name.StartsWith(((char)vk).ToString(), StringComparison.OrdinalIgnoreCase)).ToList();
            if (all.Count == 1) { Focus(all[0]); Choose(all[0]); }
            else if (all.Count > 1) Focus(all[(all.IndexOf((FocusElement as MenuRow)!) + 1) % all.Count]);
            return true;
        }
        return base.Key(vk) || !Win.Ctrl;
    }

    /// <summary>Where the mouse was when the menu came. As long as it rests there, it chooses nothing: somebody who works with
    /// the keyboard would otherwise find the menu beside the wrong row open.</summary>
    Point _rest;
    bool _moved;

    protected override nint On(uint m, nuint w, nint l)
    {
        if (m == 0x0200 && !_moved)
        {
            Point now;
            Win.GetCursorPos(&now);
            if (now.X == _rest.X && now.Y == _rest.Y) return 0;
            _moved = true;
        }
        if (m == 0x0006 && (w & 0xFFFF) == 0 && !_closing) // the menu lost the keyboard to another window
        {
            var to = l;
            var ours = false;
            for (var up = _above; up is not null; up = up._above) ours |= up.Hwnd == to;
            for (var down = _below; down is not null; down = down._below) ours |= down.Hwnd == to;
            // A menu that opens beside this one takes the keyboard before this one knows it. Look again a moment later.
            if (!ours && _below is null) Later.Run(() => { if (_below is null) CloseAll(); });
        }
        return base.On(m, w, l);
    }

    void CloseThis()
    {
        if (_closing) return;
        _closing = true;
        _below?.CloseThis();
        if (_above is { } a)
        {
            if (a._openRow is { } row) { row.Expanded = false; row.Redraw(); }
            (a._below, a._openRow) = (null, null);
            if (a.Hwnd != 0 && !a._closing) Win.SetForegroundWindow(a.Hwnd);
        }
        else if (Open == this) Open = null;
        Close();
        _closed?.Invoke();
    }

    public void CloseAll()
    {
        var top = this;
        while (top._above is not null) top = top._above;
        top.CloseThis();
    }

    internal sealed class MenuRow : Element
    {
        public readonly Item Item;
        readonly bool _icons;

        public MenuRow(Item item, bool icons)
        {
            (Item, _icons, KeysAsTheyAre) = (item, icons, true);
            if (item.Line) { Role = Role.Pane; return; }
            (Name, Keys, Enabled, Focusable, Role, Checked) = (item.Text, item.Keys, item.Enabled, true, Role.MenuItem, item.Checked);
            if (item.Sub is not null) Expanded = false;
        }

        public override void HotChanged(bool on)
        {
            base.HotChanged(on);
            if (on && !Item.Line) (Surface as Menu)?.Over(this);
        }

        public override void Paint(Canvas c, Palette p)
        {
            if (Item.Line)
            {
                c.Fill(Rect.At(Box.Left, Box.Top + Box.Height / 2, Box.Width, 1), p.Line);
                return;
            }
            if (Enabled && (Hot || Expanded == true || Surface?.FocusElement == this && Surface.ShowsFocus)) c.Round(Box, Sizes.Radius, Down ? p.Press : p.Hover);
            var ink = !Enabled ? p.Faint : Item.Danger ? p.Danger : p.Ink;
            var x = Box.Left + c.S(12);
            if (_icons)
            {
                var icon = Checked == true ? "check" : Item.Icon;
                if (Item.Picture is { } picture && Checked != true) c.Image(picture, Rect.At(Box.Left + c.S(10), Box.Top + (Box.Height - c.S(16)) / 2, c.S(16), c.S(16)));
                else if (icon is not null) c.Icon(icon, Rect.At(Box.Left + c.S(8), Box.Top, c.S(20), Box.Height), Item.Danger ? ink : Enabled ? p.Soft : p.Faint, 16);
                x = Box.Left + c.S(38);
            }
            c.Text(Item.Text, new(x, Box.Top, Box.Right - c.S(12), Box.Bottom), Font.Normal, ink);
            if (Item.Sub is not null) c.Icon("chevron-right", new(Box.Right - c.S(26), Box.Top, Box.Right - c.S(8), Box.Bottom), p.Soft, 12);
            else if (Item.Keys.Length > 0) c.Text(Item.Keys, new(x, Box.Top, Box.Right - c.S(12), Box.Bottom), Font.Normal, p.Soft, Align.Right);
        }
    }
}
