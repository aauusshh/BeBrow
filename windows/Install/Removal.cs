using System.Diagnostics;
using Bebrow.Kit;

namespace Bebrow.Install;

/// <summary>One thing that will go: what it is, where it lies and how big it is.</summary>
public sealed record Thing(string What, string Where, long Size);

/// <summary>Things that belong together, as they are shown to the person.</summary>
public sealed class Group(string title, string note)
{
    public string Title => title;
    public string Note { get; set; } = note;
    public List<Thing> Things { get; } = [];
    public long Size => Things.Sum(t => t.Size);
    public int Files;
    internal Survey? Survey;
}

/// <summary>Takes BeBrow off a computer: first it looks and lists, then, once told to, it deletes exactly that.</summary>
public sealed class Removal
{
    readonly Places _at;
    readonly string _self = Environment.ProcessPath ?? "";

    /// <summary>Folders with the program in them. Usually one.</summary>
    public List<string> ProgramFolders { get; }
    public bool KeepData { get; set; }
    /// <summary>The unpacked folder of version 0.1, once the person has confirmed it.</summary>
    public string? OldProgram { get; private set; }
    public List<Group> Groups { get; } = [];
    /// <summary>What lies in BeBrow's folders but is not BeBrow's. It stays.</summary>
    public List<string> Others { get; } = [];
    public long Size => Groups.Sum(g => g.Size);
    public int Count => Groups.Sum(g => g.Things.Count);
    public Eraser Eraser { get; private set; } = new();
    /// <summary>Things worth knowing afterwards.</summary>
    public List<string> Notes { get; } = [];
    public bool StillPinned { get; private set; }
    public bool WasDefault { get; private set; }

    public Removal(Places at, bool keepData)
    {
        (_at, KeepData) = (at, keepData);
        var own = Path.GetDirectoryName(_self) ?? "";
        ProgramFolders = [.. ((string[])[own, Entries.InstalledIn, at.Program]).Where(f => f.Length > 0 && (File.Exists(Path.Combine(f, Footprint.Exe)) || File.Exists(Path.Combine(f, Footprint.Remover))))
            .Select(f => Path.TrimEndingDirectorySeparator(Path.GetFullPath(f))).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    IReadOnlyList<string> Programs => [.. ProgramFolders.SelectMany(f => (string[])[Path.Combine(f, Footprint.Exe), Path.Combine(f, Footprint.Remover)])];
    bool Self(string path) => path.Equals(_self, StringComparison.OrdinalIgnoreCase);

    /// <summary>Folders that people chose for downloads. Nothing in them is touched, wherever they are.</summary>
    string[] DownloadFolders()
    {
        var got = new List<string> { Shell.DownloadsFolder };
        foreach (var f in (string[])[_at.Data, _at.OldData, .. Directory.Exists(_at.Profiles) && !Links.IsLink(_at.Profiles) ? Directory.GetDirectories(_at.Profiles) : []])
            if (Files.ReadJson(Path.Combine(f, "settings.json")) is JsonMap m && m.Text("download_dir") is { Length: > 0 } d && Path.IsPathFullyQualified(d)) got.Add(d);
        return [.. got];
    }

    // -- looking ------------------------------------------------------------------------------------------------------------

    public void Look()
    {
        Groups.Clear();
        Others.Clear();
        var downloads = DownloadFolders();
        foreach (var f in ProgramFolders) Folder("The program", "", f, Footprint.ProgramFiles, downloads);

        var links = new Group("Shortcuts", "");
        foreach (var l in Shortcuts()) links.Things.Add(new("Shortcut", l, 0));
        if (links.Things.Count > 0) Groups.Add(links);

        var entries = new Group("Entries in the Windows registry", "So that Windows no longer lists BeBrow as a program or as a browser.");
        foreach (var (key, value) in Entries.Found(Programs)) entries.Things.Add(new("Registry entry", @"HKEY_CURRENT_USER\" + key + (value is null ? "" : $" → {value}"), 0));
        if (entries.Things.Count > 0) Groups.Add(entries);

        if (!KeepData)
        {
            const string note = "History, bookmarks, cookies, saved passwords, settings, open tabs, filter lists, cache and extensions.";
            // Someone may have moved the whole folder and left a link. Then only the link is BeBrow's place.
            if (Links.IsLink(_at.OldData)) Folder("Your browsing data", note, _at.OldData, [], downloads);
            else
            {
                Folder("Your browsing data", note, _at.Data, Footprint.Data, downloads);
                Folder("Your other profiles", "The same for each profile you made.", _at.Profiles, [.. Footprint.Data.Select(n => @"*\" + n)], downloads);
                Folder("Data of version 0.1", "", _at.OldData, Footprint.OldData, [.. downloads, _at.Data, _at.Profiles]);
            }
            Folder("More data of version 0.1", "", _at.OldRoaming, Footprint.OldRoaming, downloads);
        }
        Temporary();
        if (!KeepData && OldProgram is { } old) Folder("The program folder of version 0.1", "With the Python environment that BeBrow made in it.", old, Footprint.OldProgram, downloads);
    }

    void Folder(string title, string note, string root, string[] names, string[] skip)
    {
        if (!Directory.Exists(root)) return;
        var s = new Survey(root, names, skip);
        var g = new Group(title, note) { Survey = s, Files = s.Files };
        if (s.LinksTo is { } to)
        {
            g.Things.Add(new("Link", root, 0));
            g.Note = $"This folder is only a link to {to}. The link goes. What lies there stays.";
        }
        foreach (var (path, size, folder) in s.Mine) g.Things.Add(new(folder ? "Folder" : "File", path, size));
        // The data of 0.2 lies inside the folder of 0.1 and has its own place in the list.
        Others.AddRange(s.Others.Where(o => !o.Equals(_at.Data, StringComparison.OrdinalIgnoreCase) && !o.Equals(_at.Profiles, StringComparison.OrdinalIgnoreCase)));
        if (g.Things.Count > 0 || s.Folders.Count > 0 && s.Others.Count == 0) Groups.Add(g);
    }

    void Temporary()
    {
        var g = new Group("Temporary files", "");
        foreach (var name in Footprint.Temporary)
        {
            var path = Path.Combine(_at.Temp, name.TrimEnd('\\'));
            if (!Links.Exists(path)) continue;
            var (size, files) = Directory.Exists(path) ? Survey.Measure(path) : (new FileInfo(path).Length, 1);
            g.Things.Add(new(Directory.Exists(path) ? "Folder" : "File", path, size));
            g.Files += files;
        }
        if (g.Things.Count > 0) Groups.Add(g);
    }

    /// <summary>The shortcuts the installer made, and copies of them that lead to the program.</summary>
    IEnumerable<string> Shortcuts()
    {
        var all = new List<string>();
        foreach (var l in (string[])[_at.StartLink, _at.RemoveLink, _at.DesktopLink])
            if (File.Exists(l) && Links.Leads(l) is var to && (to.Length == 0 || Programs.Contains(to, StringComparer.OrdinalIgnoreCase) || ((string[])[Footprint.Exe, Footprint.Remover]).Contains(Path.GetFileName(to), StringComparer.OrdinalIgnoreCase))) all.Add(l);
        foreach (var f in (string[])[_at.StartMenu, _at.Desktop, _at.PinnedLinks]) all.AddRange(Links.To(f, Programs));
        return all.Distinct(StringComparer.OrdinalIgnoreCase);
    }

    // -- the folder of 0.1 ------------------------------------------------------------------------------------------------------

    public static bool IsOldProgram(string folder) => Footprint.OldProgramSigns.All(s => File.Exists(Path.Combine(folder, s)));

    /// <summary>Is this folder a git repository, or inside of one? Those are never touched.</summary>
    public static bool InRepository(string folder)
    {
        for (var p = Path.GetFullPath(folder); p is not null; p = Path.GetDirectoryName(p))
            if (Directory.Exists(Path.Combine(p, ".git")) || File.Exists(Path.Combine(p, ".git"))) return true;
        return false;
    }

    /// <summary>The person confirmed this folder. The answer is empty, or why it cannot be taken.</summary>
    public string Confirm(string folder)
    {
        folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        // People often pick the folder around it, or one inside.
        foreach (var f in (string?[])[folder, Path.Combine(folder, "Bebrow"), Path.GetDirectoryName(folder)])
        {
            if (f is null || !IsOldProgram(f)) continue;
            if (InRepository(f)) return "This folder belongs to a git repository, and those are never touched. Delete it yourself if you do not need it any more.";
            if (!Guard.May(f, f, out var why)) return $"BeBrow does not touch this folder: {why}.";
            OldProgram = f;
            return "";
        }
        return "This is not the folder of BeBrow 0.1. It holds “Start Bebrow.bat” and “run.py”.";
    }

    public void Forget() => OldProgram = null;

    /// <summary>Looks for the unpacked folder of 0.1 where people usually leave it. A guess, so it has to be confirmed.</summary>
    public static List<string> FindOldPrograms(IEnumerable<string>? places = null)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        places ??= [Shell.DownloadsFolder, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), home];
        var found = new List<string>();
        var clock = Stopwatch.StartNew();
        foreach (var p in places.Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)) In(p, 0);
        return found;

        void In(string folder, int depth)
        {
            if (depth > 3 || clock.ElapsedMilliseconds > 3000) return;
            try
            {
                foreach (var d in Directory.EnumerateDirectories(folder))
                {
                    var name = Path.GetFileName(d);
                    if (name.StartsWith('.') || name.Equals("AppData", StringComparison.OrdinalIgnoreCase) || name.Equals("node_modules", StringComparison.OrdinalIgnoreCase) || Links.IsLink(d)) continue;
                    if (IsOldProgram(d)) { if (!InRepository(d) && !found.Contains(d, StringComparer.OrdinalIgnoreCase)) found.Add(d); }
                    else In(d, depth + 1);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    // -- closing BeBrow -----------------------------------------------------------------------------------------------------------

    public List<int> StillRunning() => Running.Find(Programs.Where(p => !Self(p)).ToList(), KeepData ? null : Path.Combine(_at.Data, "engine"), OldProgram);

    // -- deleting -------------------------------------------------------------------------------------------------------------------

    /// <summary>Deletes what was listed. Runs beside the window; <paramref name="now"/> hears what is being deleted.</summary>
    public void Run(Action<string>? now = null)
    {
        Eraser = new() { Now = now };
        Notes.Clear();
        WasDefault = Entries.IsDefault;
        var programs = Programs;

        // Off the taskbar first, while the shortcut that Windows knows it by is still there.
        var pinned = Links.To(_at.PinnedLinks, programs).ToList();
        foreach (var l in pinned.Prepend(_at.StartLink).Where(File.Exists)) Links.Unpin(l);
        StillPinned = pinned.Count > 0 && Links.To(_at.PinnedLinks, programs).Any();
        Links.ForgetRecent(Footprint.AppId);
        foreach (var l in Shortcuts().ToList()) Eraser.File_(l, Path.GetDirectoryName(l)!);

        foreach (var g in Groups.Where(g => g.Survey is not null))
        {
            var s = g.Survey!;
            s.Mine.RemoveAll(m => Self(m.Path)); // this program goes last
            Eraser.Remove(s);
        }
        foreach (var name in Footprint.Temporary)
        {
            var path = Path.Combine(_at.Temp, name.TrimEnd('\\'));
            if (!Links.Exists(path)) continue;
            if (Directory.Exists(path) && !Links.IsLink(path)) Eraser.Remove(new Survey(path, ["*", @"*\"])); else Eraser.File_(path, _at.Temp);
        }
        if (!KeepData && Directory.Exists(_at.OldData) && !Links.IsLink(_at.OldData) && Guard.May(_at.OldData, _at.OldData, out _)) Eraser.Empty(_at.OldData);

        // Last, so that BeBrow stays in Windows' list of programs until the files are gone.
        foreach (var (key, value) in Entries.Found(programs))
            if (Entries.Remove(key, value, programs) is { Length: > 0 } why) Eraser.Left.Add((@"HKEY_CURRENT_USER\" + key + (value is null ? "" : $" → {value}"), why));
            else Eraser.Gone.Add(@"HKEY_CURRENT_USER\" + key + (value is null ? "" : $" → {value}"));
        Entries.Changed();
        if (KeepData && Directory.Exists(_at.Data)) Notes.Add($"Your browsing data is still in {_at.Data}. Install BeBrow again and it is back.");
        if (WasDefault) Notes.Add("BeBrow was your default browser. Windows asks for another one when you open the next link.");
    }

    /// <summary>This program cannot delete its own file while it runs. Windows' own command line does that a moment later,
    /// and takes the program folder too if nothing else is in it.</summary>
    public void RemoveSelfAfterwards()
    {
        var folder = Path.GetDirectoryName(_self) ?? "";
        if (Path.GetFileName(_self) != Footprint.Remover || !Guard.May(_self, folder, out _)) return;
        // Windows' search writes its note about BeBrow's menu a little late, so that is looked at once more.
        // The paths go in as variables and are only ever used in quotes, so no character in them can mean anything else.
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"))
        {
            Arguments = "/d /v:on /c \"for /l %i in (1,1,40) do @if exist \"!BEBROW_SELF!\" (del /f /q \"!BEBROW_SELF!\" >nul 2>nul & if exist \"!BEBROW_SELF!\" ping -n 2 127.0.0.1 >nul) else (rmdir \"!BEBROW_FOLDER!\" >nul 2>nul & ping -n 3 127.0.0.1 >nul & reg delete \"HKCU\\Software\\Microsoft\\Windows\\CurrentVersion\\Search\\JumplistData\" /v " + Footprint.AppId + " /f >nul 2>nul & exit)\"",
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory,
        };
        start.Environment["BEBROW_SELF"] = _self;
        start.Environment["BEBROW_FOLDER"] = folder;
        Process.Start(start);
    }

    public string Report()
    {
        var t = new System.Text.StringBuilder();
        t.AppendLine($"BeBrow was removed on {DateTime.Now:d MMMM yyyy, HH:mm}.").AppendLine();
        t.AppendLine($"Deleted: {Eraser.Files} files, {Size_(Eraser.Bytes)}, and {Eraser.Gone.Count(g => g.StartsWith("HKEY", StringComparison.Ordinal))} registry entries.");
        foreach (var g in Eraser.Gone) t.AppendLine("  " + g);
        if (Eraser.Left.Count > 0) { t.AppendLine().AppendLine("Not deleted:"); foreach (var (p, w) in Eraser.Left) t.AppendLine($"  {p}: {w}"); }
        if (Others.Count > 0) { t.AppendLine().AppendLine("Left alone, because it is not BeBrow's:"); foreach (var o in Others) t.AppendLine("  " + o); }
        if (StillPinned) t.AppendLine().AppendLine("Still on the taskbar: right-click the icon and choose “Unpin from taskbar”.");
        foreach (var n in Notes) t.AppendLine().AppendLine(n);
        return t.ToString();
    }

    public static string Size_(long bytes) => Address.Bytes(bytes);
}
