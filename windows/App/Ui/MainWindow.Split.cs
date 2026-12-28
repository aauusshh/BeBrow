using Bebrow.Kit;

namespace Bebrow;

/// <summary>Two pages side by side. The two tabs stay two tabs; they lie beside each other in the strip, and choosing one shows both.</summary>
sealed unsafe partial class MainWindow
{
    /// <summary>The bar between the two pages. The mouse drags it, and so do the arrow keys.</summary>
    sealed class Divider : Element
    {
        readonly MainWindow _w;
        public Divider(MainWindow w) => (_w, Role, Focusable, Name, Tip, Visible) = (w, Role.Pane, true, "Divider between the two pages. The left and right arrow move it.", "", false);

        public override void Paint(Canvas c, Palette p)
        {
            c.Fill(Box, Hot || Down || Focused ? p.Press : p.Frame);
            c.Round(Rect.At(Box.Left + (Box.Width - c.S(2)) / 2, Box.Top + Box.Height / 2 - c.S(16), c.S(2), c.S(32)), 1, Focused ? p.Ink : p.Soft);
            PaintFocus(c, p);
        }

        public override void Dragged(int x, int y) => _w.Divide((x - _w.Area.Left) / (double)Math.Max(1, _w.Area.Width));
        public override void DoubleClicked(int x, int y) => _w.Divide(0.5);
        public override bool Key(int vk)
        {
            if (vk is not (0x25 or 0x27) || _w.Current is not { } t) return false;
            _w.Divide(t.Share + (vk == 0x25 ? -0.05 : 0.05));
            return true;
        }
    }

    readonly Divider _divider;

    /// <summary>The tab beside the one in front, while both can be seen.</summary>
    public Tab? Beside => !_fullPage && Current is { Partner: { Gone: false } p } && Tabs.Contains(p) ? p : null;
    /// <summary>The tab in front is the left one of the two.</summary>
    bool OnLeft => Beside is { } p && Tabs.IndexOf(Current!) < Tabs.IndexOf(p);

    /// <summary>Where the page of a tab is shown.</summary>
    public Rect Half(Tab t)
    {
        if (Beside is not { } p || t != Current && t != p) return Area;
        int gap = S(8), mark = S(3), middle = Area.Left + (int)((Area.Width - gap) * Current!.Share);
        var left = t == Current == OnLeft;
        return left ? new(Area.Left, Area.Top + mark, middle, Area.Bottom) : new(middle + gap, Area.Top + mark, Area.Right, Area.Bottom);
    }

    void Divide(double share)
    {
        if (Beside is not { } p) return;
        Current!.Share = p.Share = Math.Clamp(share, 0.2, 0.8);
        Arrange();
    }

    /// <summary>Shows a tab beside the one in front.</summary>
    public void ShowBeside(Tab other)
    {
        if (Current is not { } t || other == t || !Tabs.Contains(other) || other.Blank) return;
        if (t.Blank) { ShowTab(other); return; }
        Part(t);
        Part(other);
        (t.Partner, other.Partner) = (other, t);
        t.Share = other.Share = 0.5;
        if (other.Pinned != t.Pinned || other.Group != t.Group)
        {
            other.Pinned = t.Pinned;
            other.Group = t.Group;
        }
        GatherPairs();
        ShowTab(t);
        Browser.SaveSoon();
        Announce($"{other.Label} is beside {t.Label}");
    }

    public void OpenBeside(string url)
    {
        if (Current is not { Blank: false } t) { NewTab(url); return; }
        var n = NewTab(url, true, t);
        if (n.Page is null && !n.Making) n.EnsurePage(); // over the limit, but it is going to be seen
        ShowBeside(n);
    }

    /// <summary>One page again. Both tabs stay.</summary>
    public void EndSplit()
    {
        if (Beside is not { } p) return;
        Part(p);
        p.SetVisible(false);
        ShowCurrent();
        Browser.SaveSoon();
        Browser.Manager.Nudge();
    }

    /// <summary>The pairs of a saved session: each such tab with the one after it.</summary>
    public void RestorePairs(IReadOnlyList<double> shares)
    {
        for (var i = 0; i + 1 < Math.Min(shares.Count, Tabs.Count); i++)
            if (shares[i] is > 0 and < 1 && Tabs[i].Partner is null)
            {
                (Tabs[i].Partner, Tabs[i + 1].Partner) = (Tabs[i + 1], Tabs[i]);
                Tabs[i].Share = Tabs[i + 1].Share = Math.Clamp(shares[i], 0.2, 0.8);
            }
    }

    static void Part(Tab t)
    {
        if (t.Partner is not { } p) return;
        (t.Partner, p.Partner) = (null, null);
    }

    void SwapSides()
    {
        if (Beside is not { } p) return;
        int a = Tabs.IndexOf(Current!), b = Tabs.IndexOf(p);
        (Tabs[a], Tabs[b]) = (Tabs[b], Tabs[a]);
        Divide(1 - Current!.Share);
        Strip.Sync();
        Arrange();
        Browser.SaveSoon();
    }

    /// <summary>The two of a pair lie side by side in the strip.</summary>
    void GatherPairs()
    {
        foreach (var t in Tabs.ToArray())
        {
            if (t.Partner is not { } p) continue;
            int a = Tabs.IndexOf(t), b = Tabs.IndexOf(p);
            if (b < 0) { Part(t); continue; }
            if (Math.Abs(a - b) == 1) continue;
            Tabs.RemoveAt(b);
            Tabs.Insert(Tabs.IndexOf(t) + 1, p);
        }
    }

    /// <summary>The other page was clicked, so it is the one that the address and the buttons are about.</summary>
    void OtherHalf(Tab t)
    {
        if (t != Beside) return;
        Current = t;
        t.LastActive = Clock.Now;
        CloseFind(false);
        ShowCurrent();
    }

    public void ToggleSplit()
    {
        if (Beside is not null) { EndSplit(); return; }
        if (Current is not { Blank: false }) return;
        var others = Tabs.Where(t => t != Current && !t.Blank).OrderByDescending(t => t.LastActive).Take(20).ToList();
        if (others.Count == 0) { Toast.Say("Open another tab first, then it can be shown beside this one"); return; }
        List<Item> items = [new("Show beside this page") { Enabled = false }, .. others.Select(t => new Item(Short(t.Label, 60), () => ShowBeside(t)) { Icon = "globe", Picture = t.Icon })];
        Menu.Under(_menu, items, true);
    }

    List<Item> SplitItems() =>
    [
        new(Beside is null ? "Show another tab beside this one…" : "One page again", ToggleSplit, "Ctrl+\\") { Enabled = Current is { Blank: false } },
        new("Change sides", SwapSides, "Ctrl+Shift+\\") { Enabled = Beside is not null },
        new("Go to the other side", () => { if (Beside is { } p) { OtherHalf(p); FocusPage(); } }, "Alt+Shift+O") { Enabled = Beside is not null },
    ];

    /// <summary>The line over the page that has the keyboard, and what to say when the other one shows no page.</summary>
    void DrawSplit()
    {
        if (Beside is not { } p) return;
        foreach (var t in (Tab[])[Current!, p])
        {
            var h = Half(t);
            Canvas.Fill(new(h.Left, Area.Top, h.Right, h.Top), t == Current ? Look.Accent : Look.Line);
        }
        if (p.Page is not null && p.Problem is null) return;
        var r = Half(p);
        Canvas.Fill(r, Look.Page);
        if (p.Problem is { } bad) Canvas.Text(bad.Title, r.Shrink(S(24), S(24)), Font.Normal, Look.Soft, Align.Center);
    }

    protected override void Clicked(Element? e)
    {
        base.Clicked(e);
        if (e is not null && e != Root || Beside is not { } p) return;
        Point at;
        Win.GetCursorPos(&at);
        Win.ScreenToClient(Hwnd, &at);
        if (Half(p).Has(at.X, at.Y)) OtherHalf(p);
    }
}
