using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace Bebrow.Tests;

/// <summary>When the process dies in native code, notes where, so that the next person need not guess.</summary>
static unsafe partial class CrashNote
{
    [StructLayout(LayoutKind.Sequential)] struct Record { public uint Code, Flags; public Record* Next; public void* Address; public uint N; public fixed ulong Info[15]; }
    [StructLayout(LayoutKind.Sequential)] struct Pointers { public Record* Record; public void* Context; }

    [LibraryImport("kernel32")] private static partial void* SetUnhandledExceptionFilter(delegate* unmanaged[Stdcall]<Pointers*, int> handler);
    [LibraryImport("kernel32")] private static partial int GetModuleHandleExW(uint flags, void* address, nint* module);
    [LibraryImport("kernel32")] private static partial uint GetModuleFileNameW(nint module, char* name, uint n);
    [LibraryImport("kernel32")] private static partial ushort RtlCaptureStackBackTrace(uint skip, uint n, void** frames, uint* hash);

    static int _seen;
    static string _file = "";

    public static void Watch(string file)
    {
        _file = file;
        Place(null);
        SetUnhandledExceptionFilter(&Seen); // only what nobody else handles: .NET turns some violations into exceptions itself
    }

    static string Place(void* at)
    {
        nint m = 0;
        if (at is null || GetModuleHandleExW(6, at, &m) == 0) return $"{(ulong)at:X}";
        var name = stackalloc char[300];
        GetModuleFileNameW(m, name, 300);
        return $"{Path.GetFileName(new string(name))}+{(ulong)at - (ulong)m:X}";
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static int Seen(Pointers* p)
    {
        if (p->Record->Code != 0xC0000005 || Interlocked.Increment(ref _seen) > 4) return 0;
        var t = new StringBuilder($"access violation at {Place(p->Record->Address)}, {(p->Record->Info[0] == 1 ? "writing" : "reading")} {p->Record->Info[1]:X}\n");
        var frames = stackalloc void*[48];
        var n = RtlCaptureStackBackTrace(0, 48, frames, null);
        for (var i = 0; i < n; i++) t.Append("  ").AppendLine(Place(frames[i]));
        File.AppendAllText(_file, t.ToString());
        return 0;
    }
}
