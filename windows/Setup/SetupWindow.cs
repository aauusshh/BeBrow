using Bebrow.Install;
using Bebrow.Kit;

namespace Bebrow.Setup;

/// <summary>The installer's one window.</summary>
sealed class SetupWindow : Dialog
{
    protected override string ClassName => "BebrowSetup";
    readonly Places _at;
    string _folder;
    bool _desktop = true, _start = true, _open = true, _working;
    public Action? Ended;

    public SetupWindow(string folder, Places at) : base(null, "Bebrow Setup", Palette.OfSystem(Win.SystemIsDark))
    {
        (_folder, _at) = (folder, at);
        WidthAt100 = 480;
        Minimizes = true;
        Dismissed = Leave;
        Closed = () => Ended?.Invoke();
        Ask();
    }

    void Leave() { if (!_working) Close(); }

    void Ready()
    {
        if (Hwnd == 0) return;
        Fit(true);
        FocusFirst();
        Redraw();
    }

    // -- 1: the choices --------------------------------------------------------------------------------------------------

    void Ask()
    {
        ClearContents();
        var had = Entries.InstalledVersion;
        var update = had.Length > 0 && File.Exists(Path.Combine(_folder, Footprint.Exe));
        var older = update && Version.TryParse(had, out var was) && Version.TryParse(Program.Version, out var now) && now < was;
        var (title, act) = !update ? ($"Install Bebrow {Program.Version}", "Install") : had == Program.Version ? ($"Install Bebrow {had} again", "Install")
            : older ? ($"Replace Bebrow {had} with the older {Program.Version}", "Replace") : ($"Update Bebrow {had} to {Program.Version}", "Update");
        Put(new Logo(), 0);
        Text(title, Font.LargeStrong, 14);
        Text("For your Windows account only. No administrator rights are needed.", soft: true, above: 4);
        Put(new CheckBox("Shortcut on the desktop", _desktop, on => _desktop = on), 18);
        Put(new CheckBox("Shortcut in Start", _start, on => _start = on), 8);
        Put(new CheckBox("Open Bebrow when finished", _open, on => _open = on), 8);

        Text("Folder", soft: true, above: 18);
        var path = Text(_folder, above: 2);
        path.Tip = _folder;
        Put(new TextButton("Change…", () =>
        {
            if (Shell.AskFolder(Hwnd, "Where should Bebrow go?", Path.GetDirectoryName(_folder)) is not { } f) return;
            f = Installer.Own(f);
            if (Installer.Check(f) is { Length: > 0 } no) { Tell(this, "Bebrow Setup", no); return; }
            _folder = f;
            Ask();
        }) { Plain = true }, 2);
        if (Installer.Runtime.Length == 0) Text("Bebrow shows pages with the WebView2 Runtime. This computer does not have it yet, so it is fetched from Microsoft and installed too.", above: 12);
        if (!update && File.Exists(Path.Combine(_at.OldData, "settings.json")) && !Directory.Exists(_at.Data))
            Text("Your bookmarks, history, settings and tabs of version 0.1 come along. The old files stay where they are.", above: 12);
        Button("Cancel", Leave);
        Button(act, Begin, true);
        Ready();
    }

    // -- 2: Bebrow must not be open ------------------------------------------------------------------------------------------

    List<int> Open() => Running.Find([Path.Combine(_folder, Footprint.Exe)], null, null);

    void Begin()
    {
        if (Open().Count == 0) { Work(); return; }
        ClearContents();
        Text("Bebrow is open", Font.LargeStrong, 0);
        Text("It closes for the update. Your tabs come back afterwards, but text you typed on a page and did not send is lost.");
        Button("Cancel", Leave);
        Button("Close Bebrow and go on", () =>
        {
            Running.AskToClose(Open());
            var tries = 0;
            void Look()
            {
                if (Hwnd == 0) return;
                if (Open().Count == 0) { Work(); return; }
                if (++tries < 40) { Later.After(250, Look); return; }
                Tell(this, "Bebrow Setup", "Bebrow does not close", "Close it yourself, then try again.");
                Ask();
            }
            Look();
        }, true);
        Ready();
    }

    // -- 3: at work ---------------------------------------------------------------------------------------------------------------

    sealed class Bar : Element
    {
        public double Part;
        public override void Paint(Canvas c, Palette p)
        {
            c.Round(Box, 1, p.Line);
            c.Round(Rect.At(Box.Left, Box.Top, Math.Max(Box.Height, (int)(Box.Width * Math.Clamp(Part, 0, 1))), Box.Height), 1, p.Accent);
        }
    }

    void Work()
    {
        _working = true;
        ClearContents();
        Text("Installing Bebrow…", Font.LargeStrong, 0);
        var bar = Put(new Bar { Name = "Progress" }, 16, _ => Math.Max(3, S(3)));
        var now = Text("Copying files…", soft: true, above: 10);
        Ready();
        var wishes = new Wishes(_folder, _desktop, _start);
        Task.Run(() =>
        {
            Win.OleInitialize(0);
            string wrong = "", missing = "";
            var i = new Installer(Program.Payload, Program.Version, _at) { Now = (text, part) => Later.Run(() => { if (Hwnd == 0) return; (now.Name, bar.Part) = (text, part); Redraw(); }) };
            try { i.Install(wishes); }
            catch (Exception e) { wrong = e.Message; } // whatever it is, the person has to hear of it
            if (wrong.Length == 0)
                try { i.AddRuntime(); }
                catch (Exception e) { missing = e.Message; }
            Later.Run(() => { _working = false; Finish(wrong, missing); });
        });
    }

    // -- 4: the end ------------------------------------------------------------------------------------------------------------------

    void Finish(string wrong, string missing)
    {
        if (wrong.Length == 0 && missing.Length == 0 && _open) { Program.Open(_folder); Close(); return; }
        ClearContents();
        if (wrong.Length > 0)
        {
            Text("Bebrow was not installed", Font.LargeStrong, 0);
            Text(wrong);
            Text("Nothing was changed.", soft: true);
            Button("Close", Leave);
            Button("Try again", Ask, true);
        }
        else if (missing.Length > 0)
        {
            Text("Bebrow is installed, but one part is missing", Font.LargeStrong, 0);
            Text(missing);
            Button("Close", Leave);
            Button("Try again", Work, true);
        }
        else
        {
            Text("Bebrow is installed", Font.LargeStrong, 0);
            Text(_start ? "You find it in Start. To remove it, use Windows' list of apps or “Remove Bebrow completely” in Start." : "To remove it, use Windows' list of apps.");
            Button("Open Bebrow", () => { Program.Open(_folder); Close(); });
            Button("Close", Leave, true);
        }
        Ready();
    }
}
