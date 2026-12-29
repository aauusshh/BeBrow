using System.Diagnostics;
using System.Runtime.InteropServices;
using Bebrow.Kit;

namespace Bebrow;

/// <summary>Which program is at the other end of a pipe, as Windows knows it. What a program says about itself is not asked.</summary>
/// <param name="Key">The same program is known by this next time, also after an update of it.</param>
/// <param name="Maker">Who signed it. "" when nobody did.</param>
/// <param name="Lasting">A yes can be remembered. Not for a loose script or something started from a command line.</param>
sealed record Caller(string Name, string Key, string Maker, string Path, bool Lasting)
{
    // Programs that only run others on somebody's behalf. The one that started them is the one to ask about.
    static readonly HashSet<string> Between = new(["Bebrow", "node", "cmd", "conhost", "npx", "npm"], StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> Shells = new(["explorer", "powershell", "pwsh", "bash", "wsl", "wt", "WindowsTerminal", "OpenConsole", "svchost", "services", "sihost", "taskeng"], StringComparer.OrdinalIgnoreCase);

    public static Caller Of(int pid)
    {
        var parents = Win32.Parents();
        var path = Win32.PathOf(pid);
        var first = path;
        for (var i = 0; i < 6 && path.Length > 0 && Between.Contains(Plain(path)); i++)
        {
            if (!parents.TryGetValue(pid, out var up) || up == 0 || !(Win32.Began(up) <= Win32.Began(pid))) { path = ""; break; } // the number may belong to somebody else by now
            pid = up;
            path = Win32.PathOf(pid);
        }
        var lasting = path.Length > 0 && !Shells.Contains(Plain(path));
        if (!lasting) path = first;
        if (path.Length == 0) return new("A program", "", "", "", false);
        var file = System.IO.Path.GetFileName(path);
        var maker = Win32.SignedBy(path);
        return new(NameOf(path), lasting ? KeyOf(path, file, maker) : "", maker, path, lasting);
    }

    /// <summary>The name of the program. “Bebrow.exe --mcp” goes on running while a new version is put in, and its file is then
    /// called Bebrow.exe.bebrow-old.</summary>
    public static string Plain(string path)
    {
        var file = System.IO.Path.GetFileName(path);
        if (file.EndsWith(".bebrow-old", StringComparison.OrdinalIgnoreCase) && file.IndexOf(".exe.", StringComparison.OrdinalIgnoreCase) is > 0 and var i) file = file[..(i + 4)];
        return System.IO.Path.GetFileNameWithoutExtension(file);
    }

    static string NameOf(string path)
    {
        var plain = System.IO.Path.GetFileNameWithoutExtension(path);
        try
        {
            var v = FileVersionInfo.GetVersionInfo(path);
            var name = (v.ProductName is { Length: > 1 and < 40 } p ? p : v.FileDescription ?? "").Trim();
            return name.Length > 1 ? name : plain;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return plain; }
    }

    /// <summary>Programs change their folder with each update, so a signed one is known by who signed it, and one from the Store
    /// by its package, which only Windows can put there.</summary>
    static string KeyOf(string path, string file, string maker)
    {
        var parts = path.Split('\\');
        var at = Array.FindIndex(parts, p => p.Equals("WindowsApps", StringComparison.OrdinalIgnoreCase));
        if (at >= 1 && at + 1 < parts.Length && path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) + '\\', StringComparison.OrdinalIgnoreCase) && parts[at + 1].Split('_') is { Length: >= 3 } package)
            return $"store:{package[0]}_{package[^1]}\\{file}".ToLowerInvariant();
        return maker.Length > 0 ? $"signed:{maker}\\{file}".ToLowerInvariant() : "file:" + path.ToLowerInvariant();
    }

    /// <summary>For the person, below the question.</summary>
    public string About => Path.Length == 0 ? "Windows does not say which program this is." : Maker.Length > 0 ? $"{System.IO.Path.GetFileName(Path)}, signed by {Maker}" : $"{Path}\nNobody has signed this program, so Windows cannot say who made it.";
}

static unsafe partial class Win32
{
    const string K = "kernel32.dll";

    [StructLayout(LayoutKind.Sequential)]
    struct Entry { public uint Size, Usage, Pid; public nint Heap; public uint Module, Threads, Parent; public int Priority; public uint Flags; public fixed char File[260]; }

    [LibraryImport(K, SetLastError = true)] private static partial nint CreateToolhelp32Snapshot(uint what, uint pid);
    [LibraryImport(K)] private static partial int Process32FirstW(nint h, Entry* e);
    [LibraryImport(K)] private static partial int Process32NextW(nint h, Entry* e);
    [LibraryImport(K)] private static partial int GetNamedPipeClientProcessId(nint pipe, uint* pid);
    [LibraryImport(K)] private static partial int GetNamedPipeClientComputerNameW(nint pipe, char* name, uint bytes);

    public static Dictionary<int, int> Parents()
    {
        var all = new Dictionary<int, int>();
        var h = CreateToolhelp32Snapshot(2, 0);
        if (h is 0 or -1) return all;
        var e = new Entry { Size = (uint)sizeof(Entry) };
        for (var more = Process32FirstW(h, &e); more != 0; more = Process32NextW(h, &e)) all[(int)e.Pid] = (int)e.Parent;
        Win.CloseHandle(h);
        return all;
    }

    public static string PathOf(int pid)
    {
        var h = Win.OpenProcess(0x1000, 0, (uint)pid);
        if (h == 0) return "";
        char* s = stackalloc char[2048];
        uint n = 2048;
        var ok = Win.QueryFullProcessImageNameW(h, 0, s, &n);
        Win.CloseHandle(h);
        return ok == 0 ? "" : new(s, 0, (int)n);
    }

    public static long Began(int pid)
    {
        var h = Win.OpenProcess(0x1000, 0, (uint)pid);
        if (h == 0) return long.MaxValue;
        long created = long.MaxValue, a, b, c;
        Win.GetProcessTimes(h, &created, &a, &b, &c);
        Win.CloseHandle(h);
        return created;
    }

    /// <summary>The process at the other end, or 0 when it is on another computer.</summary>
    public static int Client(nint pipe)
    {
        char* name = stackalloc char[300];
        if (GetNamedPipeClientComputerNameW(pipe, name, 600) != 0) return 0; // this only succeeds for a caller from the network
        uint pid;
        return GetNamedPipeClientProcessId(pipe, &pid) == 0 ? 0 : (int)pid;
    }

    // -- who signed a file --------------------------------------------------------------------------------------------------------

    [StructLayout(LayoutKind.Sequential)]
    struct TrustFile { public uint Size; public char* Path; public nint Handle; public Guid* Subject; }
    [StructLayout(LayoutKind.Sequential)]
    struct Trust { public uint Size; public nint Policy, Sip; public uint Ui, Revocation, Kind; public TrustFile* File; public uint Action; public nint State; public char* Url; public uint Flags, Context; public nint Settings; }

    [LibraryImport("wintrust.dll")] private static partial int WinVerifyTrust(nint window, Guid* action, Trust* data);
    [LibraryImport("wintrust.dll")] private static partial nint WTHelperProvDataFromStateData(nint state);
    [LibraryImport("wintrust.dll")] private static partial nint WTHelperGetProvSignerFromChain(nint data, uint signer, int counter, uint counterAt);
    [LibraryImport("wintrust.dll")] private static partial nint WTHelperGetProvCertFromChain(nint signer, uint at);
    [LibraryImport("crypt32.dll")] private static partial uint CertGetNameStringW(nint cert, uint type, uint flags, void* what, char* name, uint count);

    /// <summary>The name in the certificate that signed a program, when Windows trusts it and the file is unchanged. Otherwise "".</summary>
    public static string SignedBy(string path)
    {
        fixed (char* p = path)
        {
            var file = new TrustFile { Size = (uint)sizeof(TrustFile), Path = p };
            var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");
            // No window, and nothing is fetched from the network for this.
            var t = new Trust { Size = (uint)sizeof(Trust), Ui = 2, Revocation = 0, Kind = 1, File = &file, Action = 1, Flags = 0x1000 };
            var name = "";
            if (WinVerifyTrust(-1, &action, &t) == 0 && WTHelperProvDataFromStateData(t.State) is not 0 and var data && WTHelperGetProvSignerFromChain(data, 0, 0, 0) is not 0 and var signer && WTHelperGetProvCertFromChain(signer, 0) is not 0 and var cert)
            {
                char* s = stackalloc char[256];
                var n = CertGetNameStringW(*(nint*)(cert + sizeof(nint)), 4, 0, null, s, 256);
                name = n > 1 ? new(s, 0, (int)n - 1) : "";
            }
            t.Action = 2;
            WinVerifyTrust(-1, &action, &t);
            return name;
        }
    }
}
