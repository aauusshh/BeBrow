using System.Runtime.InteropServices;
using Bebrow.Kit;

namespace Bebrow;

/// <summary>Pinning to the taskbar the way Windows allows it: the program asks, Windows shows its own question.</summary>
static unsafe partial class Pinning
{
    const string Rt = "api-ms-win-core-winrt-l1-1-0", RtString = "api-ms-win-core-winrt-string-l1-1-0";
    [LibraryImport(Rt)] private static partial int RoGetActivationFactory(nint name, Guid* iid, void** o);
    [LibraryImport(RtString, StringMarshalling = StringMarshalling.Utf16)] private static partial int WindowsCreateString(string s, int n, nint* o);
    [LibraryImport(RtString)] private static partial int WindowsDeleteString(nint s);

    public static bool Possible => Registration.Installed;

    static readonly Guid Statics = new("db32ab74-de52-4fe6-b7b6-95ff9f8395df"); // ITaskbarManagerStatics

    static void* Manager()
    {
        nint name;
        const string cls = "Windows.UI.Shell.TaskbarManager";
        if (WindowsCreateString(cls, cls.Length, &name) < 0) return null;
        var id = Statics;
        void* factory;
        var hr = RoGetActivationFactory(name, &id, &factory);
        WindowsDeleteString(name);
        if (hr < 0) return null;
        void* m;
        hr = ((delegate* unmanaged[Stdcall]<void*, void**, int>)(*(void***)factory)[6])(factory, &m); // GetDefault
        Marshal.Release((nint)factory);
        return hr < 0 ? null : m;
    }

    static bool Flag(void* o, int slot)
    {
        byte yes = 0;
        return ((delegate* unmanaged[Stdcall]<void*, byte*, int>)(*(void***)o)[slot])(o, &yes) >= 0 && yes != 0;
    }

    /// <summary>What Windows says about pinning, for the log and the tests.</summary>
    public static string State()
    {
        try
        {
            var m = Manager();
            if (m is null) return "no taskbar manager";
            // ITaskbarManager: IsSupported 6, IsPinningAllowed 7, IsCurrentAppPinnedAsync 8, IsAppListEntryPinnedAsync 9, RequestPinCurrentAppAsync 10
            var s = $"supported {Flag(m, 6)}, allowed {Flag(m, 7)}";
            Marshal.Release((nint)m);
            return s;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return "not in this Windows"; }
    }

    public static void Ask(MainWindow w, Action<bool> done)
    {
        void* m = null;
        try { m = Manager(); }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
        if (m is null || !Flag(m, 6) || !Flag(m, 7)) { ByHand(w); done(false); return; }
        void* operation;
        var hr = ((delegate* unmanaged[Stdcall]<void*, void**, int>)(*(void***)m)[10])(m, &operation);
        Marshal.Release((nint)m);
        if (hr < 0) { ByHand(w); done(false); return; }
        Poll(w, (nint)operation, 0, done);
    }

    /// <summary>Waits for the person's answer to Windows' question.</summary>
    static void Poll(MainWindow w, nint operation, int tries, Action<bool> done)
    {
        var o = (void*)operation;
        var id = new Guid("00000036-0000-0000-c000-000000000046"); // IAsyncInfo
        var status = 3;
        if (Marshal.QueryInterface(operation, in id, out var info) >= 0)
        {
            ((delegate* unmanaged[Stdcall]<void*, int*, int>)(*(void***)info)[7])((void*)info, &status);
            Marshal.Release(info);
        }
        if (status == 0 && tries < 600) { Later.After(200, () => Poll(w, operation, tries + 1, done)); return; }
        byte yes = 0;
        if (status == 1) ((delegate* unmanaged[Stdcall]<void*, byte*, int>)(*(void***)o)[8])(o, &yes); // GetResults
        Marshal.Release(operation);
        if (yes != 0) w.Toast.Say("Bebrow is on the taskbar now"); else ByHand(w);
        done(yes != 0);
    }

    static void ByHand(MainWindow w) => Dialog.Tell(w, "Pin to taskbar", "Windows lets only you pin Bebrow.",
        "While Bebrow is open, right-click its icon in the taskbar and choose “Pin to taskbar”.\n\nOr open Start, type Bebrow, right-click it and choose “Pin to taskbar”.");
}
