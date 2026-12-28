using Bebrow.Kit;

namespace Bebrow;

/// <summary>Bookmarks in a row under the address, for those who switch it on. Folders open as menus, and what does not fit
/// is behind the arrow at the end.</summary>
sealed class BookmarkBar : Element
{
    public const int High = 34;
    const int Widest = 172, Most = 80;

    readonly MainWindow _w;
    readonly IconButton _more;
    readonly TextButton _bring;
    List<Entry> _all = [];
    bool _read;

    public BookmarkBar(MainWindow w)
    {
        _w = w;
        (Role, Name, Tip, Roving, Visible) = (Role.ToolBar, "Bookmarks", "", true, false);
        MenuAsked = at => Menu.Show(w, [.. End()], at);
        _bring = new TextButton("Bring over bookmarks…", () => BringOver.Ask(w)) { Plain = true, Visible = false };
        _more = new IconButton("chevrons-right", "More bookmarks", "", () => Menu.Under(_more!, [.. Kids.OfType<Mark>().Where(m => !m.Visible).Select(m => m.AsItem()), .. Left()], true)) { Visible = false, Size = 14 };
    }

    public bool Wanted => _w.Browser.Settings.On("bookmarks_bar");
    IEnumerable<Mark> Marks => Kids.OfType<Mark>();

    public void Refresh()
    {
        if (!Wanted) { Clear(); (_all, _read) = ([], false); return; }
        _all = _w.Browser.Library.BookmarksInOrder();
        _read = true;
        var focus = (Surface?.FocusElement as Mark)?.Token;
        Clear();
        var folders = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in _all)
        {
            var top = e.Folder.Split(" / ")[0];
            if (top.Length > 0 && !folders.Add(top)) continue;
            Add(new Mark(this, top.Length > 0 ? null : e, top));
            if (Kids.Count == Most) break;
        }
        Add(_more);
        Add(_bring);
        if (_w.Hwnd == 0 || Box.Empty) return;
        Place(_w.Canvas, Box);
        if (focus is not null) _w.Focus(Marks.FirstOrDefault(m => m.Token == focus && m.Visible) ?? Marks.FirstOrDefault());
        Redraw();
        _w.Told(this, What.Structure);
    }

    /// <summary>The bookmarks after those that have a button of their own.</summary>
    IEnumerable<Item> Left()
    {
        if (Marks.Count() < Most) yield break;
        var shown = Marks.Select(m => m.Token).ToHashSet(StringComparer.Ordinal);
        foreach (var e in _all)
        {
            var top = e.Folder.Split(" / ")[0];
            if (shown.Add(top.Length > 0 ? "/" + top : e.Url)) yield return new Mark(this, top.Length > 0 ? null : e, top).AsItem();
        }
    }

    public void Place(Canvas c, Rect box)
    {
        Box = box;
        if (box.Empty) return;
        int x = box.Left + c.S(8), h = c.S(28), y = box.Top + (box.Height - h) / 2 - c.S(1), end = box.Right - c.S(8);
        var marks = Marks.ToList();
        var wide = marks.Select(m => m.Wants(c)).ToList();
        var fits = wide.Sum() + c.S(2) * wide.Count <= end - x && marks.Count < Most;
        if (!fits) end -= c.S(32);
        var over = false;
        for (var i = 0; i < marks.Count; i++)
        {
            over |= x + wide[i] > end;
            marks[i].Visible = !over;
            marks[i].Box = over ? default : Rect.At(x, y, wide[i], h);
            if (!over) x += wide[i] + c.S(2);
        }
        _more.Visible = over || !fits;
        _more.Box = Rect.At(end + c.S(4), y, c.S(28), h);
        _bring.Visible = _read && marks.Count == 0;
        _bring.Box = Rect.At(x + c.Measure(Empty, Font.Normal) + c.S(12), y, _bring.Wants(c), h);
    }

    const string Empty = "The star beside the address puts a page here.";

    public override void Paint(Canvas c, Palette p)
    {
        c.Fill(Box, _w.Strip.Side ? p.Frame : p.Surface);
        if (_bring.Visible) c.Text(Empty, new(Box.Left + c.S(12), Box.Top, Box.Right, Box.Bottom - c.S(2)), Font.Normal, p.Soft);
    }

    public override void PaintOver(Canvas c, Palette p)
    {
        if (_dragged is null || _into is not null || _line < 0) return;
        c.Round(Rect.At(_line - c.S(1), Box.Top + c.S(4), Math.Max(2, c.S(2)), Box.Height - c.S(10)), 1, p.Accent);
    }

    // -- what the menus hold --------------------------------------------------------------------------------------------------

    List<Item> Inside(string folder)
    {
        var items = new List<Item>();
        var below = new HashSet<string>(StringComparer.Ordinal);
        var pages = new List<Entry>();
        foreach (var e in _all)
        {
            if (e.Folder == folder) { items.Add(Page(e)); pages.Add(e); }
            else if (e.Folder.StartsWith(folder + " / ", StringComparison.Ordinal))
            {
                var name = e.Folder[(folder.Length + 3)..].Split(" / ")[0];
                if (below.Add(name)) items.Add(new(name) { Icon = "folder", Sub = () => Inside($"{folder} / {name}") });
            }
        }
        if (pages.Count > 1)
        {
            items.Add(Item.Separator);
            items.Add(new($"Open all {pages.Count} in new tabs", () => OpenAll(pages)));
        }
        return items;
    }

    Item Page(Entry e) => new(Called(e), () => _w.OpenUrl(e.Url, Win.Ctrl)) { Icon = "globe", Picture = _w.Browser.Icons.Of(e.Url), Middle = () => _w.NewTab(e.Url, true) };

    static string Called(Entry e) => e.Title.Length > 0 ? e.Title : Address.Display(e.Url);

    void OpenAll(List<Entry> pages)
    {
        void Go() { foreach (var e in pages) _w.NewTab(e.Url, true); }
        if (pages.Count < 15) { Go(); return; }
        var d = new Dialog(_w, "Open all");
        d.Text($"Open {pages.Count} tabs?", Font.LargeStrong, 0);
        d.Text("Tabs that wait behind the one in front are put to sleep as usual.");
        d.Button("Cancel", d.Close);
        d.Button("Open them", () => { d.Close(); Go(); }, true);
        d.Show();
    }

    IEnumerable<Item> End()
    {
        var t = _w.Current;
        yield return new("Bookmark this page", () => { if (t == _w.Current) _w.ToggleBookmark(); }, "Ctrl+D") { Enabled = t is { Web: true } && !_w.Browser.Library.IsBookmarked(t.Url) };
        yield return new("Show all bookmarks", () => _w.OpenInternal("bookmarks"), "Ctrl+B");
        yield return Item.Separator;
        yield return new("Hide the bookmarks bar", () => _w.Browser.Settings["bookmarks_bar"] = false, "Ctrl+Shift+B");
    }

    void Ask(Mark m, Point at)
    {
        var b = _w.Browser;
        List<Item> items;
        if (m.Page is { } e)
            items = [new("Open in new tab", () => _w.NewTab(e.Url, true)), new("Open in new window", () => b.NewWindow(false, [e.Url])), new("Open in private window", () => b.NewWindow(true, [e.Url])),
                Item.Separator, new("Edit…", () => EditBookmark.Ask(_w, e.Url)), new("Remove", () => _w.RemoveBookmark(e.Url), "Delete"), Item.Separator];
        else
        {
            var inside = _all.Where(x => Under(x, m.Folder)).ToList();
            items = [new(inside.Count == 1 ? "Open in new tab" : $"Open all {inside.Count} in new tabs", () => OpenAll(inside)), Item.Separator, new("Rename folder…", () => EditBookmark.Rename(_w, m.Folder)), Item.Separator];
        }
        Menu.Show(_w, [.. items, .. End()], at);
    }

    static bool Under(Entry e, string folder) => e.Folder == folder || e.Folder.StartsWith(folder + " / ", StringComparison.Ordinal);

    // -- moving them about ----------------------------------------------------------------------------------------------------

    Mark? _dragged, _into;
    int _line = -1, _to;

    void DragTo(Mark m, int x, int y)
    {
        _dragged = m;
        (_into, _line) = (null, -1);
        if (y > Box.Top - Box.Height && y < Box.Bottom + Box.Height)
        {
            var row = Marks.Where(k => k.Visible).ToList();
            _to = row.Count;
            for (var i = 0; i < row.Count; i++)
            {
                var r = row[i].Box;
                if (m.Page is not null && row[i].Folder.Length > 0 && x > r.Left + r.Width / 4 && x < r.Right - r.Width / 4) { _into = row[i]; break; }
                if (x < r.Left + r.Width / 2) { _to = i; break; }
            }
            _line = _to < row.Count ? row[_to].Box.Left - 1 : row.Count > 0 ? row[^1].Box.Right : -1;
        }
        Redraw();
    }

    void Drop()
    {
        var (m, into, line) = (_dragged, _into, _line);
        (_dragged, _into, _line) = (null, null, -1);
        Redraw();
        if (m is null) return;
        if (into is not null && m.Page is { } e)
        {
            var (b, order) = (_w.Browser, _all.Select(x => x.Url).ToList());
            if (b.Library.EditBookmark(e.Url, e.Title, into.Folder)) _w.Toast.Say($"Moved to {into.Folder}", "Undo", () =>
            {
                if (b.Library.EditBookmark(e.Url, e.Title, "")) b.Library.OrderBookmarks(order);
                b.MarksChanged();
            });
            b.MarksChanged();
        }
        else if (line >= 0) MoveTo(m, _to);
    }

    void MoveTo(Mark m, int to)
    {
        var row = Marks.ToList();
        var from = row.IndexOf(m);
        if (from < 0 || to < 0 || to > row.Count || to == from || to == from + 1) return;
        row.Insert(to, m);
        row.RemoveAt(from < to ? from : from + 1);
        var order = row.SelectMany(k => k.Page is { } e ? [e.Url] : _all.Where(x => Under(x, k.Folder)).Select(x => x.Url)).ToList();
        if (_w.Browser.Library.OrderBookmarks(order)) _w.Browser.MarksChanged();
    }

    /// <summary>One bookmark, or a folder.</summary>
    sealed class Mark : Element
    {
        readonly BookmarkBar _bar;
        public readonly Entry? Page;
        public readonly string Folder;
        public string Token => Page is { } e ? e.Url : "/" + Folder;

        public Mark(BookmarkBar bar, Entry? page, string folder)
        {
            (_bar, Page, Folder, Role, Focusable) = (bar, page, folder, Role.Button, true);
            Name = page is { } e ? Called(e) : folder;
            Tip = page is { } p ? $"{Called(p)}\n{Address.Display(p.Url)}" : "";
            if (page is null) Expanded = false;
            Clicked = () => { if (Page is { } x) bar._w.OpenUrl(x.Url, Win.Ctrl); else Menu.Under(this, bar.Inside(Folder)); };
            MiddleClicked = () => { if (Page is { } x) bar._w.NewTab(x.Url, true); };
            MenuAsked = at => bar.Ask(this, at);
        }

        public Item AsItem() => Page is { } e ? _bar.Page(e) : new(Folder) { Icon = "folder", Sub = () => _bar.Inside(Folder) };

        public int Wants(Canvas c) => Math.Min(c.S(Widest), c.S(38) + c.Measure(Name, Font.Normal));

        public override void Paint(Canvas c, Palette p)
        {
            var target = _bar._into == this;
            if (Down || Expanded == true || target) c.Round(Box, Sizes.Radius, p.Press, target ? p.Accent : 0);
            else if (Hot) c.Round(Box, Sizes.Radius, p.Hover);
            var faint = _bar._dragged == this;
            var icon = Rect.At(Box.Left + c.S(8), Box.Top + (Box.Height - c.S(16)) / 2, c.S(16), c.S(16));
            if (Page is { } e && _bar._w.Browser.Icons.Of(e.Url) is { } picture) c.Image(picture, icon, faint);
            else c.Icon(Page is null ? "folder" : "globe", icon, p.Soft, 16);
            c.Text(Name, new(icon.Right + c.S(6), Box.Top, Box.Right - c.S(6), Box.Bottom), Font.Normal, faint ? p.Faint : p.Ink);
            PaintFocus(c, p);
        }

        int _fromX, _fromY;
        bool _moving;

        public override void Pressed(int x, int y) => (_fromX, _fromY, _moving) = (x, y, false);

        public override void Dragged(int x, int y)
        {
            var far = Surface!.S(6);
            if (!_moving && Math.Abs(x - _fromX) < far && Math.Abs(y - _fromY) < far) return;
            _moving = true;
            _bar.DragTo(this, x, y);
        }

        public override bool Released(int x, int y)
        {
            if (!_moving) return false;
            _moving = false;
            if (x < 0 && y < 0) _bar._line = -1; // the mouse was taken away
            _bar.Drop();
            return true;
        }

        public override void DoubleClicked(int x, int y) { }

        public override bool Key(int vk)
        {
            if (vk == 0x2E && Page is { } e) { _bar._w.RemoveBookmark(e.Url); return true; }
            if (Win.Ctrl && Win.Shift && vk is 0x25 or 0x27)
            {
                var at = _bar.Marks.ToList().IndexOf(this);
                _bar.MoveTo(this, vk == 0x25 ? at - 1 : at + 2);
                return true;
            }
            return false;
        }
    }
}

/// <summary>The name and the folder of a bookmark.</summary>
static class EditBookmark
{
    public static Dialog? Ask(MainWindow w, string url)
    {
        var b = w.Browser;
        if (b.Library.Bookmark(url) is not { } was) return null;
        var d = new Dialog(w, "Edit bookmark") { WidthAt100 = 420 };
        d.Text("Name", above: 0);
        var name = d.Put(new TextBox("Name") { Text = was.Title }, 4);
        d.Text("Folder", above: 14);
        var folder = d.Put(new TextBox("Folder") { Text = was.Folder, Hint = "No folder" }, 4);
        void Save()
        {
            var (title, to) = (name.Text.Trim(), Tidy(folder.Text)); // the fields are gone with the window
            d.Close();
            if (b.Library.EditBookmark(url, title, to)) b.MarksChanged();
        }
        var folders = b.Library.Folders();
        if (folders.Count > 0)
        {
            TextButton? pick = null;
            pick = d.Button("Folders", () => Menu.Under(pick!, [.. folders.Prepend("").Select(f => new Item(f.Length > 0 ? f : "No folder", () => { folder.Text = f; d.Redraw(); }))]), left: true);
        }
        d.Button("Cancel", d.Close);
        d.Button("Save", Save, true);
        name.Entered = folder.Entered = Save;
        d.Show();
        return d;
    }

    public static Dialog Rename(MainWindow w, string folder)
    {
        var b = w.Browser;
        var d = new Dialog(w, "Rename folder") { WidthAt100 = 420 };
        d.Text("Name", above: 0);
        var name = d.Put(new TextBox("Name") { Text = folder }, 4);
        void Save()
        {
            var to = Tidy(name.Text);
            if (to.Length == 0) return;
            d.Close();
            if (to != folder && b.Library.RenameFolder(folder, to)) b.MarksChanged();
        }
        d.Button("Cancel", d.Close);
        d.Button("Rename", Save, true);
        name.Entered = Save;
        d.Show();
        return d;
    }

    /// <summary>A slash between spaces makes a folder in a folder, and nothing is left empty around it.</summary>
    public static string Tidy(string folder) => string.Join(" / ", $" {folder} ".Split(" / ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
}
