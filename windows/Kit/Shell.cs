using System.Runtime.InteropServices;

namespace Bebrow.Kit;

/// <summary>Windows' own file windows and folders.</summary>
public static unsafe partial class Shell
{
    public static string DownloadsFolder
    {
        get
        {
            var id = new Guid("374de290-123f-4565-9164-39c4925e467b");
            char* p = null;
            if (Win.SHGetKnownFolderPath(&id, 0, 0, &p) < 0) return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            var s = new string(p);
            Win.CoTaskMemFree(p);
            return s;
        }
    }

    static readonly Guid Unknown = new("43826d1e-e718-42ee-bc55-a1e261c37bfe"); // IShellItem

    static string? Ask(nint owner, bool save, uint options, string title, string? folder, string? name, (string Name, string Spec)[]? types)
    {
        var cls = save ? new Guid("c0b4e2f3-ba21-4773-8dba-335ec946eb8b") : new Guid("dc1c5a9c-e88a-4dde-a5a1-60f82a20aef7");
        var iid = save ? new Guid("84bccd23-5fde-4cdb-aea4-af64b83d78ab") : new Guid("d57c7288-d4ad-4768-be02-9d969532d960");
        void* o;
        if (Win.CoCreateInstance(&cls, null, 1, &iid, &o) < 0) return null;
        var t = *(void***)o;
        try
        {
            uint flags;
            ((delegate* unmanaged[Stdcall]<void*, uint*, int>)t[10])(o, &flags); // GetOptions
            ((delegate* unmanaged[Stdcall]<void*, uint, int>)t[9])(o, flags | options | 0x40); // files and folders only
            fixed (char* s = title) ((delegate* unmanaged[Stdcall]<void*, char*, int>)t[17])(o, s); // SetTitle
            if (name is not null) fixed (char* s = name) ((delegate* unmanaged[Stdcall]<void*, char*, int>)t[15])(o, s); // SetFileName
            if (types is not null)
            {
                var specs = stackalloc nint[types.Length * 2];
                for (var i = 0; i < types.Length; i++) (specs[2 * i], specs[2 * i + 1]) = (Marshal.StringToCoTaskMemUni(types[i].Name), Marshal.StringToCoTaskMemUni(types[i].Spec));
                ((delegate* unmanaged[Stdcall]<void*, uint, void*, int>)t[4])(o, (uint)types.Length, specs); // SetFileTypes
                for (var i = 0; i < types.Length * 2; i++) Marshal.FreeCoTaskMem(specs[i]);
                if (save) fixed (char* s = types[0].Spec.Split(';')[0].Replace("*.", "")) ((delegate* unmanaged[Stdcall]<void*, char*, int>)t[22])(o, s); // SetDefaultExtension
            }
            if (folder is not null && Item(folder) is var f && f is not null)
            {
                ((delegate* unmanaged[Stdcall]<void*, void*, int>)t[12])(o, f); // SetFolder
                Marshal.Release((nint)f);
            }
            if (((delegate* unmanaged[Stdcall]<void*, nint, int>)t[3])(o, owner) < 0) return null; // Show
            void* got;
            if (((delegate* unmanaged[Stdcall]<void*, void**, int>)t[20])(o, &got) < 0) return null; // GetResult
            char* path;
            var hr = ((delegate* unmanaged[Stdcall]<void*, uint, char**, int>)(*(void***)got)[5])(got, 0x80058000, &path); // file system path
            Marshal.Release((nint)got);
            if (hr < 0) return null;
            var r = new string(path);
            Win.CoTaskMemFree(path);
            return r;
        }
        finally { Marshal.Release((nint)o); }
    }

    static void* Item(string path)
    {
        var id = Unknown;
        void* i;
        return Win.SHCreateItemFromParsingName(path, null, &id, &i) < 0 ? null : i;
    }

    public static string? AskSave(nint owner, string title, string folder, string name, params (string, string)[] types) => Ask(owner, true, 0x2, title, folder, name, types.Length > 0 ? types : null);
    public static string? AskOpen(nint owner, string title, params (string, string)[] types) => Ask(owner, false, 0x1000, title, null, null, types.Length > 0 ? types : null);
    public static string? AskFolder(nint owner, string title, string? start = null) => Ask(owner, false, 0x20, title, start, null, null);

    /// <summary>The program Windows opens for links such as mailto:. Empty when there is none, null for addresses a browser opens itself.</summary>
    public static string? OtherProgramFor(string scheme)
    {
        if (scheme is "" or "http" or "https" or "file" or "about" or "data" or "blob" or "javascript" or "bebrow" or "view-source" or "edge" or "chrome" or "devtools" or "chrome-extension" or "extension") return null;
        var n = 260u;
        var name = stackalloc char[260];
        fixed (char* s = scheme) return AssocQueryStringW(0x1000, 4, s, null, name, &n) == 0 ? new string(name) : ""; // a protocol, the program's name
    }

    /// <summary>The program Windows opens such files with, like .txt. Empty when there is none.</summary>
    public static string ProgramFor(string ending)
    {
        var n = 260u;
        var name = stackalloc char[260];
        fixed (char* s = ending) return AssocQueryStringW(0x400, 4, s, null, name, &n) == 0 ? new string(name) : ""; // not the one for unknown files
    }

    [LibraryImport("shlwapi")] private static partial int AssocQueryStringW(uint flags, int what, char* of, char* extra, char* got, uint* n);

    public static void ShowInFolder(string path) => Win.Open("explorer.exe", null, $"/select,\"{path}\"");
}
