using Bebrow.Kit;

namespace Bebrow;

/// <summary>Extensions in the toolbar.</summary>
sealed unsafe partial class MainWindow
{
    /// <summary>The button of one extension, with its own picture.</summary>
    sealed class ExtensionButton : IconButton
    {
        public readonly Extension X;
        public ExtensionButton(Extension x, Action clicked) : base("extension", x.Name, "", clicked) => X = x;
        public override void Paint(Canvas c, Palette p)
        {
            if (X.Icon is not { } i) { base.Paint(c, p); return; }
            if (Down || Expanded == true) c.Round(Box, Sizes.Radius, p.Press);
            else if (Hot) c.Round(Box, Sizes.Radius, p.Hover);
            c.Image(i, Box.Middle(c.S(18), c.S(18)));
            PaintFocus(c, p);
        }
    }

    readonly List<ExtensionButton> _pinned = [];

    /// <summary>Brings the toolbar in line with the extensions there are. Private windows have none: the engine does not run them there.</summary>
    public void ExtensionsChanged()
    {
        if (_closing || Hwnd == 0) return;
        var all = Private ? [] : Browser.Extensions.All;
        _extensions.Visible = all.Count > 0;
        foreach (var b in _pinned) _bar.Remove(b);
        _pinned.Clear();
        foreach (var x in all.Where(x => x is { Pinned: true, On: true }).Take(6))
        {
            ExtensionButton b = null!;
            b = new(x, () => { if (x.Opens) OpenExtension(x); else Menu.Under(b, ExtensionItems(x), true); }) { MenuAsked = at => Menu.Show(this, ExtensionItems(x), at) };
            _pinned.Add(b);
            _bar.Insert(_bar.Kids.IndexOf(_extensions), b); // in the order in which the Tab key should reach them
        }
        (Panel as ExtensionsFlyout)?.Refresh();
        Arrange();
        Told(_bar, What.Structure);
    }

    public void ToggleExtensions() { if (!_full && _extensions.Visible) Open(() => new ExtensionsFlyout(this, _extensions), typeof(ExtensionsFlyout)); }

    public void OpenExtension(Extension x)
    {
        if (_full || !x.Opens) return;
        CloseFlyout();
        Panel = new ExtensionWindow(this, _pinned.FirstOrDefault(b => b.X.Id == x.Id) ?? (Element)_extensions, x);
    }

    public List<Item> ExtensionItems(Extension x)
    {
        var all = Browser.Extensions;
        void Later_(Action a) { CloseFlyout(); Later.Run(a); }
        List<Item> items = [new(x.Name) { Enabled = false }];
        if (x.Opens)
        {
            items.Add(new("Open", () => Later_(() => OpenExtension(x))));
            items.Add(new("Open in a tab", () => Later_(() => NewTab(x.Page(x.About!.Popup)))));
        }
        if (x is { On: true, About.SidePanel.Length: > 0 }) items.Add(new("Open its side panel in a tab", () => Later_(() => NewTab(x.Page(x.About.SidePanel)))));
        if (x is { On: true, About.Options.Length: > 0 }) items.Add(new("Options", () => Later_(() => NewTab(x.Page(x.About.Options)))));
        items.Add(Item.Separator);
        if (x.On) items.Add(new("Button in the toolbar", () => all.Pin(x.Id, !x.Pinned)) { Checked = x.Pinned });
        items.Add(new(x.On ? "Switch off" : "Switch on", () => all.Switch(x.Id, x.Name, !x.On, () => all.Look())));
        items.Add(new("Remove…", () => Later_(() => Dialog.Ask(this, "Remove this extension?", $"“{x.Name}” and what it has saved will be deleted.", "", [("Cancel", null), ("Remove", () => all.Remove(x.Id))]))));
        return items;
    }
}
