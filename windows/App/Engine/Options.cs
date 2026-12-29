using System.Runtime.InteropServices.Marshalling;
using WebView2;

namespace Bebrow;

// What WebView2 asks its host when it starts: switches, language, own address schemes, extensions.

[GeneratedComInterface, System.Runtime.InteropServices.Guid("2fde08a8-1e9a-4766-8c05-95a9ceb9d1c5")]
unsafe partial interface IOptions
{
    void GetArguments(char** v);
    void PutArguments(char* v);
    void GetLanguage(char** v);
    void PutLanguage(char* v);
    void GetVersion(char** v);
    void PutVersion(char* v);
    void GetSingleSignOn(int* v);
    void PutSingleSignOn(int v);
}

[GeneratedComInterface, System.Runtime.InteropServices.Guid("ac52d13f-0d38-475a-9dca-876580d6793e")]
unsafe partial interface IOptions4
{
    [System.Runtime.InteropServices.PreserveSig] int GetSchemes(uint* n, void*** v);
    [System.Runtime.InteropServices.PreserveSig] int SetSchemes(uint n, void** v);
}

[GeneratedComInterface, System.Runtime.InteropServices.Guid("0ae35d64-c47f-4464-814e-259c345d1501")]
unsafe partial interface IOptions5
{
    void GetTrackingPrevention(int* v);
    void PutTrackingPrevention(int v);
}

[GeneratedComInterface, System.Runtime.InteropServices.Guid("57d29cc3-c84f-42a0-b0e2-effbd5e179de")]
unsafe partial interface IOptions6
{
    void GetExtensions(int* v);
    void PutExtensions(int v);
}

[GeneratedComInterface, System.Runtime.InteropServices.Guid("d60ac92c-37a6-4b26-a39e-95cfe59047bb")]
unsafe partial interface IScheme
{
    void GetName(char** v);
    void GetSecure(int* v);
    void PutSecure(int v);
    void GetOrigins(uint* n, char*** v);
    void SetOrigins(uint n, char** v);
    void GetAuthority(int* v);
    void PutAuthority(int v);
}

[GeneratedComClass]
sealed unsafe partial class EngineOptions(string arguments, bool extensions) : IOptions, IOptions4, IOptions5, IOptions6
{
    static readonly StrategyBasedComWrappers Wrappers = new();
    public static nint Pointer(object o) => Wrappers.GetOrCreateComInterfaceForObject(o, System.Runtime.InteropServices.CreateComInterfaceFlags.None);

    public void GetArguments(char** v) => *v = Com.Give(arguments);
    public void PutArguments(char* v) { }
    public void GetLanguage(char** v) => *v = null;
    public void PutLanguage(char* v) { }
    /// <summary>The oldest WebView2 this program works with. Newer abilities are looked for one by one.</summary>
    public void GetVersion(char** v) => *v = Com.Give("120.0.2210.55");
    public void PutVersion(char* v) { }
    public void GetSingleSignOn(int* v) => *v = 0;
    public void PutSingleSignOn(int v) { }

    public int GetSchemes(uint* n, void*** v)
    {
        var id = typeof(IScheme).GUID;
        var unknown = Pointer(new BebrowScheme());
        System.Runtime.InteropServices.Marshal.QueryInterface(unknown, in id, out var scheme);
        System.Runtime.InteropServices.Marshal.Release(unknown);
        var list = (void**)Com.Alloc(sizeof(void*));
        list[0] = (void*)scheme;
        *n = 1;
        *v = list;
        return 0;
    }

    public int SetSchemes(uint n, void** v) => 0;
    /// <summary>Off: BeBrow blocks trackers itself, and one click has to be enough to stop that on a site.</summary>
    public void GetTrackingPrevention(int* v) => *v = 0;
    public void PutTrackingPrevention(int v) { }
    public void GetExtensions(int* v) => *v = extensions ? 1 : 0;
    public void PutExtensions(int v) { }
}

/// <summary>bebrow://settings and the other pages of the program. No web page may open or read them.</summary>
[GeneratedComClass]
sealed unsafe partial class BebrowScheme : IScheme
{
    public void GetName(char** v) => *v = Com.Give("bebrow");
    public void GetSecure(int* v) => *v = 1;
    public void PutSecure(int v) { }
    public void GetOrigins(uint* n, char*** v)
    {
        *n = 0;
        *v = null;
    }

    public void SetOrigins(uint n, char** v) { }
    public void GetAuthority(int* v) => *v = 1;
    public void PutAuthority(int v) { }
}
