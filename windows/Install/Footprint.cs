namespace Bebrow.Install;

/// <summary>
/// Everything BeBrow ever puts on a computer, in one place. The installer writes only what is named here, and the
/// remover deletes only what is named here. What is not named is somebody else's and stays.
/// </summary>
public static class Footprint
{
    public const string AppId = "Bebrow.Bebrow";
    public const string Exe = "Bebrow.exe", Remover = "Remove BeBrow completely.exe", Setup = "BeBrowSetup.exe";
    public const string Publisher = "Aayush Dhakal";
    /// <summary>The window by which “Bebrow.exe --mcp”, started by an AI app, is known.</summary>
    public const string Passing = "BebrowListener-Bridge";

    /// <summary>The program folder. A name with a * stands for any version of that file.</summary>
    public static readonly string[] ProgramFiles =
    [
        Exe, Remover, "update.json", "LICENSE.txt", "Third-party licences.txt",
        @"lists\easylist.list", @"lists\easylist.json", @"lists\easyprivacy.list", @"lists\easyprivacy.json",
        // What an interrupted update may leave behind.
        "*.bebrow-new", "*.bebrow-old", @"lists\*.bebrow-new", @"lists\*.bebrow-old",
    ];

    /// <summary>The data folder of 0.2, %LOCALAPPDATA%\Bebrow\Data. A name that ends in \ is a folder that only BeBrow or
    /// its engine writes to, so everything inside goes.</summary>
    public static readonly string[] Data =
    [
        "settings.json", "settings.damaged", "library.db", "library.db-wal", "library.db-shm", "library.db-journal", "library.damaged*", "import.db*", "error.txt",
        @"session\session.json", @"session\backup-*.json", @"session\running",
        @"filters\*-??????????????.list", @"filters\own-????????????????.list", @"filters\easylist.json", @"filters\easyprivacy.json", @"filters\cookies.json",
        @"update\BeBrowSetup.exe", @"update\state.json", @"update\*.tmp", @"extensions\add.txt", @"extensions\places.json", @"extensions\off.json", @"extensions\pins.json", @"extensions\sources.json", @"extensions\*.tmp", @"extensions\*\", @"engine\EBWebView\",
        "connect.json", "connect-tools.json", "BeBrow.mcpb",
        "*.tmp", @"session\*.tmp", @"filters\*.tmp",
    ];

    /// <summary>What version 0.1 kept directly in %LOCALAPPDATA%\Bebrow.</summary>
    public static readonly string[] OldData =
    [
        "settings.json", "settings.damaged", "library.db", "library.db-wal", "library.db-shm", "library.db-journal", "library.damaged*",
        @"session\session.json", @"session\backup-*.json", @"session\running",
        @"filters\engine.bin", @"filters\hosts.bin", @"filters\updates.json", @"filters\*.txt", @"filters\*.txt.gz", @"filters\*.json", @"filters\*.compiled", @"filters\*.cache",
        @"profile\", @"cache\", "*.tmp", @"session\*.tmp", @"filters\*.tmp",
    ];

    /// <summary>What the engine of 0.1 kept in %APPDATA%\Bebrow.</summary>
    public static readonly string[] OldRoaming = [@"QtWebEngine\"];

    /// <summary>In the folder for temporary files.</summary>
    public static readonly string[] Temporary = ["bebrow-error.txt", @"BebrowSetup\"];

    /// <summary>The unpacked folder of 0.1 that people started with “Start Bebrow.bat”. Its own Python environment was made there.</summary>
    public static readonly string[] OldProgram =
    [
        ".gitignore", "CHANGELOG.md", "DECISIONS.md", "LICENSE", "PROBLEMS.md", "README.md", "SECURITY.md", "Start Bebrow.bat", "THIRD_PARTY_LICENSES.md", "pyproject.toml", "requirements.txt", "run.py",
        @".github\ISSUE_TEMPLATE\*.yml", @".github\workflows\build.yml", @".github\workflows\test.yml", @"bench\chrome_limit_extension\background.js", @"bench\chrome_limit_extension\manifest.json",
        @"bench\RESULTS.md", @"bench\*.py", @"bench\results.json", @"docs\*.png", @"licenses\*.txt", @"tests\*.py", @"packaging\bebrow.*", @"packaging\*.py", @"packaging\linux\*",
        @"bebrow\*.py", @"bebrow\data\README.md", @"bebrow\data\easylist.txt.gz", @"bebrow\data\easyprivacy.txt.gz", @"bebrow\scripts\*.js", @"bebrow\ui\*.py",
        @".venv\", @"bebrow\__pycache__\", @"bebrow\ui\__pycache__\", @"__pycache__\", @"tests\__pycache__\", @"bench\__pycache__\", @".pytest_cache\",
    ];

    /// <summary>Files that must be there before a folder is taken for the old program folder.</summary>
    public static readonly string[] OldProgramSigns = ["Start Bebrow.bat", "run.py", @"bebrow\app.py", @"bebrow\__init__.py"];

    // -- registry, all of it under HKEY_CURRENT_USER --------------------------------------------------------------------

    public const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Bebrow";
    public const string ClientKey = @"Software\Clients\StartMenuInternet\Bebrow";
    public const string HtmlKey = @"Software\Classes\BebrowHTML", UrlKey = @"Software\Classes\BebrowURL";
    public const string PathKey = @"Software\Microsoft\Windows\CurrentVersion\App Paths\Bebrow.exe";
    public const string RegisteredKey = @"Software\RegisteredApplications";

    /// <summary>Keys that belong to BeBrow alone. The first five are written by the installer, the others by Windows about BeBrow.</summary>
    public static readonly string[] Keys =
    [
        UninstallKey, ClientKey, HtmlKey, UrlKey, PathKey,
        @"Software\Classes\Applications\Bebrow.exe", @"Software\Classes\AppUserModelId\" + AppId,
        @"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings\" + AppId, Tiles + AppId,
    ];

    /// <summary>The Start menu of Windows 11 keeps a key for each program it lists, by its id or by where its file is.</summary>
    public const string Tiles = @"Software\Microsoft\Windows\CurrentVersion\Start\TileProperties\W~";

    /// <summary>All keys that belong to BeBrow alone, given where its programs are.</summary>
    public static IEnumerable<string> KeysOf(IReadOnlyList<string> programs) => Keys.Concat(programs.Select(p => Tiles + p));

    /// <summary>Single values in keys that belong to Windows: the key, and which value names are about BeBrow.</summary>
    public static IEnumerable<(string Key, Func<string, bool> Mine)> Values(IReadOnlyList<string> programs)
    {
        // Windows notes the name and maker of every program that ran, the installer too, wherever that was.
        bool Installer(string name) => name.Contains(@"\" + Setup + ".", StringComparison.OrdinalIgnoreCase) || name.EndsWith(@"\" + Setup, StringComparison.OrdinalIgnoreCase);
        bool Program(string name) => Installer(name) || programs.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase) && (name.Length == p.Length || name[p.Length] == '.'));
        bool Id(string name) => name == AppId || Program(name);
        yield return (RegisteredKey, n => n == "Bebrow");
        yield return (@"Software\Microsoft\Windows\CurrentVersion\ApplicationAssociationToasts", n => n.StartsWith("BebrowHTML_", StringComparison.Ordinal) || n.StartsWith("BebrowURL_", StringComparison.Ordinal));
        yield return (@"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache", Program);
        yield return (@"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Compatibility Assistant\Store", Program);
        yield return (@"Software\Microsoft\Windows\CurrentVersion\Search\JumplistData", Id);
        foreach (var k in (string[])["AppBadgeUpdated", "AppLaunch", "AppSwitched", "ShowJumpView", "TrayButtonClicked"])
            yield return (@"Software\Microsoft\Windows\CurrentVersion\Explorer\FeatureUsage\" + k, Id);
        foreach (var e in Extensions)
        {
            yield return ($@"Software\Classes\{e}\OpenWithProgids", n => n == "BebrowHTML");
            yield return ($@"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts\{e}\OpenWithProgids", n => n == "BebrowHTML");
        }
    }

    public static readonly string[] Extensions = [".htm", ".html", ".mht", ".mhtml", ".pdf", ".shtml", ".svg", ".webp", ".xht", ".xhtml"];
}

/// <summary>The folders of this Windows account. Tests give others.</summary>
public sealed record Places(string Local, string Roaming, string Desktop, string Temp)
{
    public static Places Here { get; } = new(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Path.GetTempPath().TrimEnd('\\'));

    public string Program => Path.Combine(Local, "Programs", "Bebrow");
    public string OldData => Path.Combine(Local, "Bebrow");
    public string Data => Path.Combine(OldData, "Data");
    /// <summary>Each profile has a folder in here, with the same things in it as the one above.</summary>
    public string Profiles => Path.Combine(OldData, "Profiles");
    public string OldRoaming => Path.Combine(Roaming, "Bebrow");
    public string StartMenu => Path.Combine(Roaming, @"Microsoft\Windows\Start Menu\Programs");
    public string StartLink => Path.Combine(StartMenu, "BeBrow.lnk");
    public string RemoveLink => Path.Combine(StartMenu, "Remove BeBrow completely.lnk");
    public string DesktopLink => Path.Combine(Desktop, "BeBrow.lnk");
    public string PinnedLinks => Path.Combine(Roaming, @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
}
