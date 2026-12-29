using Bebrow.Kit;

namespace Bebrow;

/// <summary>What a new tab shows: sites visited often, and what the tabs cost. Drawn by BeBrow itself, so a new tab
/// needs no page and appears at once.</summary>
sealed class NewTabPage : Element
{
    sealed class SiteRow : Element
    {
        public string Host = "", Title = "";
        public Picture? Icon;
        public override void Paint(Canvas c, Palette p)
        {
            if (Hot || Down) c.Round(Box, Sizes.Radius, Down ? p.Press : p.Hover);
            var mark = Rect.At(Box.Left + c.S(10), Box.Top + (Box.Height - c.S(20)) / 2, c.S(20), c.S(20));
            if (Icon is { } picture) c.Image(picture, mark.Shrink(c.S(2), c.S(2)));
            else
            {
                c.Round(mark, Sizes.Radius, p.Frame);
                c.Text(Host.Length > 0 ? char.ToUpperInvariant(Host[0]).ToString() : "?", mark, Font.Strong, p.Soft, Align.Center);
            }
            var x = mark.Right + c.S(12);
            var host = c.Measure(Host, Font.Normal);
            c.Text(Title, new(x, Box.Top, Math.Max(x + c.S(80), Box.Right - host - c.S(28)), Box.Bottom), Font.Normal, p.Ink);
            c.Text(Host, new(x, Box.Top, Box.Right - c.S(12), Box.Bottom), Font.Normal, p.Soft, Align.Right);
            PaintFocus(c, p);
        }
    }

    readonly MainWindow _w;
    readonly Label _head, _note, _cost;
    readonly Element _sites;
    readonly Welcome _welcome;
    int _read = -1;

    public NewTabPage(MainWindow w)
    {
        _w = w;
        (Role, Name) = (Role.Group, "New tab");
        _welcome = Add(new Welcome(w));
        _head = Add(new Label(w.Private ? "Private window" : "Often visited", Font.LargeStrong));
        _sites = Add(new Element { Role = Role.List, Name = "Often visited", Tip = "", Roving = true, RovingDown = true });
        _note = Add(new Label("", soft: true) { Wrap = true });
        _cost = Add(new Label("", soft: true));
    }

    public Welcome Welcome => _welcome;

    /// <summary>Reads the sites anew. Not while the window is still coming up.</summary>
    public void Refresh(bool sites = true)
    {
        var b = _w.Browser;
        if (sites && _w.IsSettled)
        {
            _sites.Clear();
            if (!_w.Private)
                foreach (var e in b.Library.TopSites(8))
                {
                    var host = Address.ShownHost(Address.Host(e.Url));
                    if (host.StartsWith("www.", StringComparison.Ordinal)) host = host[4..];
                    var row = _sites.Add(new SiteRow { Host = host, Title = e.Title.Length > 0 ? e.Title : host, Icon = b.Icons.Of(e.Url), Role = Role.ListItem, Focusable = true, Tip = "" });
                    row.Name = row.Title == host ? host : $"{row.Title}, {host}";
                    row.Clicked = () => _w.OpenUrl(e.Url, Win.Ctrl);
                    row.MiddleClicked = () => _w.NewTab(e.Url, true);
                    row.MenuAsked = at => Menu.Show(_w, [new("Open in new tab", () => _w.NewTab(e.Url, true)), new("Open in private window", () => b.NewWindow(true, [e.Url])), Item.Separator, new("Remove from history", () => { b.ForgetPage(e.Url); Refresh(); })], at);
                }
            _read = _sites.Kids.Count;
        }
        _note.Name = _w.Private
            ? "Pages you open here leave no history, cookies or passwords on this computer once the last private window is closed. Files you download stay. The sites you visit and your network can still see you."
            : _read == 0 ? "Sites you open often will be listed here. The list stays on this computer." : "";
        var open = b.Tabs.Count(t => !t.Blank && !t.InSide);
        var asleep = b.Tabs.Count(t => !t.Blank && !t.InSide && !t.Awake);
        var total = b.Manager.Snapshot.Total;
        _cost.Name = total == 0 ? "" : $"{(open == 0 ? "No other tabs open" : $"{open} {(open == 1 ? "tab" : "tabs")} open{(asleep > 0 ? $", {asleep} asleep" : "")}")}. BeBrow uses {Address.Bytes(total)} in all" +
            (b.Manager.GivenBack is > 0 and var back ? $"; sleeping tabs gave back about {Address.Bytes(back)}." : ".");
        if (Surface is { } s && !Box.Empty) { Place(s.Canvas, Box); Redraw(); }
    }

    public void Place(Canvas c, Rect box)
    {
        Box = box;
        if (box.Empty) return;
        var w = Math.Min(c.S(620), box.Width - c.S(48));
        var x = box.Left + (box.Width - w) / 2;
        var y = box.Top + Math.Max(c.S(24), Math.Min(c.S(72), box.Height / 9));
        _welcome.Place(c, x, ref y, w);
        _head.Visible = _w.Private || _read != 0;
        _head.Visible &= _read >= 0 || _w.Private;
        _head.Box = Rect.At(x + c.S(10), y, w - c.S(20), c.S(24));
        y += c.S(34);
        _sites.Box = default;
        if (_sites.Kids.Count > 0)
        {
            var top = y;
            foreach (var r in _sites.Kids)
            {
                var fits = y + c.S(36) < box.Bottom - c.S(40);
                r.Visible = fits;
                r.Box = Rect.At(x, y, w, c.S(36));
                if (fits) y += c.S(36);
            }
            _sites.Box = new(x, top, x + w, y);
            y += c.S(12);
        }
        _note.Visible = _note.Name.Length > 0 && (_read >= 0 || _w.Private);
        if (_note.Visible)
        {
            if (!_head.Visible) y -= c.S(34);
            var h = _note.HeightFor(c, w - c.S(20));
            _note.Box = Rect.At(x + c.S(10), y, w - c.S(20), h);
            y += h + c.S(20);
        }
        _cost.Box = Rect.At(x + c.S(10), y + c.S(4), w - c.S(20), c.S(20));
        _cost.Visible = _cost.Box.Bottom < box.Bottom;
    }

    public override void Paint(Canvas c, Palette p) => c.Fill(Box, p.Page);
}

/// <summary>On the very first start: bring BeBrow to the taskbar, make it the default browser. Shown once.</summary>
sealed class Welcome : Element
{
    readonly MainWindow _w;
    readonly Logo _logo;
    readonly Label _title, _text, _live;
    readonly TextButton _limit, _bring, _pin, _default, _done;

    public Welcome(MainWindow w)
    {
        _w = w;
        Role = Role.Group;
        Name = "First start";
        _logo = Add(new Logo());
        _title = Add(new Label("BeBrow is ready", Font.Title));
        _text = Add(new Label("", soft: true) { Wrap = true });
        var n = Settings.FitsHere;
        _live = Add(new Label($"Open as many tabs as you like. The number here is how many stay in memory at once, and the others sleep until you open them. {n} fits the {Settings.InstalledGigabytes} GB of this computer.") { Wrap = true });
        _limit = Add(LiveTabs.Button(w, () => w.Arrange()));
        _limit.Name = "";
        _bring = Add(new TextButton("Bring over bookmarks…", () => BringOver.Ask(w, () => { _bring!.Visible = false; w.Arrange(); })));
        _pin = Add(new TextButton("Pin to taskbar", () => Pinning.Ask(w, ok => { if (ok) { _pin!.Visible = false; w.Arrange(); } })));
        _default = Add(new TextButton("Make default browser", () => Registration.OpenDefaultSettings(w)));
        _done = Add(new TextButton("Done", Done) { Plain = true });
        Visible = false;
    }

    public void Offer(string imported)
    {
        Visible = true;
        _text.Name = imported.Length > 0 ? imported : "A few things you may want to do now. All of them can be done later in Settings.";
        _bring.Visible = BringOver.Found().Count > 0;
        _pin.Visible = Pinning.Possible;
        _limit.Name = LiveTabs.Chosen(_w.Browser.Settings);
        _w.Arrange();
    }

    void Done()
    {
        Visible = false;
        _w.Browser.Settings["welcomed"] = true;
        _w.Arrange();
        _w.FocusAddress();
    }

    public void Place(Canvas c, int x, ref int y, int w)
    {
        if (!Visible) return;
        var top = y;
        _logo.Box = Rect.At(x + c.S(10), y, c.S(Logo.Size), c.S(Logo.Size));
        y += c.S(Logo.Size + 14);
        _title.Box = Rect.At(x + c.S(10), y, w - c.S(20), c.S(30));
        y += c.S(38);
        var h = _text.HeightFor(c, w - c.S(20));
        _text.Box = Rect.At(x + c.S(10), y, w - c.S(20), h);
        y += h + c.S(16);
        var at = x + c.S(10);
        var limit = _limit.Wants(c);
        h = _live.HeightFor(c, w - c.S(36) - limit);
        var row = Math.Max(h, c.S(32));
        _live.Box = Rect.At(at, y + (row - h) / 2, w - c.S(36) - limit, h);
        _limit.Box = Rect.At(x + w - c.S(10) - limit, y + (row - c.S(32)) / 2, limit, c.S(32));
        y += row + c.S(16);
        foreach (var b in (TextButton[])[_bring, _pin, _default, _done])
        {
            if (!b.Visible) continue;
            var bw = b.Wants(c);
            b.Box = Rect.At(at, y, bw, c.S(32));
            at += bw + c.S(8);
        }
        y += c.S(32);
        Box = new(x, top, x + w, y);
        y += c.S(40);
    }
}

/// <summary>In place of a page that did not load, was not safe or stopped working.</summary>
sealed class Notice : Element
{
    readonly MainWindow _w;
    readonly Label _title, _text, _detail;
    readonly TextButton _again, _back, _plain;
    Problem? _p;

    public Notice(MainWindow w)
    {
        (_w, Role) = (w, Role.Group);
        _title = Add(new Label("", Font.Title));
        _text = Add(new Label("") { Wrap = true });
        _again = Add(new TextButton("Try again", () => w.Current?.Reload(), true));
        _back = Add(new TextButton("Go back", w.LeaveProblem));
        _plain = Add(new TextButton("Try without encryption", w.TryHttp));
        _detail = Add(new Label("", Font.Small, true) { Wrap = true });
    }

    public Problem? Showing_ => _p;

    public void Show(Tab t, Problem p)
    {
        if (_p != p) _w.Announce($"{p.Title}. {p.Text}");
        _p = p;
        Name = p.Title;
        (_title.Name, _text.Name, _detail.Name) = (p.Title, p.Text, p.Detail);
        _again.Visible = p.Kind != "open";
        _plain.Name = p.Kind == "open" ? "Open without encryption" : "Try without encryption";
        _back.Name = t.CanBack ? "Go back" : "Close tab";
        _plain.Visible = p.Kind == "open" || p.Kind == "load" && t.TypedWithoutScheme && p.Url.StartsWith("https://", StringComparison.Ordinal);
    }

    public void Forget() => _p = null;

    public void Place(Canvas c, Rect box)
    {
        Box = box;
        if (box.Empty) return;
        var w = Math.Min(c.S(520), box.Width - c.S(48));
        var x = box.Left + (box.Width - w) / 2;
        var y = box.Top + Math.Max(c.S(24), box.Height / 5);
        _title.Box = Rect.At(x, y, w, c.S(30));
        y += c.S(40);
        var h = _text.HeightFor(c, w);
        _text.Box = Rect.At(x, y, w, h);
        y += h + c.S(20);
        var at = x;
        foreach (var b in (TextButton[])[_again, _back, _plain])
        {
            if (!b.Visible) continue;
            var bw = Math.Max(c.S(88), b.Wants(c));
            b.Box = Rect.At(at, y, bw, c.S(32));
            at += bw + c.S(8);
        }
        y += c.S(52);
        _detail.Box = Rect.At(x, y, w, _detail.HeightFor(c, w) + 1);
    }

    public override void Paint(Canvas c, Palette p) => c.Fill(Box, p.Page);
}
