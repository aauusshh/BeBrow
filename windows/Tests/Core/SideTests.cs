using Xunit;

namespace Bebrow.Tests;

public class SideTests
{
    [Fact]
    public void A_new_sidebar_has_the_tools_and_an_emptied_one_stays_empty()
    {
        Assert.Equal(SideItems.Tools, SideItems.Read(new Settings().Text("sidebar_items")).Select(i => i.Tool));
        Assert.Empty(SideItems.Read("[]"));
        Assert.Equal("[]", SideItems.Write([]));
    }

    [Fact]
    public void What_is_written_is_read_again()
    {
        List<SideItem> items = [SideItems.Site("https://chat.example/a?b=\"c\"", "Chat “x” \\ y")!, new("history"), SideItems.Site("http://127.0.0.1:8080/")!, new("bookmarks")];
        Assert.Equal(items, SideItems.Read(SideItems.Write(items)));
    }

    [Theory]
    [InlineData("nonsense"), InlineData(""), InlineData("5"), InlineData("{\"url\":\"https://a.example/\"}")]
    public void Nonsense_gives_the_usual_ones(string text) => Assert.Equal(3, SideItems.Read(text).Count);

    [Fact]
    public void Wrong_and_double_entries_are_left_out()
    {
        var items = SideItems.Read("[\"wallet\",7,null,\"history\",\"history\",{\"url\":\"javascript:alert(1)\"},{\"url\":\"bebrow://settings/\"},{\"url\":\"file:///c:/x\"},{\"url\":\"https://\"},{\"url\":\"https://a.example/\",\"name\":\"A\"},{\"url\":\"https://a.example/\",\"name\":\"B\"},{}]");
        Assert.Equal(["history", "https://a.example/"], items.Select(i => i.Key));
        Assert.Equal("A", items[1].Name);
    }

    [Fact]
    public void Names_are_the_site_and_never_too_long()
    {
        Assert.Equal("example.com", SideItems.Site("https://www.example.com/inbox?u=1")!.Name);
        Assert.Equal(60, SideItems.Site("https://a.example/", new string('x', 500))!.Name.Length);
        Assert.Equal("ab", SideItems.Site("https://a.example/", "a\nb ")!.Name);
        Assert.Null(SideItems.Site("https://a.example/" + new string('x', 3000)));
        Assert.Equal(("E", "7", "?"), (SideItems.Letter("example.com"), SideItems.Letter("(7) news"), SideItems.Letter("…")));
    }

    [Theory]
    [InlineData(400, 1200, 400), InlineData(400, 700, 400), InlineData(400, 600, 320), InlineData(900, 1000, 720), InlineData(400, 300, 150)]
    public void The_page_beside_the_panel_keeps_room(int wanted, int room, int gets) => Assert.Equal(gets, SideItems.Width(wanted, room, 280));

    [Fact]
    public void More_than_enough_is_cut()
    {
        var many = SideItems.Write(Enumerable.Range(0, 200).Select(i => SideItems.Site($"https://s{i}.example/")!));
        Assert.Equal(SideItems.Most, SideItems.Read(many).Count);
    }

    [Fact]
    public void Settings_keep_the_width_in_bounds()
    {
        var s = new Settings { ["sidebar_width"] = 5.0 };
        Assert.Equal(340, s.Number("sidebar_width"));
        s["sidebar"] = "sometimes";
        Assert.Equal(("always", "right"), (s.Text("sidebar"), s.Text("sidebar_side")));
    }
}
