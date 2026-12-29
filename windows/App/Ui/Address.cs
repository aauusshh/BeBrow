using Bebrow.Kit;

namespace Bebrow;

/// <summary>The address field: the lock with the site's choices, the address, what was blocked, and the bookmark star.</summary>
sealed class AddressField : Element
{
    readonly MainWindow _w;
    public new readonly TextBox Box;
    public readonly IconButton Site, Star;
    public readonly ShieldButton Shield;
    string _url = "", _typed = "";
    bool _edited, _selectOnUp;
    Suggestions? _list;

    public AddressField(MainWindow w)
    {
        _w = w;
        Role = Role.Group;
        Site = Add(new IconButton("globe", "Choices for this site", "", () => w.SiteMenu()) { Size = 16 });
        Box = Add(new TextBox("Address and search") { Hint = "Search or enter an address", Framed = false });
        Shield = Add(new ShieldButton(() => w.ShieldMenu()));
        Star = Add(new IconButton("star", "Bookmark this page", "Ctrl+D", () => w.ToggleBookmark()) { Size = 16 });
        Box.Changed = Edited;
        Box.KeyFirst = KeyFirst;
        Box.FocusMoved = on => { if (on) Entered(); else Left(); };
        Box.ClickedIn = () => { if (_selectOnUp) { _selectOnUp = false; if (!_edited) Box.SelectAll(); } };
    }

    public bool Editing => _edited && Box.HasFocus;
    public Suggestions? List => _list;

    /// <summary>What is showing in the field, as the person sees it.</summary>
    public void ShowUrl(string url)
    {
        _url = url.StartsWith("bebrow://newtab", StringComparison.Ordinal) ? "" : url;
        if (!Box.HasFocus || !_edited) Reset();
    }

    void Reset()
    {
        Box.Text = Box.HasFocus ? _url : Address.Display(_url);
        _edited = false;
        Redraw();
    }

    void Entered()
    {
        _typed = Box.Text;
        if (!_edited)
        {
            Box.Text = _url;
            if (Win.GetKeyState(1) < 0) _selectOnUp = true; else Box.SelectAll();
        }
        Redraw();
    }

    void Left()
    {
        if (_list is { } l && Win.GetForegroundWindow() == l.Hwnd) return;
        HideList();
        if (Box.Text.Trim().Length == 0 || !_edited) Reset();
        Redraw();
    }

    public void SelectAll()
    {
        Box.TakeFocus();
        if (!_edited) Box.Text = _url;
        Box.SelectAll();
    }

    // -- suggestions, only from this computer ---------------------------------------------------------------------------

    void Edited(string text)
    {
        _edited = true;
        var extends = Box.Extends(_typed);
        _typed = text;
        text = text.Trim();
        if (text.Length == 0) { HideList(); return; }
        var b = _w.Browser;
        var rows = new List<Suggestion>();
        var address = Address.LooksLikeAddress(text);
        var site = extends ? b.Library.SiteStarting(text) : null;
        if (site is { } s)
        {
            if (s.Name.Length > text.Length) Box.Complete(s.Name[text.Length..]);
            rows.Add(new("globe", s.Name, "", s.Url, null));
        }
        // "yt music" searches YouTube. The ordinary search stays one step below, for those who meant the words as they are.
        var word = Typed.Search(text, b.Settings.Text("search_words"));
        if (word.Word.Length > 0) rows.Add(new("search", text[word.Word.Length..].Trim(), $"Search on {Address.ShownHost(Address.Host(word.Address))}", word.Address, null));
        if (!address || site is null) rows.Add(address ? new("globe", text, "", text, null) : new("search", text, $"Search with {b.Settings.SearchName}", text, null));
        if (Typed.Sum(text) is { Length: > 0 } sum) rows.Add(new("copy", $"= {sum}", "Copy the answer", "", null) { Copies = sum });
        var seen = new HashSet<string>();
        foreach (var t in b.Tabs.Where(t => t != _w.Current && !t.Blank && !t.InSide && t.Private == _w.Private))
        {
            if (!t.Label.Contains(text, StringComparison.OrdinalIgnoreCase) && !t.Url.Contains(text, StringComparison.OrdinalIgnoreCase)) continue;
            seen.Add(t.Url);
            rows.Add(new("open", t.Label, "Switch to this tab", t.Url, t));
            if (seen.Count >= 3) break;
        }
        foreach (var (icon, found) in new[] { ("bookmarks", b.Library.Bookmarks(text).Take(3)), ("history", b.Library.Suggest(text, 6)) })
            foreach (var e in found)
                if (rows.Count < 9 && seen.Add(e.Url)) rows.Add(new(icon, e.Title.Length > 0 ? e.Title : Address.Display(e.Url), e.Title.Length > 0 ? Address.Display(e.Url) : "", e.Url, null));
        _list ??= new(_w, Use);
        _list.Show(rows);
        PlaceList();
        if (!address && !_w.Private && text.Length is > 1 and < 100) AskSearch(text, rows);
    }

    int _asked;

    /// <summary>What the search engine suggests, for those who switched that on. It is asked when the typing pauses.</summary>
    void AskSearch(string text, List<Suggestion> rows)
    {
        var url = _w.Browser.Settings.SuggestUrl(text);
        var mine = ++_asked;
        if (url.Length == 0) return;
        Later.After(180, () =>
        {
            if (mine != _asked || _list is null) return;
            Task.Run(() =>
            {
                List<string> found;
                try { found = Settings.Suggested(Net.Text(url, "Mozilla/5.0", 100_000)); }
                catch (Net.Failed) { return; }
                Later.Run(() =>
                {
                    // Nothing moves once the person has begun to choose.
                    if (mine != _asked || _list is not { AtFirst: true } l) return;
                    var more = found.Where(f => !f.Equals(text, StringComparison.OrdinalIgnoreCase)).Select(f => new Suggestion("search", f, "", f, null)).ToList();
                    if (more.Count == 0) return;
                    l.Show([.. rows.Take(5), .. more]);
                    PlaceList();
                });
            });
        });
    }

    public void PlaceList()
    {
        if (_list is null) return;
        var r = _w.ToScreen(base.Box);
        _list.Place(r.Left, r.Bottom + _w.S(4), r.Width);
    }

    void HideList()
    {
        _list?.Close();
        _list = null;
    }

    void Use(Suggestion s, bool newTab)
    {
        HideList();
        _edited = false;
        if (s.Copies.Length > 0) { Win.Copy(_w.Hwnd, s.Copies); _w.Toast.Say($"Copied {s.Copies}"); Reset(); }
        else if (s.Tab is { Gone: false } t) { Reset(); _w.GoToTab(t); }
        else _w.Go(s.Target, newTab);
    }

    bool KeyFirst(int vk)
    {
        if (vk is 0x28 or 0x26 && _list is { } l) { l.Step(vk == 0x28 ? 1 : -1); return true; }
        if (vk == 0x0D)
        {
            var newTab = Win.Alt;
            if (Win.Ctrl && !newTab && Address.Completed(Box.Text) is { Length: > 0 } whole) { HideList(); _edited = false; _w.Go(whole, false); return true; }
            if (_list is { Chosen: { } s }) Use(s, newTab);
            else if (Box.Text.Trim().Length > 0) { _edited = false; _w.Go(Box.Text, newTab); }
            return true;
        }
        if (vk == 0x2E && Win.Shift && _list?.Chosen is { Icon: "history" } old)
        {
            _w.Browser.ForgetPage(old.Target);
            Edited(Box.Text);
            return true;
        }
        if (vk == 0x1B)
        {
            if (_list is not null) HideList();
            else { _edited = false; Reset(); _w.FocusPage(); }
            return true;
        }
        return false;
    }

    // -- looks ----------------------------------------------------------------------------------------------------------------

    public void Place(Canvas c, Rect box)
    {
        base.Box = box;
        var h = c.S(28);
        var y = box.Top + (box.Height - h) / 2;
        Site.Box = Rect.At(box.Left + c.S(2), y, c.S(30), h);
        var x = box.Right - c.S(2);
        if (Star.Visible) { x -= c.S(30); Star.Box = Rect.At(x, y, c.S(30), h); }
        if (Shield.Visible) { var w = Shield.Wants(c); x -= w; Shield.Box = Rect.At(x, y, w, h); }
        Box.Place(c, new(Site.Box.Right, box.Top + 1, x, box.Bottom - 1), 4, 4);
        PlaceList();
    }

    public override void Paint(Canvas c, Palette p) =>
        c.Round(base.Box, Sizes.Radius, p.Field, Box.HasFocus ? p.Accent : p.FieldLine, Box.HasFocus ? 2 : 1);
}

/// <summary>How many ads and trackers were blocked on this page. Quiet until it is wanted.</summary>
sealed class ShieldButton : IconButton
{
    public int Count;
    public bool On = true;

    public ShieldButton(Action clicked) : base("shield", "Ad and tracker blocking", "", clicked) => Size = 15;

    string Text => !On ? "off" : Count > 0 ? Count.ToString() : "";
    public int Wants(Canvas c) => c.S(28) + (Text.Length > 0 ? c.Measure(Text, Font.Small) + c.S(8) : 0);

    public override void Paint(Canvas c, Palette p)
    {
        if (Down || Expanded == true) c.Round(Box, Sizes.Radius, p.Press);
        else if (Hot) c.Round(Box, Sizes.Radius, p.Hover);
        var ink = On ? p.Soft : p.Warn;
        c.Icon(On ? "shield" : "shield-off", Rect.At(Box.Left, Box.Top, c.S(28), Box.Height), ink, 15);
        c.Text(Text, new(Box.Left + c.S(26), Box.Top, Box.Right, Box.Bottom), Font.Small, ink);
        PaintFocus(c, p);
    }
}

sealed record Suggestion(string Icon, string Text, string More, string Target, Tab? Tab)
{
    /// <summary>The answer to a sum. It goes to the clipboard and opens nothing.</summary>
    public string Copies = "";
}

/// <summary>The list under the address field. The keyboard stays in the field.</summary>
sealed class Suggestions : Floating
{
    sealed class Row : Element
    {
        public Suggestion S = null!;
        public override void Paint(Canvas c, Palette p)
        {
            if (Selected) c.Round(Box, Sizes.Radius, p.Press, p.Contrast ? p.Ink : 0);
            else if (Hot) c.Round(Box, Sizes.Radius, p.Hover);
            c.Icon(S.Icon, Rect.At(Box.Left + c.S(8), Box.Top, c.S(20), Box.Height), p.Soft, 16);
            var x = Box.Left + c.S(38);
            var more = S.More.Length > 0 ? c.Measure(S.More, Font.Normal) : 0;
            var text = Math.Min(c.Measure(S.Text, Font.Normal) + 1, Math.Max((Box.Right - x) * 6 / 10, Box.Right - x - more - c.S(24)));
            c.Text(S.Text, new(x, Box.Top, x + text, Box.Bottom), Font.Normal, p.Ink);
            if (more > 0) c.Text(S.More, new(x + text + c.S(12), Box.Top, Box.Right - c.S(10), Box.Bottom), Font.Normal, S.Tab is not null ? p.Accent : p.Soft);
        }
    }

    readonly Action<Suggestion, bool> _use;
    readonly Surface _w;
    int _at;

    public Suggestions(Surface w, Action<Suggestion, bool> use) : base(w, false)
    {
        (_use, _w, NoTips) = (use, w, true);
        (Root.Role, Root.Name) = (Role.List, "Suggestions");
    }

    public bool AtFirst => _at == 0;
    public Suggestion? Chosen => _at < Root.Kids.Count ? ((Row)Root.Kids[_at]).S : null;
    public IEnumerable<Suggestion> Rows => Root.Kids.Cast<Row>().Select(r => r.S);

    public void Show(List<Suggestion> rows)
    {
        Root.Clear();
        foreach (var s in rows)
        {
            var r = Root.Add(new Row { S = s, Role = Role.ListItem, Name = s.More.Length > 0 ? $"{s.Text}, {s.More}" : s.Text, Tip = "" });
            r.Clicked = () => _use(s, Win.Ctrl);
        }
        _at = 0;
        Mark();
    }

    void Mark()
    {
        for (var i = 0; i < Root.Kids.Count; i++) Root.Kids[i].Selected = i == _at;
        Redraw();
    }

    public void Step(int by)
    {
        if (Root.Kids.Count == 0) return;
        _at = (_at + by + Root.Kids.Count) % Root.Kids.Count;
        Mark();
        _w.Announce(Root.Kids[_at].Name);
    }

    public void Place(int x, int y, int width) => ShowAt(x, y, width, Root.Kids.Count * S(34) + S(8), false);

    protected override void Layout(int width, int height)
    {
        base.Layout(width, height);
        for (var i = 0; i < Root.Kids.Count; i++) Root.Kids[i].Box = Rect.At(S(4), S(4) + i * S(34), width - S(8), S(34));
    }
}
