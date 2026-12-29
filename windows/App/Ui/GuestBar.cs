using Bebrow.Connecting;
using Bebrow.Kit;

namespace Bebrow;

/// <summary>The line that stands over every page a connected app uses. It says who that is and what it does, it stops it, and it
/// is the only place where the app's questions are answered. It pushes the page down, so nothing on a page can cover it.</summary>
sealed class GuestBar : Element
{
    /// <summary>A question that appears under the mouse must not be answered by a click that was meant for something else.</summary>
    public const int Pause = 600;
    const int Most = 1500;

    readonly MainWindow _w;
    readonly Label _text, _title, _quote, _why;
    readonly TextButton _stop, _go;
    readonly List<(string Id, TextButton B)> _buttons = [];
    Guest? _guest;
    Card? _card;

    public GuestBar(MainWindow w)
    {
        (_w, Visible, Role) = (w, false, Role.Group);
        _text = Add(new Label(""));
        _title = Add(new Label("", Font.Strong) { Wrap = true, Visible = false });
        _quote = Add(new Label("") { Wrap = true, Visible = false });
        _why = Add(new Label("", Font.Small, true) { Wrap = true, Visible = false });
        _go = Add(new TextButton("Go on", () => _guest?.GoOn()) { Visible = false });
        _stop = Add(new TextButton("Stop", () => _guest?.Stop()));
    }

    public Guest? Guest => _guest;
    public Card? Card => _card;
    public bool Ready => _buttons.Count > 0 && _buttons.All(b => b.B.Enabled);
    public void Press(string id) => _buttons.First(b => b.Id == id).B.Click();
    public Element? First => !Visible ? null : _card is not null ? _buttons[0].B : _stop.Visible ? _stop : _go;

    /// <summary>Brings the line up to date.</summary>
    /// <param name="beside">The app has the page beside the one in front.</param>
    /// <returns>True when its size may have changed.</returns>
    public bool Show(Guest? g, Card? card, bool beside = false)
    {
        var was = (Seen: Visible, _card, _go.Visible);
        (_guest, Visible) = (g, g is not null);
        if (g is null) { _card = null; return was.Seen; }
        var (stopped, which) = (g.Stopped, beside ? "the page beside this one" : "this tab");
        Name = $"Connected app: {g.Name}";
        _text.Name = card is not null ? "" : stopped ? $"{g.Name} is stopped. It does nothing here until you let it go on." : g.Doing.Length > 0 ? $"{g.Name} is using {which}. {g.Doing}…" : $"{g.Name} can use {which}.";
        (_text.Visible, _go.Visible, _stop.Visible) = (card is null, stopped && card is null, !stopped);
        if (card != _card) Ask(card);
        return was != (Visible, _card, _go.Visible);
    }

    void Ask(Card? card)
    {
        _card = card;
        foreach (var (_, b) in _buttons) Remove(b);
        _buttons.Clear();
        foreach (var l in (Label[])[_title, _quote, _why]) l.Visible = false;
        if (card is null) return;
        var quote = card.Quote.Length > Most ? $"{card.Quote[..Most]}… and {card.Quote.Length - Most} more characters" : card.Quote;
        (_title.Name, _quote.Name, _why.Name) = (card.Title, quote, card.Reason);
        (_title.Visible, _quote.Visible, _why.Visible) = (true, quote.Length > 0, card.Reason.Length > 0);
        var g = _guest;
        foreach (var (id, text) in card.Buttons) _buttons.Add((id, Add(new TextButton(text, () => g?.Answer(id), _buttons.Count == 0) { Enabled = false })));
        Later.After(Pause, () =>
        {
            if (_card != card) return;
            foreach (var (_, b) in _buttons) b.Enabled = true;
            Redraw();
        });
        _w.Announce(string.Join(". ", new[] { card.Title, quote, card.Reason }.Where(t => t.Length > 0)) + ". " + string.Join(", ", card.Buttons.Select(b => b.Text)));
    }

    int Pad(Canvas c) => c.S(14);

    public int Wants(Canvas c, int width)
    {
        if (!Visible) return 0;
        if (_card is null) return c.S(40);
        var inner = width - 2 * Pad(c);
        var h = c.S(12) + _title.HeightFor(c, inner) + c.S(6);
        if (_quote.Visible) h += _quote.HeightFor(c, inner - c.S(20)) + c.S(20);
        if (_why.Visible) h += _why.HeightFor(c, inner) + c.S(8);
        return h + Rows(c, inner) * c.S(38) + c.S(8);
    }

    /// <summary>The buttons stand in one row where there is room, otherwise in several.</summary>
    int Rows(Canvas c, int inner)
    {
        int rows = 1, x = 0;
        foreach (var w in _buttons.Select(b => b.B.Wants(c)).Append(_stop.Wants(c)))
        {
            if (x > 0 && x + w > inner) (rows, x) = (rows + 1, 0);
            x += w + c.S(8);
        }
        return rows;
    }

    public void Place(Canvas c, Rect box)
    {
        Box = box;
        if (box.Empty) return;
        var m = Pad(c);
        if (_card is null)
        {
            var right = box.Right - m;
            foreach (var b in (TextButton[])[_stop, _go])
            {
                if (!b.Visible) continue;
                var w = b.Wants(c);
                b.Box = Rect.At(right - w, box.Top + (box.Height - c.S(28)) / 2, w, c.S(28));
                right -= w + c.S(8);
            }
            _text.Box = new(box.Left + m, box.Top, right, box.Bottom);
            return;
        }
        int left = box.Left + m, inner = box.Width - 2 * m, y = box.Top + c.S(12);
        void Put(Label l, int x, int width, int after) { var h = l.HeightFor(c, width); l.Box = Rect.At(x, y, width, h); y += h + after; }
        Put(_title, left, inner, c.S(6));
        if (_quote.Visible) { y += c.S(6); Put(_quote, left + c.S(10), inner - c.S(20), c.S(14)); }
        if (_why.Visible) Put(_why, left, inner, c.S(8));
        var at = left;
        foreach (var b in _buttons.Select(b => b.B).Append(_stop))
        {
            var w = b.Wants(c);
            if (at > left && at + w > left + inner) (at, y) = (left, y + c.S(38));
            // Stop stands apart, at the end of the row.
            b.Box = Rect.At(b == _stop ? left + inner - w : at, y, w, c.S(30));
            at += w + c.S(8);
        }
    }

    public override void Paint(Canvas c, Palette p)
    {
        c.Fill(Box, p.Surface);
        c.Fill(Box with { Right = Box.Left + c.S(4) }, p.Accent);
        c.Fill(new(Box.Left, Box.Bottom - 1, Box.Right, Box.Bottom), p.Line);
        // Words of a page stand in a box of their own, so they cannot pass for Bebrow's.
        if (_card is not null && _quote.Visible) c.Round(_quote.Box.Shrink(-c.S(10), -c.S(6)), Sizes.Radius, p.Frame);
    }
}
