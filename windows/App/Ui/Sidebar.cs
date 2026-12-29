using Bebrow.Kit;

namespace Bebrow;

/// <summary>The sidebar of one window: a strip of icons at one side, and beside it a panel with a site or a list. A site in it is a
/// <see cref="Tab"/> that is not among the tabs, so it is measured, blocked and put to sleep like all others. Nothing of it is loaded
/// before its icon is pressed.</summary>
sealed class Sidebar
{
    public const int Handle = 7, Page = 280;

    readonly MainWindow _w;
    readonly Dictionary<string, Tab> _tabs = [];
    readonly SideStrip _strip;
    readonly SidePanel _panel;
    string _read = "\0", _last = "";
    double _width;

    public Sidebar(MainWindow w)
    {
        _w = w;
        _width = w.Browser.Settings.Number("sidebar_width");
        _panel = new(this);
        _strip = new(this);
        Read();
    }

    /// <summary>After everything else of the window, so that the Tab key comes here last.</summary>
    public void Join(Element root)
    {
        root.Add(_panel);
        root.Add(_strip);
    }

    public MainWindow Window => _w;
    Settings Settings => _w.Browser.Settings;
    public List<SideItem> Items { get; private set; } = [];
    /// <summary>What the panel shows. Null while it is closed.</summary>
    public SideItem? Open { get; private set; }
    /// <summary>The page in the panel, when it shows a site.</summary>
    public Tab? Shown => Open is { } o ? Of(o) : null;
    public IEnumerable<Tab> Tabs => _tabs.Values;
    public Tab? Of(SideItem i) => _tabs.GetValueOrDefault(i.Key);
    public SideItem? For(Tab t) => Items.FirstOrDefault(i => Of(i) == t);
    public SideStrip Strip => _strip;
    public SidePanel Panel => _panel;
    /// <summary>The page in the panel fills the screen, as a video does.</summary>
    public bool Full { get; private set; }
    /// <summary>The keyboard is in the page of the panel.</summary>
    public bool HasKeys { get; set; }

    /// <summary>A site with a window of its own and the window of a connected app have none.</summary>
    public bool Can => _w.App.Length == 0 && _w.Guest is null;
    public string Mode => Settings.Text("sidebar");
    public bool OnRight => Settings.Text("sidebar_side") != "left";
    public bool Docked => Can && (Mode == "always" || Open is not null);
    public Rect PageBox => Full ? _w.Area : _panel.Content;

    // -- what is in it ------------------------------------------------------------------------------------------------------

    void Read()
    {
        var text = Settings.Text("sidebar_items");
        if (text == _read) return;
        _read = text;
        Items = SideItems.Read(text);
        foreach (var key in _tabs.Keys.Where(k => Items.All(i => i.Key != k)).ToArray())
        {
            var t = _tabs[key];
            _tabs.Remove(key);
            if (Open?.Key == key) Hide();
            t.Dispose();
        }
        if (Open is { } o)
        {
            if (Items.Find(i => i.Key == o.Key) is { } now) { Open = now; _panel.Refresh(); } // it may have another name now
            else Hide();
        }
        _strip.Sync();
    }

    void Keep(IEnumerable<SideItem> items) => Settings["sidebar_items"] = SideItems.Write(items);

    public void SettingChanged(string name)
    {
        if (name == "sidebar_items") Read();
        else if (name == "sidebar_width") _width = Settings.Number(name);
        else if (name is not ("sidebar" or "sidebar_side" or "show_tab_cost")) return;
        _w.Arrange();
    }

    public void Add(string url, string name = "")
    {
        if (SideItems.Site(url, name) is not { } item) return;
        if (Items.Any(i => i.Key == item.Key)) { _w.Toast.Say($"{item.Name} is in the sidebar already"); return; }
        if (Items.Count >= SideItems.Most) { _w.Toast.Say("The sidebar is full. Take something out first."); return; }
        Keep([.. Items, item]);
        if (Mode == "never") _w.Toast.Say($"{item.Name} is in the sidebar, which is hidden", "Show it", () => Settings["sidebar"] = "always", 8);
        else _w.Toast.Say($"{item.Name} is in the sidebar", "Undo", () => Keep(Items.Where(i => i.Key != item.Key)));
    }

    void AddTool(string tool) => Keep([.. Items, new SideItem(tool)]);

    public void Remove(SideItem item)
    {
        var before = Items.ToList();
        void Go()
        {
            // Text that was typed there and not sent goes on in a tab, with its page.
            var saved = Of(item) is { Form: true, Page: not null };
            if (saved) ToTab(item);
            Keep(Items.Where(i => i.Key != item.Key));
            _w.Toast.Say(saved ? $"{Called(item)} is out of the sidebar. Its page is in a tab, because text there has not been sent." : $"{Called(item)} is out of the sidebar", "Undo", () => Keep(before));
        }
        if (Of(item) is { Page: not null, Level: Level.Live } t) t.CheckUnsaved(_ => Go()); else Go();
    }

    /// <param name="keep">Written down at once. Not while the mouse still drags.</param>
    public void Move(SideItem item, int to, bool keep = true)
    {
        var from = Items.IndexOf(item);
        if (from < 0) return;
        to = Math.Clamp(to, 0, Items.Count - 1);
        if (to != from)
        {
            Items.RemoveAt(from);
            Items.Insert(to, item);
            _strip.Sync();
        }
        if (keep) Dropped();
    }

    public void Dropped()
    {
        _read = SideItems.Write(Items);
        Keep(Items);
    }

    public static string Called(SideItem i) => i.Tool switch { "bookmarks" => "Bookmarks", "later" => "Read later", "history" => "History", _ => i.Name };
    public static string IconOf(SideItem i) => i.IsSite ? "globe" : i.Tool;

    // -- opening and closing --------------------------------------------------------------------------------------------------

    public void Toggle(SideItem item) { if (Open?.Key == item.Key) Hide(); else Show(item); }

    /// <summary>The panel with what it showed last, or away with it.</summary>
    public void Toggle()
    {
        if (!Can || _w.IsFull) return;
        if (Open is not null) { Hide(); return; }
        if ((Items.Find(i => i.Key == _last) ?? Items.FirstOrDefault()) is { } item) Show(item);
        else _w.Toast.Say("The sidebar is empty", "Show it", () => Settings["sidebar"] = "always");
    }

    public void Show(SideItem item)
    {
        if (!Can) return;
        if (Open?.Key == item.Key) { TakeFocus(); return; }
        if (Full) _w.LeaveFull();
        Shown?.SetVisible(false);
        (Open, _last) = (item, item.Key);
        _panel.Turn();
        if (item.IsSite)
        {
            if (Of(item) is not { } t)
            {
                t = _tabs[item.Key] = new Tab(_w.Browser, _w, _w.Private) { InSide = true };
                t.WaitWith(item.Url);
            }
            t.SetVisible(true);
        }
        _w.Arrange();
        Refresh();
        Question();
        _w.Told(_w.Root, What.Structure);
        _w.Announce($"{Called(item)}, in the sidebar");
        TakeFocus();
        _w.Browser.Manager.Nudge();
    }

    /// <summary>The panel closes. A page in it goes on for a while and then sleeps, like a tab that nobody looks at.</summary>
    public void Hide()
    {
        if (Open is null) return;
        if (Full) _w.LeaveFull();
        var had = HasKeys && !_w.Address.Box.HasFocus || _w.FocusElement is { } f && Has(f);
        if (_w.Sought is { InSide: true }) _w.CloseFind(false);
        Shown?.SetVisible(false);
        (Open, HasKeys) = (null, false);
        _panel.Turn();
        _w.Arrange();
        Refresh();
        _w.Told(_w.Root, What.Structure);
        if (had) _w.FocusPage();
        _w.Browser.Manager.Nudge();
    }

    public void ShowTab(Tab t) { if (For(t) is { } i) Show(i); }

    /// <summary>The page goes on as an ordinary tab, without loading again. The site stays in the sidebar.</summary>
    public void ToTab(SideItem item)
    {
        if (Of(item) is not { } t) { _w.NewTab(item.Url); return; }
        if (Open?.Key == item.Key) Hide();
        _tabs.Remove(item.Key);
        t.InSide = false;
        _w.TakeFromSide(t);
        Refresh();
    }

    /// <summary>The page closed itself, as some do after a log-out.</summary>
    public void Closed(Tab t)
    {
        if (For(t) is not { } item) return;
        if (Open?.Key == item.Key) Hide();
        _tabs.Remove(item.Key);
        t.Dispose();
        Refresh();
    }

    /// <summary>The engine was started again.</summary>
    public void Revive() => Shown?.SetVisible(true);

    public void Dispose()
    {
        foreach (var t in _tabs.Values.ToArray()) t.Dispose();
        _tabs.Clear();
        Open = null;
    }

    // -- layout -------------------------------------------------------------------------------------------------------------------

    /// <summary>Takes its part of the room below the toolbar and gives back what is left for the page.</summary>
    public Rect Place(Canvas c, Rect room, bool bars)
    {
        var (docked, open) = (bars && Docked, bars && Can && Open is not null);
        (_strip.Visible, _panel.Visible) = (docked, open);
        var right = OnRight;
        Rect Cut(int wide)
        {
            var r = right ? room with { Left = room.Right - wide } : room with { Right = room.Left + wide };
            if (right) room.Right -= wide; else room.Left += wide;
            return r;
        }
        _strip.Place(c, docked ? Cut(c.S(SideStrip.Wide)) : default);
        _panel.Place(c, open ? Cut(SideItems.Width(c.S(_width), room.Width, c.S(Page))) : default);
        return room;
    }

    public void PlacePage()
    {
        if (Shown is not { Page: { Gone: false } p } t) return;
        if (!PageBox.Empty) p.Place(PageBox);
        t.ShowPage();
    }

    public void Resize(int x, bool done)
    {
        var s = _w.S(1000) / 1000.0;
        var outer = _panel.Box;
        if (!done) _width = Math.Clamp((OnRight ? outer.Right - x : x - outer.Left) / s, 340, 1200);
        else Settings["sidebar_width"] = _width;
        _w.Arrange();
    }

    public void ResizeBy(int by)
    {
        Settings["sidebar_width"] = _width + (OnRight ? -by : by);
        _w.Arrange();
    }

    // -- news from the pages ---------------------------------------------------------------------------------------------------------

    /// <summary>Titles, figures and buttons are brought up to date.</summary>
    public void Refresh()
    {
        _strip.Refresh();
        _panel.Refresh();
    }

    public void ViewChanged(Tab t)
    {
        if (t != Shown) return;
        Refresh();
        PlacePage();
    }

    public void PageMade(Tab t)
    {
        if (t.Page is not { } p) return;
        if (t == Shown) PlacePage(); else p.Visible = false;
        if (t == Shown && _w.Active && _wants) { _wants = false; p.Focus(); }
    }

    public void MarksChanged() { if (Open is { Tool: "bookmarks" or "later" }) _panel.List.Fill(true); }
    public void HistoryChanged() { if (Open is { Tool: "history" }) _panel.List.Soon(); }

    /// <summary>A question of the page in the panel stands in the panel.</summary>
    public void Question() => _w.AskIn(_panel.Ask, Shown);

    public void SetFull(bool on)
    {
        Full = on;
        if (!on) Refresh();
    }

    // -- the keyboard ----------------------------------------------------------------------------------------------------------------------

    bool _wants;

    /// <summary>Is this a part of the sidebar?</summary>
    public bool Has(Element e) => _panel.All.Contains(e) || _strip.All.Contains(e);
    /// <summary>Where F6 stops.</summary>
    public Element? Stop => !_strip.Visible ? null : _strip.Icons.FirstOrDefault(i => i.Item.Key == Open?.Key && i.Visible) ?? _strip.Icons.FirstOrDefault(i => i.Visible) ?? (Element)_strip.Plus;

    /// <summary>To what the panel shows, or to the icons while it is closed.</summary>
    public void TakeFocus()
    {
        _wants = false;
        if (Open is null) { if (Stop is { } s) _w.Focus(s); }
        else if (!Open.IsSite) _w.Focus(_panel.List.Search);
        else if (Shown is { Problem: null, Page: { Gone: false } p }) { _w.Focus(null, false); p.Focus(); }
        else { _w.Focus(null, false); _wants = true; }
    }

    /// <summary>The Tab key goes from the buttons over the page into the page, and past its end to the icons.</summary>
    public bool Step(bool back)
    {
        if (Shown is not { Problem: null, Page: { Gone: false } p } || _w.FocusElement is not { } at) return false;
        if (back ? !_strip.All.Contains(at) : at != _panel.Last) return false;
        _w.Focus(null, false);
        p.Focus(back, true);
        return true;
    }

    public void LeavePage(bool back)
    {
        HasKeys = false;
        Win.SetFocus(_w.Hwnd);
        _w.Focus(back ? _panel.Last : Stop);
    }

    /// <summary>What a key does while the keyboard is in the page of the panel. Null for those that mean the whole window.</summary>
    public Action? Command(Tab t, string id) => id switch
    {
        "close_tab" => Hide,
        "reload" => () => t.Reload(),
        "reload_all" => () => t.Reload(true),
        "back" => t.Back,
        "forward" => t.Forward,
        "zoom_in" => () => _w.Zoom(t, 1),
        "zoom_out" => () => _w.Zoom(t, -1),
        "zoom_usual" => () => _w.Zoom(t, 0),
        "mute_tab" => () => t.Mute(!t.Muted),
        "find" => () => _w.OpenFind(t),
        "print" => () => t.Page?.Print(),
        "tools" => () => _w.DevTools(t),
        _ => null,
    };

    // -- menus --------------------------------------------------------------------------------------------------------------------------------

    public List<Item> AddItems()
    {
        var items = new List<Item>();
        if (_w.Current is { Web: true } t && SideItems.Site(t.Url) is { } site && Items.All(i => i.Key != site.Key)) items.Add(new($"Add {site.Name}", () => Add(t.Url)) { Icon = "globe", Picture = t.Icon });
        else items.Add(new(_w.Current is { Web: true } ? "This page is in the sidebar already" : "Open a site first, then add it here") { Enabled = false });
        foreach (var tool in SideItems.Tools.Where(x => Items.All(i => i.Key != x))) items.Add(new(Called(new(tool)), () => AddTool(tool)) { Icon = tool });
        items.Add(Item.Separator);
        items.Add(new("Another site…", () => Edit(null)));
        return items;
    }

    public List<Item> SettingItems()
    {
        var s = Settings;
        void Never() { s["sidebar"] = "never"; _w.Toast.Say("The sidebar is hidden. You find it in the menu, under Show.", "Undo", () => s["sidebar"] = "always", 8); }
        return
        [
            new("Always there", () => s["sidebar"] = "always") { Checked = Mode == "always" }, new("Hidden", Never) { Checked = Mode == "never" },
            Item.Separator, new("On the right", () => s["sidebar_side"] = "right") { Checked = OnRight }, new("On the left", () => s["sidebar_side"] = "left") { Checked = !OnRight },
        ];
    }

    /// <summary>Everything that can be done with one thing in the sidebar.</summary>
    public List<Item> ItemMenu(SideItem item)
    {
        var (s, t, open) = (Settings, Of(item), Open?.Key == item.Key);
        List<Item> items = [new(open ? "Close the panel" : "Open", () => Toggle(item))];
        if (item.IsSite)
        {
            if (t is not null) items.Add(new("Go on in a tab", () => ToTab(item)));
            items.Add(new("Open in a new tab", () => _w.NewTab(item.Url)));
            if (t is { Blank: false } && t.Url != item.Url) items.Add(new("Back to its first page", () => { t.Load(item.Url); Show(item); }));
            if (t is { Page: not null, Awake: true }) items.Add(new(t.Muted ? "Unmute" : "Mute", () => t.Mute(!t.Muted)));
            items.Add(Item.Separator);
            var host = Settings.SiteKey(t is { Host.Length: > 0 } ? t.Host : Address.Host(item.Url));
            if (t is { Awake: true, Page: not null }) items.Add(new("Put to sleep now", () => { if (open) Hide(); _w.SleepOne(t); }));
            var never = s.Site(host, "never_sleep") is true;
            items.Add(new($"Never put {host} to sleep", () => s.SetSite(host, "never_sleep", never ? null : true)) { Checked = never });
            if (s.On("blocking"))
            {
                var blocks = s.BlockingOn(host);
                items.Add(new($"Block ads and trackers on {host}", () => { s.SetSite(host, "blocking", blocks ? false : null); t?.Reload(true); _w.Sync(); }) { Checked = blocks });
            }
            items.Add(Item.Separator);
            items.Add(new("Name and address…", () => Edit(item)));
        }
        else items.Add(new(item.Tool == "history" ? "All of the history" : "All bookmarks", () => _w.OpenInternal(item.Tool == "history" ? "history" : "bookmarks")));
        items.Add(new("Take out of the sidebar", () => Remove(item), "Delete"));
        items.Add(Item.Separator);
        items.Add(new("Sidebar") { Sub = SettingItems });
        return items;
    }

    /// <summary>The name and the address of a site, for a new one or one that is there.</summary>
    public Dialog Edit(SideItem? was)
    {
        var d = new Dialog(_w, was is null ? "Add a site to the sidebar" : "Name and address") { WidthAt100 = 420 };
        d.Text("Address", above: 0);
        var url = d.Put(new TextBox("Address") { Text = was?.Url ?? "", Hint = "example.com" }, 4);
        d.Text("Name", above: 14);
        var name = d.Put(new TextBox("Name") { Text = was?.Name ?? "", Hint = "The site's own, if you leave this empty" }, 4);
        var wrong = d.Text("", above: 10);
        wrong.Color = p => p.Danger;
        wrong.Visible = false;
        void Say(string text) { (wrong.Name, wrong.Visible) = (text, true); d.Fit(); d.Announce(text); }
        void Save()
        {
            var typed = url.Text.Trim();
            var full = Address.LooksLikeAddress(typed) ? Address.FromTyped(typed, "") : "";
            if (SideItems.Site(full, name.Text) is not { } item) { Say("This is not the address of a site."); return; }
            if (Items.Any(i => i.Key == item.Key && i.Key != was?.Key)) { Say("This address is in the sidebar already."); return; }
            d.Close();
            if (was is null) Add(item.Url, item.Name); else Keep(Items.Select(i => i.Key == was.Key ? item : i));
        }
        d.Button("Cancel", d.Close);
        d.Button(was is null ? "Add" : "Save", Save, true);
        url.Entered = name.Entered = Save;
        d.Show();
        return d;
    }
}

/// <summary>One icon in the strip. Under it runs the same line as under a tab, as long as the memory of its page.</summary>
sealed class SideIcon : Element
{
    readonly SideStrip _strip;
    readonly Sidebar _side;
    public SideItem Item { get; private set; }

    public SideIcon(SideStrip strip, SideItem item)
    {
        (_strip, _side, Item) = (strip, strip.Side, item);
        (Role, Focusable, Expanded) = (Role.Button, true, false);
        Clicked = () => { if (Win.Ctrl && Item.IsSite) _side.Window.NewTab(Item.Url); else _side.Toggle(Item); };
        MiddleClicked = () => { if (Item.IsSite) _side.Window.NewTab(Item.Url, true); };
        MenuAsked = at => Menu.Show(Surface!, _side.ItemMenu(Item), at);
    }

    public bool Active => _side.Open?.Key == Item.Key;

    public void Refresh(SideItem item)
    {
        Item = item;
        var t = _side.Of(item);
        Name = Sidebar.Called(item);
        Expanded = Active;
        Status = t is null || t.Blank ? "" : !t.Awake ? "asleep" : t.Cost.Memory > 0 ? Address.Bytes(t.Cost.Memory) : "";
        Tip = !item.IsSite ? Name : t is null ? $"{Name}\n{Address.Display(item.Url)}" : _side.Window.Describe(t);
    }

    public override void Paint(Canvas c, Palette p)
    {
        var box = Box.Middle(c.S(36), c.S(36));
        var t = _side.Of(Item);
        if (Active) c.Round(box, Sizes.Radius, p.Surface, p.Contrast ? p.Ink : p.Line);
        else if (Down) c.Round(box, Sizes.Radius, p.Press);
        else if (Hot) c.Round(box, Sizes.Radius, p.Hover);
        var asleep = t is { Awake: false, Making: false };
        var icon = Box.Middle(c.S(20), c.S(20));
        if (!Item.IsSite) c.Icon(Sidebar.IconOf(Item), Box, Active ? p.Accent : p.Ink, 20);
        else if ((t?.Icon ?? _side.Window.Browser.Icons.Of(Item.Url)) is { } picture) c.Image(picture, icon, asleep);
        else
        {
            c.Round(icon, Sizes.Radius, p.Frame, p.Soft);
            c.Text(SideItems.Letter(Item.Name), icon, Font.Strong, asleep ? p.Soft : p.Ink, Align.Center);
        }
        if (t is { Audible: true } or { Muted: true })
        {
            var at = Rect.At(box.Right - c.S(14), box.Top, c.S(14), c.S(14));
            c.Round(at, 7, p.Frame);
            c.Icon(t.Muted ? "mute" : "sound", at, p.Ink, 12);
        }
        if (_side.Window.Strip.ShowCost && t is { Awake: true, Blank: false } && t.Cost.Memory > 0)
        {
            var room = box.Width - c.S(8);
            var length = Math.Max(c.S(4), (int)Math.Min(room, room * (double)t.Cost.Memory / _side.Window.Strip.Longest));
            var thick = Math.Max(2, c.S(2));
            c.Round(Rect.At(box.Left + c.S(4), box.Bottom - thick - c.S(1), length, thick), 1, Active ? p.Accent : t.BusySince is not null ? p.Warn : p.Meter);
        }
        if (Focused) c.Round(box, Sizes.Radius, 0, p.Ink, 2);
    }

    // -- dragging ------------------------------------------------------------------------------------------------------------------

    int _from;
    bool _dragging;
    public override void Pressed(int x, int y) => (_from, _dragging) = (y, false);
    public override void Dragged(int x, int y)
    {
        if (!_dragging && Math.Abs(y - _from) < Surface!.S(6)) return;
        _dragging = true;
        _strip.DragTo(this, y);
    }
    public override bool Released(int x, int y)
    {
        if (!_dragging) return false;
        _dragging = false;
        _side.Dropped();
        return true;
    }
    public override void DoubleClicked(int x, int y) { }

    public override bool Key(int vk)
    {
        if (vk == 0x2E) { _side.Remove(Item); return true; }
        if (!Win.Ctrl || !Win.Shift || vk is not (0x26 or 0x28)) return false;
        _side.Move(Item, _side.Items.IndexOf(Item) + (vk == 0x26 ? -1 : 1));
        _side.Window.Announce($"{Name}, {_side.Items.IndexOf(Item) + 1} of {_side.Items.Count}");
        return true;
    }
}

/// <summary>The icons, one under the other. What does not fit is behind the arrow.</summary>
sealed class SideStrip : Element
{
    public const int Wide = 44, Each = 42;
    readonly IconButton _add, _more, _set;
    public Sidebar Side { get; }

    public SideStrip(Sidebar side)
    {
        Side = side;
        (Role, Name, Tip, Roving, RovingDown) = (Role.ToolBar, "Sidebar", "", true, true);
        MenuAsked = at => Menu.Show(Surface!, side.SettingItems(), at);
        _add = new IconButton("add", "Add to the sidebar", "", () => Menu.Under(_add!, side.AddItems(), side.OnRight));
        _more = new IconButton("chevron-down", "More of the sidebar", "", () => Menu.Under(_more!, [.. Icons.Where(i => !i.Visible).Select(i => new Item(i.Name, () => side.Toggle(i.Item)) { Icon = Sidebar.IconOf(i.Item), Picture = i.Item.IsSite ? side.Window.Browser.Icons.Of(i.Item.Url) : null })], side.OnRight)) { Visible = false, Size = 14 };
        _set = new IconButton("settings", "Where and when the sidebar shows", "", () => Menu.Under(_set!, side.SettingItems(), side.OnRight)) { Quiet = true, Size = 18 };
        foreach (var b in (IconButton[])[_add, _more, _set]) Add(b);
    }

    public IEnumerable<SideIcon> Icons => Kids.OfType<SideIcon>();
    public IconButton Plus => _add;
    public IconButton Gear => _set;
    public IconButton More => _more;

    /// <summary>Brings the icons in line with the items. Those that stay are kept, or a drag would end in the middle.</summary>
    public void Sync()
    {
        var have = Icons.ToDictionary(i => i.Item.Key);
        foreach (var (key, i) in have) if (Side.Items.All(x => x.Key != key)) Remove(i);
        Kids.RemoveAll(k => k is SideIcon);
        for (var n = 0; n < Side.Items.Count; n++)
        {
            var item = Side.Items[n];
            if (have.TryGetValue(item.Key, out var i)) Kids.Insert(n, i); else Insert(n, new SideIcon(this, item));
        }
        Refresh();
        if (Surface is { Hwnd: not 0 } s && !Box.Empty) { Place(s.Canvas, Box); s.Told(this, What.Structure); }
    }

    public void Refresh()
    {
        foreach (var i in Icons) if (Side.Items.Find(x => x.Key == i.Item.Key) is { } item) i.Refresh(item);
        Redraw();
    }

    public void Place(Canvas c, Rect box)
    {
        Box = box;
        if (box.Empty) return;
        int each = c.S(Each), y = box.Top + c.S(3), end = box.Bottom - c.S(3);
        _set.Box = Rect.At(box.Left + c.S(4), end - c.S(36), box.Width - c.S(8), c.S(36));
        end -= each;
        var icons = Icons.ToList();
        var room = Math.Max(0, (end - y) / each - 1); // the plus always has its place
        var over = icons.Count > room;
        if (over) room = Math.Max(0, room - 1);
        for (var i = 0; i < icons.Count; i++)
        {
            icons[i].Visible = i < room;
            icons[i].Box = i < room ? Rect.At(box.Left, y, box.Width, each) : default; // to the edge of the screen, where the mouse stops
            if (i < room) y += each;
        }
        _more.Visible = over;
        _more.Box = over ? Rect.At(box.Left + c.S(4), y + c.S(3), box.Width - c.S(8), c.S(36)) : default;
        if (over) y += each;
        _add.Box = Rect.At(box.Left + c.S(4), y + c.S(3), box.Width - c.S(8), c.S(36));
    }

    public void DragTo(SideIcon icon, int y)
    {
        var shown = Icons.Where(i => i.Visible).ToList();
        var (from, to) = (shown.IndexOf(icon), shown.FindIndex(i => y < i.Box.Bottom));
        if (to < 0) to = shown.Count - 1;
        if (from >= 0 && to != from) Side.Move(icon.Item, to, false);
    }

    public override void Paint(Canvas c, Palette p)
    {
        c.Fill(Box, p.Frame);
        c.Fill(Side.OnRight ? Box with { Right = Box.Left + 1 } : Box with { Left = Box.Right - 1 }, p.Line);
    }
}

/// <summary>What stands beside the page: a site with a few buttons over it, or a list.</summary>
sealed class SidePanel : Element
{
    /// <summary>The edge that makes the panel wider. The mouse drags it, and so do the arrow keys.</summary>
    sealed class Edge : Element
    {
        readonly Sidebar _side;
        bool _moved;
        public Edge(Sidebar side) => (_side, Role, Focusable, Name, Tip) = (side, Role.Pane, true, "Width of the panel. The left and right arrow change it.", "");
        public override void Paint(Canvas c, Palette p)
        {
            c.Fill(Box, Hot || Down || Focused ? p.Press : p.Frame);
            c.Round(Rect.At(Box.Left + (Box.Width - c.S(2)) / 2, Box.Top + Box.Height / 2 - c.S(16), c.S(2), c.S(32)), 1, Focused ? p.Ink : p.Soft);
        }
        public override void Pressed(int x, int y) => _moved = false;
        public override void Dragged(int x, int y) { _moved = true; _side.Resize(x, false); }
        public override bool Released(int x, int y) { if (_moved) _side.Resize(0, true); return true; }
        public override void DoubleClicked(int x, int y) => _side.Window.Browser.Settings["sidebar_width"] = 400.0;
        public override bool Key(int vk)
        {
            if (vk is not (0x25 or 0x27)) return false;
            _side.ResizeBy(vk == 0x25 ? -20 : 20);
            return true;
        }
    }

    const int Head = 40;
    readonly Sidebar _side;
    readonly Edge _edge;
    readonly Label _title;
    readonly IconButton _back, _reload, _out, _menu, _close;
    readonly Element _unsafe;
    readonly Label _bad, _why;
    readonly TextButton _again, _tab;
    public InfoBar Ask { get; }
    public SideList List { get; }
    public Rect Content { get; private set; }

    public SidePanel(Sidebar side)
    {
        _side = side;
        (Role, Name, Visible) = (Role.Group, "Panel of the sidebar", false);
        _edge = Add(new Edge(side));
        _title = Add(new Label("", Font.Strong));
        _unsafe = Add(new IconButton("warning", "Connection is not encrypted. Others could read or change it.", "", () => { }) { Focusable = false, Role = Role.Text, Size = 16, Color = p => p.Danger, Visible = false });
        _back = Add(new IconButton("back", "Back", "", () => side.Shown?.Back()) { Size = 18 });
        _reload = Add(new IconButton("reload", "Reload", "", () => { if (side.Shown is { } t) { if (t.Loading) t.StopLoading(); else t.Reload(); } }) { Size = 18 });
        _out = Add(new IconButton("open", "Go on in a tab", "", () => { if (side.Open is { } o) side.ToTab(o); }) { Size = 16 });
        _menu = Add(new IconButton("menu", "More", "", () => { if (side.Open is { } o) Kit.Menu.Under(_menu!, side.ItemMenu(o), true); }) { Size = 18 });
        _close = Add(new IconButton("close", "Close the panel", "Ctrl+Shift+K", side.Hide) { Size = 12 });
        Ask = Add(new InfoBar(side.Window));
        List = Add(new SideList(side) { Visible = false });
        _bad = Add(new Label("", Font.LargeStrong) { Wrap = true, Visible = false });
        _why = Add(new Label("") { Wrap = true, Visible = false });
        _again = Add(new TextButton("Try again", () => side.Shown?.Reload(), true) { Visible = false });
        _tab = Add(new TextButton("Open in a tab", () => { if (side.Open is { } o) side.ToTab(o); }) { Visible = false });
    }

    /// <summary>The last thing before the page, for the Tab key.</summary>
    public Element Last => _again.Visible ? _tab : _close;

    /// <summary>Something else is shown now, or nothing.</summary>
    public void Turn()
    {
        Ask.Hide();
        List.Turn(_side.Open is { IsSite: false } o ? o.Tool : "");
        Refresh();
    }

    public void Refresh()
    {
        if (_side.Open is not { } o) return;
        var t = _side.Shown;
        Name = $"{Sidebar.Called(o)}, in the sidebar";
        // The name is the person's own. Whenever another site stands in the panel, that one says who it is.
        var there = t is null ? "" : Address.ShownHost(t.Host);
        _title.Name = t is null ? Sidebar.Called(o) : there.Length == 0 || there == Address.ShownHost(Address.Host(o.Url)) ? t.Problem is null && t.Title.Length > 0 ? t.Title : o.Name : $"{there}: {t.Label}";
        _title.Tip = t is null ? "" : Address.Display(t.Url);
        _unsafe.Visible = t is { Web: true, Problem: null } && t.Url.StartsWith("http:", StringComparison.Ordinal) && !Address.IsThisComputer(t.Host);
        foreach (var b in (IconButton[])[_back, _reload, _out]) b.Visible = o.IsSite;
        _back.Enabled = t?.CanBack == true;
        (_reload.Icon, _reload.Name) = t is { Loading: true } ? ("stop", "Stop") : ("reload", "Reload");
        var bad = t?.Problem;
        foreach (var e in (Element[])[_bad, _why, _again, _tab]) e.Visible = bad is not null;
        (_bad.Name, _why.Name) = (bad?.Title ?? "", bad?.Text ?? "");
        if (Surface is { Hwnd: not 0 } s && !Box.Empty) Place(s.Canvas, Box);
        Redraw();
    }

    public void Place(Canvas c, Rect box)
    {
        Box = box;
        List.Shows(!box.Empty);
        if (box.Empty) { Content = default; return; }
        var handle = c.S(Sidebar.Handle);
        _edge.Box = _side.OnRight ? box with { Right = box.Left + handle } : box with { Left = box.Right - handle };
        var r = _side.OnRight ? box with { Left = box.Left + handle } : box with { Right = box.Right - handle };
        int high = c.S(Head), size = c.S(30), y = r.Top + (high - size) / 2, right = r.Right - c.S(6);
        foreach (var b in (IconButton[])[_close, _menu, _out, _reload, _back])
        {
            if (!b.Visible) continue;
            right -= size;
            b.Box = Rect.At(right, y, size, size);
        }
        var left = r.Left + c.S(12);
        if (_unsafe.Visible) { _unsafe.Box = Rect.At(left - c.S(6), y, c.S(24), size); left += c.S(20); }
        _title.Box = new(left, r.Top, right - c.S(6), r.Top + high);
        var ask = Ask.Wants(c, r.Width);
        Ask.Place(c, ask > 0 ? Rect.At(r.Left, r.Top + high, r.Width, ask) : default);
        Content = r with { Top = r.Top + high + ask };
        List.Place(c, List.Visible ? Content : default);
        if (!_bad.Visible) return;
        int x = r.Left + c.S(20), w = r.Width - c.S(40), at = Content.Top + c.S(32);
        void Put(Label l, int after) { var h = l.HeightFor(c, w); l.Box = Rect.At(x, at, w, h); at += h + after; }
        Put(_bad, c.S(10));
        Put(_why, c.S(18));
        _again.Box = Rect.At(x, at, _again.Wants(c), c.S(32));
        _tab.Box = Rect.At(_again.Box.Right + c.S(8), at, _tab.Wants(c), c.S(32));
    }

    public override void Paint(Canvas c, Palette p)
    {
        c.Fill(Box, p.Surface);
        c.Fill(Content, List.Visible ? p.Surface : p.Page);
        c.Fill(Rect.At(Content.Left, Content.Top - 1, Content.Width, 1), p.Line);
    }
}

/// <summary>Bookmarks, what was kept for later, or the history. Drawn by BeBrow itself, so it costs no page.</summary>
sealed class SideList : Element
{
    sealed class Row(string icon) : Element
    {
        public Entry? Page;
        public string Note = "";
        public Picture? Picture;
        public int Deep;
        public bool Head;
        public override void Paint(Canvas c, Palette p)
        {
            if (Head) { c.Text(Name, Box with { Left = Box.Left + c.S(8) }, Font.Small, p.Soft); return; }
            if (Down) c.Round(Box, Sizes.Radius, p.Press); else if (Hot) c.Round(Box, Sizes.Radius, p.Hover);
            var at = Rect.At(Box.Left + c.S(8 + 16 * Deep), Box.Top + (Box.Height - c.S(16)) / 2, c.S(16), c.S(16));
            if (Expanded is { } open) { c.Icon(open ? "chevron-down" : "chevron-right", at, p.Soft, 12); at = at.Move(c.S(18), 0); }
            if (Picture is { } i) c.Image(i, at); else c.Icon(icon, at, p.Soft, 16);
            var right = Box.Right - c.S(8);
            if (Note.Length > 0)
            {
                var w = Math.Min(c.Measure(Note, Font.Small), Box.Width / 3);
                c.Text(Note, new(right - w - 1, Box.Top, right, Box.Bottom), Font.Small, p.Soft, Align.Right);
                right -= w + c.S(10);
            }
            c.Text(Name, new(at.Right + c.S(8), Box.Top, right, Box.Bottom), Font.Normal, p.Ink);
            PaintFocus(c, p);
        }
        public Action? Removes;
        public override bool Key(int vk)
        {
            if (vk == 0x2E && Removes is { } r) { r(); return true; }
            if (Expanded is { } open && vk == (open ? 0x25 : 0x27)) { Click(); return true; }
            return false;
        }
    }

    const int Many = 300;
    readonly Sidebar _side;
    readonly MainWindow _w;
    readonly Scroller _rows;
    readonly Label _none;
    readonly TextButton _all, _keep;
    readonly HashSet<string> _open = [];
    readonly Later.Calm _soon, _typed;
    string _what = "";
    public TextBox Search { get; }

    public SideList(Sidebar side)
    {
        (_side, _w) = (side, side.Window);
        Search = Add(new TextBox("Search this list") { Hint = "Search" });
        _rows = Add(new Scroller("List") { Roving = true, RovingDown = true });
        _rows.Place = (x, y, width) =>
        {
            foreach (var k in _rows.Kids)
            {
                var h = _w.S(k is Row { Head: true } ? 28 : 32);
                k.Box = Rect.At(x, y, width - (_rows.Scrolls ? _w.S(8) : 0), h);
                y += h;
            }
            return y;
        };
        _none = Add(new Label("", soft: true) { Wrap = true });
        _all = Add(new TextButton("", () => _w.OpenInternal(_what == "history" ? "history" : "bookmarks")));
        _keep = Add(new TextButton("Keep this page", () =>
        {
            if (_w.Current is { Web: true } t) _w.ReadLater(t.Url, t.Label); else _w.Toast.Say("Open a page first");
        }));
        _soon = new(700, () => { if (Visible && Search.Text.Length == 0) Fill(true); });
        _typed = new(120, () => Fill());
        Search.Changed = _ => _typed.Ask(true);
        Search.Escaped = () => { if (Search.Text.Length > 0) { Search.Text = ""; Fill(); } else side.Hide(); };
        Search.KeyFirst = vk =>
        {
            if (vk != 0x28 || _rows.Kids.FirstOrDefault(k => k.Focusable) is not { } first) return false;
            _w.Focus(first);
            return true;
        };
        Search.Entered = () => { if (Search.Text.Length > 0) _rows.Kids.FirstOrDefault(k => k is Row { Page: not null })?.Click(); };
    }

    public IEnumerable<string> Texts => _rows.Kids.Select(k => k.Name);
    public Element? Find(string name) => _rows.Kids.FirstOrDefault(k => k.Name == name);

    public void Turn(string what)
    {
        (_what, Visible) = (what, what.Length > 0);
        Search.Visible = Visible;
        Search.Text = "";
        if (!Visible) { Clear_(); return; }
        _all.Name = what == "history" ? "All of the history" : "All bookmarks";
        _keep.Visible = what == "later";
        Fill();
    }

    public void Shows(bool on) => Search.ShowEdit(on && Visible);
    public void Soon() => _soon.Ask(true);
    void Clear_() => _rows.Clear();

    /// <param name="stay">Only brought up to date, so what the person looks at stays where it is.</param>
    public void Fill(bool stay = false)
    {
        if (!Visible) return;
        var (at, focus) = (_rows.Offset, (_w.FocusElement as Row)?.Name);
        _rows.Clear();
        var text = Search.Text.Trim();
        if (_what == "history") History(text);
        else if (_what == "later") foreach (var e in _w.Browser.Library.BookmarksInOrder().Where(e => e.Folder == MainWindow.LaterFolder && Fits(e, text)).Reverse()) Later_(e);
        else if (text.Length > 0) foreach (var e in _w.Browser.Library.Bookmarks(text).Take(Many)) Mark(e, 0, e.Folder);
        else Folder("", _w.Browser.Library.BookmarksInOrder(), 0);
        _none.Name = _rows.Kids.Count > 0 ? "" : text.Length > 0 ? "Nothing here matches." : _what switch
        {
            "history" => "Pages you visit will be listed here.",
            "later" => "Pages you keep for later wait here. One that you open leaves the list.",
            _ => "The star beside the address puts a page here.",
        };
        _none.Visible = _none.Name.Length > 0;
        if (Surface is { Hwnd: not 0 } s && !Box.Empty) Place(s.Canvas, Box);
        _rows.To(stay ? at : 0);
        if (stay && focus is not null) _w.Focus(_rows.Kids.FirstOrDefault(k => k.Name == focus) ?? _rows.Kids.FirstOrDefault(k => k.Focusable) ?? Search);
        Redraw();
    }

    static bool Fits(Entry e, string text) => text.Length == 0 || e.Title.Contains(text, StringComparison.CurrentCultureIgnoreCase) || e.Url.Contains(text, StringComparison.OrdinalIgnoreCase);
    static string Called(Entry e) => e.Title.Length > 0 ? e.Title : Address.Display(e.Url);

    Row Page(Entry e, string note, Action open, Action remove, IEnumerable<Item> more)
    {
        var b = _w.Browser;
        var r = _rows.Add(new Row("globe") { Page = e, Name = Called(e), Note = note, Picture = b.Icons.Of(e.Url), Role = Role.ListItem, Focusable = true, Tip = $"{Called(e)}\n{Address.Display(e.Url)}", Status = note });
        r.Clicked = open;
        r.MiddleClicked = () => _w.NewTab(e.Url, true);
        r.Removes = remove;
        r.MenuAsked = at => Menu.Show(_w, [new("Open in new tab", () => _w.NewTab(e.Url, true)), new("Open in new window", () => b.NewWindow(_w.Private, [e.Url])), new("Open in private window", () => b.NewWindow(true, [e.Url])),
            new("Put this site into the sidebar", () => _side.Add(e.Url)), Item.Separator, .. more], at);
        return r;
    }

    void Mark(Entry e, int deep, string note = "") =>
        Page(e, note, () => _w.OpenUrl(e.Url, Win.Ctrl), () => _w.RemoveBookmark(e.Url), [new("Edit…", () => EditBookmark.Ask(_w, e.Url)), new("Remove", () => _w.RemoveBookmark(e.Url), "Delete")]).Deep = deep;

    void Later_(Entry e) => Page(e, "", () => _w.OpenLater(e), () => _w.RemoveBookmark(e.Url), [new("Edit…", () => EditBookmark.Ask(_w, e.Url)), new("Take off the list", () => _w.RemoveBookmark(e.Url), "Delete")]);

    void Folder(string folder, List<Entry> all, int deep)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in all)
        {
            if (e.Folder == folder) { Mark(e, deep); continue; }
            if (folder.Length > 0 && !e.Folder.StartsWith(folder + " / ", StringComparison.Ordinal)) continue;
            var name = e.Folder[(folder.Length == 0 ? 0 : folder.Length + 3)..].Split(" / ")[0];
            if (!seen.Add(name)) continue;
            var path = folder.Length == 0 ? name : $"{folder} / {name}";
            var open = _open.Contains(path);
            var r = _rows.Add(new Row("folder") { Name = name, Deep = deep, Expanded = open, Role = Role.ListItem, Focusable = true, Tip = "" });
            r.Clicked = () => { if (!_open.Remove(path)) _open.Add(path); Fill(true); };
            r.MenuAsked = at => Menu.Show(_w, [new("Rename folder…", () => EditBookmark.Rename(_w, path))], at);
            if (open) Folder(path, all, deep + 1);
        }
    }

    void History(string text)
    {
        var last = "";
        var today = DateTime.Today;
        foreach (var e in _w.Browser.Library.History(text, Many))
        {
            var when = DateTimeOffset.FromUnixTimeSeconds((long)e.When).ToLocalTime().DateTime;
            var day = when.Date == today ? "Today" : when.Date == today.AddDays(-1) ? "Yesterday" : $"{when:dddd, d MMMM}";
            if (day != last) _rows.Add(new Row("") { Head = true, Name = last = day, Role = Role.Text, Tip = "" });
            void Forget()
            {
                if (!_w.Browser.ForgetPage(e.Url)) _w.Toast.Say("The page could not be removed. The disk may be full.");
                Fill(true);
            }
            Page(e, $"{when:HH:mm}", () => _w.OpenUrl(e.Url, Win.Ctrl), Forget, [new("Remove from history", Forget, "Delete")]);
        }
    }

    public void Place(Canvas c, Rect box)
    {
        Box = box;
        if (box.Empty) { _rows.Box = default; return; }
        var m = c.S(10);
        Search.Place(c, new(box.Left + m, box.Top + c.S(10), box.Right - m, box.Top + c.S(42)));
        var foot = box.Bottom - c.S(44);
        _rows.Arrange(new(box.Left + c.S(6), box.Top + c.S(50), box.Right - c.S(6), foot));
        if (_none.Visible) _none.Box = Rect.At(box.Left + c.S(18), box.Top + c.S(60), box.Width - c.S(36), c.S(60));
        _all.Box = Rect.At(box.Left + m, foot + c.S(6), _all.Wants(c), c.S(30));
        _keep.Box = _keep.Visible ? Rect.At(_all.Box.Right + c.S(8), foot + c.S(6), _keep.Wants(c), c.S(30)) : default;
    }
}
