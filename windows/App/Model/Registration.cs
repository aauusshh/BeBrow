using Bebrow.Kit;
using Microsoft.Win32;

namespace Bebrow;

/// <summary>How Windows knows BeBrow: as a program that can open web pages. The installer writes these entries and
/// the remover takes them away; BeBrow itself only reads them.</summary>
static class Registration
{
    public static string Program => Path.Combine(AppContext.BaseDirectory, "Bebrow.exe");

    /// <summary>BeBrow was installed, so Windows can offer it as a browser.</summary>
    public static bool Installed
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications");
            return k?.GetValue("Bebrow") is string;
        }
    }

    public static bool IsDefault
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice");
            using var latest = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoiceLatest\ProgId");
            return (latest?.GetValue("ProgId") as string ?? k?.GetValue("ProgId") as string) == "BebrowURL";
        }
    }

    /// <summary>Only Windows may change the default browser, so open the right page of its settings.</summary>
    public static void OpenDefaultSettings(MainWindow w)
    {
        if (!Installed)
        {
            w.Toast.Say("Install BeBrow with BeBrowSetup.exe first, then Windows can offer it as the default browser", seconds: 8);
            return;
        }
        Win.Open(Win.Is11 ? "ms-settings:defaultapps?registeredAppUser=Bebrow" : "ms-settings:defaultapps");
        w.Toast.Say(Win.Is11 ? "In the Windows settings, press “Set default” beside BeBrow" : "In the Windows settings, choose BeBrow under “Web browser”", seconds: 12);
    }

    /// <summary>For the tests: names and programs in place of the installed ones.</summary>
    public static List<(string Name, string Program)>? Elsewhere { get; set; }

    /// <summary>The other browsers that told Windows about themselves, by name.</summary>
    public static List<(string Name, string Program)> Others()
    {
        if (Elsewhere is { } set) return set;
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (root, path) in ((RegistryKey, string)[])[(Registry.CurrentUser, @"Software\Clients\StartMenuInternet"), (Registry.LocalMachine, @"SOFTWARE\Clients\StartMenuInternet"), (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Clients\StartMenuInternet")])
        {
            using var all = root.OpenSubKey(path);
            foreach (var id in all?.GetSubKeyNames() ?? [])
            {
                using var k = all!.OpenSubKey(id);
                using var c = k?.OpenSubKey(@"shell\open\command");
                if (c?.GetValue(null) is not string command || k!.GetValue(null) is not string { Length: > 0 } name) continue;
                var exe = command.StartsWith('"') ? command[1..].Split('"')[0] : command;
                if (id.StartsWith("BeBrow", StringComparison.OrdinalIgnoreCase) || id.Contains("IEXPLORE", StringComparison.OrdinalIgnoreCase)) continue;
                if (exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && Path.IsPathFullyQualified(exe) && File.Exists(exe)) found.TryAdd(name, exe);
            }
        }
        return [.. found.OrderBy(f => f.Key, StringComparer.CurrentCultureIgnoreCase).Select(f => (f.Key, f.Value))];
    }

    /// <summary>The address goes along as one argument, whatever is in it. Only web pages.</summary>
    public static bool OpenIn(string program, string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) return false;
        var start = new System.Diagnostics.ProcessStartInfo(program) { UseShellExecute = false };
        start.ArgumentList.Add(u.AbsoluteUri);
        try { System.Diagnostics.Process.Start(start)?.Dispose(); return true; }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; }
    }

    public const string RemoverName = "Remove BeBrow completely.exe";
    public static string? Remover => Path.Combine(AppContext.BaseDirectory, RemoverName) is var p && File.Exists(p) ? p : null;

    public static void OpenRemover(MainWindow w)
    {
        if (Remover is { } r) Win.Open(r);
        else w.Toast.Say("The remover is not in this program folder");
    }
}
