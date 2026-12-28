using System.Runtime.InteropServices;

namespace Bebrow.Kit;

public sealed partial record Palette
{
    /// <summary>One of Windows' contrast themes is on. Things that differ only by a shade then need an outline.</summary>
    public bool Contrast { get; init; }

    /// <summary>The look for windows that follow Windows: its contrast theme if one is on, else light or dark.</summary>
    public static Palette OfSystem(bool dark) => Win.HighContrast ? FromContrastTheme() : dark ? DarkLook : LightLook;

    /// <summary>Only the colours the person chose for text, background, links, disabled and selected things.</summary>
    static Palette FromContrastTheme()
    {
        static uint C(int i) { var c = Win.GetSysColor(i); return 0xFF000000 | (c & 0xFF) << 16 | (c & 0xFF00) | (c >> 16 & 0xFF); }
        static uint Mix(uint ink, uint alpha) => alpha << 24 | (ink & 0xFFFFFF);
        uint back = C(5), ink = C(8), mark = C(13), onMark = C(14), off = C(17);
        var dark = (back >> 16 & 0xFF) + (back >> 8 & 0xFF) + (back & 0xFF) < 3 * 128;
        return new(dark, back, back, back, ink, back, ink, ink, off, ink, Mix(ink, 0x26), Mix(ink, 0x40), mark, onMark, mark, ink, ink, ink, back, ink, back, Mix(mark, 0x60)) { Contrast = true };
    }
}

public static unsafe partial class Win
{
    [LibraryImport("user32")] public static partial uint GetSysColor(int index);

    [StructLayout(LayoutKind.Sequential)] struct HighContrastInfo { public uint Size, Flags; public char* Scheme; }

    public static bool HighContrast
    {
        get
        {
            var h = new HighContrastInfo { Size = (uint)sizeof(HighContrastInfo) };
            return SystemParametersInfoW(0x42, h.Size, &h, 0) != 0 && (h.Flags & 1) != 0;
        }
    }

    /// <summary>Settings > Accessibility > Text size, from 1 to 2.25. Bebrow's window grows with it as a whole, up to one and a
    /// half times, so that nothing is cut off.</summary>
    public static double TextSize
    {
        get
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Accessibility");
            return k?.GetValue("TextScaleFactor") is int f ? Math.Clamp(f / 100.0, 1, 1.5) : 1;
        }
    }
}
