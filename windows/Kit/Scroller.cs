namespace Bebrow.Kit;

/// <summary>Holds more than fits, and scrolls. Its contents are placed by <see cref="Place"/>, which gets the width to
/// fill and the top to start from, and returns where the contents end.</summary>
public class Scroller : Element
{
    /// <summary>(left, top, width) to the bottom of the contents.</summary>
    public Func<int, int, int, int>? Place;
    public int Offset { get; private set; }
    int _content, _grab = -1, _grabOffset;
    bool _barHot;

    public Scroller(string name, Role role = Role.List)
    {
        (Name, Role, Tip) = (name, role, "");
    }

    int Room => Math.Max(0, _content - Box.Height);
    public bool Scrolls => Room > 0;

    public void Arrange(Rect box)
    {
        Box = box;
        if (Place is null) return;
        _content = Place(Box.Left, Box.Top - Offset, Box.Width) - (Box.Top - Offset);
        if (Offset <= Room) return;
        Offset = Room;
        Place(Box.Left, Box.Top - Offset, Box.Width);
    }

    public void To(int offset)
    {
        offset = Math.Clamp(offset, 0, Room);
        if (offset == Offset) return;
        Offset = offset;
        Place?.Invoke(Box.Left, Box.Top - Offset, Box.Width);
        Surface?.HideTip();
        Redraw();
    }

    public void Reveal(Element e)
    {
        if (e.Box.Top < Box.Top) To(Offset - (Box.Top - e.Box.Top));
        else if (e.Box.Bottom > Box.Bottom) To(Offset + e.Box.Bottom - Box.Bottom);
    }

    Rect Bar(int wide)
    {
        if (!Scrolls || Surface is not { } s) return default;
        var h = Math.Max(s.S(24), (int)((long)Box.Height * Box.Height / _content));
        var y = Box.Top + (int)((long)(Box.Height - h) * Offset / Room);
        return new(Box.Right - s.S(wide) - s.S(2), y + s.S(2), Box.Right - s.S(2), y + h - s.S(2));
    }

    public override Element? Find(int x, int y)
    {
        if (!Visible || !Box.Has(x, y)) return null;
        return Scrolls && x >= Box.Right - Surface!.S(12) ? this : base.Find(x, y);
    }

    public override bool Wheel(int steps)
    {
        if (!Scrolls) return base.Wheel(steps);
        To(Offset - steps * Surface!.S(72) / 120);
        return true;
    }

    public override void Pressed(int x, int y)
    {
        if (x < Box.Right - Surface!.S(12)) return;
        var bar = Bar(8);
        if (y < bar.Top) To(Offset - Box.Height);
        else if (y >= bar.Bottom) To(Offset + Box.Height);
        else (_grab, _grabOffset) = (y, Offset);
    }

    public override void Dragged(int x, int y)
    {
        if (_grab < 0 || Box.Height == Bar(8).Height) return;
        To(_grabOffset + (int)((long)(y - _grab) * Room / (Box.Height - Bar(8).Height)));
    }

    public override bool Released(int x, int y)
    {
        _grab = -1;
        return true;
    }

    public override void Moved(int x, int y)
    {
        var hot = Scrolls && x >= Box.Right - Surface!.S(12);
        if (hot != _barHot) Redraw();
        _barHot = hot;
    }

    public override void HotChanged(bool on)
    {
        if (!on) _barHot = false;
        base.HotChanged(on);
    }

    protected override void PaintKids(Canvas c, Palette p)
    {
        if (!Scrolls) { base.PaintKids(c, p); return; }
        c.Clip(Box);
        foreach (var k in Kids)
            if (k.Box.Bottom > Box.Top && k.Box.Top < Box.Bottom) k.PaintAll(c, p);
        c.Unclip();
    }

    public override void PaintOver(Canvas c, Palette p)
    {
        if (!Scrolls) return;
        var wide = _barHot || _grab >= 0 ? 6 : 3;
        c.Round(Bar(wide), wide / 2.0, p.Faint);
    }
}
