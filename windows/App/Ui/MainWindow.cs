using Bebrow.Kit;
using WebView2;

namespace Bebrow;

/// <summary>The browser window: puts the parts together and carries out what people ask for.</summary>
sealed unsafe partial class MainWindow : Surface
{
    const string Name = "BeBrow";
    public Browser Browser { get; }
    public bool Private { get; }
    /// <summary>The address of the site that has this window for itself. Empty for a window with tabs.</summary>
    public string App { get; }
    /// <summary>Its tabs come back at the next start.</summary>
    public bool Kept => !Private && App.Length == 0 && Guest is null;
    public List<Tab> Tabs { get; } = [];
    public Tab? Current { get; private set; }
    public List<(int At, JsonMap Data)> Closed { get; } = [];
    public bool Active { get; private set; }
    /// <summary>For how long another program has been in use. BeBrow's own menus and boxes do not count.</summary>
    public double AwaySeconds => Active || Lit || _leftAt == 0 ? 0 : Clock.Now - _leftAt;
    internal double _leftAt;
    /// <summary>Looks active: this window or a panel of it has the keyboard.</summary>
    public bool Lit => Active || (Win.GetForegroundWindow() is not 0 and var f && Win.GetWindow(f, 4) == Hwnd);
    public bool Shown { get; private set; }
    /// <summary>Down in the taskbar. Its page is not drawn then.</summary>
    public bool Minimised { get; private set; }
    /// <summary>The first picture is on the screen, so slower things may be read now.</summary>
    public bool IsSettled { get; private set; }
    /// <summary>Where pages are shown.</summary>
    public Rect Area { get; private set; }

    public Strip Strip { get; }
    public AddressField Address { get; }
    public BookmarkBar Marks { get; }
    public InfoBar Info { get; }
    public GuestBar Guests { get; }
    public Toast Toast { get; }
    public StatusLine Status { get; }
    public NewTabPage NewPage { get; }
    public Notice Notice { get; }
    public Sidebar Sidebar { get; }
    public FindBar? Finder { get; private set; }
    public Flyout? Panel { get; private set; }
    readonly IconButton _back, _forward, _reload, _down, _menu, _extensions;
    readonly MeterButton _meter;
    readonly CaptionButton _min, _max, _close;
    readonly Element _bar, _caption;
    readonly Label _mark, _site;
    CaptionButton? _pressedCaption;
    Tab? _unsent; // the tab we asked about before closing it
    bool _mayClose, _closing, _fullPage, _full;
    Win.Placement _before;
    Rect _start;

    public MainWindow(Browser b, bool isPrivate, JsonMap? place = null, string app = "")
    {
        (Browser, Private, App) = (b, isPrivate, app);
        Look = b.Look(isPrivate);
        Root.Name = Name;
        _caption = Root.Add(new Element());
        Strip = new Strip(this);
        Strip.Side = b.Settings.Text("tab_layout") == "side";
        Strip.ShowCost = b.Settings.On("show_tab_cost");
        Root.Insert(1, Strip);
        _bar = Root.Add(new Element { Role = Role.ToolBar, Name = "Toolbar", Tip = "" });
        _back = _bar.Add(new IconButton("back", "Back", "Alt+Left", () => GoBack()) { MenuAsked = _ => TrailMenu(true), MiddleClicked = () => OpenStop(-1) });
        _forward = _bar.Add(new IconButton("forward", "Forward", "Alt+Right", () => GoForward()) { MenuAsked = _ => TrailMenu(false), MiddleClicked = () => OpenStop(1) });
        _reload = _bar.Add(new IconButton("reload", "Reload", "Ctrl+R", ReloadOrStop) { MiddleClicked = () => { if (Current is { Blank: false } t) RestoreTab(t.ToJson(), Tabs.IndexOf(t) + 1); } });
        Address = _bar.Add(new AddressField(this));
        _meter = _bar.Add(new MeterButton(() => ToggleCosts()));
        _extensions = _bar.Add(new IconButton("extension", "Extensions", "", ToggleExtensions) { Visible = false });
        _down = _bar.Add(new IconButton("download", "Downloads", "Ctrl+J", () => ToggleDownloads()));
        _menu = _bar.Add(new IconButton("menu", "Menu", "Alt+F", MainMenu));
        Marks = Root.Add(new BookmarkBar(this));
        Guests = Root.Add(new GuestBar(this));
        Info = Root.Add(new InfoBar(this));
        _divider = Root.Add(new Divider(this));
        NewPage = Root.Add(new NewTabPage(this));
        Notice = Root.Add(new Notice(this) { Visible = false });
        _mark = Root.Add(new Label(isPrivate ? "Private" : Profiles.Mine, Font.Small, true));
        _site = Root.Add(new Label("", Font.Normal, true) { Visible = app.Length > 0 });
        _min = Root.Add(new CaptionButton(0, "Minimise", () => Win.ShowWindow(Hwnd, 6)));
        _max = Root.Add(new CaptionButton(1, "Maximise", ToggleMaximised));
        _close = Root.Add(new CaptionButton(2, "Close", () => Win.PostMessageW(Hwnd, 0x10, 0, 0)));
        Sidebar = new(this);
        Sidebar.Join(Root);
        Toast = new(this);
        Status = new(this);
        _start = Placed(place);
        Create("BebrowWindow", Name, Win.WsOverlapped | Win.WsClipChildren, Win.ExAppWindow, 0, _start);
        // Now that the window knows how it wants its frame, have Windows ask again.
        Win.SetWindowPos(Hwnd, 0, 0, 0, 0, 0, 0x37);
        ApplyLook();
        b.Manager.Measured += Figures;
        b.Manager.Slept += OnSlept;
        b.Manager.Quieted += Quieted;
        b.Downloads.Changed += DownloadsChanged;
        b.Downloads.Started += DownloadStarted;
        b.Downloads.Finished += DownloadFinished;
    }

    /// <summary>Where the window goes: where it was if that is still on a screen, otherwise a good place on this one.</summary>
    static Rect Placed(JsonMap? saved)
    {
        var g = saved?.List("geometry");
        var dpi = Win.GetDpiForSystem() / 96.0;
        if (g is { Count: 4 } && g.All(x => x is double) && saved!.Text("kind") == "outer")
        {
            var r = Rect.At((int)(double)g[0]!, (int)(double)g[1]!, (int)(double)g[2]!, (int)(double)g[3]!);
            var work = Floating.WorkArea(r);
            var w = Math.Clamp(r.Width, 400, work.Width);
            var h = Math.Clamp(r.Height, 300, work.Height);
            if (r.Left + 60 < work.Right && r.Right - 60 > work.Left && r.Top + 20 < work.Bottom && r.Top > work.Top - 20) return Rect.At(Math.Clamp(r.Left, work.Left - 8, work.Right - w + 8), Math.Clamp(r.Top, work.Top, work.Bottom - h), w, h);
        }
        var area = Floating.WorkArea(new(0, 0, 1, 1));
        var width = Math.Min((int)(1240 * dpi), area.Width - (int)(24 * dpi));
        var height = Math.Min((int)(820 * dpi), area.Height - (int)(24 * dpi));
        var n = Browser.Me.Windows.Count(x => x.Shown) % 6 * (int)(26 * dpi);
        return Rect.At(Math.Min(area.Left + (area.Width - width) / 2 + n, area.Right - width), Math.Min(area.Top + (area.Height - height) / 2 + n, area.Bottom - height), width, height);
    }

    public void Appear(bool maximised, bool quiet = false)
    {
        if (Shown) return;
        Shown = true;
        Win.ShowWindow(Hwnd, quiet ? 4 : maximised ? 3 : 1);
        Win.UpdateWindow(Hwnd);
        if (Browser.Manager.Snapshot.Total > 0) Figures(); // a second window need not wait for the next measurement
        if (Current is null && Tabs.Count > 0) return;
        if (Browser.Windows.Any(w => w.IsSettled)) Settled();
        ExtensionsChanged();
    }

    public void Settled()
    {
        if (IsSettled) return;
        IsSettled = true;
        _ = Browser.Library; // from here on, sleeping tabs know their pictures
        Strip.Redraw();
        if (Tabs.Count > 0) NewPage.Refresh();
        if (!Private && !Browser.Settings.On("welcomed") && Browser.Windows.IndexOf(this) == 0) NewPage.Welcome.Offer(Program.Imported);
    }

    public void ApplyLook()
    {
        var dark = Look.Dark ? 1 : 0;
        Win.DwmSetWindowAttribute(Hwnd, 20, &dark, 4);
        Arrange();
    }

    // -- layout -----------------------------------------------------------------------------------------------------------

    bool Zoomed_ => Win.IsZoomed(Hwnd) != 0;
    int Edge => Win.GetSystemMetricsForDpi(33, (uint)Dpi) + Win.GetSystemMetricsForDpi(92, (uint)Dpi);

    protected override void Layout(int width, int height)
    {
        base.Layout(width, height);
        var c = Canvas;
        var bars = !_full;
        foreach (var e in (Element[])[_bar, _min, _max, _close, _caption]) e.Visible = bars;
        var alone = App.Length > 0;
        Strip.Visible = Strip.NewButton.Visible = bars && !alone;
        foreach (var e in (Element[])[Address, _down]) e.Visible = !alone;
        _site.Visible = bars && alone;
        Marks.Visible = bars && !alone && Marks.Wanted;
        Address.Box.ShowEdit(bars && !alone);
        Strip.AllButton.Visible = false; // the strip shows it when it is needed
        _mark.Visible = bars && _mark.Name.Length > 0;
        var side = Strip.Side || alone;
        int y = 0, left = 0;
        if (bars)
        {
            var bw = S(46);
            var head = side ? S(Sizes.Toolbar) : S(Sizes.Strip);
            var captionTop = 0;
            _close.Box = Rect.At(width - bw, captionTop, bw, side ? head : head - S(2));
            _max.Box = Rect.At(width - 2 * bw, captionTop, bw, _close.Box.Height);
            _min.Box = Rect.At(width - 3 * bw, captionTop, bw, _close.Box.Height);
            var right = _min.Box.Left;
            if (_mark.Visible)
            {
                var w = Math.Min(c.Measure(_mark.Name, Font.Small), S(140)) + S(20);
                _mark.Align = Align.Center;
                _mark.Box = Rect.At(right - w, 0, w, head);
                right -= w;
            }
            if (!side)
            {
                Strip.Box = new(S(8), S(Sizes.Strip - Sizes.Tab), right - S(40), S(Sizes.Strip)); // the gap is for moving the window
                y = S(Sizes.Strip);
                Bar(Rect.At(0, y, width, S(Sizes.Toolbar)));
                y += S(Sizes.Toolbar);
                PlaceMarks();
            }
            else
            {
                Bar(Rect.At(0, 0, right - S(40), head));
                y = head;
                PlaceMarks();
                left = alone ? 0 : Math.Min(S(Sizes.Side), width / 3);
                Strip.Box = new(S(8), y + S(44), left - S(8), height - S(8));
                Strip.NewButton.Box = Rect.At(S(8), y + S(8), left - S(16), S(32));
            }
            Strip.Place();
            if (side && !alone) Strip.NewButton.Box = Rect.At(S(8), y + S(8), S(32), S(32));
        }
        _tabsEnd = left;
        var room = Sidebar.Place(c, new(left, bars && !side ? y + 1 : y, width, height), bars);
        left = room.Left;
        var wide = room.Width;
        var guest = Guests.Visible && bars ? Guests.Wants(c, wide) : 0;
        Guests.Place(c, guest > 0 ? Rect.At(left, y, wide, guest) : default);
        y += guest;
        var info = Info.Visible && bars ? Info.Wants(c, wide) : 0;
        Info.Place(c, info > 0 ? Rect.At(left, y, wide, info) : default);
        y += info;
        void PlaceMarks()
        {
            Marks.Place(c, Marks.Visible ? Rect.At(0, y, width, S(BookmarkBar.High)) : default);
            y += Marks.Box.Height;
        }
        Area = new(left, bars && !side ? y + 1 : y, room.Right, height);
        NewPage.Place(c, NewPage.Visible ? Area : default);
        Notice.Place(c, Notice.Visible && Current is { } shown ? Half(shown) : default);
        _divider.Visible = Beside is not null;
        _divider.Box = Beside is { } other && Half(OnLeft ? Current! : other) is var half ? new(half.Right, Area.Top, half.Right + S(8), Area.Bottom) : default;
        PlacePage();
        Follow();
    }

    void Bar(Rect r)
    {
        _bar.Box = r;
        int x = r.Left + S(8), h = S(32), y = r.Top + (r.Height - h) / 2, w = S(34);
        foreach (var b in (IconButton[])[_back, _forward, _reload])
        {
            b.Box = Rect.At(x, y, w, h);
            x += w + S(2);
        }
        var end = r.Right - S(8);
        foreach (var b in (IconButton[])[_menu, _down])
        {
            if (!b.Visible) continue;
            end -= w;
            b.Box = Rect.At(end, y, w, h);
            end -= S(2);
        }
        var meter = Math.Max(S(64), Canvas.Measure(_meter.Figure, Font.Normal) + S(18));
        _meter.Visible = _meter.Figure.Length > 0;
        end -= meter;
        _meter.Box = Rect.At(end, y, meter, h);
        foreach (var b in _pinned.Prepend(_extensions).Where(b => b.Visible))
        {
            end -= S(2) + w;
            b.Box = Rect.At(end, y, w, h);
        }
        if (App.Length > 0) _site.Box = new(x + S(8), r.Top, end - S(8), r.Bottom);
        else Address.Place(Canvas, new(x + S(4), y, end - S(6), y + h));
    }

    int _tabsEnd; // where the tabs down the side end

    void PlacePage()
    {
        Sidebar.PlacePage();
        if (Current?.Page is { Gone: false } p && !NewPage.Visible && !Notice.Visible) p.Place(Half(Current));
        if (Beside is { Page: { Gone: false } q } b) q.Place(Half(b));
    }

    void Follow()
    {
        if (!Shown) return;
        Finder?.Place();
        Toast.Follow();
        Address.PlaceList();
    }

    protected override void Draw(Rect area)
    {
        base.Draw(area);
        if (_full) return;
        var side = Strip.Side || App.Length > 0;
        var r = _bar.Box with { Bottom = Math.Max(_bar.Box.Bottom, Marks.Box.Bottom), Right = Math.Max(_bar.Box.Right, Marks.Box.Right) };
        var c = Client;
        // The toolbar and the tab in front are one sheet.
        Canvas.Fill(side ? new(0, 0, c.Right, r.Bottom) : r, side ? Look.Frame : Look.Surface);
        if (side)
        {
            if (_tabsEnd > 0) DrawSide();
        }
        void DrawSide()
        {
            var strip = new Rect(0, r.Bottom, _tabsEnd, c.Bottom);
            Canvas.Fill(strip, Look.Frame);
            Canvas.Fill(new(_tabsEnd - 1, r.Bottom, _tabsEnd, c.Bottom), Look.Line);
            var total = Browser.Manager.Snapshot.Total;
            if (total > 0 && Strip.ShowCost) Canvas.Text("Tabs", new(S(48), r.Bottom + S(8), _tabsEnd - S(16), r.Bottom + S(40)), Font.Small, Look.Soft, Align.Right);
        }
        Root.PaintAll(Canvas, Look);
        var under = Info.Visible ? Info.Box.Bottom : Guests.Visible ? Guests.Box.Bottom : r.Bottom;
        if (!side)
        {
            Canvas.Fill(new(0, r.Bottom, c.Right, r.Bottom + 1), Look.Line);
            Canvas.Fill(new(Area.Left, under, Area.Right, under + 1), Look.Line);
        }
        else Canvas.Fill(new(0, r.Bottom - 1, c.Right, r.Bottom), Look.Line);
        if (Current is { Page: null, Blank: false, Problem: null } || (Current?.Page is not null && !NewPage.Visible && !Notice.Visible)) Canvas.Fill(Half(Current), Look.Page);
        DrawSplit();
        if (!Win.Is11 && !Zoomed_) Canvas.Fill(new(0, 0, c.Right, 1), Lit ? Look.Soft : Look.PopupLine);
    }

    bool _painted;
    protected override void Painted()
    {
        if (_painted) return;
        _painted = true;
        Trace.Mark("first picture");
    }

    // -- the window itself: a title bar of BeBrow's own that behaves like Windows' ----------------------------------------------

    protected override nint On(uint m, nuint w, nint l)
    {
        switch (m)
        {
            case 0x0083 when w != 0: // WM_NCCALCSIZE: the tabs take the place of the title bar
            {
                var r = (Rect*)l;
                if (_full) return 0;
                r->Left += Edge;
                r->Right -= Edge;
                r->Bottom -= Edge;
                if (Win.IsZoomed(Hwnd) != 0) r->Top += Edge;
                return 0;
            }
            case 0x0084: return HitTest((short)(l & 0xFFFF), (short)((l >> 16) & 0xFFFF));
            case 0x0085 when !Win.Is11: break;
            case 0x0086: // WM_NCACTIVATE
                return Win.DefWindowProcW(Hwnd, m, w, -1);
            case 0x0006: // WM_ACTIVATE
                Active = (w & 0xFFFF) != 0;
                _leftAt = Active ? 0 : Clock.Now;
                if (Active) foreach (var t in Everything) t.BackAgain();
                if (Active) Browser.Windows.Sort((a, b) => (b == this).CompareTo(a == this));
                else { Status.Hide(); HideTip(); }
                if (!Active && l != 0 && Win.GetWindow(l, 4) == Hwnd) Win.DefWindowProcW(Hwnd, 0x0086, 1, -1); // a panel of its own
                Redraw();
                if (m == 6 && Active && _refocus) { _refocus = false; Later.Run(() => { if (Active) FocusPage(); }); }
                break;
            case 0x0018 when w == 0: break;
            case 0x0005 when Minimised != (w == 1): // WM_SIZE: into the taskbar, or back
                Minimised = w == 1;
                foreach (var t in Everything) if (t.Visible) t.ShowPage();
                break;
            case 0x0024: // WM_GETMINMAXINFO
                ((Win.MinMax*)l)->MinTrack = new() { X = S(420), Y = S(300) };
                return 0;
            case 0x0003: // WM_MOVE
                Current?.Page?.Moved();
                Beside?.Page?.Moved();
                Sidebar.Shown?.Page?.Moved();
                Follow();
                return 0;
            case 0x001A or 0x0015: // WM_SETTINGCHANGE, WM_SYSCOLORCHANGE
                NewLook();
                TakeTextSize();
                break;
            case 0x00A0: // WM_NCMOUSEMOVE
                SetHot(CaptionAt((int)w) ?? UnderEdge(w, l));
                if (HotElement is not null)
                {
                    var t = new Win.Track { Size = (uint)sizeof(Win.Track), Flags = 0x12, Hwnd = Hwnd };
                    Win.TrackMouseEvent(&t);
                }
                break;
            case 0x02A2: // WM_NCMOUSELEAVE
                SetHot(null);
                _pressedCaption = null;
                break;
            case 0x00A1 when CaptionAt((int)w) is { } b: // WM_NCLBUTTONDOWN
                _pressedCaption = b;
                HideTip();
                return 0;
            case 0x00A2 when CaptionAt((int)w) is { } b: // WM_NCLBUTTONUP
                if (_pressedCaption == b) b.Click();
                _pressedCaption = null;
                return 0;
            case 0x00A1 when UnderEdge(w, l) is { } e: // the thin edge that resizes, over a tab or a button
            {
                // Windows resizes for as long as the mouse button is held. When the edge stayed where it was, it was a click on what lies there.
                HideTip();
                Rect before, after;
                Win.GetWindowRect(Hwnd, &before);
                Win.DefWindowProcW(Hwnd, m, w, l);
                Win.GetWindowRect(Hwnd, &after);
                if (Math.Abs(after.Top - before.Top) + Math.Abs(after.Left - before.Left) + Math.Abs(after.Right - before.Right) > S(3)) return 0;
                if (!after.Equals(before)) Win.SetWindowPos(Hwnd, 0, before.Left, before.Top, before.Width, before.Height, 0x14);
                e.Click();
                return 0;
            }
            case 0x00A3 when UnderEdge(w, l) is { } e: // the second click of two quick ones
                if (e is not TabElement) e.Click();
                return 0;
            case 0x00A8 when UnderEdge(w, l) is { } e: // WM_NCMBUTTONUP
                e.MiddleClicked?.Invoke();
                return 0;
            case 0x00A5 when UnderEdge(w, l) is { MenuAsked: { } ask }:
                HideTip();
                ask(new() { X = (short)(l & 0xFFFF), Y = (short)((l >> 16) & 0xFFFF) });
                return 0;
            case 0x00A5 when w == 2: // WM_NCRBUTTONUP on the title bar
                SystemMenu((short)(l & 0xFFFF), (short)((l >> 16) & 0xFFFF));
                return 0;
            case 0x0010: // WM_CLOSE
                AskCloseWindow();
                return 0;
            case 0x0011: // WM_QUERYENDSESSION
                Browser.SaveSession();
                return 1;
            case 0x0016 when w != 0: // WM_ENDSESSION
                Browser.Quit();
                return 0;
            case 0x0233: // WM_DROPFILES
                Dropped((nint)w);
                return 0;
            case 0x0319: // WM_APPCOMMAND: the back and forward buttons of a mouse or keyboard
                var command = (int)((l >> 16) & 0xFFF);
                if (command == 1) { GoBack(); return 1; }
                if (command == 2) { GoForward(); return 1; }
                if (command == 3) { Current?.Reload(); return 1; }
                break;
            case 0x020C: // WM_XBUTTONUP
                if ((w >> 16) == 1) GoBack(); else GoForward();
                return 1;
            case 0x0112 when (w & 0xFFF0) == 0xF100 && l == 0: // Alt alone: go to the menu, as in other programs
                Focus(_menu);
                return 0;
        }
        return base.On(m, w, l);
    }

    CaptionButton? CaptionAt(int hit) => hit switch { 8 => _min, 9 => _max, 20 => _close, _ => null };

    /// <summary>Is this something to press, and not the empty part of the title bar?</summary>
    bool CanPress(Element? e) => e is not null && e != Root && e != _caption && e != Strip && e != _bar && e != _mark;

    /// <summary>The edge of the window belongs to what lies along it. In a maximised window it is the edge of the screen, where people
    /// throw the mouse without aiming. A tab's close mark does not reach that far, or aiming at a tab would close it.</summary>
    protected override Element? Hit(int x, int y)
    {
        var hit = base.Hit(x, y);
        return _full || CanPress(hit) ? hit : AlongEdge(x, y) ?? hit;
    }

    Element? AlongEdge(int x, int y)
    {
        if (x < 0 || y < 0) return null;
        bool Over(Element e) => e.Visible && x >= e.Box.Left && x < e.Box.Right;
        if (Strip.Side || App.Length > 0)
        {
            if (y < _bar.Box.Bottom) return _bar.Kids.Find(e => e is IconButton or MeterButton && y < e.Box.Top && Over(e));
            return x < Strip.Box.Left && y < Strip.Box.Bottom ? Strip.Shown.Where(_ => y >= Strip.Box.Top).Append<Element>(Strip.NewButton).FirstOrDefault(e => y >= e.Box.Top && y < e.Box.Bottom) : null;
        }
        if (y >= Strip.Box.Bottom) return null;
        if (Zoomed_ && x < Strip.Box.Left) return Strip.Shown.FirstOrDefault(); // the corner of the screen
        return Strip.Shown.FirstOrDefault(Over) ?? (Over(Strip.NewButton) ? Strip.NewButton : Over(Strip.AllButton) ? Strip.AllButton : (Element?)null);
    }

    /// <summary>What lies under the thin edge that resizes the window at the top.</summary>
    Element? UnderEdge(nuint hit, nint at)
    {
        if ((int)hit is not (12 or 13 or 14)) return null;
        var p = new Point { X = (short)(at & 0xFFFF), Y = (short)((at >> 16) & 0xFFFF) };
        Win.ScreenToClient(Hwnd, &p);
        var e = Hit(p.X, p.Y);
        return CanPress(e) ? e : null;
    }

    nint HitTest(int sx, int sy)
    {
        var at = new Point { X = sx, Y = sy };
        Win.ScreenToClient(Hwnd, &at);
        var c = Client;
        if (_full) return 1;
        int x = at.X, y = at.Y;
        var hit = Hit(x, y);
        if (!Zoomed_)
        {
            // Over a tab or a button the edge that resizes is thinner.
            var top = y >= -Edge && y < (x >= _min.Box.Left ? S(2) : CanPress(hit) ? S(3) : S(5));
            if (x < 0) return y < S(16) ? 13 : y > c.Bottom - S(12) ? 16 : 10;
            if (x >= c.Right) return y < S(16) ? 14 : y > c.Bottom - S(12) ? 17 : 11;
            if (y >= c.Bottom) return x < S(12) ? 16 : x > c.Right - S(12) ? 17 : 15;
            if (top) return x < S(12) ? 13 : x > c.Right - S(12) ? 14 : 12;
        }
        if (_close.Box.Has(x, y)) return 20;
        if (_max.Box.Has(x, y)) return 9;
        if (_min.Box.Has(x, y)) return 8;
        var head = Strip.Side || App.Length > 0 ? _bar.Box.Bottom : S(Sizes.Strip);
        if (y < head && !CanPress(hit)) return 2;
        return 1;
    }

    void SystemMenu(int x, int y)
    {
        var max = Zoomed_;
        void Do(uint c) => Win.PostMessageW(Hwnd, 0x0112, c, 0);
        Menu.Show(this, [
            new("Restore", () => Do(0xF120)) { Enabled = max }, new("Move", () => Do(0xF010)) { Enabled = !max }, new("Size", () => Do(0xF000)) { Enabled = !max }, new("Minimise", () => Do(0xF020)), new("Maximise", () => Do(0xF030)) { Enabled = !max },
            Item.Separator, new("New tab", () => NewTab(), "Ctrl+T"), new("Reopen closed tab", Reopen, "Ctrl+Shift+T") { Enabled = Closed.Count > 0 }, Item.Separator, new("Close", () => Do(0xF060), "Alt+F4"),
        ], new() { X = x, Y = y });
    }

    void ToggleMaximised() => Win.ShowWindow(Hwnd, Zoomed_ ? 9 : 3);

    public void Raise()
    {
        if (Win.IsIconic(Hwnd) != 0) Win.ShowWindow(Hwnd, 9);
        Win.SetForegroundWindow(Hwnd);
    }

    void NewLook()
    {
        var look = Browser.Look(Private);
        if (look == Look) return;
        Look = look;
        ApplyLook();
        CloseFlyout();
        foreach (var t in Everything) t.Page?.Prepare(look.Page, Browser.Settings.On("smartscreen"), Browser.Settings.On("save_passwords"), Browser.Settings.On("save_addresses"));
        Browser.Pages.LookChanged();
    }

    public JsonMap ToJson()
    {
        var tabs = Tabs.Where(t => !t.Blank).ToList();
        var list = new JsonList();
        foreach (var t in tabs)
        {
            var m = t.ToJson();
            if (t.Partner is { } pair && Tabs.IndexOf(pair) == Tabs.IndexOf(t) + 1) m["pair"] = t.Share; // with the next one
            list.Add(m);
        }
        var p = new Win.Placement { Length = (uint)sizeof(Win.Placement) };
        if (_full) p = _before; else Win.GetWindowPlacement(Hwnd, &p);
        var r = p.Normal;
        // Windows gives this place relative to the work area, not the screen.
        var info = new Win.MonitorInfo { Size = (uint)sizeof(Win.MonitorInfo) };
        Win.GetMonitorInfoW(Win.MonitorFromRect(&r, 2), &info);
        r = r.Move(info.Work.Left - info.Screen.Left, info.Work.Top - info.Screen.Top);
        return new()
        {
            ["tabs"] = list,
            ["current"] = (double)Math.Max(0, Current is null ? 0 : tabs.IndexOf(Current) is >= 0 and var i ? i : tabs.Count - 1),
            ["geometry"] = new JsonList { (double)r.Left, (double)r.Top, (double)r.Width, (double)r.Height },
            ["kind"] = "outer",
            ["maximized"] = p.Show == 3,
        };
    }
}
