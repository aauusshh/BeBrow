using System.Runtime.InteropServices;

namespace Bebrow.Kit;

/// <summary>A window drawn by BeBrow: it paints a tree of elements and passes them the mouse and the keyboard.</summary>
public abstract unsafe class Surface
{
    static readonly Dictionary<nint, Surface> All = [];
    static readonly HashSet<string> Classes = [];
    static Surface? _making;
    static readonly nint Arrow = Win.LoadCursorW(0, 32512);

    public nint Hwnd { get; private set; }
    public Element Root { get; }
    public Canvas Canvas { get; } = new();
    public Palette Look { get; set; } = Palette.LightLook;
    public Element? HotElement { get; private set; }
    public Element? DownElement { get; private set; }
    public Element? FocusElement { get; private set; }
    /// <summary>The keyboard was used last, so show where it is. Clicking hides the ring again.</summary>
    public bool ShowsFocus { get; private set; }
    public int Dpi { get; private set; } = 96;
    protected bool NoTips;
    bool _tracking;
    Tip? _tip;

    protected Surface()
    {
        Root = new Element { Surface = this };
    }

    public int S(double v) => (int)Math.Round(v * Dpi / 96.0);
    public Rect Client { get { Rect r; Win.GetClientRect(Hwnd, &r); return r; } }
    public Rect Outside { get { Rect r; Win.GetWindowRect(Hwnd, &r); return r; } }

    // -- the window -------------------------------------------------------------------------------------

    protected void Create(string cls, string title, uint style, uint ex, nint owner, Rect at, uint classStyle = 0)
    {
        if (Classes.Add(cls))
        {
            fixed (char* name = cls)
            {
                var c = new Win.WndClass { Size = (uint)sizeof(Win.WndClass), Style = 8 | classStyle, Proc = &Proc, Instance = Win.Instance, Name = name, Icon = Win.LoadImageW(Win.Instance, 32512, 1, 0, 0, 0x8040) };
                c.SmallIcon = Win.LoadImageW(Win.Instance, 32512, 1, Win.GetSystemMetrics(49), Win.GetSystemMetrics(50), 0x8000);
                Win.RegisterClassExW(&c);
            }
        }
        _making = this;
        var h = Win.CreateWindowExW(ex, cls, title, style, at.Left, at.Top, at.Width, at.Height, owner, 0, Win.Instance, 0);
        _making = null;
        if (h == 0) throw new InvalidOperationException($"no window: error {Marshal.GetLastPInvokeError()}");
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    static nint Proc(nint h, uint m, nuint w, nint l)
    {
        if (!All.TryGetValue(h, out var s))
        {
            if (_making is null) return Win.DefWindowProcW(h, m, w, l);
            s = _making;
            s.Hwnd = h;
            s.Dpi = s.DpiFor(Win.GetDpiForWindow(h));
            All[h] = s;
        }
        try
        {
            var r = s.On(m, w, l);
            if (m == 0x82) // WM_NCDESTROY
            {
                All.Remove(h);
                s.Hwnd = 0;
                s.Canvas.Dispose();
            }
            return r;
        }
        catch (Exception e)
        {
            Crash(e);
            return 0;
        }
    }

    /// <summary>What to do with an error nobody caught. A window must not vanish silently.</summary>
    public static Action<Exception> Crash { get; set; } = e => Environment.FailFast(e.ToString());

    /// <summary>How much larger than usual everything in BeBrow's own windows is, on top of what Windows says.</summary>
    public static double Enlarged { get; set; } = 1;

    int DpiFor(uint screen) => (int)Math.Round(screen * Win.TextSize * Enlarged);

    /// <summary>After a change of the text size in Windows' settings.</summary>
    protected void TakeTextSize()
    {
        var now = DpiFor(Win.GetDpiForWindow(Hwnd));
        if (now == Dpi) return;
        Dpi = now;
        Arrange();
        Redraw();
    }

    protected virtual nint On(uint m, nuint w, nint l)
    {
        int x = (short)(l & 0xFFFF), y = (short)((l >> 16) & 0xFFFF);
        switch (m)
        {
            case 0x0F: Paint(); return 0;
            case 0x14: return 1; // WM_ERASEBKGND
            case 0x05: // WM_SIZE
                if (w != 1) Arrange();
                return 0;
            case 0x02E0: // WM_DPICHANGED
                Dpi = DpiFor((uint)(w & 0xFFFF));
                var to = *(Rect*)l;
                Win.SetWindowPos(Hwnd, 0, to.Left, to.Top, to.Width, to.Height, 0x14);
                Arrange();
                return 0;
            case 0x0200: // WM_MOUSEMOVE
                if (!_tracking)
                {
                    var t = new Win.Track { Size = (uint)sizeof(Win.Track), Flags = 2, Hwnd = Hwnd };
                    _tracking = Win.TrackMouseEvent(&t) != 0;
                }
                if (DownElement is { } held) { held.Dragged(x, y); SetHot(Reaches(held, x, y) ? held : null); }
                else { var hit = Hit(x, y); SetHot(hit); hit?.Moved(x, y); }
                return 0;
            case 0x02A3: // WM_MOUSELEAVE
                _tracking = false;
                if (DownElement is null) SetHot(null);
                return 0;
            case 0x0201 or 0x0203: // WM_LBUTTONDOWN, WM_LBUTTONDBLCLK
                HideTip();
                ShowsFocus = false;
                var under = Hit(x, y);
                if (under is { Enabled: true })
                {
                    DownElement = under;
                    Win.SetCapture(Hwnd);
                    if (m == 0x0203) under.DoubleClicked(x, y); else under.Pressed(x, y);
                    under.Redraw();
                }
                Clicked(under);
                return 0;
            case 0x0202: // WM_LBUTTONUP
                if (DownElement is { } was)
                {
                    DownElement = null;
                    Win.ReleaseCapture();
                    var dragged = was.Released(x, y);
                    was.Redraw();
                    if (!dragged && was.Showing && Reaches(was, x, y) && was.Surface == this) ClickedOnce(was);
                }
                return 0;
            case 0x0215: // WM_CAPTURECHANGED
                if (DownElement is { } lost && l != Hwnd)
                {
                    DownElement = null;
                    lost.Released(-1, -1);
                    lost.Redraw();
                }
                return 0;
            case 0x0208: // WM_MBUTTONUP
                Hit(x, y)?.MiddleClicked?.Invoke();
                return 0;
            case 0x0205: // WM_RBUTTONUP
                HideTip();
                for (var e = Hit(x, y); e is not null; e = e.Parent)
                    if (e.MenuAsked is { } ask) { ask(ToScreen(x, y)); break; }
                return 0;
            case 0x020A: // WM_MOUSEWHEEL
                var at = new Point { X = x, Y = y };
                Win.ScreenToClient(Hwnd, &at);
                (Hit(at.X, at.Y) ?? Root).Wheel((short)(w >> 16));
                return 0;
            case 0x0020: // WM_SETCURSOR
                if ((l & 0xFFFF) == 1) { Win.SetCursor(Arrow); return 1; }
                break;
            case 0x0007: // WM_SETFOCUS
                FocusElement?.FocusChanged(true);
                return 0;
            case 0x0008: // WM_KILLFOCUS
                FocusElement?.FocusChanged(false);
                return 0;
            case 0x0100 or 0x0104: // WM_KEYDOWN, WM_SYSKEYDOWN
                if (Key((int)w)) return 0;
                break;
            case 0x0113 when w == TipTimer: ShowTip(); return 0;
            case 0x0133 or 0x0138 or 0x0111 when TextBox.Answer(this, m, w, l) is { } done: return done;
            case 0x003D when (int)l == -25: // WM_GETOBJECT from UI Automation
                return Provider.Answer(this, w, l);
        }
        return Win.DefWindowProcW(Hwnd, m, w, l);
    }

    protected virtual Element? Hit(int x, int y) => Root.Find(x, y);
    /// <summary>A window can give an element more room for the mouse than it is drawn in.</summary>
    bool Reaches(Element e, int x, int y) => e.Box.Has(x, y) || Hit(x, y) == e;
    protected virtual void Clicked(Element? e) { }
    /// <summary>Puts every element in its place.</summary>
    protected virtual void Layout(int width, int height) => Root.Box = new(0, 0, width, height);
    protected virtual uint Background => Look.Frame;

    public void Arrange()
    {
        if (Hwnd == 0) return;
        var r = Client;
        if (r.Empty) return;
        Canvas.Resize(r.Width, r.Height, Dpi / 96f);
        Root.Box = r;
        Layout(r.Width, r.Height);
        Win.InvalidateRect(Hwnd, null, 0);
    }

    public Point ToScreen(int x, int y)
    {
        var p = new Point { X = x, Y = y };
        Win.ClientToScreen(Hwnd, &p);
        return p;
    }

    public Rect ToScreen(Rect r)
    {
        var p = ToScreen(r.Left, r.Top);
        return Rect.At(p.X, p.Y, r.Width, r.Height);
    }

    void Paint()
    {
        Win.PaintStruct ps;
        var dc = Win.BeginPaint(Hwnd, &ps);
        if (Canvas.Width > 0 && !ps.Area.Empty)
        {
            var r = Client;
            if (r.Width != Canvas.Width || r.Height != Canvas.Height) Canvas.Resize(r.Width, r.Height, Dpi / 96f);
            Canvas.Clip(ps.Area);
            Draw(ps.Area);
            Canvas.Unclip();
            Canvas.Show(dc, ps.Area);
        }
        Win.EndPaint(Hwnd, &ps);
        Painted();
    }

    protected virtual void Painted() { }

    protected virtual void Draw(Rect area)
    {
        Canvas.Fill(area, Background);
        Root.PaintAll(Canvas, Look);
    }

    /// <summary>For the tests: what the window shows, as a PNG file.</summary>
    public void SavePicture(string path)
    {
        Arrange();
        Draw(Client);
        Canvas.Save(path);
    }

    public void Redraw(Rect r) { if (Hwnd != 0) Win.InvalidateRect(Hwnd, &r, 0); }
    public void Redraw() { if (Hwnd != 0) Win.InvalidateRect(Hwnd, null, 0); }

    public virtual void Close()
    {
        HideTip();
        if (Hwnd != 0) Win.DestroyWindow(Hwnd);
    }

    // -- mouse -------------------------------------------------------------------------------------------

    protected void SetHot(Element? e)
    {
        if (e == HotElement) return;
        var was = HotElement;
        HotElement = e;
        was?.HotChanged(false);
        e?.HotChanged(true);
        HideTip();
        if (e is not null && !NoTips && TipFor(e).Length > 0 && Hwnd != 0) Win.SetTimer(Hwnd, TipTimer, 550, 0);
    }

    internal void ClickedOnce(Element e)
    {
        if (e.Enabled) e.Click();
    }

    internal void Forget(Element e)
    {
        bool Within(Element? x) { for (; x is not null; x = x.Parent) if (x == e) return true; return false; }
        if (Within(HotElement)) HotElement = null;
        if (Within(DownElement)) DownElement = null;
        if (Within(FocusElement)) FocusElement = null;
    }

    // -- keyboard ----------------------------------------------------------------------------------------

    public void Focus(Element? e, bool ring = true)
    {
        if (e is TextBox box)
        {
            FocusElement = e;
            box.TakeFocus();
            return;
        }
        var was = FocusElement;
        FocusElement = e;
        if (ring) ShowsFocus = true;
        if (was != e) was?.FocusChanged(false);
        if (e is null) return;
        if (Hwnd != 0 && Win.GetFocus() != Hwnd) Win.SetFocus(Hwnd);
        e.FocusChanged(true);
        Told(e, What.Focus);
    }

    static Element? RovingGroup(Element e)
    {
        for (var p = e.Parent; p is not null; p = p.Parent) if (p.Roving) return p;
        return null;
    }

    static List<Element> Members(Element group) => [.. group.All.Where(e => e != group && e.Focusable && e.Showing && !e.Box.Empty)];

    /// <summary>Every place the Tab key stops at, in reading order. A group counts once.</summary>
    public List<Element> Stops()
    {
        var stops = new List<Element>();
        var groups = new HashSet<Element>();
        foreach (var e in Root.All.Where(e => e.Focusable && e.Showing && !e.Box.Empty))
        {
            if (RovingGroup(e) is { } g)
            {
                if (!groups.Add(g)) continue;
                var members = Members(g);
                stops.Add(members.Contains(FocusElement!) ? FocusElement! : members.FirstOrDefault(m => m.Selected) ?? members[0]);
            }
            else if (e.Enabled) stops.Add(e);
        }
        return stops;
    }

    /// <summary>Moves on by the Tab key. False at the end, when the page should come next.</summary>
    public bool Step(bool back)
    {
        ShowsFocus = true;
        var stops = Stops();
        if (stops.Count == 0) return false;
        var at = FocusElement is null ? (back ? stops.Count : -1) : stops.IndexOf(FocusElement);
        at += back ? -1 : 1;
        if (at < 0 || at >= stops.Count)
        {
            if (LeaveByTab(back)) return true;
            at = back ? stops.Count - 1 : 0;
        }
        if (Crosses(stops[at], back)) return true;
        Focus(stops[at]);
        return true;
    }

    /// <summary>Something else, such as a page, lies between the element with the keyboard and the next one, and took the keyboard.</summary>
    protected virtual bool Crosses(Element to, bool back) => false;

    /// <summary>The Tab key went past the last element. True when something else, such as the page, took the focus.</summary>
    protected virtual bool LeaveByTab(bool back) => false;

    /// <summary>A key that means the same wherever the keyboard is, such as Ctrl+T.</summary>
    public virtual bool Shortcut(int vk) => false;

    public virtual bool Key(int vk)
    {
        if (Shortcut(vk)) return true;
        if (vk is 0x10 or 0x11 or 0x12) return false;
        if (vk == 0x09 && !Win.Ctrl && !Win.Alt) { Step(Win.Shift); return true; }
        if (FocusElement is not { } f || Win.GetFocus() != Hwnd) return false;
        ShowsFocus = true;
        if (f.Key(vk)) return true;
        if (Win.Ctrl || Win.Alt) return false;
        if (vk is 0x0D or 0x20) { if (f.Enabled) f.Click(); return true; }
        if (vk == 0x5D || (vk == 0x79 && Win.Shift)) // the menu key, or Shift+F10
        {
            for (var e = f; e is not null; e = e.Parent)
                if (e.MenuAsked is { } ask) { ask(ToScreen(f.Box.Left + f.Box.Width / 4, f.Box.Bottom)); return true; }
        }
        if (RovingGroup(f) is { } g)
        {
            var members = Members(g);
            var i = members.IndexOf(f);
            var next = vk switch
            {
                0x25 when !g.RovingDown => i - 1, 0x27 when !g.RovingDown => i + 1, 0x26 when g.RovingDown => i - 1, 0x28 when g.RovingDown => i + 1,
                0x24 => 0, 0x23 => members.Count - 1, _ => -99,
            };
            if (next == -99 || members.Count == 0) return false;
            Focus(members[(next + members.Count) % members.Count]);
            return true;
        }
        return false;
    }

    // -- tooltips and screen readers ------------------------------------------------------------------------

    const nuint TipTimer = 0x7001;

    static string TipFor(Element e)
    {
        var text = e.Tip ?? (e is IconButton ? e.Name : "");
        return text.Length > 0 && e.Keys.Length > 0 ? $"{text} ({e.Keys})" : text;
    }

    void ShowTip()
    {
        Win.KillTimer(Hwnd, TipTimer);
        if (HotElement is not { } e || !e.Showing || DownElement is not null) return;
        var text = TipFor(e);
        if (text.Length == 0) return;
        _tip = new Tip(this, text);
        var box = ToScreen(e.Box);
        _tip.Place(box);
    }

    public void HideTip()
    {
        if (Hwnd != 0) Win.KillTimer(Hwnd, TipTimer);
        _tip?.Close();
        _tip = null;
    }

    public void Told(Element e, What what) => Provider.Tell(this, e, what);

    /// <summary>Has a screen reader say something, for messages that appear by themselves.</summary>
    public void Announce(string text) => Provider.Announce(this, text);
}

public enum What { Focus, Selected, Toggle, Name, Structure, Invoked, Expanded }

/// <summary>A small window that floats over the page: menus, tooltips, the cost list.</summary>
public abstract unsafe class Floating : Surface
{
    protected Floating(Surface owner, bool takesFocus)
    {
        Look = owner.Look;
        Create(takesFocus ? "BebrowPopup" : "BebrowTip", "", Win.WsPopup | Win.WsClipChildren, Win.ExToolWindow | (takesFocus ? 0 : Win.ExNoActivate), owner.Hwnd, default, 0x20000);
        if (Win.Is11)
        {
            var round = takesFocus ? 2 : 3; // Windows 11 cuts the corners and draws the shadow itself
            Win.DwmSetWindowAttribute(Hwnd, 33, &round, 4);
            if (!Win.Rounds) return;
            var line = ((Look.PopupLine & 0xFF) << 16) | (Look.PopupLine & 0xFF00) | ((Look.PopupLine >> 16) & 0xFF);
            Win.DwmSetWindowAttribute(Hwnd, 34, &line, 4);
        }
    }

    protected override uint Background => Look.Popup;

    protected override void Draw(Rect area)
    {
        base.Draw(area);
        if (Win.Rounds) return;
        var r = Client;
        Canvas.Fill(new(0, 0, r.Right, 1), Look.PopupLine);
        Canvas.Fill(new(0, 0, 1, r.Bottom), Look.PopupLine);
        Canvas.Fill(new(0, r.Bottom - 1, r.Right, r.Bottom), Look.PopupLine);
        Canvas.Fill(new(r.Right - 1, 0, r.Right, r.Bottom), Look.PopupLine);
    }

    public static Rect WorkArea(Rect near)
    {
        var info = new Win.MonitorInfo { Size = (uint)sizeof(Win.MonitorInfo) };
        Win.GetMonitorInfoW(Win.MonitorFromRect(&near, 2), &info);
        return info.Work;
    }

    /// <summary>Shows the window at a place, moved so that it stays on the screen.</summary>
    protected void ShowAt(int x, int y, int w, int h, bool activate)
    {
        var work = WorkArea(Rect.At(x, y, 1, 1));
        x = Math.Max(work.Left, Math.Min(x, work.Right - w));
        y = Math.Max(work.Top, Math.Min(y, work.Bottom - h));
        Win.SetWindowPos(Hwnd, 0, x, y, w, h, activate ? 0x40u : 0x50u);
        Arrange();
    }
}

sealed class Tip : Floating
{
    readonly string _text;

    public Tip(Surface owner, string text) : base(owner, false)
    {
        _text = text;
        NoTips = true;
    }

    public void Place(Rect under)
    {
        Canvas.Resize(1, 1, Dpi / 96f);
        var lines = _text.Split('\n');
        var w = Math.Min(S(420), lines.Max(l => Canvas.Measure(l, Font.Normal))) + S(18);
        var h = Canvas.Paragraph(_text, new(0, 0, w - S(18), 9999), Font.Normal, 0, false) + S(12);
        var work = WorkArea(under);
        var y = under.Bottom + S(6);
        if (y + h > work.Bottom) y = under.Top - h - S(6);
        ShowAt(under.Left + (under.Width > S(120) ? 0 : (under.Width - w) / 2), y, w, h, false);
    }

    protected override void Draw(Rect area)
    {
        base.Draw(area);
        Canvas.Paragraph(_text, Client.Shrink(S(9), S(6)), Font.Normal, Look.Ink);
    }
}
