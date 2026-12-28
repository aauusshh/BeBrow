using Bebrow.Kit;

namespace Bebrow;

/// <summary>The names of keys, as they stand in menus and in shared/rules/keys.json.</summary>
static class KeyNames
{
    static readonly Dictionary<int, string> Names = new()
    {
        [0x08] = "Backspace", [0x09] = "Tab", [0x0D] = "Enter", [0x1B] = "Esc", [0x20] = "Space", [0x21] = "PageUp", [0x22] = "PageDown", [0x23] = "End", [0x24] = "Home",
        [0x25] = "Left", [0x26] = "Up", [0x27] = "Right", [0x28] = "Down", [0x2D] = "Insert", [0x2E] = "Delete",
        // The same place on every keyboard, whatever is printed on it, and the block of numbers.
        [0xBB] = "+", [0x6B] = "+", [0xBD] = "-", [0x6D] = "-", [0xBC] = ",", [0xBE] = ".", [0xDC] = "\\", [0xE2] = "\\", [0x6A] = "*", [0x6F] = "/",
    };

    /// <returns>Null for the keys that only go with others, for AltGr, which types characters, and for keys without a name.</returns>
    public static string? Of(int vk, bool ctrl, bool alt, bool shift)
    {
        if (ctrl && alt) return null;
        if (vk is 0xA6 or 0xA7) return vk == 0xA6 ? "Alt+Left" : "Alt+Right"; // keyboards with keys for back and forward
        var key = vk switch
        {
            >= 'A' and <= 'Z' or >= '0' and <= '9' => ((char)vk).ToString(),
            >= 0x60 and <= 0x69 => ((char)(vk - 0x30)).ToString(),
            >= 0x70 and <= 0x87 => $"F{vk - 0x6F}",
            _ => Names.GetValueOrDefault(vk) ?? (vk >= 0xBA && (Win.MapVirtualKeyW((uint)vk, 2) & 0x7FFF) is > 32 and var c ? char.ToUpperInvariant((char)c).ToString() : ""),
        };
        return key.Length == 0 ? null : (ctrl ? "Ctrl+" : "") + (alt ? "Alt+" : "") + (shift ? "Shift+" : "") + key;
    }
}
