using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace Bebrow.Kit;

/// <summary>Work for the window thread: as soon as it is free, after a while, or again and again.</summary>
public static unsafe class Later
{
    static readonly ConcurrentQueue<Action> Queue = new();
    static readonly Dictionary<nuint, Timer> Timers = [];
    static nint _window;
    static nuint _next = 100;
    public static int Thread { get; private set; }

    /// <summary>Call once on the window thread, before anything else here.</summary>
    public static void Start()
    {
        if (_window != 0) return;
        Thread = Environment.CurrentManagedThreadId;
        fixed (char* name = "BebrowLater")
        {
            var c = new Win.WndClass { Size = (uint)sizeof(Win.WndClass), Proc = &Proc, Instance = Win.Instance, Name = name };
            Win.RegisterClassExW(&c);
        }
        _window = Win.CreateWindowExW(0, "BebrowLater", null, 0, 0, 0, 0, 0, -3, 0, Win.Instance, 0);
    }

    public static void Stop()
    {
        foreach (var t in Timers.Values.ToArray()) t.Dispose();
        if (_window != 0) Win.DestroyWindow(_window);
        _window = 0;
        Queue.Clear();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    static nint Proc(nint h, uint m, nuint w, nint l)
    {
        try
        {
            if (m == 0x8001)
            {
                for (var n = Queue.Count; n > 0 && Queue.TryDequeue(out var a); n--) a();
                return 0;
            }
            if (m == 0x0113 && Timers.TryGetValue(w, out var t)) { t.Fire(); return 0; }
        }
        catch (Exception e) { Surface.Crash(e); return 0; }
        return Win.DefWindowProcW(h, m, w, l);
    }

    /// <summary>Safe from every thread.</summary>
    public static void Run(Action a)
    {
        Queue.Enqueue(a);
        Win.PostMessageW(_window, 0x8001, 0, 0);
    }

    public static Timer After(int ms, Action a) => new(ms, a, false);
    public static Timer Every(int ms, Action a) => new(ms, a, true);

    public sealed class Timer : IDisposable
    {
        readonly Action _a;
        readonly bool _again;
        readonly nuint _id = _next++;

        internal Timer(int ms, Action a, bool again)
        {
            (_a, _again) = (a, again);
            Timers[_id] = this;
            Win.SetTimer(_window, _id, (uint)ms, 0);
        }

        public bool Active => Timers.ContainsKey(_id);

        internal void Fire()
        {
            if (!_again) Dispose();
            _a();
        }

        public void Dispose()
        {
            if (Timers.Remove(_id)) Win.KillTimer(_window, _id);
        }
    }

    /// <summary>Runs something once, a moment after the last time it was asked for.</summary>
    public sealed class Calm(int ms, Action a)
    {
        Timer? _t;
        public void Ask(bool restart = false)
        {
            if (_t is { Active: true })
            {
                if (!restart) return;
                _t.Dispose();
            }
            _t = After(ms, a);
        }
        public void Cancel() => _t?.Dispose();
        public bool Waiting => _t is { Active: true };
    }
}
