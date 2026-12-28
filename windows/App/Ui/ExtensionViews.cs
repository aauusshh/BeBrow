using Bebrow.Kit;

namespace Bebrow;

/// <summary>The extensions, behind the button in the toolbar. A press opens what the extension shows.</summary>
sealed class ExtensionsFlyout : Flyout
{
    sealed class Row : Element
    {
        public Extension X = null!;
        public IconButton Pin = null!, More = null!;
        public override void Paint(Canvas c, Palette p)
        {
            if (Enabled && (Hot || Pin.Hot || More.Hot)) c.Round(Box, Sizes.Radius, p.Hover);
            var icon = Rect.At(Box.Left + c.S(10), Box.Top + (Box.Height - c.S(18)) / 2, c.S(18), c.S(18));
            if (X.Icon is { } i) c.Image(i, icon, !X.On); else c.Icon("extension", icon, p.Soft, 18);
            c.Text(X.Name, new(icon.Right + c.S(10), Box.Top, Pin.Box.Left - c.S(4), Box.Bottom), Font.Normal, X.On ? p.Ink : p.Soft);
            PaintFocus(c, p);
        }
    }

    readonly Label _title, _empty;
    readonly Scroller _list;
    readonly TextButton _manage;

    public ExtensionsFlyout(MainWindow w, Element from) : base(w, from)
    {
        Root.Name = "Extensions";
        _title = Root.Add(new Label("Extensions", Font.LargeStrong));
        _list = Root.Add(new Scroller("Extensions"));
        _list.Roving = _list.RovingDown = true;
        _list.Place = (x, y, width) =>
        {
            foreach (Row r in _list.Kids)
            {
                r.Box = Rect.At(x, y, width - (_list.Scrolls ? S(8) : 0), S(38));
                r.More.Box = Rect.At(r.Box.Right - S(34), y + S(5), S(28), S(28));
                r.Pin.Box = Rect.At(r.More.Box.Left - S(30), y + S(5), S(28), S(28));
                y += S(40);
            }
            return y;
        };
        _empty = Root.Add(new Label("No extensions yet.", soft: true));
        _manage = Root.Add(new TextButton("Add and manage extensions", () => { Close(); w.OpenInternal("settings/extensions"); }));
        Refresh();
        Hang(S(340), S(46) + Math.Clamp(_list.Kids.Count, 1, 10) * S(40) + S(64));
        Focus(_list.Kids.FirstOrDefault() ?? _manage, false);
    }

    public void Refresh()
    {
        _list.Clear();
        var all = W.Browser.Extensions;
        foreach (var x in all.All)
        {
            var r = _list.Add(new Row { X = x, Role = Role.ListItem, Focusable = true, Name = x.On ? x.Name : $"{x.Name}, switched off", Tip = x.Opens ? "" : x.On ? "This one works by itself. There is nothing behind its button." : "Switched off" });
            r.Clicked = () => { if (x.Opens) { Close(); W.OpenExtension(x); } else More(r); };
            r.Pin = r.Add(new IconButton("pin", x.Pinned ? "Take the button out of the toolbar" : "Give it a button in the toolbar", "", () => all.Pin(x.Id, !x.Pinned)) { Size = 14, Quiet = !x.Pinned, Color = x.Pinned ? p => p.Accent : null, Focusable = false });
            r.More = r.Add(new IconButton("menu", $"More for {x.Name}", "", () => More(r)) { Size = 16, Quiet = true, Focusable = false });
            r.MenuAsked = at => Menu.Show(this, W.ExtensionItems(x), at);
        }
        _empty.Visible = _list.Kids.Count == 0;
        if (Hwnd != 0 && !Client.Empty) Arrange();

        void More(Row r) => Menu.Under(r.More, W.ExtensionItems(r.X), true);
    }

    protected override void Layout(int width, int height)
    {
        base.Layout(width, height);
        int m = S(12);
        _title.Box = Rect.At(m + S(10), S(10), width - 2 * m, S(28));
        _empty.Box = Rect.At(m + S(10), S(46), width - 2 * m, S(38));
        _manage.Box = Rect.At(m, height - S(12) - S(32), _manage.Wants(Canvas), S(32));
        _list.Arrange(new(m, S(46), width - m, _manage.Box.Top - S(10)));
    }
}

/// <summary>What an extension shows when its button is pressed. WebView2 has no window for that, so this is one: as large as the
/// page in it wants to be, and gone when something else is clicked.</summary>
sealed class ExtensionWindow : Flyout
{
    readonly Tab? _for;
    readonly Extension _x;
    Page? _page;
    Later.Timer? _size;
    int _wide = 380, _high = 160;

    public ExtensionWindow(MainWindow w, Element from, Extension x) : base(w, from)
    {
        (_x, _for) = (x, w.Current);
        Root.Name = x.Name;
        Fit();
        w.Browser.Engine.MakePage(Hwnd, false, Look.Page, Made);
    }

    void Fit()
    {
        var work = WorkArea(W.Outside);
        Hang(Math.Min(S(_wide), work.Width) + 2, Math.Min(S(_high), work.Height * 3 / 4) + 2);
    }

    protected override void Layout(int width, int height)
    {
        base.Layout(width, height);
        _page?.Place(new(1, 1, width - 1, height - 1));
    }

    void Made(Page? p)
    {
        if (p is null) return;
        if (Hwnd == 0) { p.Dispose(); return; }
        _page = p;
        var s = W.Browser.Settings;
        p.Prepare(Look.Page, s.On("smartscreen"), false, false);
        // Its own pages stay in the window. Everything else is a page for a tab.
        p.Starting = (url, _, _, _) =>
        {
            if (url.StartsWith($"chrome-extension://{_x.Id}/", StringComparison.Ordinal)) return true;
            if (url.StartsWith("http", StringComparison.Ordinal)) Out(url);
            return false;
        };
        p.WindowAsked = (n, answer) => { answer(null); if (!n.Url.StartsWith("bebrow:", StringComparison.Ordinal)) Out(n.Url); };
        p.CloseAsked = () => Later.Run(Close);
        p.Says = (kind, _, _, _, answer) => answer(kind is DialogKind.Alert or DialogKind.Leave, "");
        p.Asks = (_, _, _, answer) => answer(null);
        p.Download = (t, answer) => { if (_for is { Gone: false } tab) W.Browser.Downloads.Handle(tab, t, answer); else { answer(null); t.Release(); } };
        p.KeyFirst = vk => { if (vk != 0x1B) return false; Later.Run(Close); return true; };
        p.Completed = _ => { Measure(); _size ??= Later.Every(400, Measure); };
        Arrange();
        // The engine keeps scripts of the program out of an extension's pages, except by this way.
        var script = Scripts.Popup.Replace("URL_IN_FRONT", Json.Quote(_for?.Url ?? ""));
        p.Command("Page.enable", "{}");
        p.Command("Page.addScriptToEvaluateOnNewDocument", $"{{\"source\":{Json.Quote(script)}}}", _ =>
        {
            if (_page != p || Hwnd == 0) return;
            p.Go(_x.Page(_x.About!.Popup));
            p.Focus();
        });
    }

    void Out(string url) => Later.Run(() => { Close(); W.NewTab(url); });

    // Old pages without a doctype give the size of the window as that of their body, so only the body's own box counts there.
    // The page says how large it wants to be. One without a width of its own takes all there is, and gets an ordinary one.
    const string Wish = "(()=>{const b=document.body,r=document.documentElement;if(!b)return null;const s=getComputedStyle(b),m=parseFloat(s.marginLeft)+parseFloat(s.marginRight),v=parseFloat(s.marginTop)+parseFloat(s.marginBottom),w=b.offsetWidth+m,q=document.compatMode==='BackCompat';return[q?w:Math.max(w,b.scrollWidth),q?b.offsetHeight+v:Math.max(b.offsetHeight+v,b.scrollHeight),w>=innerWidth-1,parseFloat(s.minWidth)||0,parseFloat(getComputedStyle(r).minWidth)||0]})()";

    void Measure() => _page?.Run(Wish, a =>
    {
        if (Hwnd == 0 || Json.TryParse(a) is not JsonList { Count: 5 } l) return;
        double N(int i) => l[i] is double d ? d : 0;
        // As in other browsers, at most 800 by 600.
        var wide = l[2] is true && N(3) <= _wide && N(4) <= _wide && N(0) <= _wide ? _wide : (int)Math.Clamp(Math.Max(Math.Max(N(0), N(3)), N(4)), 120, 800);
        var high = (int)Math.Clamp(N(1), 60, 600);
        if (Math.Abs(wide - _wide) < 2 && Math.Abs(high - _high) < 2) return;
        (_wide, _high) = (wide, high);
        Fit();
    });

#if TESTS
    /// <summary>What the page in the window says.</summary>
    public string Said { get { _page?.Run("document.body?.innerText.trim().replace('popup','')??''", a => _said = Json.TryParse(a) as string ?? ""); return _said; } }
    string _said = "";
#endif

    public override void Close()
    {
        _size?.Dispose();
        var p = _page;
        _page = null;
        p?.Dispose();
        base.Close();
    }
}
