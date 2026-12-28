namespace Bebrow.Kit;

/// <summary>A window with a title bar, for a question or a form. While it is open the window underneath waits.
/// The contents stand in a column: add elements with <see cref="Put"/> and buttons with <see cref="Button"/>.</summary>
public unsafe class Dialog : Surface
{
    readonly Surface? _owner;
    readonly List<(Element E, int Above, Func<int, int>? Height)> _rows = [];
    readonly List<TextButton> _buttons = [];
    readonly List<TextButton> _left = [];
    public int WidthAt100 = 440;
    public int Margin = 24;
    /// <summary>Called when the window closes in any way.</summary>
    public Action? Closed;
    /// <summary>What Escape and the close button do. Closing, unless something else is set.</summary>
    public Action? Dismissed;
    /// <summary>The main button.</summary>
    public TextButton? Default { get; private set; }
    public bool Minimizes { get; init; }
    protected virtual string ClassName => "BebrowDialog";

    public Dialog(Surface? owner, string title, Palette? look = null)
    {
        (_owner, Title) = (owner, title);
        Look = look ?? owner?.Look ?? Palette.LightLook;
        Root.Name = title;
    }

    public string Title { get; }

    public T Put<T>(T e, int above = 8, Func<int, int>? height = null) where T : Element
    {
        Root.Add(e);
        _rows.Add((e, above, height));
        return e;
    }

    public Label Text(string text, Font? font = null, int above = 8, bool soft = false) => Put(new Label(text, font, soft) { Wrap = true }, above);

    public TextButton Button(string text, Action clicked, bool main = false, bool danger = false, bool left = false)
    {
        var b = Root.Add(new TextButton(text, clicked, main) { Danger = danger });
        (left ? _left : _buttons).Add(b);
        if (main) Default = b;
        return b;
    }

    public void ClearContents()
    {
        Root.Clear();
        _rows.Clear();
        _buttons.Clear();
        _left.Clear();
        Default = null;
    }

    int HeightOf((Element E, int Above, Func<int, int>? Height) r, int width) => r.Height is { } f ? f(width) : r.E switch
    {
        Label l => l.HeightFor(Canvas, width),
        Logo => S(Logo.Size),
        CheckBox { Note.Length: > 0 } b => S(24) + Canvas.Paragraph(b.Note, Rect.At(0, 0, width - S(30), 9999), Font.Small, 0, false),
        CheckBox => S(24),
        TextBox => S(Sizes.Field),
        TextButton => S(Sizes.Field),
        _ => S(24),
    };

    int Wants(int width)
    {
        var h = S(Margin) - S(4);
        foreach (var r in _rows.Where(r => r.E.Visible)) h += S(r.Above) + HeightOf(r, width);
        if (_buttons.Count + _left.Count > 0) h += S(24) + S(32);
        return h + S(Margin);
    }

    /// <summary>The dialog that waits for an answer, if there is one.</summary>
    public static Dialog? Front { get; private set; }

    public void Show()
    {
        Front = this;
        const uint style = Win.WsPopup | Win.WsCaption | Win.WsSysMenu | Win.WsClipChildren;
        Create(ClassName, Title, style | (Minimizes ? 0x20000u : 0), _owner is null ? 0x40000u : 0, _owner?.Hwnd ?? 0, default);
        ApplyLook();
        Fit(true);
        if (_owner is { Hwnd: not 0 } o) Win.EnableWindow(o.Hwnd, 0);
        Win.ShowWindow(Hwnd, 5);
        Win.SetForegroundWindow(Hwnd);
        FocusFirst();
    }

    public void FocusFirst() => Focus(Stops().FirstOrDefault(e => e is TextBox) ?? Default ?? Stops().FirstOrDefault(), false);

    public void ApplyLook()
    {
        var dark = Look.Dark ? 1 : 0;
        Win.DwmSetWindowAttribute(Hwnd, 20, &dark, 4);
    }

    /// <summary>Makes the window as high as its contents, in the middle of its owner.</summary>
    public void Fit(bool center = false)
    {
        if (Hwnd == 0) return;
        Canvas.Resize(1, 1, Dpi / 96f);
        var w = S(WidthAt100);
        var h = Wants(w - 2 * S(Margin));
        var frame = new Rect(0, 0, w, h);
        Win.AdjustWindowRectExForDpi(&frame, Win.WsPopup | Win.WsCaption | Win.WsSysMenu, 0, 0, (uint)Dpi);
        var now = Outside;
        int x = now.Left, y = now.Top;
        if (center)
        {
            var over = _owner is { Hwnd: not 0 } o ? o.Outside : Floating.WorkArea(now);
            (x, y) = (over.Left + (over.Width - frame.Width) / 2, over.Top + Math.Max(0, (over.Height - frame.Height) / 2));
        }
        var work = Floating.WorkArea(Rect.At(x, y, frame.Width, frame.Height));
        x = Math.Clamp(x, work.Left, Math.Max(work.Left, work.Right - frame.Width));
        y = Math.Clamp(y, work.Top, Math.Max(work.Top, work.Bottom - frame.Height));
        Win.SetWindowPos(Hwnd, 0, x, y, frame.Width, frame.Height, 0x14);
        Arrange();
    }

    protected override uint Background => Look.Surface;

    protected override void Layout(int width, int height)
    {
        base.Layout(width, height);
        int m = S(Margin), y = m - S(4), w = width - 2 * m;
        foreach (var r in _rows.Where(r => r.E.Visible))
        {
            y += S(r.Above);
            var h = HeightOf(r, w);
            var box = Rect.At(m, y, w, h);
            if (r.E is TextBox t) t.Place(Canvas, box);
            else if (r.E is Scroller s) s.Arrange(box);
            else if (r.E is TextButton b) b.Box = Rect.At(m - (b.Plain ? S(8) : 0), y, b.Wants(Canvas), h);
            else r.E.Box = box;
            Placed(r.E);
            y += h;
        }
        var x = width - m;
        var bottom = height - m;
        foreach (var b in Enumerable.Reverse(_buttons).Where(b => b.Visible))
        {
            var bw = Math.Max(S(88), b.Wants(Canvas));
            b.Box = Rect.At(x - bw, bottom - S(32), bw, S(32));
            x -= bw + S(8);
        }
        x = m;
        foreach (var b in _left.Where(b => b.Visible))
        {
            var bw = Math.Max(S(88), b.Wants(Canvas));
            b.Box = Rect.At(x, bottom - S(32), bw, S(32));
            x += bw + S(8);
        }
    }

    protected virtual void Placed(Element e) { }

    protected override nint On(uint m, nuint w, nint l)
    {
        if (m == 0x10) { Dismiss(); return 0; }
        if (m == 0x02E0) { var r = base.On(m, w, l); Fit(); return r; }
        return base.On(m, w, l);
    }

    public void Dismiss()
    {
        if (Dismissed is { } d) d(); else Close();
    }

    public override bool Key(int vk)
    {
        if (vk == 0x1B) { Dismiss(); return true; }
        if (vk == 0x0D && FocusElement is null or not (TextButton or CheckBox) && Default is { Enabled: true } b) { b.Click(); return true; }
        return base.Key(vk);
    }

    public override void Close()
    {
        if (Front == this) Front = null;
        if (Hwnd == 0) return;
        if (_owner is { Hwnd: not 0 } o)
        {
            Win.EnableWindow(o.Hwnd, 1);
            Win.SetForegroundWindow(o.Hwnd);
        }
        base.Close();
        Closed?.Invoke();
    }

    /// <summary>A question with buttons. The last button is the main one; Escape means the first.</summary>
    public static Dialog Ask(Surface? owner, string title, string text, string note, (string Text, Action? Run)[] buttons, bool danger = false)
    {
        var d = new Dialog(owner, title);
        d.Text(text, Font.LargeStrong, 0);
        if (note.Length > 0) d.Text(note, soft: false);
        Action? first = null;
        for (var i = 0; i < buttons.Length; i++)
        {
            var run = buttons[i].Run;
            void Go()
            {
                d.Close();
                run?.Invoke();
            }
            if (i == 0) first = Go;
            d.Button(buttons[i].Text, Go, i == buttons.Length - 1, danger && i == buttons.Length - 1);
        }
        d.Dismissed = first;
        d.Show();
        return d;
    }

    public static Dialog Tell(Surface? owner, string title, string text, string note = "", Action? then = null) => Ask(owner, title, text, note, [("OK", then)]);
}
