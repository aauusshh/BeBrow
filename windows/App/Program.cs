using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Bebrow.Kit;

namespace Bebrow;

/// <summary>Starting and stopping.</summary>
static unsafe class Program
{
    /// <summary>What came over from version 0.1, in words. Empty when nothing did.</summary>
    public static string Imported { get; private set; } = "";
    /// <summary>The switch that opens this same BeBrow again: a profile, a data folder given by hand, or nothing.</summary>
    public static string Own { get; private set; } = "";
    public static bool OwnFolder => Own.StartsWith("--data-dir=", StringComparison.Ordinal);
    static string _folder = "";
    static string _listener = "";
    static string[] _args = [];

    [STAThread]
    static int Main(string[] args)
    {
        var urls = new List<string>();
        // Windows starts BeBrow as "Bebrow.exe --open <address>". The rest of the line is that one address, whatever is in it,
        // so that no link in a mail or a document can smuggle in switches of its own.
        if (Array.IndexOf(args, "--open") is >= 0 and var open)
        {
            if (Address.FromArgument(Rest(Environment.CommandLine)) is { Length: > 0 } one) urls.Add(one);
            args = args[..open];
        }
        _args = args;
        Trace.Mark("main");
        Win.SetDefaultDllDirectories(0x1000); // system and program folders only, never the folder BeBrow was started from
        if (args is ["--mcp"]) return Bridge();
        var isPrivate = false;
        string? folder = null;
        var app = "";
        for (var i = 0; i < args.Length; i++)
        {
            var a = args[i];
            if (a == "--private") isPrivate = true;
            else if (a == "--version") { Console.WriteLine($"BeBrow {Browser.Version}"); return 0; }
            else if (a.StartsWith("--data-dir=", StringComparison.Ordinal)) folder = a["--data-dir=".Length..];
            else if (a == "--data-dir" && i + 1 < args.Length) folder = args[++i];
            else if (a.StartsWith("--profile=", StringComparison.Ordinal) && Profiles.Clean(a["--profile=".Length..]) is { Length: > 0 } profile) (folder, Profiles.Mine) = (Profiles.DataOf(profile), profile);
            else if (a.StartsWith("--app=", StringComparison.Ordinal) && Address.FromArgument(a["--app=".Length..]) is var site && (site.StartsWith("https://", StringComparison.Ordinal) || site.StartsWith("http://", StringComparison.Ordinal))) app = site;
            else if (a.StartsWith("--trace=", StringComparison.Ordinal)) Trace.File = a["--trace=".Length..];
            else if (a.StartsWith("--after=", StringComparison.Ordinal) && int.TryParse(a["--after=".Length..], out var pid)) WaitFor(pid);
            else if (a == "--quit") { Tell("quit"); return 0; }
            else if (!a.StartsWith("--", StringComparison.Ordinal) && Address.FromArgument(a) is { Length: > 0 } url) urls.Add(url);
        }
        urls.RemoveAll(NotFromOutside);
        _folder = Path.GetFullPath(folder ?? Files.Data);
        Own = Profiles.Mine.Length > 0 ? $"--profile={Profiles.Mine}" : folder is not null ? $"--data-dir={_folder}" : "";
        _listener = ListenerOf(_folder);
        if (args.Contains("--quit-running")) { Tell("quit"); return 0; }

        // One BeBrow per data folder. A second start hands its addresses to the first.
        using var only = new Mutex(false, @"Local\" + _listener);
        var mine = false;
        try { mine = only.WaitOne(0); }
        catch (AbandonedMutexException) { mine = true; }
        if (!mine)
        {
            var message = new JsonMap { ["private"] = isPrivate, ["app"] = app };
            var list = new JsonList();
            list.AddRange(urls);
            message["urls"] = list;
            if (Tell(Json.Write(message))) return 0;
            // It is on its way out: wait a moment, then take its place.
            try { mine = only.WaitOne(20000); }
            catch (AbandonedMutexException) { mine = true; }
            if (!mine)
            {
                _ = Win.MessageBoxW(0, "BeBrow is already running but does not answer. Close it in the Task Manager, then start it again.", "BeBrow", 0x30);
                return 1;
            }
        }

        Surface.Crash = Log;
        Win.OleInitialize(0);
        Win.SetCurrentProcessExplicitAppUserModelID("Bebrow.Bebrow");
        Later.Start();
        if (folder is null && OldVersion.Found(Files.OldData, _folder)) Import();
        var b = new Browser(_folder);
        Listen();
        b.Start(urls, isPrivate, app);
        Win.Loop();
        Later.Stop();
        only.ReleaseMutex();
        // The engine's processes close by themselves once this one is gone.
        return 0;
    }

    /// <summary>“Bebrow.exe --mcp” is started by an AI app and hands its steps to the BeBrow that is running. It shows nothing and
    /// keeps nothing.</summary>
    static int Bridge()
    {
        var bridge = new Connecting.Bridge(Console.OpenStandardInput(), Console.OpenStandardOutput(), Built.Text("connect/server/tools.json"), Browser.Version, Connections.Enter);
        // A removal asks every BeBrow to close, this one too. A new version leaves it alone: see Running.InTheWay.
        _listener = Install.Footprint.Passing;
        Listen();
        Task.Run(bridge.Run).ContinueWith(_ => Environment.Exit(0), TaskScheduler.Default);
        Win.Loop();
        return 0;
    }

    /// <summary>What follows the first " --open " of a command line, without the quotes around it.</summary>
    public static string Rest(string line)
    {
        const string mark = " --open ";
        return line.IndexOf(mark, StringComparison.Ordinal) is >= 0 and var i ? line[(i + mark.Length)..].Trim().Trim('"') : "";
    }

    static bool NotFromOutside(string url) => url.StartsWith("bebrow:", StringComparison.OrdinalIgnoreCase) || url.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase);

    static void Import()
    {
        try
        {
            var (marks, pages, tabs) = OldVersion.Import(Files.OldData, _folder);
            var parts = new List<string>();
            if (marks > 0) parts.Add($"{marks} {(marks == 1 ? "bookmark" : "bookmarks")}");
            if (pages > 0) parts.Add($"{pages} {(pages == 1 ? "page" : "pages")} of history");
            if (tabs > 0) parts.Add($"{tabs} open {(tabs == 1 ? "tab" : "tabs")}");
            if (parts.Count > 0) Imported = $"Your settings and {string.Join(", ", parts)} came over from the version before. The old files are still in their place.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log(e); }
    }

    static void WaitFor(int pid)
    {
        try { Process.GetProcessById(pid).WaitForExit(15000); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { }
    }

    /// <summary>Starts BeBrow anew once this one has ended.</summary>
    public static void RestartAfterExit()
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        start.ArgumentList.Add($"--after={Environment.ProcessId}");
        foreach (var a in _args.Where(a => a.StartsWith("--data-dir", StringComparison.Ordinal) || a.StartsWith("--profile=", StringComparison.Ordinal))) start.ArgumentList.Add(a);
        if (_args.SkipWhile(a => a != "--data-dir").Skip(1).FirstOrDefault() is { } f && _args.Contains("--data-dir")) start.ArgumentList.Add(f);
        Process.Start(start);
    }

    /// <summary>Errors go to a file beside the data, never anywhere else. BeBrow keeps running if it can.</summary>
    public static void Log(Exception e)
    {
        try
        {
            var path = Path.Combine(_folder, "error.txt");
            if (File.Exists(path) && new FileInfo(path).Length > 200_000) File.Delete(path);
            File.AppendAllText(path, $"{DateTime.Now:s} BeBrow {Browser.Version}\r\n{e}\r\n\r\n");
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
        Errors.Add(e);
    }

    /// <summary>What went wrong since the start, for the tests.</summary>
    public static List<Exception> Errors { get; } = [];

    // -- one BeBrow at a time ---------------------------------------------------------------------------------------------

    static string ListenerOf(string folder) => "BebrowListener-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(folder.ToUpperInvariant())))[..20];

    /// <summary>Does a BeBrow use this data folder now?</summary>
    public static bool IsRunning(string folder) => Win.FindWindowExW(-3, 0, ListenerOf(Path.GetFullPath(folder)), null) != 0;

    static bool Tell(string text)
    {
        var h = Win.FindWindowExW(-3, 0, _listener, null);
        if (h == 0) return false;
        uint pid;
        Win.GetWindowThreadProcessId(h, &pid);
        Win.AllowSetForegroundWindow(pid);
        fixed (char* p = text)
        {
            var d = new Win.CopyData { Id = 0xBEB, Bytes = (uint)text.Length * 2, Data = p };
            nuint answer;
            return Win.SendMessageTimeoutW(h, 0x4A, 0, (nint)(&d), 2, 5000, &answer) != 0 && answer == 1;
        }
    }

    static void Listen()
    {
        fixed (char* name = _listener)
        {
            var c = new Win.WndClass { Size = (uint)sizeof(Win.WndClass), Proc = &Heard, Instance = Win.Instance, Name = name };
            Win.RegisterClassExW(&c);
        }
        Win.CreateWindowExW(0, _listener, null, 0, 0, 0, 0, 0, -3, 0, Win.Instance, 0);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    static nint Heard(nint h, uint m, nuint w, nint l)
    {
        if (m != 0x4A) return Win.DefWindowProcW(h, m, w, l);
        var d = (Win.CopyData*)l;
        if (d->Id != 0xBEB || d->Bytes > 1 << 20) return 0;
        var text = new string((char*)d->Data, 0, (int)d->Bytes / 2);
        if (text == "quit") { if (Browser.Me is null) Environment.Exit(0); Later.Run(() => Browser.Me.Quit()); return 1; }
        if (Json.TryParse(text) is not JsonMap got || Browser.Me is not { Quitting: false }) return 0;
        // From another program of this user, so read it as carefully as anything from outside.
        var urls = got.List("urls").OfType<string>().Select(Address.FromArgument).Where(u => u.Length > 0 && !NotFromOutside(u)).Take(50).ToList();
        var isPrivate = got.Flag("private");
        if (Address.FromArgument(got.Text("app")) is var site && (site.StartsWith("https://", StringComparison.Ordinal) || site.StartsWith("http://", StringComparison.Ordinal))) { Later.Run(() => { if (!Browser.Me.Quitting) Browser.Me.OpenApp(site); }); return 1; }
        Browser.Me.FromOutside(urls, isPrivate);
        return 1;
    }
}
