using Bebrow.Kit;

namespace Bebrow;

/// <summary>Minimise, maximise, close: drawn like Windows draws them.</summary>
sealed class CaptionButton : Element
{
    readonly int _kind; // 0 minimise, 1 maximise, 2 close

    public CaptionButton(int kind, string name, Action clicked) => (_kind, Name, Tip, Clicked, Role) = (kind, name, name, clicked, Role.Button);

    public override void Paint(Canvas c, Palette p)
    {
        var ink = p.Ink;
        if (Hot || Down)
        {
            if (_kind == 2) { c.Fill(Box, Down ? 0xFFB22A1Bu : 0xFFC42B1Cu); ink = 0xFFFFFFFF; }
            else c.Fill(Box, Down ? p.Press : p.Hover);
        }
        else if (Surface is MainWindow { Lit: false }) ink = p.Faint;
        var r = Box.Middle(c.S(10), c.S(10));
        var w = Math.Max(1f, (float)Math.Floor(c.Scale));
        float l = r.Left + w / 2, t = r.Top + w / 2, rt = r.Right - w / 2, b = r.Bottom - w / 2;
        switch (_kind)
        {
            case 0: c.Fill(Rect.At(r.Left, r.Top + r.Height / 2, r.Width, (int)w), ink); break;
            case 1 when Win.IsZoomed(Surface!.Hwnd) != 0:
                var d = c.S(2);
                c.Outline(new(r.Left, r.Top + d, r.Right - d, r.Bottom), ink, w);
                c.Line(l + d, t, rt, t, ink, w);
                c.Line(rt, t, rt, b - d, ink, w);
                break;
            case 1: c.Outline(r, ink, w); break;
            default:
                c.Line(l, t, rt, b, ink, w + .1f);
                c.Line(rt, t, l, b, ink, w + .1f);
                break;
        }
    }
}

/// <summary>The button that says what all tabs cost together.</summary>
sealed class MeterButton : TextButton
{
    public MeterButton(Action clicked) : base("", clicked) => (Tip, Keys) = ("What tabs cost", "Shift+Esc");
    public string Figure = "";

    public void Show(string figure)
    {
        if (Figure == figure) return;
        Figure = figure;
        Name = $"What tabs cost: {figure}";
        Redraw();
    }

    public override void Paint(Canvas c, Palette p)
    {
        if (Down || Expanded == true) c.Round(Box, Sizes.Radius, p.Press);
        else if (Hot) c.Round(Box, Sizes.Radius, p.Hover);
        c.Text(Figure, Box, Font.Normal, p.Ink, Align.Center);
        PaintFocus(c, p);
    }
}

/// <summary>A line under the toolbar with a message or a question. It pushes the page down, so nothing is covered.</summary>
sealed class InfoBar : Element
{
    readonly MainWindow _w;
    readonly Label _text;
    readonly IconButton _close;
    readonly List<TextButton> _buttons = [];
    public Action? Dismissed;

    public InfoBar(MainWindow w)
    {
        (_w, Visible, Role) = (w, false, Role.Alert);
        _text = Add(new Label("") { Wrap = true });
        _close = Add(new IconButton("close", "Close message", "", () => { var d = Dismissed; Hide(); d?.Invoke(); }) { Size = 12, Quiet = true });
    }

    public bool Showing_ => Visible;

    public void Ask(string text, (string Text, Action Run)[] buttons, Action? dismissed = null)
    {
        foreach (var b in _buttons) Remove(b);
        _buttons.Clear();
        Name = _text.Name = text;
        foreach (var (t, run) in buttons) _buttons.Add(Add(new TextButton(t, run)));
        Dismissed = dismissed;
        Visible = true;
        _w.Arrange();
        _w.Announce(text + ". " + string.Join(", ", buttons.Select(b => b.Text)));
    }

    public void Hide()
    {
        if (!Visible) return;
        Visible = false;
        Dismissed = null;
        _w.Arrange();
    }

    int Buttons(Canvas c) => _buttons.Sum(b => b.Wants(c) + c.S(8));

    public int Wants(Canvas c, int width)
    {
        if (!Visible) return 0;
        var text = width - c.S(14 + 40) - Buttons(c);
        return text < c.S(220) ? c.S(20) + _text.HeightFor(c, width - c.S(54)) + c.S(40) : Math.Max(c.S(44), _text.HeightFor(c, text) + c.S(20));
    }

    public void Place(Canvas c, Rect box)
    {
        Box = box;
        if (box.Empty) return;
        _close.Box = Rect.At(box.Right - c.S(36), box.Top + c.S(8), c.S(28), c.S(28));
        var buttons = Buttons(c);
        var beside = box.Width - c.S(54) - buttons >= c.S(220);
        var right = _close.Box.Left - c.S(4);
        var x = beside ? right - buttons : box.Left + c.S(14);
        var y = beside ? box.Top + (box.Height - c.S(30)) / 2 : box.Bottom - c.S(38);
        foreach (var b in _buttons)
        {
            var w = b.Wants(c);
            b.Box = Rect.At(x, y, w, c.S(30));
            x += w + c.S(8);
        }
        var h = _text.HeightFor(c, beside ? right - buttons - box.Left - c.S(14) : box.Width - c.S(54));
        _text.Box = Rect.At(box.Left + c.S(14), beside ? box.Top + (box.Height - h) / 2 : box.Top + c.S(12), beside ? right - buttons - box.Left - c.S(22) : box.Width - c.S(54), h);
    }

    public override void Paint(Canvas c, Palette p)
    {
        c.Fill(Box, p.Surface);
        c.Fill(new(Box.Left, Box.Bottom - 1, Box.Right, Box.Bottom), p.Line);
    }
}

/// <summary>A short message at the bottom of the page that goes away by itself.</summary>
sealed class Toast(MainWindow w)
{
    sealed class Bubble : Floating
    {
        readonly Label _text;
        readonly TextButton? _button;
        readonly IconButton? _close;
        public Bubble(MainWindow w, string text, string action, Action? run, Action close, bool stays) : base(w, false)
        {
            NoTips = true;
            Root.Role = Role.Alert;
            _text = Root.Add(new Label(text) { Wrap = true });
            if (action.Length > 0) _button = Root.Add(new TextButton(action, () => { close(); run?.Invoke(); }) { Plain = true });
            if (stays) _close = Root.Add(new IconButton("close", "Close message", "", close) { Size = 12, Quiet = true });
        }

        int Buttons => (_button is { } b ? b.Wants(Canvas) + S(6) : 0) + (_close is null ? 0 : S(32));

        public void Place(Rect area)
        {
            Canvas.Resize(1, 1, Dpi / 96f);
            var b = Buttons;
            var most = Math.Min(S(560), area.Width - S(32));
            var text = Math.Min(Canvas.Measure(_text.Name, Font.Normal) + 1, most - b - S(32));
            var h = Math.Max(S(40), _text.HeightFor(Canvas, text) + S(22));
            var width = text + S(28) + b;
            ShowAt(area.Left + (area.Width - width) / 2, area.Bottom - h - S(20), width, h, false);
        }

        protected override void Layout(int width, int height)
        {
            base.Layout(width, height);
            var b = Buttons;
            var h = _text.HeightFor(Canvas, width - S(28) - b);
            _text.Box = Rect.At(S(14), (height - h) / 2, width - S(28) - b, h);
            var right = width - S(6);
            if (_close is not null) { _close.Box = Rect.At(right - S(28), (height - S(28)) / 2, S(28), S(28)); right -= S(32); }
            if (_button is not null) _button.Box = Rect.At(right - _button.Wants(Canvas), (height - S(30)) / 2, _button.Wants(Canvas), S(30));
        }
    }

    Bubble? _now;
    Later.Timer? _timer;
    /// <summary>The last message, for the tests.</summary>
    public string Text { get; private set; } = "";
    public string Action { get; private set; } = "";
    Action? _run;

    public void Say(string text, string action = "", Action? run = null, double seconds = 5)
    {
        Hide();
        if (w.Hwnd == 0 || !w.Shown || Win.IsIconic(w.Hwnd) != 0) return;
        (Text, Action, _run) = (text, action, run);
        // Some people need longer to read, or to reach the button.
        var time = w.Browser.Settings.Text("message_time");
        _now = new(w, text, action, run, Hide, time == "stay");
        _now.Place(w.ToScreen(w.Area));
        w.Announce(action.Length > 0 ? $"{text}. {action}" : text);
        if (time != "stay") _timer = Later.After((int)(seconds * (time == "long" ? 3000 : 1000)), Hide);
    }

    public void Press() { var r = _run; Hide(); r?.Invoke(); }

    public void Hide()
    {
        _timer?.Dispose();
        _now?.Close();
        (_now, _run) = (null, null);
    }

    public void Follow() { if (_now is not null) _now.Place(w.ToScreen(w.Area)); }
    public Surface? Shown => _now;
}

/// <summary>The address of the link under the mouse, in the corner of the page.</summary>
sealed class StatusLine(MainWindow w)
{
    sealed class Line : Floating
    {
        public string Text = "";
        public Line(MainWindow w) : base(w, false) => NoTips = true;
        public void Place(Rect area)
        {
            Canvas.Resize(1, 1, Dpi / 96f);
            var width = Math.Min(Canvas.Measure(Text, Font.Small) + S(18), Math.Min(S(620), area.Width * 2 / 3));
            // Out of the way when the mouse is there.
            var at = Pointer();
            var h = S(24);
            var under = at.Y > area.Bottom - h - S(30) && at.X < area.Left + width + S(30);
            ShowAt(under ? area.Right - width - S(2) : area.Left + S(2), area.Bottom - h - S(2), width, h, false);
        }
        static unsafe Point Pointer() { Point p; Win.GetCursorPos(&p); return p; }
        protected override void Draw(Rect area)
        {
            base.Draw(area);
            Canvas.Text(Text, Client.Shrink(S(9), 0), Font.Small, Look.Soft);
        }
    }

    Line? _line;
    Later.Timer? _wait;
    public string Text { get; private set; } = "";

    public void Show(string text)
    {
        if (text == Text) return;
        Text = text;
        _wait?.Dispose();
        _wait = Later.After(text.Length == 0 ? 120 : _line is null ? 250 : 1, () =>
        {
            if (Text.Length == 0 || !w.Active) { Hide(); return; }
            _line ??= new(w);
            _line.Text = Address.Display(Text);
            _line.Place(w.ToScreen(w.Area));
            _line.Redraw();
        });
    }

    public void Hide()
    {
        _wait?.Dispose();
        _line?.Close();
        (_line, Text) = (null, "");
    }
}

/// <summary>Finding text in a page.</summary>
sealed class FindBar : Floating
{
    readonly MainWindow _w;
    readonly Label _count;
    readonly IconButton _up, _down, _close;
    public TextBox Box { get; }

    public FindBar(MainWindow w, string text) : base(w, true)
    {
        _w = w;
        Root.Name = "Find in page";
        Box = Root.Add(new TextBox("Find in page") { Hint = "Find in page", Framed = false, Text = text });
        _count = Root.Add(new Label("", Font.Small, true) { Align = Align.Right });
        _up = Root.Add(new IconButton("chevron-up", "Previous", "Shift+Enter", () => Search(true)) { Size = 12 });
        _down = Root.Add(new IconButton("chevron-down", "Next", "Enter", () => Search(false)) { Size = 12 });
        _close = Root.Add(new IconButton("close", "Close", "Esc", () => w.CloseFind()) { Size = 12 });
        var calm = new Later.Calm(150, () => { if (Hwnd != 0) w.FindText(Box.Text, false, true); });
        Box.Changed = _ => calm.Ask(true);
        Box.Entered = () => Search(Win.Shift);
        Box.Escaped = () => w.CloseFind();
        Place();
        Focus(Box);
        Box.SelectAll();
        if (text.Length > 0) w.FindText(text, false, true);
    }

    void Search(bool back) => _w.FindText(Box.Text, back, false);

    public void Place()
    {
        var a = _w.ToScreen(_w.Sought is { InSide: true } ? _w.Sidebar.PageBox : _w.Current is { } t ? _w.Half(t) : _w.Area);
        ShowAt(a.Right - S(360) - S(18), a.Top + S(6), S(360), S(44), true);
    }

    protected override void Layout(int width, int height)
    {
        base.Layout(width, height);
        int x = width - S(6), y = (height - S(30)) / 2;
        foreach (var b in (IconButton[])[_close, _down, _up])
        {
            x -= S(30);
            b.Box = Rect.At(x, y, S(30), S(30));
        }
        _count.Box = new(x - S(70), 0, x - S(6), height);
        Box.Place(Canvas, new(S(4), y, x - S(72), y + S(30)));
    }

    public void Result(int which, int of)
    {
        _count.Name = Box.Text.Length == 0 ? "" : of == 0 ? "No match" : $"{which} of {of}";
        _count.Color = p => of == 0 ? p.Danger : p.Soft;
        Redraw();
        if (_count.Name.Length > 0) Announce(_count.Name);
    }

    public override bool Shortcut(int vk)
    {
        if (vk == 0x72 || (Win.Ctrl && vk == 'G')) { Search(Win.Shift); return true; }
        if (vk == 0x1B) { _w.CloseFind(); return true; }
        return _w.Shortcut(vk);
    }

    protected override uint Background => Look.Popup;
}
