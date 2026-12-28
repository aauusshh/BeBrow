using Xunit;

namespace Bebrow.Tests;

public class ShortcutTests
{
    static readonly string Table = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "rules", "keys.json"));

    [Fact]
    public void The_table_has_everything_once()
    {
        var s = new Shortcuts(Table);
        Assert.True(s.All.Count > 60);
        Assert.Equal(s.All.Count, s.All.Select(c => c.Id).Distinct().Count());
        Assert.Equal(s.All.Count, s.All.Select(c => c.Name).Distinct().Count());
        var keys = s.All.SelectMany(c => c.Usual).ToList();
        Assert.Equal(keys.Count, keys.Distinct().Count());
        Assert.All(keys, k => Assert.Null(Shortcuts.Problem(k)));
        Assert.Equal("new_tab", s.Of("Ctrl+T"));
        Assert.Equal("reload", s.Of("F5"));
        Assert.Null(s.Of("Ctrl+Shift+Y"));
    }

    [Fact]
    public void Own_keys_take_the_place_of_the_usual_ones()
    {
        var s = new Shortcuts(Table);
        s.Use(s.With("reader", "Ctrl+Shift+Y"));
        Assert.Equal("reader", s.Of("Ctrl+Shift+Y"));
        Assert.Null(s.Of("F9"));
        Assert.Equal("Ctrl+Shift+Y", s.Shown("F9"));
        Assert.True(s.Changed("reader"));
        // Keys that belong to something else move over. What had them falls back to its other ones, or has none.
        s.Use(s.With("save_pdf", "Ctrl+R"));
        Assert.Equal(("save_pdf", "F5", "reload"), (s.Of("Ctrl+R"), s.For("reload"), s.Of("F5")));
        s.Use(s.With("lite", "Ctrl+J"));
        Assert.Equal("", s.For("downloads"));
        s.Use(s.With("qr", "Ctrl+J")); // the same keys once more: only the last one has them
        Assert.Equal(("qr", ""), (s.Of("Ctrl+J"), s.For("lite")));
        s.Use(s.With("print", ""));
        Assert.Null(s.Of("Ctrl+P"));
        s.Use(s.With("reader", null));
        Assert.Equal("reader", s.Of("F9"));
        Assert.False(s.Changed("reader"));
        Assert.Equal("Esc", s.Shown("Esc"));
    }

    [Fact]
    public void The_usual_keys_chosen_by_hand_need_no_entry() => Assert.Equal("", new Shortcuts(Table).With("new_tab", "Ctrl+T"));

    [Theory]
    [InlineData("Ctrl+C"), InlineData("K"), InlineData("Shift+K"), InlineData("Ctrl+Alt+K"), InlineData("Alt+F4"), InlineData("Ctrl+3"), InlineData(""), InlineData("Ctrl+"), InlineData("Win+K"), InlineData("Fn")]
    public void Some_keys_cannot_be_used(string keys)
    {
        Assert.NotNull(Shortcuts.Problem(keys));
        var s = new Shortcuts(Table, $"{{\"reader\":{Json.Quote(keys)}}}");
        Assert.Equal(keys.Length == 0, s.Of("F9") is null);
    }

    [Theory]
    [InlineData("Ctrl++"), InlineData("Ctrl+Shift+K"), InlineData("Alt+K"), InlineData("F8"), InlineData("Shift+F2"), InlineData("Ctrl+\\"), InlineData("Shift+Esc")]
    public void Others_can(string keys) => Assert.Null(Shortcuts.Problem(keys));

    [Fact]
    public void Nonsense_in_the_settings_changes_nothing()
    {
        foreach (var own in (string[])["", "x", "[]", "{\"nothing\":\"Ctrl+T\"}", "{\"reader\":5}"]) Assert.Equal("reader", new Shortcuts(Table, own).Of("F9"));
    }
}
