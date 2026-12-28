using System.Runtime.InteropServices;

namespace Bebrow.Install;

/// <summary>A path that must not be deleted, and why.</summary>
public sealed class Refused(string why) : Exception(why);

/// <summary>Decides whether a path may be deleted at all. Every path passes through here, whatever list it came from.</summary>
public static class Guard
{
    static readonly Environment.SpecialFolder[] Theirs =
    [
        Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.Desktop, Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures,
        Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.Favorites, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.ApplicationData,
        Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.StartMenu, Environment.SpecialFolder.Programs, Environment.SpecialFolder.Startup, Environment.SpecialFolder.SendTo, Environment.SpecialFolder.Recent,
        Environment.SpecialFolder.Windows, Environment.SpecialFolder.System, Environment.SpecialFolder.SystemX86, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
        Environment.SpecialFolder.CommonProgramFiles, Environment.SpecialFolder.CommonProgramFilesX86, Environment.SpecialFolder.CommonDesktopDirectory, Environment.SpecialFolder.CommonDocuments,
        Environment.SpecialFolder.CommonStartMenu, Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.Fonts, Environment.SpecialFolder.InternetCache, Environment.SpecialFolder.Cookies, Environment.SpecialFolder.History,
    ];

    /// <summary>Folders of the person and of Windows, which are never deleted and hold nothing Bebrow may delete as a whole.</summary>
    static readonly string[] Protected = [.. Collect()];
    static readonly string[] Windows = [.. ((Environment.SpecialFolder[])[Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonApplicationData]).Select(Environment.GetFolderPath).Where(p => p.Length > 0).Select(Clean)];

    static IEnumerable<string> Collect()
    {
        foreach (var f in Theirs) if (Environment.GetFolderPath(f) is { Length: > 0 } p) yield return Clean(p);
        yield return Clean(Path.GetTempPath());
        if (Kit.Shell.DownloadsFolder is { Length: > 0 } d) yield return Clean(d);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (var n in (string[])["Downloads", "OneDrive", "source", "AppData", @"AppData\LocalLow", @"AppData\Local\Programs", @"AppData\Local\Packages", @"AppData\Local\Microsoft"]) yield return Clean(Path.Combine(home, n));
    }

    static string Clean(string p) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(p));

    /// <summary>The path in its plain form. Throws when it must not be touched.</summary>
    /// <param name="within">The folder of Bebrow's that it has to lie in, or be.</param>
    public static string Check(string path, string within)
    {
        if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(within)) throw new Refused("the path is empty");
        if (!Path.IsPathFullyQualified(path) || !Path.IsPathFullyQualified(within)) throw new Refused("the path is not complete");
        if (path.StartsWith(@"\\", StringComparison.Ordinal)) throw new Refused("the path is on another computer or a device");
        // Windows drops dots and spaces at the end of a name, so such a path would mean another file than it says.
        if (path.Split('\\').Any(p => p.Length > 0 && (p[^1] is '.' or ' ') && p is not (".." or "."))) throw new Refused("the path has a name that ends in a dot or a space");
        var full = Clean(path);
        var root = Clean(within);
        if (full.Length <= 3 || Path.GetPathRoot(full) == full) throw new Refused("the path is a whole drive");
        if (Protected.Contains(full, StringComparer.OrdinalIgnoreCase)) throw new Refused("the path is one of your own or Windows' folders");
        if (Protected.Any(p => p.StartsWith(full + '\\', StringComparison.OrdinalIgnoreCase))) throw new Refused("the path has one of your own or Windows' folders inside");
        if (Windows.Any(p => full.StartsWith(p + '\\', StringComparison.OrdinalIgnoreCase))) throw new Refused("the path is inside a Windows folder");
        if (!full.Equals(root, StringComparison.OrdinalIgnoreCase) && !full.StartsWith(root + '\\', StringComparison.OrdinalIgnoreCase)) throw new Refused("the path is outside of Bebrow's folder");
        return full;
    }

    public static bool May(string path, string within, out string why)
    {
        try { Check(path, within); why = ""; return true; }
        catch (Refused e) { why = e.Message; return false; }
        catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException) { why = "the path cannot be read"; return false; }
    }
}

/// <summary>A folder of Bebrow's, seen through its list of names: what goes and what stays.</summary>
public sealed class Survey
{
    public string Root { get; }
    /// <summary>Files and whole folders to delete, with their sizes.</summary>
    public List<(string Path, long Size, bool Folder)> Mine { get; } = [];
    /// <summary>Folders on the way, deleted only once they are empty.</summary>
    public List<string> Folders { get; } = [];
    /// <summary>What is not Bebrow's.</summary>
    public List<string> Others { get; } = [];
    public long Size => Mine.Sum(m => m.Size);
    public int Files { get; private set; }
    /// <summary>The folder itself is a link to another place. Only the link goes.</summary>
    public string? LinksTo { get; }

    /// <param name="skip">Paths that stay whatever their name is, such as the folder for downloads.</param>
    public Survey(string root, string[] names, params string[] skip)
    {
        Root = root;
        if (!Directory.Exists(root)) return;
        if (Links.IsLink(root)) { LinksTo = Links.Target(root); return; }
        Look(root, [.. names.Select(n => n.Split('\\'))], 0, [.. skip.Where(s => s.Length > 0).Select(s => Path.TrimEndingDirectorySeparator(Path.GetFullPath(s)))]);
    }

    void Look(string folder, string[][] names, int depth, string[] skip)
    {
        Folders.Add(folder);
        foreach (var path in Directory.EnumerateFileSystemEntries(folder).Order(StringComparer.OrdinalIgnoreCase))
        {
            var name = Path.GetFileName(path);
            var here = names.Where(n => n.Length > depth && Fits(name, n[depth])).ToArray();
            var isFolder = Directory.Exists(path);
            var holdsSkipped = skip.Any(s => s.Equals(path, StringComparison.OrdinalIgnoreCase) || s.StartsWith(path + '\\', StringComparison.OrdinalIgnoreCase));
            if (holdsSkipped) { Others.Add(path); continue; }
            if (Links.IsLink(path))
            {
                // A link that lies where Bebrow's own things lie is removed as a link. What it leads to stays.
                if (here.Length > 0) Mine.Add((path, 0, isFolder)); else Others.Add(path);
                continue;
            }
            if (!isFolder)
            {
                if (!here.Any(n => n.Length == depth + 1)) { Others.Add(path); continue; }
                Mine.Add((path, new FileInfo(path).Length, false));
                Files++;
            }
            else if (here.Any(n => n.Length == depth + 2 && n[depth + 1].Length == 0))
            {
                var (size, files) = Measure(path);
                Mine.Add((path, size, true));
                Files += files;
            }
            else if (here.Length > 0) Look(path, here, depth + 1, skip);
            else Others.Add(path);
        }
    }

    /// <summary>Compares a name with one that may have * and ? in it, without regard to case.</summary>
    public static bool Fits(ReadOnlySpan<char> name, ReadOnlySpan<char> wanted)
    {
        if (wanted.Length == 0) return name.Length == 0;
        if (wanted[0] == '*')
        {
            for (var i = 0; i <= name.Length; i++) if (Fits(name[i..], wanted[1..])) return true;
            return false;
        }
        return name.Length > 0 && (wanted[0] == '?' || char.ToUpperInvariant(wanted[0]) == char.ToUpperInvariant(name[0])) && Fits(name[1..], wanted[1..]);
    }

    /// <summary>Size and number of the files in a folder, without going through links.</summary>
    public static (long Size, int Files) Measure(string folder)
    {
        long size = 0;
        var files = 0;
        try
        {
            foreach (var e in new DirectoryInfo(folder).EnumerateFileSystemInfos())
            {
                if (e.Attributes.HasFlag(FileAttributes.ReparsePoint) && Links.IsLink(e.FullName)) continue;
                if (e is FileInfo f) { size += f.Length; files++; }
                else { var (s, n) = Measure(e.FullName); size += s; files += n; }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return (size, files);
    }
}

/// <summary>Deletes, and remembers what could not be deleted and why.</summary>
public sealed class Eraser
{
    public int Files { get; private set; }
    public long Bytes { get; private set; }
    public List<(string Path, string Why)> Left { get; } = [];
    public List<string> Gone { get; } = [];
    public Action<string>? Now;

    public void Remove(Survey s)
    {
        if (s.LinksTo is not null)
        {
            if (!Guard.May(s.Root, s.Root, out var no)) { Left.Add((s.Root, no)); return; }
            if (Try(s.Root, () => Directory.Delete(s.Root, false))) { Gone.Add(s.Root); Left.Add((s.LinksTo, "Bebrow's folder was a link to this place. The link is gone, the place was not touched")); }
            return;
        }
        foreach (var (path, _, folder) in s.Mine)
        {
            Now?.Invoke(path);
            string full;
            try { full = Guard.Check(path, s.Root); }
            catch (Refused e) { Left.Add((path, e.Message)); continue; }
            if (folder && !Links.IsLink(full)) Tree(full, s.Root); else One(full, folder);
        }
        // From the inside out, and only what is empty.
        foreach (var f in s.Folders.OrderByDescending(f => f.Length))
            if (Guard.May(f, s.Root, out _)) Empty(f);
    }

    /// <summary>Deletes a folder that is Bebrow's own with all that is in it. Links inside go as links.</summary>
    void Tree(string folder, string root)
    {
        string[] all;
        try { all = Directory.GetFileSystemEntries(folder); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Left.Add((folder, Why(folder, e))); return; }
        foreach (var path in all)
        {
            var isFolder = Directory.Exists(path);
            if (isFolder && !Links.IsLink(path)) Tree(path, root);
            else One(path, isFolder);
        }
        Empty(folder, true);
    }

    void One(string path, bool folder)
    {
        long size = 0;
        try { if (!folder && !Links.IsLink(path)) size = new FileInfo(path).Length; } catch (IOException) { }
        if (!Try(path, () =>
        {
            if (folder) { Directory.Delete(path, false); return; }
            var a = File.GetAttributes(path);
            if (a.HasFlag(FileAttributes.ReadOnly)) File.SetAttributes(path, a & ~FileAttributes.ReadOnly);
            File.Delete(path);
        })) return;
        Files++;
        Bytes += size;
        Gone.Add(path);
    }

    /// <summary>Removes a folder if nothing is left in it.</summary>
    public bool Empty(string folder, bool mine = false)
    {
        try
        {
            if (!Directory.Exists(folder)) return true;
            if (Directory.EnumerateFileSystemEntries(folder).Any()) return false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Left.Add((folder, Why(folder, e))); return false; }
        if (!Try(folder, () => Directory.Delete(folder, false))) return false;
        if (!mine) Gone.Add(folder);
        return true;
    }

    /// <summary>One file at a known place, such as a shortcut.</summary>
    public void File_(string path, string within)
    {
        if (!Links.Exists(path)) return;
        Now?.Invoke(path);
        if (!Guard.May(path, within, out var no)) { Left.Add((path, no)); return; }
        One(path, false);
    }

    bool Try(string path, Action delete)
    {
        for (var wait = 50; ; wait *= 2)
        {
            try { delete(); return true; }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return true; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A virus scanner or the search index may look at a file for a moment.
                if (wait <= 400) { Thread.Sleep(wait); continue; }
                Left.Add((path, Why(path, e)));
                return false;
            }
        }
    }

    static string Why(string path, Exception e)
    {
        if (File.Exists(path) && Locks.Of(path) is { Count: > 0 } who) return $"in use by {string.Join(", ", who)}";
        return e switch
        {
            UnauthorizedAccessException => "Windows does not allow it",
            IOException when (e.HResult & 0xFFFF) is 32 or 33 => "in use by another program",
            IOException when (e.HResult & 0xFFFF) == 145 => "something was put into it meanwhile",
            _ => e.Message.TrimEnd('.'),
        };
    }
}

/// <summary>Which programs have a file open, from Windows' Restart Manager.</summary>
public static unsafe partial class Locks
{
    [LibraryImport("rstrtmgr")] private static partial int RmStartSession(uint* session, int flags, char* key);
    [LibraryImport("rstrtmgr")] private static partial int RmEndSession(uint session);
    [LibraryImport("rstrtmgr")] private static partial int RmRegisterResources(uint session, uint files, char** names, uint apps, void* a, uint services, void* s);
    [LibraryImport("rstrtmgr")] private static partial int RmGetList(uint session, uint* needed, uint* n, void* info, uint* reasons);

    const int Size = 668; // RM_PROCESS_INFO

    public static List<(int Pid, string Name)> Processes(string path)
    {
        var got = new List<(int, string)>();
        uint session;
        char* key = stackalloc char[33];
        if (RmStartSession(&session, 0, key) != 0) return got;
        try
        {
            fixed (char* p = path)
            {
                var one = p;
                if (RmRegisterResources(session, 1, &one, 0, null, 0, null) != 0) return got;
            }
            uint needed, n = 10, reasons;
            var data = new byte[Size * n];
            fixed (byte* d = data)
            {
                if (RmGetList(session, &needed, &n, d, &reasons) != 0) return got;
                for (var i = 0; i < n; i++)
                {
                    var at = d + i * Size;
                    got.Add((*(int*)at, new string((char*)(at + 12))));
                }
            }
        }
        finally { RmEndSession(session); }
        return got;
    }

    public static List<string> Of(string path)
    {
        try { return [.. Processes(path).Select(p => p.Name).Where(n => n.Length > 0).Distinct()]; }
        catch (DllNotFoundException) { return []; }
    }
}
