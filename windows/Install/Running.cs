using System.Diagnostics;
using System.Runtime.InteropServices;
using Bebrow.Kit;

namespace Bebrow.Install;

/// <summary>Finds the processes that are BeBrow's own and asks them to close. Nothing else is ever stopped.</summary>
public static unsafe class Running
{
    static string PathOf(int pid)
    {
        var h = Win.OpenProcess(0x1000, 0, (uint)pid);
        if (h == 0) return "";
        char* s = stackalloc char[2048];
        uint n = 2048;
        var ok = Win.QueryFullProcessImageNameW(h, 0, s, &n);
        Win.CloseHandle(h);
        return ok == 0 ? "" : new string(s, 0, (int)n);
    }

    static List<Process> Named(params string[] names) => [.. names.SelectMany(Process.GetProcessesByName)];

    /// <summary>Processes of the installed program, of the engine that uses BeBrow's data, and of an unpacked 0.1.</summary>
    /// <param name="programs">Program files, with full paths.</param>
    /// <param name="engine">The engine's folder in BeBrow's data.</param>
    /// <param name="old">The folder of an unpacked 0.1, if one is known.</param>
    public static List<int> Find(IReadOnlyList<string> programs, string? engine, string? old)
    {
        var got = new List<int>();
        foreach (var p in Named([.. programs.Select(Path.GetFileNameWithoutExtension).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)]))
            if (p.Id != Environment.ProcessId && programs.Contains(PathOf(p.Id), StringComparer.OrdinalIgnoreCase)) got.Add(p.Id);
        // Whoever holds the engine's lock file runs on BeBrow's data.
        if (engine is not null && Path.Combine(engine, "EBWebView", "lockfile") is var l && File.Exists(l))
            got.AddRange(Locks.Processes(l).Select(p => p.Pid).Where(p => Path.GetFileName(PathOf(p)).Equals("msedgewebview2.exe", StringComparison.OrdinalIgnoreCase)));
        if (old is not null)
            foreach (var p in Named("python", "pythonw", "QtWebEngineProcess"))
                if (PathOf(p.Id).StartsWith(Path.Combine(old, ".venv") + '\\', StringComparison.OrdinalIgnoreCase)) got.Add(p.Id);
        return [.. got.Distinct()];
    }

    /// <summary>The ones that a new version has to wait for. “Bebrow.exe --mcp” is none of them: an AI app started it and keeps
    /// it, it only passes lines on, and it goes on doing that for the new version while its old file lies aside. Closing it
    /// would take the connection away from the app until that is started again.</summary>
    public static List<int> InTheWay(string program)
    {
        var passing = Windows(true).Where(h => Class(h) == Footprint.Passing).Select(h => { uint pid; Win.GetWindowThreadProcessId(h, &pid); return (int)pid; }).ToHashSet();
        return [.. Find([program], null, null).Where(p => !passing.Contains(p))];
    }

    static string Class(nint h)
    {
        char* s = stackalloc char[128];
        return new(s, 0, Win.GetClassName(h, s, 128));
    }

    /// <summary>Asks politely, the way the close button does: tabs are saved first.</summary>
    public static void AskToClose(List<int> pids)
    {
        var text = "quit";
        foreach (var h in Windows(true))
        {
            uint pid;
            Win.GetWindowThreadProcessId(h, &pid);
            if (!pids.Contains((int)pid)) continue;
            fixed (char* p = text)
            {
                var d = new Win.CopyData { Id = 0xBEB, Bytes = (uint)text.Length * 2, Data = p };
                nuint answer;
                Win.SendMessageTimeoutW(h, 0x4A, 0, (nint)(&d), 2, 3000, &answer);
            }
        }
        // Version 0.1 knows no such message. Its windows are closed as a person would.
        foreach (var h in Windows(false))
        {
            uint pid;
            Win.GetWindowThreadProcessId(h, &pid);
            if (pids.Contains((int)pid) && Path.GetFileName(PathOf((int)pid)).StartsWith("python", StringComparison.OrdinalIgnoreCase)) Win.PostMessageW(h, 0x10, 0, 0);
        }
    }

    /// <summary>Is one of them open for the person to see? If not, they are only what is left of a BeBrow that is closing.</summary>
    public static bool Open(List<int> pids)
    {
        foreach (var h in Windows(true).Concat(Windows(false)))
        {
            uint pid;
            Win.GetWindowThreadProcessId(h, &pid);
            if (pids.Contains((int)pid)) return true;
        }
        return false;
    }

    static List<nint>? _seen;

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    static int Each(nint h, nint l) { _seen!.Add(h); return 1; }

    static List<nint> Windows(bool listeners)
    {
        _seen = [];
        if (!listeners) { Win.EnumWindows(&Each, 0); return [.. _seen.Where(h => Win.IsWindowVisible(h) != 0)]; }
        for (var h = Win.FindWindowExW(-3, 0, null, null); h != 0; h = Win.FindWindowExW(-3, h, null, null)) _seen.Add(h);
        return [.. _seen.Where(h => Class(h).StartsWith("BebrowListener-", StringComparison.Ordinal))];
    }

    public static bool Alive(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return !p.HasExited; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }

    /// <summary>For a BeBrow that does not answer, and only after the person agreed.</summary>
    public static void End(IEnumerable<int> pids)
    {
        foreach (var pid in pids)
            try { using var p = Process.GetProcessById(pid); p.Kill(); p.WaitForExit(3000); }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }
}
