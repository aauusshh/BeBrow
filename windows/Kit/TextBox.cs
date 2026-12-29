using System.Runtime.InteropServices;

namespace Bebrow.Kit;

/// <summary>A field to type in. The typing is done by Windows' own edit control, so every keyboard, input method and
/// screen reader works with it; BeBrow draws the frame around it.</summary>
public unsafe class TextBox : Element
{
    static readonly Dictionary<nint, TextBox> Fields = [];
    static readonly delegate* unmanaged[Stdcall]<nint, uint, nuint, nint, nint> Proc = &OnEdit;

    public nint Edit { get; private set; }
    public string Hint = "";
    public bool Password, Framed = true;
    public Font Font = Font.Normal;
    public Action<string>? Changed;
    public Action? Entered, Escaped;
    /// <summary>Keys before the field sees them. True when dealt with.</summary>
    public Func<int, bool>? KeyFirst;
    public Action<bool>? FocusMoved;
    /// <summary>The mouse button came up in the field.</summary>
    public Action? ClickedIn;
    nint _was, _brush;
    uint _brushColor;
    bool _quiet;

    public TextBox(string name)
    {
        (Name, Focusable, Tip) = (name, true, "");
    }

    public string Text
    {
        get => Edit == 0 ? _early : Win.TextOf(Edit);
        set
        {
            if (Edit == 0) { _early = value; return; }
            if (Text == value) return;
            _quiet = true;
            Win.SetWindowTextW(Edit, value);
            _quiet = false;
        }
    }

    string _early = "";

    public bool HasFocus => Edit != 0 && Win.GetFocus() == Edit;

    void Make()
    {
        var s = Surface!;
        // 0x80 scrolls sideways. 0x4 is the kind for several lines, in which Windows does not hide what is typed: never for a password.
        var style = Win.WsChild | Win.WsVisible | Win.WsClipSiblings | 0x80 | (Password ? 0x20u : 0x4);
        Edit = Win.CreateWindowExW(0, "EDIT", _early, style, 0, 0, 10, 10, s.Hwnd, 0, Win.Instance, 0);
        Fields[Edit] = this;
        _was = Win.SetWindowLongPtrW(Edit, -4, (nint)Proc);
        Win.SendMessageW(Edit, 0xC5, 0x7FFF, 0); // room for long addresses
        Naming.Set(Edit, Name);
    }

    /// <summary>Puts the edit control into the box. Call from Layout.</summary>
    public void Place(Canvas c, Rect box, int left = 10, int right = 10)
    {
        Box = box;
        if (Edit == 0) Make();
        Win.SendMessageW(Edit, 0x30, (nuint)c.FontHandle(Font), 0);
        var h = c.LineHeight(Font);
        var y = box.Top + (box.Height - h) / 2;
        Win.SetWindowPos(Edit, 0, box.Left + c.S(left), y, Math.Max(1, box.Width - c.S(left + right)), h, 0x14);
        Win.SendMessageW(Edit, 0xD3, 3, 0);
    }

    public void ShowEdit(bool on)
    {
        if (Edit != 0) Win.ShowWindow(Edit, on ? 5 : 0);
    }

    public void TakeFocus()
    {
        if (Edit == 0) return;
        ShowEdit(true);
        Win.SetFocus(Edit);
    }

    public void SelectAll() => Win.SendMessageW(Edit, 0xB1, 0, -1);
    /// <summary>Adds an ending to what was typed and marks it, so that the next key replaces it.</summary>
    public void Complete(string ending)
    {
        var typed = Text;
        Text = typed + ending;
        Win.SendMessageW(Edit, 0xB1, (nuint)typed.Length, typed.Length + ending.Length);
    }

    bool CaretAtEnd()
    {
        int a, b;
        Win.SendMessageW(Edit, 0xB0, (nuint)(&a), (nint)(&b));
        return a == b && b == Text.Length;
    }

    /// <summary>True when the last change was typing at the end, not deleting or changing the middle.</summary>
    public bool Extends(string before) => Text.Length > before.Length && Text.StartsWith(before, StringComparison.Ordinal) && CaretAtEnd();

    public void CaretToEnd() => Win.SendMessageW(Edit, 0xB1, (nuint)Text.Length, Text.Length);

    public override void Pressed(int x, int y)
    {
        TakeFocus();
        CaretToEnd();
    }

    public override void Paint(Canvas c, Palette p)
    {
        if (!Framed) return;
        c.Round(Box, Sizes.Radius, p.Field, HasFocus ? p.Accent : Hot ? p.Soft : p.FieldLine, HasFocus ? 2 : 1);
    }

    protected override void Gone()
    {
        base.Gone();
        if (Edit != 0) Win.DestroyWindow(Edit);
    }

    /// <summary>The window passes WM_CTLCOLOREDIT and WM_COMMAND on to here.</summary>
    public static nint? Answer(Surface s, uint m, nuint w, nint l)
    {
        if (!Fields.TryGetValue(l, out var box)) return null;
        if (m is 0x0133 or 0x0138)
        {
            var p = s.Look;
            static uint Bgr(uint c) => ((c & 0xFF) << 16) | (c & 0xFF00) | ((c >> 16) & 0xFF);
            Win.SetTextColor((nint)w, Bgr(p.Ink));
            Win.SetBkColor((nint)w, Bgr(p.Field));
            if (box._brush == 0 || box._brushColor != p.Field)
            {
                if (box._brush != 0) Win.DeleteObject(box._brush);
                box._brush = Win.CreateSolidBrush(Bgr(p.Field));
                box._brushColor = p.Field;
            }
            return box._brush;
        }
        if (m == 0x0111 && (w >> 16) == 0x0300 && !box._quiet)
        {
            box.Changed?.Invoke(box.Text);
            if (box.Hint.Length > 0) Win.InvalidateRect(box.Edit, null, 1);
        }
        return 0;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(System.Runtime.CompilerServices.CallConvStdcall)])]
    static nint OnEdit(nint h, uint m, nuint w, nint l)
    {
        if (!Fields.TryGetValue(h, out var box)) return Win.DefWindowProcW(h, m, w, l);
        try
        {
            if (box.Handle(m, w, l) is { } done) return done;
        }
        catch (Exception e) { Surface.Crash(e); }
        var was = box._was;
        var r = Win.CallWindowProcW(was, h, m, w, l);
        if (m == 0x82)
        {
            Fields.Remove(h);
            if (box._brush != 0) Win.DeleteObject(box._brush);
            (box.Edit, box._brush) = (0, 0);
        }
        if (m == 0x0F && box.Hint.Length > 0 && Win.GetWindowTextLengthW(h) == 0) box.PaintHint();
        return r;
    }

    void PaintHint()
    {
        if (Surface is not { } s) return;
        var dc = Win.GetDC(Edit);
        Win.SelectObject(dc, s.Canvas.FontHandle(Font));
        Win.SetBkMode(dc, 1);
        var c = s.Look.Soft;
        Win.SetTextColor(dc, ((c & 0xFF) << 16) | (c & 0xFF00) | ((c >> 16) & 0xFF));
        Rect r;
        Win.GetClientRect(Edit, &r);
        r.Left += 1;
        fixed (char* p = Hint) Win.DrawTextW(dc, p, Hint.Length, &r, 0x8824);
        Win.ReleaseDC(Edit, dc);
    }

    nint? Handle(uint m, nuint w, nint l)
    {
        switch (m)
        {
            case 0x0007 or 0x0008:
                if (m == 7 && Surface is { } s && s.FocusElement != this) s.Focus(this);
                Later.Run(() => { FocusMoved?.Invoke(HasFocus); Surface?.Redraw(Box); });
                return null;
            case 0x0202:
                Later.Run(() => ClickedIn?.Invoke());
                return null;
            case 0x0100:
                var vk = (int)w;
                if (KeyFirst?.Invoke(vk) == true) return 0;
                if (vk == 0x0D && Entered is not null) { Entered(); return 0; }
                if (vk == 0x1B && Escaped is not null) { Escaped(); return 0; }
                if (vk == 0x09 && !Win.Ctrl) { Surface?.Step(Win.Shift); return 0; }
                if (Win.Ctrl && !Win.Shift && vk == 'A') { SelectAll(); return 0; }
                if (Win.Ctrl && vk == 0x08) { DeleteWord(); return 0; }
                return Surface is { } own && own.Shortcut(vk) ? 0 : null;
            case 0x0104:
                return Surface is { } o && o.Shortcut((int)w) ? 0 : null;
            case 0x0102 when w is 0x0D or 0x1B or 0x09 or 0x7F or 1: return 0; // or it beeps
        }
        return null;
    }

    void DeleteWord()
    {
        int a, b;
        Win.SendMessageW(Edit, 0xB0, (nuint)(&a), (nint)(&b));
        if (a == b)
        {
            var t = Password ? new string('x', a) : Text; // where a password has its words is nobody's business
            while (a > 0 && !char.IsLetterOrDigit(t[a - 1])) a--;
            while (a > 0 && char.IsLetterOrDigit(t[a - 1])) a--;
            Win.SendMessageW(Edit, 0xB1, (nuint)a, b);
        }
        fixed (char* empty = "") Win.SendMessageW(Edit, 0xC2, 1, (nint)empty);
    }
}

/// <summary>Gives an edit control the name a screen reader says.</summary>
static unsafe class Naming
{
    static void** _service;

    public static void Set(nint h, string name)
    {
        if (name.Length == 0) return;
        if (_service == null)
        {
            var cls = new Guid("b5f8350b-0548-48b1-a6ee-88bd00b4a5e7");
            var iid = new Guid("6e26e776-04f0-495d-80e4-3330352e3169");
            void* o;
            if (Win.CoCreateInstance(&cls, null, 1, &iid, &o) < 0) return;
            _service = (void**)o;
        }
        var prop = new Guid("608d3df8-8128-4aa7-a428-f55e49267291"); // PROPID_ACC_NAME
        // SetHwndPropStr(hwnd, OBJID_CLIENT, CHILDID_SELF, property, text)
        fixed (char* p = name) ((delegate* unmanaged[Stdcall]<void*, nint, uint, uint, Guid, char*, int>)(*(void***)_service)[7])(_service, h, 0xFFFFFFFC, 0, prop, p);
    }
}
