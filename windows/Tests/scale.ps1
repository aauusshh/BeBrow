<#
  Sets the scaling of the main screen, as "Scale" in Windows' display settings does, and a resolution that has room for it.
      pwsh scale.ps1 -Percent 150 [-Width 1920 -Height 1080]
#>
param([int]$Percent = 100, [int]$Width = 0, [int]$Height = 0)
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class Scale {
  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Mode { [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; public ushort Spec, Driver, Size, Extra; public uint Fields; public int X, Y; public uint Turn, Fixed; public short Color, Duplex, YRes, TT, Collate; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Form; public ushort Log; public uint Bits, Wide, High, Flags, Hz, a, b, c, d, e, f, g, h; }
  [DllImport("user32", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsW(string d, int n, ref Mode m);
  [DllImport("user32", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettingsW(ref Mode m, uint f);
  [StructLayout(LayoutKind.Sequential)] public struct Luid { public uint Low; public int High; }
  [StructLayout(LayoutKind.Sequential)] struct Source { public Luid Adapter; public uint Id, Mode, Status; }
  [StructLayout(LayoutKind.Sequential)] struct Target { public Luid Adapter; public uint Id, Mode, Tech, Turn, Scaling, N, D, Order; public int Available; public uint Status; }
  [StructLayout(LayoutKind.Sequential)] struct PathInfo { public Source S; public Target T; public uint Flags; }
  [StructLayout(LayoutKind.Sequential)] struct Get { public int Type; public uint Size; public Luid Adapter; public uint Id; public int Min, Now, Max; }
  [StructLayout(LayoutKind.Sequential)] struct Set { public int Type; public uint Size; public Luid Adapter; public uint Id; public int To; }
  [DllImport("user32")] static extern int GetDisplayConfigBufferSizes(uint f, out uint p, out uint m);
  [DllImport("user32")] static extern int QueryDisplayConfig(uint f, ref uint p, [Out] PathInfo[] ps, ref uint m, IntPtr ms, IntPtr t);
  [DllImport("user32")] static extern int DisplayConfigGetDeviceInfo(ref Get g);
  [DllImport("user32")] static extern int DisplayConfigSetDeviceInfo(ref Set s);
  static readonly int[] Steps = { 100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500 };
  public static string To(int percent, int wide, int high) {
    var said = "";
    if (wide > 0) {
      var m = new Mode(); m.Size = (ushort)Marshal.SizeOf<Mode>(); EnumDisplaySettingsW(null, -1, ref m);
      m.Wide = (uint)wide; m.High = (uint)high; m.Fields = 0x180000;
      said += "resolution " + ChangeDisplaySettingsW(ref m, 0) + ", ";
    }
    uint p, n; GetDisplayConfigBufferSizes(2, out p, out n);
    var ps = new PathInfo[p]; var ms = Marshal.AllocHGlobal((int)n * 64);
    QueryDisplayConfig(2, ref p, ps, ref n, ms, IntPtr.Zero);
    var g = new Get { Type = -3, Size = 32, Adapter = ps[0].S.Adapter, Id = ps[0].S.Id };
    var r = DisplayConfigGetDeviceInfo(ref g);
    var recommended = -g.Min; // steps below the recommended one
    var to = Array.IndexOf(Steps, percent) - recommended;
    said += "asked " + r + ", steps " + g.Min + " to " + g.Max + ", now " + g.Now;
    if (to > g.Max) return said + ", " + percent + "% is more than this screen allows";
    var s = new Set { Type = -4, Size = 24, Adapter = g.Adapter, Id = g.Id, To = to };
    return said + ", set " + DisplayConfigSetDeviceInfo(ref s);
  }
}
'@
[Scale]::To($Percent, $Width, $Height)
Start-Sleep 2
