using System.Globalization;
using System.Runtime.InteropServices;

namespace Bebrow.Kit;

public enum Align { Left, Center, Right }

/// <summary>A picture, such as a site's icon.</summary>
public sealed unsafe class Picture : IDisposable
{
    internal nint Handle;
    public int Width { get; }
    public int Height { get; }

    Picture(nint handle)
    {
        Handle = handle;
        int w, h;
        Gdip.GdipGetImageWidth(handle, &w);
        Gdip.GdipGetImageHeight(handle, &h);
        (Width, Height) = (w, h);
    }

    public static Picture? FromStream(nint stream)
    {
        Gdip.Start();
        nint image;
        return stream != 0 && Gdip.GdipCreateBitmapFromStream(stream, &image) == 0 && image != 0 ? new(image) : null;
    }

    public static Picture? FromBytes(ReadOnlySpan<byte> data)
    {
        nint stream;
        fixed (byte* p = data) stream = Win.SHCreateMemStream(p, (uint)data.Length);
        var image = FromStream(stream);
        if (stream != 0) Marshal.Release(stream);
        return image;
    }

    /// <summary>For the tests: the canvas as a PNG file.</summary>
    internal static void Save(nint bitmap, string path)
    {
        Gdip.Start();
        nint image;
        if (Gdip.GdipCreateBitmapFromHBITMAP(bitmap, 0, &image) != 0) return;
        var png = new Guid("557cf406-1a04-11d3-9a73-0000f81ef32e");
        fixed (char* p = path) Gdip.GdipSaveImageToFile(image, p, &png, null);
        Gdip.GdipDisposeImage(image);
    }

    public void Dispose()
    {
        if (Handle != 0) Gdip.GdipDisposeImage(Handle);
        Handle = 0;
    }
}

static unsafe partial class Gdip
{
    const string L = "gdiplus";
    struct Input { public uint Version; public nint Debug; public int NoThread, NoCodecs; }
    [LibraryImport(L)] private static partial int GdiplusStartup(nint* token, Input* input, void* output);
    [LibraryImport(L)] public static partial int GdipCreateFromHDC(nint dc, nint* g);
    [LibraryImport(L)] public static partial int GdipDeleteGraphics(nint g);
    [LibraryImport(L)] public static partial int GdipSetSmoothingMode(nint g, int mode);
    [LibraryImport(L)] public static partial int GdipSetPixelOffsetMode(nint g, int mode);
    [LibraryImport(L)] public static partial int GdipSetInterpolationMode(nint g, int mode);
    [LibraryImport(L)] public static partial int GdipCreatePath(int mode, nint* path);
    [LibraryImport(L)] public static partial int GdipDeletePath(nint path);
    [LibraryImport(L)] public static partial int GdipStartPathFigure(nint path);
    [LibraryImport(L)] public static partial int GdipClosePathFigure(nint path);
    [LibraryImport(L)] public static partial int GdipAddPathLine(nint path, float a, float b, float c, float d);
    [LibraryImport(L)] public static partial int GdipAddPathBezier(nint path, float a, float b, float c, float d, float e, float f, float g, float h);
    [LibraryImport(L)] public static partial int GdipAddPathArc(nint path, float x, float y, float w, float h, float from, float sweep);
    [LibraryImport(L)] public static partial int GdipFillPath(nint g, nint brush, nint path);
    [LibraryImport(L)] public static partial int GdipDrawPath(nint g, nint pen, nint path);
    [LibraryImport(L)] public static partial int GdipFillRectangle(nint g, nint brush, float x, float y, float w, float h);
    [LibraryImport(L)] public static partial int GdipDrawLine(nint g, nint pen, float a, float b, float c, float d);
    [LibraryImport(L)] public static partial int GdipCreateSolidFill(uint argb, nint* brush);
    [LibraryImport(L)] public static partial int GdipSetSolidFillColor(nint brush, uint argb);
    [LibraryImport(L)] public static partial int GdipCreatePen1(uint argb, float width, int unit, nint* pen);
    [LibraryImport(L)] public static partial int GdipSetPenColor(nint pen, uint argb);
    [LibraryImport(L)] public static partial int GdipSetPenWidth(nint pen, float width);
    [LibraryImport(L)] public static partial int GdipDeleteBrush(nint b);
    [LibraryImport(L)] public static partial int GdipDeletePen(nint p);
    [LibraryImport(L)] public static partial int GdipTranslateWorldTransform(nint g, float x, float y, int order);
    [LibraryImport(L)] public static partial int GdipScaleWorldTransform(nint g, float x, float y, int order);
    [LibraryImport(L)] public static partial int GdipResetWorldTransform(nint g);
    [LibraryImport(L)] public static partial int GdipSetClipRectI(nint g, int x, int y, int w, int h, int mode);
    [LibraryImport(L)] public static partial int GdipResetClip(nint g);
    [LibraryImport(L)] public static partial int GdipFlush(nint g, int how);
    [LibraryImport(L)] public static partial int GdipCreateBitmapFromStream(nint s, nint* image);
    [LibraryImport(L)] public static partial int GdipCreateBitmapFromHBITMAP(nint bitmap, nint palette, nint* image);
    [LibraryImport(L)] public static partial int GdipSaveImageToFile(nint image, char* path, Guid* encoder, void* how);
    [LibraryImport(L)] public static partial int GdipDisposeImage(nint image);
    [LibraryImport(L)] public static partial int GdipGetImageWidth(nint image, int* w);
    [LibraryImport(L)] public static partial int GdipGetImageHeight(nint image, int* h);
    [LibraryImport(L)] public static partial int GdipDrawImageRectRectI(nint g, nint image, int x, int y, int w, int h, int sx, int sy, int sw, int sh, int unit, nint attributes, nint abort, nint data);
    [LibraryImport(L)] public static partial int GdipCreateImageAttributes(nint* a);
    [LibraryImport(L)] public static partial int GdipSetImageAttributesColorMatrix(nint a, int type, int on, float* matrix, float* gray, int flags);

    static nint _token;
    public static void Start()
    {
        if (_token != 0) return;
        var i = new Input { Version = 1 };
        nint t;
        if (GdiplusStartup(&t, &i, null) == 0) _token = t;
    }
}

/// <summary>A font size and weight. Sizes are pixels at 100%.</summary>
public readonly record struct Font(int Size, int Weight = 400, string? Face = null)
{
    public static readonly Font Normal = new(12), Small = new(11), Strong = new(12, 600), Title = new(20, 600), Large = new(14), LargeStrong = new(14, 600);
}

/// <summary>An off-screen picture of a window. Text goes through Windows' own text drawing, so it is as sharp as in
/// other programs; shapes and icons are drawn as outlines, so they are sharp at every scaling.</summary>
public sealed unsafe class Canvas : IDisposable
{
    nint _dc, _bitmap, _old, _g, _brush, _pen, _faded;
    readonly Dictionary<Font, nint> _fonts = [];
    readonly Dictionary<(string, Font), int> _widths = [];
    static readonly Dictionary<string, (int Box, nint Path)> IconPaths = [];
    readonly Stack<Rect> _clips = [];

    public int Width { get; private set; }
    public int Height { get; private set; }
    public float Scale { get; private set; } = 1;
    public nint Dc => _dc;

    public Canvas()
    {
        Gdip.Start();
        _dc = Win.CreateCompatibleDC(0);
        nint o;
        Gdip.GdipCreateSolidFill(0, &o);
        _brush = o;
        Gdip.GdipCreatePen1(0, 1, 2, &o);
        _pen = o;
    }

    public void Resize(int w, int h, float scale)
    {
        if (scale != Scale)
        {
            Scale = scale;
            foreach (var f in _fonts.Values) Win.DeleteObject(f);
            _fonts.Clear();
            _widths.Clear();
        }
        w = Math.Max(1, w);
        h = Math.Max(1, h);
        if (w == Width && h == Height) return;
        // Grow in steps, so dragging an edge does not make a new picture for every pixel.
        (Width, Height) = (w, h);
        if (_bitmap != 0 && w <= _room.W && h <= _room.H && w * 2 > _room.W && h * 2 > _room.H) return;
        _room = new() { W = (w + 127) & ~127, H = (h + 63) & ~63 };
        if (_g != 0) Gdip.GdipDeleteGraphics(_g);
        var info = new Win.BitmapInfo { Size = 40, Width = _room.W, Height = -_room.H, Planes = 1, Bits = 32 };
        void* bits;
        var bitmap = Win.CreateDIBSection(_dc, &info, 0, &bits, 0, 0);
        var was = Win.SelectObject(_dc, bitmap);
        if (_bitmap == 0) _old = was; else Win.DeleteObject(_bitmap);
        _bitmap = bitmap;
        Win.SetBkMode(_dc, 1);
        nint g;
        Gdip.GdipCreateFromHDC(_dc, &g);
        _g = g;
        Gdip.GdipSetSmoothingMode(g, 4);
        Gdip.GdipSetPixelOffsetMode(g, 4);
        Gdip.GdipSetInterpolationMode(g, 7);
    }

    Size _room;

    public int S(double v) => (int)Math.Round(v * Scale);

    public void Show(nint dc, Rect r)
    {
        Gdip.GdipFlush(_g, 1);
        Win.BitBlt(dc, r.Left, r.Top, r.Width, r.Height, _dc, r.Left, r.Top, 0x00CC0020);
    }

    public void Save(string path)
    {
        Gdip.GdipFlush(_g, 1);
        Win.GdiFlush();
        Win.SelectObject(_dc, _old);
        Picture.Save(_bitmap, path);
        Win.SelectObject(_dc, _bitmap);
    }

    // -- shapes ---------------------------------------------------------------------------------------

    static uint Bgr(uint argb) => ((argb & 0xFF) << 16) | (argb & 0xFF00) | ((argb >> 16) & 0xFF);

    public void Fill(Rect r, uint color)
    {
        if (r.Empty || color >> 24 == 0) return;
        Gdip.GdipSetSolidFillColor(_brush, color);
        Gdip.GdipFillRectangle(_g, _brush, r.Left, r.Top, r.Width, r.Height);
    }

    nint Path(Rect r, float inset, float tl, float tr, float br, float bl)
    {
        float l = r.Left + inset, t = r.Top + inset, w = r.Width - 2 * inset, h = r.Height - 2 * inset;
        nint made;
        Gdip.GdipCreatePath(0, &made);
        var p = made;
        void Corner(float radius, float x, float y, float from)
        {
            if (radius <= 0) Gdip.GdipAddPathLine(p, x, y, x, y);
            else Gdip.GdipAddPathArc(p, from is 180 or 90 ? x : x - 2 * radius, from is 180 or 270 ? y : y - 2 * radius, 2 * radius, 2 * radius, from, 90);
        }
        Corner(tl, l, t, 180);
        Corner(tr, l + w, t, 270);
        Corner(br, l + w, t + h, 0);
        Corner(bl, l, t + h, 90);
        Gdip.GdipClosePathFigure(p);
        return p;
    }

    /// <summary>A box with round corners, filled, outlined or both.</summary>
    public void Round(Rect r, double radius, uint fill, uint line = 0, double thick = 1, bool topOnly = false)
    {
        if (r.Empty) return;
        var q = (float)radius * Scale;
        q = Math.Min(q, Math.Min(r.Width, r.Height) / 2f);
        if (fill >> 24 != 0)
        {
            var p = Path(r, 0, q, q, topOnly ? 0 : q, topOnly ? 0 : q);
            Gdip.GdipSetSolidFillColor(_brush, fill);
            Gdip.GdipFillPath(_g, _brush, p);
            Gdip.GdipDeletePath(p);
        }
        if (line >> 24 != 0)
        {
            var width = Math.Max(1, (float)Math.Floor(thick * Scale));
            var p = Path(r, width / 2, Math.Max(0, q - width / 2), Math.Max(0, q - width / 2), topOnly ? 0 : Math.Max(0, q - width / 2), topOnly ? 0 : Math.Max(0, q - width / 2));
            Gdip.GdipSetPenColor(_pen, line);
            Gdip.GdipSetPenWidth(_pen, width);
            Gdip.GdipDrawPath(_g, _pen, p);
            Gdip.GdipDeletePath(p);
        }
    }

    public void Line(float x1, float y1, float x2, float y2, uint color, float width = 1)
    {
        Gdip.GdipSetPenColor(_pen, color);
        Gdip.GdipSetPenWidth(_pen, width);
        Gdip.GdipDrawLine(_g, _pen, x1, y1, x2, y2);
    }

    /// <summary>A box of one line, sharp at every scaling.</summary>
    public void Outline(Rect r, uint color, float width)
    {
        var w = (int)width;
        Fill(Rect.At(r.Left, r.Top, r.Width, w), color);
        Fill(Rect.At(r.Left, r.Bottom - w, r.Width, w), color);
        Fill(new(r.Left, r.Top + w, r.Left + w, r.Bottom - w), color);
        Fill(new(r.Right - w, r.Top + w, r.Right, r.Bottom - w), color);
    }

    /// <summary>Part of a circle, for something that is loading.</summary>
    public void Arc(Rect r, float from, float sweep, uint color, float width)
    {
        nint p;
        Gdip.GdipCreatePath(0, &p);
        Gdip.GdipAddPathArc(p, r.Left, r.Top, r.Width, r.Height, from, sweep);
        Gdip.GdipSetPenColor(_pen, color);
        Gdip.GdipSetPenWidth(_pen, width);
        Gdip.GdipDrawPath(_g, _pen, p);
        Gdip.GdipDeletePath(p);
    }

    static (int, nint) IconPath(string name)
    {
        if (IconPaths.TryGetValue(name, out var got)) return got;
        var (box, text) = Icons.Get(name);
        nint p;
        Gdip.GdipCreatePath(1, &p);
        float x = 0, y = 0;
        Span<float> v = stackalloc float[6];
        foreach (var part in text.AsSpan().Split(' '))
        {
            var s = text.AsSpan()[part];
            var c = s[0];
            var n = 0;
            if (s.Length > 1)
                foreach (var num in s[1..].Split(',')) v[n++] = float.Parse(s[1..][num], CultureInfo.InvariantCulture);
            switch (c)
            {
                case 'M': Gdip.GdipStartPathFigure(p); (x, y) = (v[0], v[1]); break;
                case 'L': Gdip.GdipAddPathLine(p, x, y, v[0], v[1]); (x, y) = (v[0], v[1]); break;
                case 'C': Gdip.GdipAddPathBezier(p, x, y, v[0], v[1], v[2], v[3], v[4], v[5]); (x, y) = (v[4], v[5]); break;
                case 'Z': Gdip.GdipClosePathFigure(p); break;
            }
        }
        return IconPaths[name] = (box, p);
    }

    /// <summary>An icon in the middle of a box, at its own size unless another is given.</summary>
    public void Icon(string name, Rect box, uint color, double size = 0)
    {
        var (units, path) = IconPath(name);
        var px = (float)Math.Round((size > 0 ? size : units) * Scale);
        var k = px / units;
        Gdip.GdipTranslateWorldTransform(_g, (float)Math.Floor(box.Left + (box.Width - px) / 2f), (float)Math.Floor(box.Top + (box.Height - px) / 2f), 1);
        Gdip.GdipScaleWorldTransform(_g, k, k, 0);
        Gdip.GdipSetSolidFillColor(_brush, color);
        Gdip.GdipFillPath(_g, _brush, path);
        Gdip.GdipResetWorldTransform(_g);
    }

    /// <summary>The program's own icon, from the picture in it that is made for this size.</summary>
    public void Logo(Rect r)
    {
        var icon = Win.LoadImageW(Win.Instance, 32512, 1, r.Width, r.Height, 0);
        if (icon == 0) return;
        Gdip.GdipFlush(_g, 1);
        Win.DrawIconEx(_dc, r.Left, r.Top, icon, r.Width, r.Height, 0, 0, 3);
        Win.DestroyIcon(icon);
    }

    public void Image(Picture p, Rect r, bool faded = false)
    {
        if (p.Handle == 0) return;
        nint attributes = 0;
        if (faded)
        {
            if (_faded == 0)
            {
                // Grey, and half as strong.
                float* m = stackalloc float[25];
                new Span<float>(m, 25).Clear();
                for (var i = 0; i < 3; i++) (m[i], m[5 + i], m[10 + i]) = (.3f, .59f, .11f);
                m[18] = .5f;
                m[24] = 1;
                nint a;
                Gdip.GdipCreateImageAttributes(&a);
                Gdip.GdipSetImageAttributesColorMatrix(a, 0, 1, m, null, 0);
                _faded = a;
            }
            attributes = _faded;
        }
        Gdip.GdipDrawImageRectRectI(_g, p.Handle, r.Left, r.Top, r.Width, r.Height, 0, 0, p.Width, p.Height, 2, attributes, 0, 0);
    }

    // -- text -------------------------------------------------------------------------------------------

    public nint FontHandle(Font f)
    {
        if (_fonts.TryGetValue(f, out var h)) return h;
        var l = new Win.LogFont { Height = -(int)Math.Round(f.Size * Scale), Weight = f.Weight, CharSet = 1, Quality = 5 };
        (f.Face ?? "Segoe UI").CopyTo(new Span<char>(l.Face, 31));
        return _fonts[f] = Win.CreateFontIndirectW(&l);
    }

    public int Measure(string s, Font f)
    {
        if (s.Length == 0) return 0;
        if (_widths.TryGetValue((s, f), out var w)) return w;
        if (_widths.Count > 2000) _widths.Clear();
        Win.SelectObject(_dc, FontHandle(f));
        Size z;
        fixed (char* p = s) Win.GetTextExtentPoint32W(_dc, p, s.Length, &z);
        return _widths[(s, f)] = z.W;
    }

    public int LineHeight(Font f)
    {
        Win.SelectObject(_dc, FontHandle(f));
        Win.TextMetric t;
        Win.GetTextMetricsW(_dc, &t);
        return t.Height;
    }

    /// <summary>One line of text, in the middle of the box from top to bottom. Too long ends in an ellipsis.</summary>
    public void Text(string s, Rect r, Font f, uint color, Align align = Align.Left)
    {
        if (s.Length == 0 || r.Empty) return;
        Gdip.GdipFlush(_g, 1);
        Win.SelectObject(_dc, FontHandle(f));
        Win.SetTextColor(_dc, Bgr(color));
        const uint oneLine = 0x20 | 0x4 | 0x800 | 0x8000; // single line, middle, no prefix, ellipsis
        fixed (char* p = s) Win.DrawTextW(_dc, p, s.Length, &r, oneLine | align switch { Align.Center => 1u, Align.Right => 2u, _ => 0u });
    }

    /// <summary>A path on one line. When it is too long the middle goes, and the name at the end stays readable.</summary>
    public void Path(string s, Rect r, Font f, uint color)
    {
        if (s.Length == 0 || r.Empty) return;
        Gdip.GdipFlush(_g, 1);
        Win.SelectObject(_dc, FontHandle(f));
        Win.SetTextColor(_dc, Bgr(color));
        fixed (char* p = s) Win.DrawTextW(_dc, p, s.Length, &r, 0x20u | 0x800 | 0x4 | 0x4000);
    }

    /// <summary>Text over several lines. Returns the height it takes; with <paramref name="draw"/> off it only measures.</summary>
    public int Paragraph(string s, Rect r, Font f, uint color, bool draw = true)
    {
        if (s.Length == 0) return 0;
        Gdip.GdipFlush(_g, 1);
        Win.SelectObject(_dc, FontHandle(f));
        Win.SetTextColor(_dc, Bgr(color));
        var z = r;
        fixed (char* p = s) Win.DrawTextW(_dc, p, s.Length, &z, 0x10u | 0x800 | 0x400); // wrap, no prefix, measure
        if (draw) fixed (char* p = s) Win.DrawTextW(_dc, p, s.Length, &r, 0x10u | 0x800);
        return z.Bottom - r.Top;
    }

    // -- clipping ------------------------------------------------------------------------------------------

    public void Clip(Rect r)
    {
        if (_clips.TryPeek(out var o)) r = new(Math.Max(r.Left, o.Left), Math.Max(r.Top, o.Top), Math.Min(r.Right, o.Right), Math.Min(r.Bottom, o.Bottom));
        if (r.Empty) r = new(0, 0, 0, 0);
        _clips.Push(r);
        Win.SaveDC(_dc);
        Win.IntersectClipRect(_dc, r.Left, r.Top, r.Right, r.Bottom);
        Clipped();
    }

    public void Unclip()
    {
        _clips.Pop();
        Gdip.GdipFlush(_g, 1);
        Win.RestoreDC(_dc, -1);
        Clipped();
    }

    void Clipped()
    {
        Gdip.GdipFlush(_g, 1);
        if (_clips.TryPeek(out var r)) Gdip.GdipSetClipRectI(_g, r.Left, r.Top, r.Width, r.Height, 0);
        else Gdip.GdipResetClip(_g);
    }

    public void Dispose()
    {
        foreach (var f in _fonts.Values) Win.DeleteObject(f);
        _fonts.Clear();
        if (_g != 0) Gdip.GdipDeleteGraphics(_g);
        Gdip.GdipDeleteBrush(_brush);
        Gdip.GdipDeletePen(_pen);
        if (_bitmap != 0)
        {
            Win.SelectObject(_dc, _old);
            Win.DeleteObject(_bitmap);
        }
        Win.DeleteDC(_dc);
        _dc = _bitmap = _g = _brush = _pen = 0;
    }
}
