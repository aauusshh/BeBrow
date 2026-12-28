using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Bebrow.Kit;
using WebView2;

namespace Bebrow;

/// <summary>The few things needed to talk to WebView2 through its COM interfaces.</summary>
static unsafe class Com
{
    [DllImport("ole32")] static extern void CoTaskMemFree(void* p);
    [DllImport("ole32")] static extern void* CoTaskMemAlloc(nuint n);

    /// <summary>A text that WebView2 handed over. Reads it and frees it.</summary>
    public static string Take(char* p)
    {
        if (p is null) return "";
        var s = new string(p);
        CoTaskMemFree(p);
        return s;
    }

    /// <summary>A text for WebView2 to keep and free.</summary>
    public static char* Give(string s)
    {
        var p = (char*)CoTaskMemAlloc((nuint)(s.Length + 1) * 2);
        s.CopyTo(new Span<char>(p, s.Length));
        p[s.Length] = '\0';
        return p;
    }

    public static void Free(void* p) => CoTaskMemFree(p);
    public static void* Alloc(int n) => CoTaskMemAlloc((nuint)n);

    /// <summary>The same object through another interface, or null when this version of WebView2 does not have it.</summary>
    public static T* As<T>(void* o) where T : unmanaged, IComType
    {
        if (o is null) return null;
        var id = T.IID;
        void* p = null;
        return Marshal.QueryInterface((nint)o, in id, out var got) >= 0 ? (T*)got : null;
    }

    public static void Release(void* o)
    {
        if (o is not null) Marshal.Release((nint)o);
    }

    public static bool Fine(int hr) => hr >= 0;

    // -- objects that WebView2 calls back -----------------------------------------------------------------

    struct Callback { public void** Table; public nint Action; public int Count; public Guid Iid; }

    static readonly void** Two = Table(false), One = Table(true);

    static void** Table(bool one)
    {
        var t = (void**)NativeMemory.Alloc(4, (nuint)sizeof(void*));
        t[0] = (delegate* unmanaged[Stdcall]<Callback*, Guid*, void**, int>)&Query;
        t[1] = (delegate* unmanaged[Stdcall]<Callback*, uint>)&AddRef;
        t[2] = (delegate* unmanaged[Stdcall]<Callback*, uint>)&Drop;
        t[3] = one ? (delegate* unmanaged[Stdcall]<Callback*, int, int>)&Invoke1 : (delegate* unmanaged[Stdcall]<Callback*, nint, nint, int>)&Invoke2;
        return t;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static int Query(Callback* me, Guid* id, void** o)
    {
        if (*id == me->Iid || *id == new Guid("00000000-0000-0000-c000-000000000046"))
        {
            *o = me;
            Interlocked.Increment(ref me->Count);
            return 0;
        }
        *o = null;
        return unchecked((int)0x80004002);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static uint AddRef(Callback* me) => (uint)Interlocked.Increment(ref me->Count);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static uint Drop(Callback* me)
    {
        var n = Interlocked.Decrement(ref me->Count);
        if (n == 0)
        {
            GCHandle.FromIntPtr(me->Action).Free();
            NativeMemory.Free(me);
        }
        return (uint)n;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static int Invoke2(Callback* me, nint a, nint b)
    {
        try { ((Action<nint, nint>)GCHandle.FromIntPtr(me->Action).Target!)(a, b); }
        catch (Exception e) { Surface.Crash(e); }
        return 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static int Invoke1(Callback* me, int hr)
    {
        try { ((Action<nint, nint>)GCHandle.FromIntPtr(me->Action).Target!)(hr, 0); }
        catch (Exception e) { Surface.Crash(e); }
        return 0;
    }

    /// <summary>An object of the handler interface <typeparamref name="T"/> that runs an action.</summary>
    public readonly ref struct Handler<T> where T : unmanaged, IComType
    {
        public readonly T* Me;
        Handler(void* p) => Me = (T*)p;

        internal static Handler<T> Make(Action<nint, nint> a, bool one)
        {
            var c = (Callback*)NativeMemory.Alloc((nuint)sizeof(Callback));
            *c = new() { Table = one ? One : Two, Action = GCHandle.ToIntPtr(GCHandle.Alloc(a)), Count = 1, Iid = T.IID };
            return new(c);
        }

        /// <summary>WebView2 holds its own reference by now.</summary>
        public void Dispose() => Release(Me);
        public static implicit operator T*(Handler<T> h) => h.Me;
    }

    /// <summary>For events (sender, arguments) and answers (result code, value).</summary>
    public static Handler<T> On<T>(Action<nint, nint> a) where T : unmanaged, IComType => Handler<T>.Make(a, false);

    /// <summary>For answers that are only a result code.</summary>
    public static Handler<T> Done<T>(Action<int> a) where T : unmanaged, IComType => Handler<T>.Make((hr, _) => a((int)hr), true);
}

/// <summary>An event that waits for an answer. Answers once, whatever happens.</summary>
sealed unsafe class Waiting(ICoreWebView2Deferral* deferral, void* args) : IDisposable
{
    ICoreWebView2Deferral* _d = deferral;
    void* _args = Keep(args);

    static void* Keep(void* p)
    {
        Marshal.AddRef((nint)p);
        return p;
    }

    public bool Open => _d is not null;

    public void Dispose()
    {
        if (_d is null) return;
        var d = _d;
        _d = null;
        d->Complete();
        Com.Release(d);
        Com.Release(_args);
        _args = null;
    }
}
