using Bebrow.Kit;

namespace Bebrow;

/// <summary>Tabs that belong together, under a name and a colour. A closed group takes the room of one small tab, and its
/// pages go to sleep.</summary>
sealed class TabGroup(string key)
{
    static int _ids;
    public int Id { get; } = ++_ids;
    /// <summary>Its name in the saved session, so that tabs of it find each other again.</summary>
    public string Key => key;
    public string Name = "";
    public int Colour;
    public bool Closed;

    /// <summary>White is easy to read on each of them. They have names, because not everybody can tell them apart.</summary>
    public static readonly (string Name, uint Fill)[] Colours = [("Grey", 0xFF5F6B6E), ("Blue", 0xFF1F6FB2), ("Green", 0xFF2E7D4F), ("Orange", 0xFFA85400), ("Red", 0xFFB3382C), ("Brown", 0xFF7A5C3E)];
    public uint Fill => Colours[Colour].Fill;
    public string Label => Name.Length > 0 ? Name : $"{Colours[Colour].Name} group";

    public JsonMap ToJson() => new() { ["key"] = key, ["name"] = Name, ["colour"] = (double)Colour, ["closed"] = Closed };
}

sealed unsafe partial class MainWindow
{
    IEnumerable<TabGroup> AllGroups => Tabs.Select(t => t.Group).OfType<TabGroup>().Distinct();
    public List<Tab> Of(TabGroup g) => [.. Tabs.Where(t => t.Group == g)];
    List<int> Numbers => [.. Tabs.Select(t => t.Group?.Id ?? 0)];

    /// <summary>The group a saved tab belonged to: the one that is here already, or a new one like it.</summary>
    public TabGroup GroupFrom(JsonMap m) => AllGroups.FirstOrDefault(g => g.Key == m.Text("key")) ?? new(m.Text("key") is { Length: > 0 } k ? k : Guid.NewGuid().ToString("N")[..12])
    {
        Name = m.Text("name"), Colour = Math.Clamp((int)m.Number("colour"), 0, TabGroup.Colours.Length - 1), Closed = m.Flag("closed"),
    };

    /// <summary>After a tab was put somewhere: does it belong to a group there?</summary>
    void Settle(Tab t)
    {
        if (t.Pinned) { t.Group = null; return; }
        var numbers = Numbers;
        var id = Groups.At(numbers, Tabs.IndexOf(t));
        if (id != (t.Group?.Id ?? 0)) t.Group = id == 0 ? null : Tabs.First(x => x.Group?.Id == id).Group;
    }

    /// <summary>Brings the tabs of each group side by side.</summary>
    void Gather()
    {
        var before = Tabs.ToList();
        var order = Groups.Together(Numbers);
        Tabs.Clear();
        Tabs.AddRange(order.Select(i => before[i]));
        GatherPairs();
    }

    void GroupsChanged()
    {
        Gather();
        Strip.Sync();
        Browser.SaveSoon();
    }

    public TabGroup NewGroup(IEnumerable<Tab> tabs, string name = "")
    {
        var used = AllGroups.Select(g => g.Colour).ToList();
        var g = new TabGroup(Guid.NewGuid().ToString("N")[..12]) { Name = name, Colour = Enumerable.Range(1, TabGroup.Colours.Length - 1).MinBy(c => used.Count(u => u == c)) };
        foreach (var t in tabs.Where(t => !t.Pinned)) t.Group = g;
        GroupsChanged();
        return g;
    }

    public void PutInto(Tab t, TabGroup? g)
    {
        if (t.Pinned || t.Group == g) return;
        if (g is null)
        {
            // Out at the end of the group, not from its middle.
            var last = Tabs.FindLastIndex(x => x.Group == t.Group);
            t.Group = null;
            Tabs.Remove(t);
            Tabs.Insert(last, t);
        }
        else
        {
            t.Group = g;
            Tabs.Remove(t);
            Tabs.Insert(Tabs.FindLastIndex(x => x.Group == g) + 1, t);
            if (g.Closed && t == Current) g.Closed = false;
        }
        GroupsChanged();
        Announce(g is null ? $"{t.Label} is in no group now" : $"{t.Label} is in the group {g.Label} now");
    }

    /// <summary>Opens or closes a group. The pages of a closed one sleep; the tab in front has to be one that can be seen.</summary>
    public void Toggle(TabGroup g)
    {
        if (!g.Closed && Current?.Group == g)
        {
            var at = Tabs.IndexOf(Current);
            var near = Tabs.Skip(at).Concat(Tabs.Take(at).Reverse()).FirstOrDefault(t => t.Group is not { } x || x != g && !x.Closed);
            g.Closed = true;
            if (near is not null) ShowTab(near); else NewTab();
        }
        else g.Closed = !g.Closed;
        if (g.Closed) foreach (var t in Of(g).Where(t => t is { Awake: true, Page: not null } && Manager.WhyAwake(t).Length == 0)) Browser.Manager.SleepNow(t);
        Strip.Sync();
        Browser.SaveSoon();
        Announce($"{g.Label}, {(g.Closed ? "closed" : "open")}, {Of(g).Count} tabs");
    }

    public void GroupSites()
    {
        var before = Tabs.Select(t => (t, t.Group)).ToList();
        var sites = Loose.Where(t => t is { Group: null, Blank: false } && t.Host.Length > 0).GroupBy(t => Blocker.Site(t.Host)).Where(g => g.Count() > 1).ToList();
        if (sites.Count == 0) { Toast.Say("No site has several tabs outside a group"); return; }
        foreach (var s in sites) NewGroup(s, Bebrow.Address.ShownHost(s.Key));
        Toast.Say(sites.Count == 1 ? "One group was made" : $"{sites.Count} groups were made", "Undo", () =>
        {
            foreach (var (t, g) in before) if (Tabs.Contains(t)) t.Group = g;
            var old = before.Select(b => b.t).Where(Tabs.Contains).ToList();
            var added = Tabs.Where(t => !old.Contains(t)).ToList();
            Tabs.Clear();
            Tabs.AddRange([.. old, .. added]);
            GroupsChanged();
        });
    }

    /// <summary>Moves a whole group past its neighbour, which may be a group too.</summary>
    public void MoveGroup(TabGroup g, int by)
    {
        var mine = Of(g);
        int first = Tabs.IndexOf(mine[0]), last = first + mine.Count - 1, edge = by < 0 ? first - 1 : last + 1;
        if (edge < 0 || edge >= Tabs.Count || Tabs[edge].Pinned) return;
        var next = Tabs[edge].Group is { } other ? Of(other) : [Tabs[edge]];
        Tabs.RemoveRange(first, mine.Count);
        Tabs.InsertRange(by < 0 ? Tabs.IndexOf(next[0]) : Tabs.IndexOf(next[^1]) + 1, mine);
        GroupsChanged();
    }

    public void EditGroup(TabGroup g)
    {
        var d = new Dialog(this, "Tab group") { WidthAt100 = 380 };
        d.Text("Name", above: 0);
        var name = d.Put(new TextBox("Name") { Text = g.Name, Hint = "Without a name it is called by its colour" }, 4);
        d.Text("Colour", above: 14);
        var colour = g.Colour;
        TextButton pick = null!;
        pick = d.Put(new TextButton(TabGroup.Colours[colour].Name, () => Menu.Under(pick, [.. TabGroup.Colours.Select((c, i) => new Item(c.Name, () => { colour = i; pick.Name = c.Name; d.Redraw(); }) { Checked = i == colour })])) { Drops = true }, 4);
        void Save()
        {
            (g.Name, g.Colour) = (name.Text.Trim(), colour);
            d.Close();
            Strip.Sync();
            Browser.SaveSoon();
        }
        name.Entered = Save;
        d.Button("Cancel", d.Close);
        d.Button("Save", Save, true);
        d.Show();
    }

    public void GroupMenu(TabGroup g, Point at)
    {
        var tabs = Of(g);
        Menu.Show(this, [
            new(g.Closed ? "Open group" : "Close up group", () => Toggle(g)), new("Name and colour…", () => EditGroup(g)), Item.Separator,
            new("New tab in this group", () => { g.Closed = false; NewTab(after: tabs[^1]); }),
            new("Put to sleep now", () => { foreach (var t in tabs.Where(t => t is { Visible: false, Awake: true, Page: not null })) Browser.Manager.SleepNow(t); }) { Enabled = tabs.Any(t => t is { Visible: false, Awake: true, Page: not null }) },
            new("Bookmark these tabs", () => BookmarkThese(tabs, g.Label)) { Enabled = tabs.Any(t => t.Web) },
            Item.Separator,
            new("Move left", () => MoveGroup(g, -1), "Ctrl+Shift+Left") { Enabled = Tabs[0] != tabs[0] }, new("Move right", () => MoveGroup(g, 1), "Ctrl+Shift+Right") { Enabled = Tabs[^1] != tabs[^1] },
            new("Move to new window", () => MoveOut(g)) { Enabled = tabs.Count < Tabs.Count },
            Item.Separator,
            new("Dissolve group", () => { foreach (var t in tabs) t.Group = null; GroupsChanged(); }), new($"Close all {tabs.Count} tabs", () => CloseThese(tabs)),
        ], at);
    }

    void MoveOut(TabGroup g)
    {
        var tabs = Of(g);
        if (tabs.Count == Tabs.Count) return;
        if (Current?.Group == g) ShowTab(Tabs.First(t => t.Group != g));
        foreach (var t in tabs) Tabs.Remove(t);
        Sync();
        var w = Browser.NewWindow(Private, blank: false);
        foreach (var t in tabs) { t.MoveTo(w); w.Take(t); }
        g.Closed = false;
        w.ShowTab(tabs[0]);
        Browser.SaveSoon();
    }

    /// <summary>For the menu of a tab.</summary>
    List<Item> GroupItems(Tab t)
    {
        var items = new List<Item> { new("New group", () => EditGroup(NewGroup(t.Partner is { } p ? [t, p] : [t])), "Alt+Shift+G") };
        var others = AllGroups.Where(g => g != t.Group).ToList();
        if (others.Count > 0) items.Add(Item.Separator);
        items.AddRange(others.Select(g => new Item(Short(g.Label, 40), () => PutInto(t, g)) { Icon = "group" }));
        if (t.Group is not null) { items.Add(Item.Separator); items.Add(new("Take out of the group", () => PutInto(t, null))); }
        return items;
    }
}
