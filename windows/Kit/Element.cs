namespace Bebrow.Kit;

public enum Role { Pane, Button, Tab, TabList, Text, Menu, MenuItem, CheckBox, Radio, List, ListItem, Link, ToolBar, Group, Alert }

/// <summary>One thing in a window: something to see, and often to press. Windows' accessibility services see the same
/// tree of elements, so a screen reader finds everything that can be clicked.</summary>
public class Element
{
    static int _ids;
    public int Id { get; } = ++_ids;
    public Rect Box;
    public Element? Parent { get; private set; }
    public List<Element> Kids { get; } = [];
    public Role Role = Role.Pane;
    /// <summary>What a screen reader says, and the tooltip when <see cref="Tip"/> is not set.</summary>
    public string Name = "";
    public string? Tip;
    /// <summary>The shortcut, for the tooltip and for screen readers.</summary>
    public string Keys { get => KeysAsTheyAre ? _keys : KeysShown(_keys); set => _keys = value; }
    string _keys = "";
    protected bool KeysAsTheyAre;
    /// <summary>The program names the usual keys everywhere. When a person has chosen others, this gives those.</summary>
    public static Func<string, string> KeysShown { get; set; } = k => k;
    /// <summary>More about its state, such as "412 MB".</summary>
    public string Status = "";
    public bool Visible = true, Enabled = true, Focusable, Selected;
    public bool? Checked, Expanded;
    /// <summary>One stop for the Tab key. Arrow keys move between the elements inside.</summary>
    public bool Roving;
    public bool RovingDown;
    public Action? Clicked;
    public Action<Point>? MenuAsked;
    public Action? MiddleClicked;
    internal Provider? Access;

    Surface? _surface;
    public Surface? Surface
    {
        get => _surface ?? Parent?.Surface;
        internal set => _surface = value;
    }

    public bool Hot => Surface?.HotElement == this;
    public bool Down => Surface?.DownElement == this && Hot;
    public bool Focused => Surface is { ShowsFocus: true } s && s.FocusElement == this;

    public T Add<T>(T kid) where T : Element
    {
        kid.Parent = this;
        Kids.Add(kid);
        return kid;
    }

    public void Insert(int at, Element kid)
    {
        kid.Parent = this;
        Kids.Insert(at, kid);
    }

    public void Remove(Element kid)
    {
        if (!Kids.Remove(kid)) return;
        Surface?.Forget(kid);
        kid.Parent = null;
        kid.Gone();
    }

    public void Clear()
    {
        foreach (var k in Kids.ToArray()) Remove(k);
    }

    /// <summary>The element left its window for good.</summary>
    protected virtual void Gone()
    {
        foreach (var k in Kids) k.Gone();
        Access?.Disconnect();
        Access = null;
    }

    public bool Showing => Visible && (Parent?.Showing ?? true);
    public IEnumerable<Element> All => Kids.SelectMany(k => k.All).Prepend(this);

    public virtual Element? Find(int x, int y)
    {
        if (!Visible || !Box.Has(x, y)) return null;
        for (var i = Kids.Count - 1; i >= 0; i--)
            if (Kids[i].Find(x, y) is { } hit) return hit;
        return this;
    }

    public void Redraw() => Surface?.Redraw(Box);

    public void PaintAll(Canvas c, Palette p)
    {
        if (!Visible || Box.Empty) return;
        Paint(c, p);
        PaintKids(c, p);
        PaintOver(c, p);
    }

    protected virtual void PaintKids(Canvas c, Palette p)
    {
        foreach (var k in Kids) k.PaintAll(c, p);
    }

    public virtual void Paint(Canvas c, Palette p) { }
    public virtual void PaintOver(Canvas c, Palette p) { }

    /// <summary>The mouse went down, moved while held, or came up. Return true from Press to keep the ordinary click away.</summary>
    public virtual void Pressed(int x, int y) { }
    public virtual void Dragged(int x, int y) { }
    /// <returns>True when this was a drag and not a click.</returns>
    public virtual bool Released(int x, int y) => false;
    public virtual void Moved(int x, int y) { }
    public virtual bool Wheel(int steps) => Parent?.Wheel(steps) ?? false;
    public virtual void DoubleClicked(int x, int y) => Surface?.ClickedOnce(this);
    public virtual void HotChanged(bool on) => Redraw();
    public virtual void FocusChanged(bool on)
    {
        if (on)
            for (var p = Parent; p is not null; p = p.Parent)
                if (p is Scroller s) { s.Reveal(this); break; }
        Redraw();
    }
    public virtual bool Key(int vk) => false;

    public virtual void Click()
    {
        if (Enabled) Clicked?.Invoke();
    }

    /// <summary>The ring that shows where the keyboard is.</summary>
    public void PaintFocus(Canvas c, Palette p, double radius = Sizes.Radius, int inset = 0)
    {
        if (Focused) c.Round(Box.Shrink(c.S(inset), c.S(inset)), radius, 0, p.Ink, 2);
    }
}

/// <summary>An icon that can be pressed.</summary>
public class IconButton : Element
{
    public string Icon;
    public Func<Palette, uint>? Color;
    public double Size;
    public bool Quiet;

    public IconButton(string icon, string name, string keys, Action clicked)
    {
        (Icon, Name, Keys, Clicked, Role, Focusable) = (icon, name, keys, clicked, Role.Button, true);
    }

    public override void Paint(Canvas c, Palette p)
    {
        if (Enabled && (Down || Expanded == true)) c.Round(Box, Sizes.Radius, p.Press);
        else if (Enabled && Hot) c.Round(Box, Sizes.Radius, p.Hover);
        c.Icon(Icon, Box, !Enabled ? p.Faint : Color?.Invoke(p) ?? (Quiet && !Hot ? p.Soft : p.Ink), Size);
        PaintFocus(c, p);
    }
}

/// <summary>A button with words. The main one of a group is filled with the accent colour.</summary>
public class TextButton : Element
{
    public bool Main, Danger, Plain;
    /// <summary>Opens a menu, so an arrow stands after the text.</summary>
    public bool Drops;
    public string? Icon;

    public TextButton(string text, Action clicked, bool main = false)
    {
        (Name, Clicked, Main, Role, Focusable, Tip) = (text, clicked, main, Role.Button, true, "");
    }

    public int Wants(Canvas c) => c.Measure(Name, Font.Normal) + c.S(Plain ? 16 : 28) + (Icon is null ? 0 : c.S(24)) + (Drops ? c.S(16) : 0);

    public override void Paint(Canvas c, Palette p)
    {
        uint fill = Main ? (Danger ? p.Danger : Hot || Down ? p.AccentHover : p.Accent) : Plain ? 0 : p.Field, ink = Main ? (Danger && !p.Dark ? 0xFFFFFFFF : p.OnAccent) : Plain ? p.Accent : p.Ink;
        if (!Enabled) (fill, ink) = (Plain ? 0 : p.Frame, p.Faint);
        c.Round(Box, Sizes.Radius, fill, Main || Plain ? 0 : p.FieldLine);
        if (Enabled && !Main && (Hot || Down)) c.Round(Box, Sizes.Radius, Down ? p.Press : p.Hover);
        var r = Box;
        if (Icon is not null)
        {
            c.Icon(Icon, Rect.At(Box.Left + c.S(8), Box.Top, c.S(20), Box.Height), ink, 16);
            r.Left += c.S(20);
        }
        if (Drops)
        {
            c.Icon("chevron-down", Rect.At(Box.Right - c.S(26), Box.Top, c.S(20), Box.Height), Enabled ? p.Soft : ink, 12);
            r.Right -= c.S(18);
        }
        c.Text(Name, r, Font.Normal, ink, Align.Center);
        if (Focused) c.Round(Main ? Box.Shrink(-c.S(2), -c.S(2)) : Box, Sizes.Radius + (Main ? 2 : 0), 0, p.Ink, 2);
    }
}

public class Label : Element
{
    public Font Font = Font.Normal;
    public Func<Palette, uint> Color = p => p.Ink;
    public Align Align;
    public bool Wrap;

    public Label(string text, Font? font = null, bool soft = false)
    {
        (Name, Role, Tip) = (text, Role.Text, "");
        if (font is { } f) Font = f;
        if (soft) Color = p => p.Soft;
    }

    public int HeightFor(Canvas c, int width) => Wrap ? c.Paragraph(Name, Rect.At(0, 0, width, 9999), Font, 0, false) : c.LineHeight(Font);

    public override void Paint(Canvas c, Palette p)
    {
        if (Wrap) c.Paragraph(Name, Box, Font, Color(p));
        else c.Text(Name, Box, Font, Color(p), Align);
    }
}

/// <summary>Bebrow's sign. It says nothing that the title beside it does not say, so it has no name for screen readers.</summary>
public class Logo : Element
{
    public const int Size = 48;
    public Logo() => Tip = "";
    public override void Paint(Canvas c, Palette p) => c.Logo(Rect.At(Box.Left, Box.Top, c.S(Size), c.S(Size)));
}

public class CheckBox : Element
{
    public string Note = "";

    public CheckBox(string text, bool on, Action<bool>? changed = null)
    {
        (Name, Checked, Role, Focusable, Tip) = (text, on, Role.CheckBox, true, "");
        Clicked = () =>
        {
            Checked = Checked != true;
            Redraw();
            Surface?.Told(this, What.Toggle);
            changed?.Invoke(Checked == true);
        };
    }

    public override void Paint(Canvas c, Palette p)
    {
        var box = Rect.At(Box.Left + c.S(2), Box.Top + (c.S(24) - c.S(18)) / 2, c.S(18), c.S(18));
        var on = Checked == true;
        c.Round(box, 3, !Enabled ? p.Frame : on ? (Hot ? p.AccentHover : p.Accent) : Hot ? p.Popup : p.Field, on ? 0 : Enabled ? p.Soft : p.Faint);
        if (on) c.Icon("check", box, Enabled ? p.OnAccent : p.Faint, 14);
        var text = Rect.At(box.Right + c.S(10), Box.Top, Box.Right - box.Right - c.S(10), c.S(24));
        c.Text(Name, text, Font.Normal, Enabled ? p.Ink : p.Faint);
        if (Note.Length > 0) c.Paragraph(Note, new(text.Left, text.Bottom, Box.Right, Box.Bottom), Font.Small, p.Soft);
        PaintFocus(c, p);
    }
}

/// <summary>One of several choices.</summary>
public sealed class RadioButton(string text, bool on, Action chosen) : CheckBox(text, on)
{
    public Action Chosen { get; } = chosen;

    public override void Click()
    {
        foreach (var other in Parent!.Kids.OfType<RadioButton>()) (other.Checked, other.Selected) = (other == this, other == this);
        Surface?.Redraw();
        Surface?.Told(this, What.Selected);
        Chosen();
    }

    public override void Paint(Canvas c, Palette p)
    {
        Role = Role.Radio;
        var box = Rect.At(Box.Left + c.S(2), Box.Top + (c.S(24) - c.S(18)) / 2, c.S(18), c.S(18));
        var on = Checked == true;
        c.Round(box, 9, on ? p.Accent : Hot ? p.Popup : p.Field, on ? 0 : p.Soft);
        if (on) c.Round(box.Shrink(c.S(5), c.S(5)), 4, p.OnAccent);
        var text = Rect.At(box.Right + c.S(10), Box.Top, Box.Right - box.Right - c.S(10), c.S(24));
        c.Text(Name, text, Font.Normal, p.Ink);
        if (Note.Length > 0) c.Paragraph(Note, new(text.Left, text.Bottom, Box.Right, Box.Bottom), Font.Small, p.Soft);
        PaintFocus(c, p);
    }
}
