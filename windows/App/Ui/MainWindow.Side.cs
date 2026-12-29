using Bebrow.Kit;

namespace Bebrow;

/// <summary>What the window does for its sidebar.</summary>
sealed partial class MainWindow
{
    /// <summary>The tabs and the pages of the sidebar.</summary>
    Tab[] Everything => [.. Tabs, .. Sidebar.Tabs];

    /// <summary>Something else has the whole window, so this page need not be drawn.</summary>
    public bool Covered(Tab t) => t.InSide ? Sidebar.PageBox.Empty : Sidebar.Full;

    /// <summary>A key in a page of the sidebar. Reload, zoom, find and the like mean that page, all others the window.</summary>
    public bool SideKey(Tab t, int vk)
    {
        if (Browser.KeysWanted is null && KeyNames.Of(vk, Win.Ctrl, Win.Alt, Win.Shift) is { } keys)
        {
            if (keys == "Esc")
            {
                if (t.Loading) Later.Run(t.StopLoading);
                return false;
            }
            if (Browser.Keys.Of(keys) is { } id && Sidebar.Command(t, id) is { } run)
            {
                Later.Run(() => { if (Hwnd != 0) run(); });
                return true;
            }
        }
        return Shortcut(vk);
    }

    /// <summary>A page of the sidebar goes on as a tab.</summary>
    public void TakeFromSide(Tab t)
    {
        Take(t);
        ShowTab(t);
        FocusPage();
        Browser.SaveSoon();
    }
}
