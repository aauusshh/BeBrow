using Microsoft.Win32;

namespace Bebrow.Install;

/// <summary>Bebrow's entries in the registry, all under HKEY_CURRENT_USER.</summary>
public static class Entries
{
    static readonly RegistryKey User = Registry.CurrentUser;

    static void Write(string key, params (string Name, object Value)[] values)
    {
        using var k = User.CreateSubKey(key);
        foreach (var (n, v) in values) k.SetValue(n, v);
    }

    /// <summary>Tells Windows about the program: how to remove it, and that it can open web pages.</summary>
    public static void Add(string program, string version, long bytes)
    {
        var exe = Path.Combine(program, Footprint.Exe);
        var remover = Path.Combine(program, Footprint.Remover);
        Write(Footprint.UninstallKey,
            ("DisplayName", "Bebrow"), ("DisplayVersion", version), ("Publisher", Footprint.Publisher), ("DisplayIcon", $"{exe},0"), ("InstallLocation", program),
            ("UninstallString", $"\"{remover}\" /uninstall"), ("QuietUninstallString", $"\"{remover}\" /uninstall /quiet /keep-data"),
            ("InstallDate", DateTime.Now.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture)), ("EstimatedSize", (int)(bytes >> 10)), ("NoModify", 1), ("NoRepair", 1));
        var open = $"\"{exe}\" --open \"%1\"";
        Write(Footprint.PathKey, ("", exe));
        Write(Footprint.HtmlKey, ("", "Web page"), ("AppUserModelId", Footprint.AppId));
        Write(Footprint.HtmlKey + @"\DefaultIcon", ("", $"{exe},0"));
        Write(Footprint.HtmlKey + @"\shell\open\command", ("", open));
        Write(Footprint.UrlKey, ("", "Web address"), ("URL Protocol", ""), ("AppUserModelId", Footprint.AppId));
        Write(Footprint.UrlKey + @"\DefaultIcon", ("", $"{exe},0"));
        Write(Footprint.UrlKey + @"\shell\open\command", ("", open));
        Write(Footprint.ClientKey, ("", "Bebrow"));
        Write(Footprint.ClientKey + @"\DefaultIcon", ("", $"{exe},0"));
        Write(Footprint.ClientKey + @"\shell\open\command", ("", $"\"{exe}\""));
        var can = Footprint.ClientKey + @"\Capabilities";
        Write(can, ("ApplicationName", "Bebrow"), ("ApplicationIcon", $"{exe},0"), ("ApplicationDescription", "A web browser that shows what each tab costs and puts unused tabs to sleep."));
        Write(can + @"\StartMenu", ("StartMenuInternet", "Bebrow"));
        Write(can + @"\FileAssociations", [.. Footprint.Extensions.Select(e => (e, (object)"BebrowHTML"))]);
        Write(can + @"\URLAssociations", ("http", "BebrowURL"), ("https", "BebrowURL"));
        Write(Footprint.RegisteredKey, ("Bebrow", can));
        Changed();
    }

    /// <summary>Lets Explorer and the settings notice.</summary>
    public static void Changed() => Kit.Win.SHChangeNotify(0x08000000, 0, 0, 0);

    /// <summary>Where Bebrow was installed, or empty.</summary>
    public static string InstalledIn
    {
        get { using var k = User.OpenSubKey(Footprint.UninstallKey); return k?.GetValue("InstallLocation") as string ?? ""; }
    }

    public static string InstalledVersion
    {
        get { using var k = User.OpenSubKey(Footprint.UninstallKey); return k?.GetValue("DisplayVersion") as string ?? ""; }
    }

    /// <summary>Entries that are there now: a key, or a key and the name of one value in it.</summary>
    public static List<(string Key, string? Value)> Found(IReadOnlyList<string> programs)
    {
        var all = new List<(string, string?)>();
        foreach (var key in Footprint.KeysOf(programs)) { using var k = User.OpenSubKey(key); if (k is not null) all.Add((key, null)); }
        foreach (var (key, mine) in Footprint.Values(programs))
        {
            using var k = User.OpenSubKey(key);
            if (k is not null) all.AddRange(k.GetValueNames().Where(mine).Select(n => (key, (string?)n)));
        }
        return all;
    }

    /// <summary>Removes one entry. The answer is empty, or why it did not work.</summary>
    public static string Remove(string key, string? value, IReadOnlyList<string> programs)
    {
        try
        {
            if (value is null)
            {
                if (!Footprint.KeysOf(programs).Contains(key)) return "not an entry of Bebrow's";
                User.DeleteSubKeyTree(key, false);
                // Windows keeps such a key inside one for the folder. That one goes too when nothing else is in it.
                if (programs.Any(p => key == Footprint.Tiles + p))
                {
                    var folder = key[..key.LastIndexOf('\\')];
                    using var f = User.OpenSubKey(folder);
                    if (f is { SubKeyCount: 0, ValueCount: 0 }) User.DeleteSubKey(folder, false);
                }
            }
            else
            {
                using var k = User.OpenSubKey(key, true);
                k?.DeleteValue(value, false);
            }
            return "";
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or System.Security.SecurityException or ArgumentException) { return "Windows does not allow it"; }
    }

    /// <summary>Is Bebrow the browser that links open in? Windows alone can change that.</summary>
    public static bool IsDefault
    {
        get
        {
            foreach (var what in (string[])["http", "https"])
            {
                using var a = User.OpenSubKey($@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\{what}\UserChoiceLatest\ProgId");
                using var b = User.OpenSubKey($@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\{what}\UserChoice");
                if ((a?.GetValue("ProgId") as string ?? b?.GetValue("ProgId") as string) == "BebrowURL") return true;
            }
            return false;
        }
    }
}
