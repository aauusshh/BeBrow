using Bebrow.Kit;

namespace Bebrow;

sealed partial class MainWindow
{
    // -- connected apps ----------------------------------------------------------------------------------------------------------

    /// <summary>The app this window was opened for. Null for the person's own windows.</summary>
    public Guest? Guest { get => _guestOf; set { _guestOf = value; if (Hwnd == 0) return; Arrange(); GuestChanged(); } }
    Guest? _guestOf;

    /// <summary>Something about an app is different now: what it does, what it asks, or that it left.</summary>
    public void GuestChanged()
    {
        if (Hwnd == 0 || _closing) return;
        var asks = Browser.Connections.Guests.FirstOrDefault(g => g.CardWindow == this) ?? (_guestOf?.CardWindow == this ? _guestOf : null);
        // Of two pages side by side, the app may have the one that is not in front.
        var beside = Current?.Guest is null ? Beside?.Guest : null;
        var size = Guests.Show(asks ?? Current?.Guest ?? beside ?? _guestOf, asks?.Card, beside is not null);
        if (asks is not null && _full) LeaveFull();
        if (size) { Arrange(); Told(Root, What.Structure); }
        Redraw();
    }

    /// <summary>A question waits. Somebody who is in another program sees the button in the taskbar blink.</summary>
    public void GuestAsks() { if (!Lit) Win.FlashWindow(Hwnd, 1); }

    /// <summary>Back from the taskbar, without taking the keyboard away from what the person is doing. Also out of the full screen,
    /// because an app does nothing where its line with the Stop button cannot be seen.</summary>
    public void Unfold()
    {
        if (Win.IsIconic(Hwnd) != 0) Win.ShowWindow(Hwnd, 4);
        if (_full) LeaveFull();
    }
}
