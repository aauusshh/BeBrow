using System.Diagnostics;
using System.Reflection;
using Bebrow.Install;
using Bebrow.Kit;

namespace Bebrow.Setup;

/// <summary>BebrowSetup.exe.
///     /quiet            no windows
///     /to=folder        where the program goes
///     /no-desktop       no shortcut on the desktop
///     /no-start         no shortcuts in Start
///     /no-open          do not open Bebrow afterwards
///     /update /wait=n   used by Bebrow itself: replace the files once process n has ended, then open Bebrow again
///     /again=switch     what to open it with: a profile, a data folder, or nothing. Once for each Bebrow that was open</summary>
static class Program
{
    public static string Version { get; } = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.2.0";
    public static Stream Payload => Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip") ?? Stream.Null;

    [STAThread]
    static int Main(string[] args)
    {
        bool Has(string a) => args.Contains(a, StringComparer.OrdinalIgnoreCase);
        string? Value(string a) => args.FirstOrDefault(x => x.StartsWith(a, StringComparison.OrdinalIgnoreCase))?[a.Length..];
        Win.SetDefaultDllDirectories(0x1000); // never a file that lies beside the installer in the download folder
        Win.OleInitialize(0);
        if (Environment.OSVersion.Version.Build < 16299)
        {
            if (!Has("/quiet")) _ = Win.MessageBoxW(0, "Bebrow needs Windows 10, version 1709 or newer. The WebView2 Runtime that shows its pages does not work on older Windows.", "Bebrow Setup", 0x40);
            return 10;
        }
        using var only = new Mutex(true, @"Local\BebrowSetup", out var first);
        if (!first) return 1;
        var at = Places.Here;
        var folder = Value("/to=") is { Length: > 0 } to ? Path.GetFullPath(to) : Entries.InstalledIn is { Length: > 0 } was && Directory.Exists(was) ? was : at.Program;
        if (Value("/wait=") is { } w && int.TryParse(w, out var pid))
            try { Process.GetProcessById(pid).WaitForExit(20000); } catch (Exception e) when (e is ArgumentException or InvalidOperationException) { }

        if (Has("/quiet") || Has("/update"))
        {
            // An update leaves the shortcuts as the person has them.
            var update = Has("/update");
            var wishes = new Wishes(folder, !Has("/no-desktop") && !update, !Has("/no-start") && (!update || File.Exists(at.StartLink)));
            var said = "";
            var code = update && NewerIn(folder) is { Length: > 0 } newer ? Say(4, $"Version {newer} is installed already, and this one is older: {Version}.", out said) : Quietly(wishes, at, out said);
            if (update && code != 0) _ = Win.MessageBoxW(0, $"The update was not installed. Your Bebrow is as it was.\n\n{said}", "Bebrow", 0x30);
            var again = args.Where(a => a.StartsWith("/again=", StringComparison.OrdinalIgnoreCase)).Select(a => a["/again=".Length..]).Where(a => a.Length == 0 || a.StartsWith("--profile=", StringComparison.Ordinal) || a.StartsWith("--data-dir=", StringComparison.Ordinal)).Distinct().ToList();
            if (update && again.Count > 0) foreach (var a in again) Open(folder, a);
            else if (update || !Has("/no-open")) Open(folder);
            return code;
        }
        Surface.Crash = e => { _ = Win.MessageBoxW(0, Environment.GetEnvironmentVariable("BEBROW_TRACE") is null ? e.Message : e.ToString(), "Bebrow Setup", 0x10); Environment.Exit(1); };
        Later.Start();
        new SetupWindow(folder, at) { Ended = () => Win.PostQuitMessage(0) }.Show();
        Win.Loop();
        Later.Stop();
        return 0;
    }

    static int Say(int code, string text, out string said) { said = text; return code; }

    /// <summary>The version that is installed, when it is newer than this one. An update never goes back.</summary>
    static string NewerIn(string folder)
    {
        var exe = Path.Combine(folder, Footprint.Exe);
        var had = File.Exists(exe) ? FileVersionInfo.GetVersionInfo(exe).ProductVersion ?? "" : "";
        return System.Version.TryParse(had, out var was) && System.Version.TryParse(Version, out var mine) && mine < was ? had : "";
    }

    static int Quietly(Wishes w, Places at, out string said)
    {
        said = "";
        var programs = (string[])[Path.Combine(w.Folder, Footprint.Exe)];
        Running.AskToClose(Running.Find(programs, null, null));
        for (var i = 0; i < 100 && Running.Find(programs, null, null).Count > 0; i++) Thread.Sleep(100);
        // One without any window has nothing to lose: it hangs, or it only passes on what another program asks.
        if (Running.Find(programs, null, null) is { Count: > 0 } left && !Running.Open(left)) Running.End(left);
        if (Running.Find(programs, null, null).Count > 0) { said = "Bebrow is still running."; return 2; }
        try
        {
            var i = new Installer(Payload, Version, at);
            i.Install(w);
            i.AddRuntime();
            return 0;
        }
        catch (Exception e) { said = e.Message; return 3; }
    }

    public static void Open(string folder, string with = "")
    {
        var exe = Path.Combine(folder, Footprint.Exe);
        if (!File.Exists(exe)) return;
        var start = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = folder };
        if (with.Length > 0) start.ArgumentList.Add(with);
        Process.Start(start)?.Dispose();
    }
}
