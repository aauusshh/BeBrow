using System.Runtime.InteropServices;

namespace Bebrow.Kit;

public struct Rect(int left, int top, int right, int bottom)
{
    public int Left = left, Top = top, Right = right, Bottom = bottom;
    public readonly int Width => Right - Left;
    public readonly int Height => Bottom - Top;
    public readonly bool Empty => Right <= Left || Bottom <= Top;
    public readonly bool Has(int x, int y) => x >= Left && x < Right && y >= Top && y < Bottom;
    public readonly Rect Shrink(int x, int y) => new(Left + x, Top + y, Right - x, Bottom - y);
    public readonly Rect Move(int x, int y) => new(Left + x, Top + y, Right + x, Bottom + y);
    public static Rect At(int x, int y, int w, int h) => new(x, y, x + w, y + h);
    public readonly Rect Middle(int w, int h) => At(Left + (Width - w) / 2, Top + (Height - h) / 2, w, h);
}

public struct Point { public int X, Y; }
public struct Size { public int W, H; }

/// <summary>The Windows calls BeBrow uses, and nothing else.</summary>
public static unsafe partial class Win
{
    public struct Msg { public nint Hwnd; public uint Message; public nuint W; public nint L; public uint Time; public Point At; }
    public struct WndClass
    {
        public uint Size, Style; public delegate* unmanaged[Stdcall]<nint, uint, nuint, nint, nint> Proc; public int ClassExtra, WindowExtra;
        public nint Instance, Icon, Cursor, Background; public char* Menu, Name; public nint SmallIcon;
    }
    public struct PaintStruct { public nint Dc; public int Erase; public Rect Area; public int A, B; public fixed byte Rest[32]; }
    public struct MonitorInfo { public uint Size; public Rect Screen, Work; public uint Flags; }
    public struct MinMax { public Point Reserved, MaxSize, MaxPosition, MinTrack, MaxTrack; }
    public struct Track { public uint Size, Flags; public nint Hwnd; public uint Hover; }
    public struct Placement { public uint Length, Flags, Show; public Point Min, Max; public Rect Normal; }
    public struct Margins { public int Left, Right, Top, Bottom; }
    public struct CopyData { public nuint Id; public uint Bytes; public void* Data; }
    public struct LogFont
    {
        public int Height, Width, Escapement, Orientation, Weight; public byte Italic, Underline, StrikeOut, CharSet, OutPrecision, ClipPrecision, Quality, Pitch;
        public fixed char Face[32];
    }
    public struct TextMetric { public int Height, Ascent, Descent, InternalLeading, ExternalLeading, AveWidth, MaxWidth, Weight, Overhang, AspectX, AspectY; public char First, Last, Default, Break; public byte Italic, Underlined, StruckOut, Pitch, CharSet; }
    public struct BitmapInfo { public uint Size; public int Width, Height; public ushort Planes, Bits; public uint Compression, ImageSize; public int X, Y; public uint Used, Important, Mask; }
    public struct PowerStatus { public byte Ac, Battery, Percent, Saver; public uint Life, Full; }

    const string U = "user32", G = "gdi32", K = "kernel32";

    [LibraryImport(U)] public static partial ushort RegisterClassExW(WndClass* c);
    [LibraryImport(U, StringMarshalling = StringMarshalling.Utf16, SetLastError = true)] public static partial nint CreateWindowExW(uint ex, string cls, string? name, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
    [LibraryImport(U)] public static partial nint DefWindowProcW(nint h, uint m, nuint w, nint l);
    [LibraryImport(U)] public static partial int ShowWindow(nint h, int how);
    [LibraryImport(U)] public static partial int UpdateWindow(nint h);
    [LibraryImport(U)] public static partial int GetMessageW(Msg* m, nint h, uint a, uint b);
    [LibraryImport(U)] public static partial int PeekMessageW(Msg* m, nint h, uint a, uint b, uint remove);
    [LibraryImport(U)] public static partial int TranslateMessage(Msg* m);
    [LibraryImport(U)] public static partial nint DispatchMessageW(Msg* m);
    [LibraryImport(U)] public static partial void PostQuitMessage(int code);
    [LibraryImport(U)] public static partial int PostMessageW(nint h, uint m, nuint w, nint l);
    [LibraryImport(U)] public static partial nint SendMessageW(nint h, uint m, nuint w, nint l);
    [LibraryImport(U)] public static partial nint SendMessageTimeoutW(nint h, uint m, nuint w, nint l, uint flags, uint ms, nuint* result);
    [LibraryImport(U)] public static partial int DestroyWindow(nint h);
    [LibraryImport(U)] public static partial int SetWindowPos(nint h, nint after, int x, int y, int w, int hh, uint flags);
    [LibraryImport(U)] public static partial int GetClientRect(nint h, Rect* r);
    [LibraryImport(U)] public static partial int AdjustWindowRectExForDpi(Rect* r, uint style, int menu, uint ex, uint dpi);
    [LibraryImport(U)] public static partial int GetWindowRect(nint h, Rect* r);
    [LibraryImport(U)] public static partial int InvalidateRect(nint h, Rect* r, int erase);
    [LibraryImport(U)] public static partial nint BeginPaint(nint h, PaintStruct* p);
    [LibraryImport(U)] public static partial int EndPaint(nint h, PaintStruct* p);
    [LibraryImport(U)] public static partial uint GetDpiForWindow(nint h);
    [LibraryImport(U)] public static partial uint GetDpiForSystem();
    [LibraryImport(U)] public static partial int GetSystemMetricsForDpi(int i, uint dpi);
    [LibraryImport(U)] public static partial int GetSystemMetrics(int i);
    [LibraryImport(U)] public static partial nint SetCapture(nint h);
    [LibraryImport(U)] public static partial int ReleaseCapture();
    [LibraryImport(U)] public static partial int TrackMouseEvent(Track* t);
    [LibraryImport(U)] public static partial nint SetCursor(nint c);
    [LibraryImport(U)] public static partial nint LoadCursorW(nint inst, nint id);
    [LibraryImport("kernel32.dll")] public static partial int GetUserDefaultLocaleName(char* name, int room);
    [LibraryImport(U)] public static partial int DrawIconEx(nint dc, int x, int y, nint icon, int w, int h, uint step, nint brush, uint flags);
    [LibraryImport(U)] public static partial int DestroyIcon(nint icon);
    [LibraryImport(U)] public static partial nint LoadImageW(nint inst, nint id, uint type, int w, int h, uint flags);
    [LibraryImport(U)] public static partial nuint SetTimer(nint h, nuint id, uint ms, nint proc);
    [LibraryImport(U)] public static partial int KillTimer(nint h, nuint id);
    [LibraryImport(U)] public static partial nint SetFocus(nint h);
    [LibraryImport(U)] public static partial nint GetFocus();
    [LibraryImport(U)] public static partial short GetKeyState(int k);
    [LibraryImport(U)] public static partial uint MapVirtualKeyW(uint code, uint kind);
    [LibraryImport(U)] public static partial short GetAsyncKeyState(int k);
    [LibraryImport(U)] public static partial nint MonitorFromWindow(nint h, uint how);
    [LibraryImport(U)] public static partial nint MonitorFromRect(Rect* r, uint how);
    [LibraryImport(U)] public static partial int GetMonitorInfoW(nint m, MonitorInfo* i);
    [LibraryImport(U, StringMarshalling = StringMarshalling.Utf16)] public static partial int SetWindowTextW(nint h, string s);
    [LibraryImport(U)] public static partial int GetWindowTextLengthW(nint h);
    [LibraryImport(U)] public static partial int GetWindowTextW(nint h, char* s, int n);
    [LibraryImport(U)] public static partial int SetForegroundWindow(nint h);
    [LibraryImport(U)] public static partial nint GetForegroundWindow();
    [LibraryImport(U)] public static partial int IsZoomed(nint h);
    [LibraryImport(U)] public static partial int IsIconic(nint h);
    [LibraryImport(U)] public static partial int FlashWindow(nint h, int invert);
    [LibraryImport(U)] public static partial int IsWindow(nint h);
    [LibraryImport(U)] public static partial int IsWindowVisible(nint h);
    [LibraryImport(U)] public static partial int IsChild(nint parent, nint h);
    [LibraryImport(U)] public static partial int GetWindowPlacement(nint h, Placement* p);
    [LibraryImport(U)] public static partial int SetWindowPlacement(nint h, Placement* p);
    [LibraryImport(U)] public static partial int ScreenToClient(nint h, Point* p);
    [LibraryImport(U)] public static partial int ClientToScreen(nint h, Point* p);
    [LibraryImport(U)] public static partial int GetCursorPos(Point* p);
    [LibraryImport(U)] public static partial int EnableWindow(nint h, int on);
    [LibraryImport(U, StringMarshalling = StringMarshalling.Utf16)] public static partial nint FindWindowExW(nint parent, nint after, string? cls, string? name);
    [LibraryImport(U)] public static partial int AllowSetForegroundWindow(uint pid);
    [LibraryImport(U)] public static partial uint GetWindowThreadProcessId(nint h, uint* pid);
    [LibraryImport(U)] public static partial int OpenClipboard(nint h);
    [LibraryImport(U)] public static partial int CloseClipboard();
    [LibraryImport(U)] public static partial int EmptyClipboard();
    [LibraryImport(U)] public static partial nint SetClipboardData(uint format, nint data);
    [LibraryImport(U)] public static partial nint GetClipboardData(uint format);
    /// <summary>Windows' own switch for movement, under Accessibility, Visual effects.</summary>
    public static bool Animates { get { var on = 1; return SystemParametersInfoW(0x1042, 0, &on, 0) == 0 || on != 0; } }
    [LibraryImport(U)] public static partial int SystemParametersInfoW(uint what, uint n, void* p, uint flags);
    // 32-bit Windows knows these two only by their older names.
    [LibraryImport(U, EntryPoint = "SetWindowLongPtrW")] private static partial nint SetLong64(nint h, int i, nint v);
    [LibraryImport(U, EntryPoint = "GetWindowLongPtrW")] private static partial nint GetLong64(nint h, int i);
    [LibraryImport(U, EntryPoint = "SetWindowLongW")] private static partial int SetLong32(nint h, int i, int v);
    [LibraryImport(U, EntryPoint = "GetWindowLongW")] private static partial int GetLong32(nint h, int i);
    public static nint SetWindowLongPtrW(nint h, int i, nint v) => sizeof(nint) == 8 ? SetLong64(h, i, v) : SetLong32(h, i, (int)v);
    public static nint GetWindowLongPtrW(nint h, int i) => sizeof(nint) == 8 ? GetLong64(h, i) : GetLong32(h, i);
    [LibraryImport(U)] public static partial nint CallWindowProcW(nint proc, nint h, uint m, nuint w, nint l);
    [LibraryImport(U)] public static partial nint GetDC(nint h);
    [LibraryImport(U)] public static partial int ReleaseDC(nint h, nint dc);
    [LibraryImport(U)] public static partial int FillRect(nint dc, Rect* r, nint brush);
    [LibraryImport(U)] public static partial int DrawTextW(nint dc, char* s, int n, Rect* r, uint how);
    [LibraryImport(U)] public static partial int RedrawWindow(nint h, Rect* r, nint region, uint flags);
    [LibraryImport(U)] public static partial int GetDoubleClickTime();
    [LibraryImport(U)] public static partial uint GetCaretBlinkTime();
    [LibraryImport(U)] public static partial nint GetWindow(nint h, uint what);
    [LibraryImport(U, EntryPoint = "GetClassNameW")] public static partial int GetClassName(nint h, char* s, int n);
    [LibraryImport(U)] public static partial int EnumWindows(delegate* unmanaged[Stdcall]<nint, nint, int> f, nint l);
    [LibraryImport(U)] public static partial int EnumChildWindows(nint h, delegate* unmanaged[Stdcall]<nint, nint, int> f, nint l);
    [LibraryImport(U)] public static partial int PrintWindow(nint h, nint dc, uint flags);
    [LibraryImport(U)] public static partial int MessageBeep(uint kind);
    [LibraryImport(U, StringMarshalling = StringMarshalling.Utf16)] public static partial int MessageBoxW(nint h, string text, string title, uint how);

    [LibraryImport(G)] public static partial nint CreateCompatibleDC(nint dc);
    [LibraryImport(G)] public static partial nint CreateDIBSection(nint dc, BitmapInfo* i, uint use, void** bits, nint section, uint at);
    [LibraryImport(G)] public static partial nint SelectObject(nint dc, nint o);
    [LibraryImport(G)] public static partial int DeleteObject(nint o);
    [LibraryImport(G)] public static partial int DeleteDC(nint dc);
    [LibraryImport(G)] public static partial int BitBlt(nint dc, int x, int y, int w, int h, nint from, int fx, int fy, uint op);
    [LibraryImport(G)] public static partial nint CreateFontIndirectW(LogFont* f);
    [LibraryImport(G)] public static partial uint SetTextColor(nint dc, uint c);
    [LibraryImport(G)] public static partial uint SetBkColor(nint dc, uint c);
    [LibraryImport(G)] public static partial int SetBkMode(nint dc, int mode);
    [LibraryImport(G)] public static partial int GetTextExtentPoint32W(nint dc, char* s, int n, Size* z);
    [LibraryImport(G)] public static partial int GetTextMetricsW(nint dc, TextMetric* t);
    [LibraryImport(G)] public static partial nint CreateSolidBrush(uint c);
    [LibraryImport(G)] public static partial int SaveDC(nint dc);
    [LibraryImport(G)] public static partial int RestoreDC(nint dc, int to);
    [LibraryImport(G)] public static partial int IntersectClipRect(nint dc, int l, int t, int r, int b);
    [LibraryImport(G)] public static partial int GdiFlush();

    [LibraryImport("dwmapi")] public static partial int DwmExtendFrameIntoClientArea(nint h, Margins* m);
    [LibraryImport("dwmapi")] public static partial int DwmSetWindowAttribute(nint h, uint a, void* v, uint n);
    [LibraryImport("dwmapi")] public static partial int DwmGetWindowAttribute(nint h, uint a, void* v, uint n);

    [LibraryImport(K, StringMarshalling = StringMarshalling.Utf16)] public static partial nint GetModuleHandleW(string? name);
    [LibraryImport(K)] public static partial int GetSystemPowerStatus(PowerStatus* s);
    [LibraryImport(K)] public static partial nint GlobalAlloc(uint flags, nuint n);
    [LibraryImport(K)] public static partial void* GlobalLock(nint h);
    [LibraryImport(K)] public static partial int GlobalUnlock(nint h);
    [LibraryImport(K)] public static partial nint OpenProcess(uint access, int inherit, uint pid);
    [LibraryImport(K)] public static partial int CloseHandle(nint h);
    [LibraryImport(K)] public static partial int GetProcessTimes(nint h, long* created, long* exited, long* kernel, long* user);
    [LibraryImport(K)] public static partial int QueryFullProcessImageNameW(nint h, uint flags, char* s, uint* n);
    [LibraryImport(K)] public static partial void GetSystemTimePreciseAsFileTime(long* t);
    [LibraryImport(K)] public static partial int SetDefaultDllDirectories(uint flags);
    [LibraryImport("psapi")] public static partial int GetProcessMemoryInfo(nint h, void* counters, uint n);

    [LibraryImport("ole32")] public static partial int OleInitialize(nint r);
    [LibraryImport("ole32")] public static partial void* CoTaskMemAlloc(nuint n);
    [LibraryImport("ole32")] public static partial void CoTaskMemFree(void* p);
    [LibraryImport("ole32")] public static partial int CoCreateInstance(Guid* cls, void* outer, uint context, Guid* iid, void** o);
    [LibraryImport("shlwapi")] public static partial nint SHCreateMemStream(byte* data, uint n);
    [LibraryImport("shell32", StringMarshalling = StringMarshalling.Utf16)] public static partial nint ShellExecuteW(nint h, string? verb, string file, string? args, string? folder, int show);
    [LibraryImport("shell32", StringMarshalling = StringMarshalling.Utf16)] public static partial int SetCurrentProcessExplicitAppUserModelID(string id);
    [LibraryImport("shell32", StringMarshalling = StringMarshalling.Utf16)] public static partial int SHCreateItemFromParsingName(string path, void* bind, Guid* iid, void** item);
    [LibraryImport("shell32")] private static partial uint DragQueryFileW(nint drop, uint i, char* s, uint n);
    [LibraryImport("shell32")] private static partial void DragFinish(nint drop);
    [LibraryImport("shell32")] public static partial void SHChangeNotify(int what, uint flags, nint a, nint b);
    [LibraryImport("shell32")] public static partial int SHGetKnownFolderPath(Guid* id, uint flags, nint token, char** path);

    public const uint WsOverlapped = 0x00CF0000, WsPopup = 0x80000000, WsChild = 0x40000000, WsVisible = 0x10000000, WsClipChildren = 0x02000000, WsClipSiblings = 0x04000000, WsTabStop = 0x10000, WsCaption = 0x00C00000, WsSysMenu = 0x00080000,
        ExToolWindow = 0x80, ExNoActivate = 0x08000000, ExTopMost = 8, ExNoRedirect = 0x00200000, ExAppWindow = 0x40000;

    public static nint Instance { get; } = GetModuleHandleW(null);

    public static bool KeyDown(int vk) => GetKeyState(vk) < 0;
    public static bool Ctrl => KeyDown(0x11);
    public static bool Shift => KeyDown(0x10);
    public static bool Alt => KeyDown(0x12);

    /// <summary>Windows 11 has round corners and its own maximise menu; 22000 is its first build.</summary>
    public static bool Is11 { get; } = Environment.OSVersion.Version.Build >= 22000;

    /// <summary>Windows 11 cuts corners and draws edges and shadows for small windows, but not without a real graphics
    /// driver, as in virtual machines and remote desktops. There BeBrow draws the edge itself.</summary>
    public static bool Rounds { get; } = Is11 && !Plain();

    static bool Plain()
    {
        // DISPLAY_DEVICEW: size, name (32), description (128), flags, id (128), key (128)
        var d = stackalloc char[420];
        for (uint i = 0; i < 8; i++)
        {
            *(uint*)d = 840;
            if (EnumDisplayDevicesW(null, i, d, 0) == 0) break;
            if ((*(uint*)(d + 162) & 4) != 0) return new string(d + 34).StartsWith("Microsoft ", StringComparison.Ordinal); // the main screen's
        }
        return false;
    }

    [LibraryImport("user32")] private static partial int EnumDisplayDevicesW(char* device, uint i, void* d, uint flags);

    public static bool SystemIsDark
    {
        get
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("AppsUseLightTheme") is 0;
        }
    }

    public static string TextOf(nint h)
    {
        var n = GetWindowTextLengthW(h);
        if (n <= 0) return "";
        var buffer = new char[n + 1];
        fixed (char* p = buffer) n = GetWindowTextW(h, p, n + 1);
        return new(buffer, 0, n);
    }

    /// <summary>Opens a file, folder or address with the program Windows has for it.</summary>
    public static bool Open(string what, string? verb = null, string? args = null) => ShellExecuteW(0, verb, what, args, null, 1) > 32;

    public static void Copy(nint owner, string text)
    {
        if (OpenClipboard(owner) == 0) return;
        EmptyClipboard();
        var h = GlobalAlloc(2, (nuint)(text.Length + 1) * 2);
        var p = (char*)GlobalLock(h);
        text.CopyTo(new Span<char>(p, text.Length));
        p[text.Length] = '\0';
        GlobalUnlock(h);
        SetClipboardData(13, h);
        CloseClipboard();
    }

    public static List<string> DroppedFiles(nint drop)
    {
        var got = new List<string>();
        var buffer = new char[4096];
        var n = DragQueryFileW(drop, 0xFFFFFFFF, null, 0);
        for (uint i = 0; i < n; i++)
            fixed (char* p = buffer) got.Add(new(buffer, 0, (int)DragQueryFileW(drop, i, p, (uint)buffer.Length)));
        DragFinish(drop);
        return got;
    }

    /// <summary>Everything in a COM stream, from its start.</summary>
    public static byte[] ReadStream(nint stream)
    {
        var t = *(void***)stream;
        long at;
        ((delegate* unmanaged[Stdcall]<nint, long, uint, long*, int>)t[5])(stream, 0, 0, &at); // Seek
        using var m = new MemoryStream();
        var buffer = new byte[1 << 16];
        while (true)
        {
            uint got;
            fixed (byte* p = buffer) ((delegate* unmanaged[Stdcall]<nint, void*, uint, uint*, int>)t[3])(stream, p, (uint)buffer.Length, &got);
            if (got == 0) return m.ToArray();
            m.Write(buffer, 0, (int)got);
        }
    }

    static int _loops;

    /// <summary>Runs until PostQuitMessage. <paramref name="before"/> may take a message for itself.</summary>
    public static void Loop(Func<Msg, bool>? before = null)
    {
        _loops++;
        Msg m;
        while (GetMessageW(&m, 0, 0, 0) > 0)
        {
            if (before?.Invoke(m) == true) continue;
            TranslateMessage(&m);
            DispatchMessageW(&m);
        }
        _loops--;
    }
}
