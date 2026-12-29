using System.Runtime.InteropServices;
using Bebrow.Kit;

namespace Bebrow.Install;

/// <summary>Links between folders, and the shortcuts that Windows shows on the desktop and in Start.</summary>
public static unsafe class Links
{
    public static bool Exists(string path)
    {
        try { File.GetAttributes(path); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>A junction or symbolic link. Files that only lie in the cloud have the same mark but no target.</summary>
    public static bool IsLink(string path)
    {
        try
        {
            if (!File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) return false;
            FileSystemInfo i = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
            return i.LinkTarget is not null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    public static string Target(string path) => (Directory.Exists(path) ? (FileSystemInfo)new DirectoryInfo(path) : new FileInfo(path)).LinkTarget ?? "";

    /// <summary>Windows finds a file however its name is written and goes on showing the old spelling. This shows the new one.</summary>
    public static void Spell(string path)
    {
        try
        {
            var name = Path.GetFileName(path);
            if (File.Exists(path) && Directory.EnumerateFiles(Path.GetDirectoryName(path)!, name).FirstOrDefault() is { } real && Path.GetFileName(real) != name) File.Move(real, path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // the shortcut works all the same
    }

    // -- shortcuts ------------------------------------------------------------------------------------------------------

    static readonly Guid ShellLink = new("00021401-0000-0000-c000-000000000046"), IShellLinkW = new("000214f9-0000-0000-c000-000000000046"),
        IPersistFile = new("0000010b-0000-0000-c000-000000000046"), IPropertyStore = new("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99");

    [StructLayout(LayoutKind.Sequential)] struct PropertyKey { public Guid Set; public uint Id; }
    [StructLayout(LayoutKind.Sequential)] struct Variant { public ushort Type, A, B, C; public nint Value, More; }

    static void* Get(void* o, Guid id) => Marshal.QueryInterface((nint)o, in id, out var p) >= 0 ? (void*)p : null;

    /// <summary>Writes a shortcut. The id ties it to the window, so the taskbar treats both as one program.</summary>
    public static void Make(string path, string target, string about, string arguments = "", string? id = null)
    {
        void* made;
        Guid cls = ShellLink, iid = IShellLinkW;
        Marshal.ThrowExceptionForHR(Win.CoCreateInstance(&cls, null, 1, &iid, &made));
        var link = made;
        var t = *(void***)link;
        try
        {
            void Set(int slot, string s) { fixed (char* p = s) Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<void*, char*, int>)t[slot])(link, p)); }
            Set(20, target); // SetPath
            Set(9, Path.GetDirectoryName(target)!); // SetWorkingDirectory
            Set(7, about); // SetDescription
            if (arguments.Length > 0) Set(11, arguments);
            if (id is not null && Get(link, IPropertyStore) is var store && store is not null)
            {
                var s = *(void***)store;
                var key = new PropertyKey { Set = new("9f4c2855-9f79-4b39-a8d0-e1d42de1d5f3"), Id = 5 }; // System.AppUserModel.ID
                var v = new Variant { Type = 31, Value = Marshal.StringToCoTaskMemUni(id) };
                ((delegate* unmanaged[Stdcall]<void*, PropertyKey*, Variant*, int>)s[6])(store, &key, &v);
                ((delegate* unmanaged[Stdcall]<void*, int>)s[7])(store);
                Marshal.FreeCoTaskMem(v.Value);
                Marshal.Release((nint)store);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var file = Get(link, IPersistFile);
            fixed (char* p = path) Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<void*, char*, int, int>)(*(void***)file)[6])(file, p, 1));
            Marshal.Release((nint)file);
        }
        finally { Marshal.Release((nint)link); }
        Win.SHChangeNotify(2, 5, 0, 0);
    }

    /// <summary>Where a shortcut leads, without going there. Empty when it cannot be read.</summary>
    public static string Leads(string path)
    {
        void* link;
        Guid cls = ShellLink, iid = IShellLinkW;
        if (Win.CoCreateInstance(&cls, null, 1, &iid, &link) < 0) return "";
        try
        {
            var file = Get(link, IPersistFile);
            int hr;
            fixed (char* p = path) hr = ((delegate* unmanaged[Stdcall]<void*, char*, uint, int>)(*(void***)file)[5])(file, p, 0);
            Marshal.Release((nint)file);
            if (hr < 0) return "";
            char* s = stackalloc char[1024];
            s[0] = '\0';
            ((delegate* unmanaged[Stdcall]<void*, char*, int, void*, uint, int>)(*(void***)link)[3])(link, s, 1024, null, 4); // GetPath, as written
            return new(s);
        }
        finally { Marshal.Release((nint)link); }
    }

    /// <summary>All shortcuts in a folder that lead to one of the programs.</summary>
    public static IEnumerable<string> To(string folder, IReadOnlyList<string> programs)
    {
        if (!Directory.Exists(folder)) yield break;
        foreach (var f in Directory.EnumerateFiles(folder, "*.lnk"))
            if (Leads(f) is { Length: > 0 } to && programs.Contains(to, StringComparer.OrdinalIgnoreCase)) yield return f;
    }

    /// <summary>Asks Windows to take a program off the taskbar and the pinned part of Start. The way meant for uninstallers.</summary>
    /// <returns>True when Windows said yes.</returns>
    public static bool Unpin(string shortcut)
    {
        var item = new Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe");
        void* i, list;
        if (Win.SHCreateItemFromParsingName(shortcut, null, &item, &i) < 0) return false;
        Guid cls = new("a2a9545d-a0c2-42b4-9708-a0b2badd77c8"), iid = new("4cd19ada-25a5-4a32-b3b7-347bee5be36b"); // IStartMenuPinnedList
        var hr = Win.CoCreateInstance(&cls, null, 1, &iid, &list);
        if (hr >= 0)
        {
            hr = ((delegate* unmanaged[Stdcall]<void*, void*, int>)(*(void***)list)[3])(list, i); // RemoveFromList
            Marshal.Release((nint)list);
        }
        Marshal.Release((nint)i);
        return hr >= 0;
    }

    /// <summary>Forgets the list of recent things that Windows keeps for the program's taskbar button.</summary>
    public static void ForgetRecent(string id)
    {
        Guid cls = new("86c14003-4d6b-4ef3-a7b4-0506663b2e68"), iid = new("12337d35-94c6-48a0-bce7-6a9c69d4d600"); // IApplicationDestinations
        void* o;
        if (Win.CoCreateInstance(&cls, null, 1, &iid, &o) >= 0)
        {
            var t = *(void***)o;
            fixed (char* p = id) if (((delegate* unmanaged[Stdcall]<void*, char*, int>)t[3])(o, p) >= 0) ((delegate* unmanaged[Stdcall]<void*, int>)t[5])(o); // SetAppID, RemoveAllDestinations
            Marshal.Release((nint)o);
        }
        Guid list = new("77f10cf0-3db5-4966-b520-b7c54fd35ed6"), id2 = new("6332debf-87b5-4670-90c0-5e57b408a49e"); // ICustomDestinationList
        if (Win.CoCreateInstance(&list, null, 1, &id2, &o) < 0) return;
        fixed (char* p = id) ((delegate* unmanaged[Stdcall]<void*, char*, int>)(*(void***)o)[10])(o, p); // DeleteList
        Marshal.Release((nint)o);
    }
}
