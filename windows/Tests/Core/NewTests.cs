using Xunit;

namespace Bebrow.Tests;

public class GroupTests
{
    [Theory]
    [InlineData("1 0 1", 1, 1)] // between two of a group
    [InlineData("1 1 2 0", 2, 2)] // the only one of its group keeps it
    [InlineData("1 0 0 1", 3, 0)] // away from the others
    [InlineData("1 1 0", 1, 1)]
    [InlineData("0 1 1", 0, 0)]
    [InlineData("2 1 2 1", 1, 2)]
    public void Group_of_a_moved_tab(string groups, int place, int want) => Assert.Equal(want, Groups.At([.. groups.Split(' ').Select(int.Parse)], place));

    [Fact]
    public void Closed_groups_are_stepped_over()
    {
        int[] g = [0, 5, 5, 5, 0];
        Assert.Equal(3, Groups.Over(g, x => x == 5, 0, 1));
        Assert.Equal(1, Groups.Over(g, x => x == 5, 4, 3));
        Assert.Equal(1, Groups.Over(g, _ => false, 0, 1));
        Assert.Equal(2, Groups.Over(g, _ => true, 1, 2));
    }

    [Fact]
    public void Groups_lie_side_by_side() => Assert.Equal([0, 1, 4, 2, 3, 5], Groups.Together([0, 1, 2, 2, 1, 0]));
}

public class CleanLinkTests
{
    [Theory]
    [InlineData("https://a.example/x?utm_source=mail&id=5&fbclid=abc#part", "https://a.example/x?id=5#part")]
    [InlineData("https://a.example/x?gclid=1", "https://a.example/x")]
    [InlineData("https://www.youtube.com/watch?v=abc&si=xyz&t=30", "https://www.youtube.com/watch?v=abc&t=30")]
    [InlineData("https://shop.example/?si=5&s=2", "https://shop.example/?si=5&s=2")]
    [InlineData("https://a.example/?q=a+b%20c&b=", "https://a.example/?q=a+b%20c&b=")]
    [InlineData("https://a.example/#/x?utm_source=1", "https://a.example/#/x")]
    [InlineData("mailto:a@b.example?subject=utm_x", "mailto:a@b.example?subject=utm_x")]
    public void Marks_go_and_the_rest_stays(string url, string want) => Assert.Equal(want, CleanLink.Of(url));
}

public class RightTests
{
    [Fact]
    public void Answers_are_kept_for_one_encrypted_site_only()
    {
        using var s = new Scratch();
        var a = new Settings(s["s.json"]);
        a.SetRight("https://meet.example", "camera", true);
        a.SetRight("https://meet.example", "location", false);
        a.SetRight("http://meet.example", "camera", true);
        a.SetRight("http://localhost:8080", "microphone", true);
        a.SetRight("https://meet.example", "everything", true);
        a.Save();
        var b = new Settings(s["s.json"]);
        Assert.Equal((true, false, null), (b.Right("https://meet.example", "camera"), b.Right("https://meet.example", "location"), b.Right("https://meet.example", "microphone")));
        Assert.Null(b.Right("http://meet.example", "camera"));
        Assert.Null(b.Right("https://sub.meet.example", "camera"));
        Assert.True(b.Right("http://localhost:8080", "microphone"));
        Assert.Equal(2, b.RightsJson().Count);
        b.SetRight("https://meet.example", "camera", null);
        b.SetRight("https://meet.example", "location", null);
        Assert.Single(b.RightsJson());
    }

    [Fact]
    public void A_changed_file_cannot_give_rights_to_an_open_connection()
    {
        using var s = new Scratch();
        File.WriteAllText(s["s.json"], """{"permissions":{"http://bad.example":{"camera":true},"https://ok.example":{"camera":"yes","microphone":true,"root":true},"":{"camera":true}}}""");
        var a = new Settings(s["s.json"]);
        Assert.Null(a.Right("http://bad.example", "camera"));
        Assert.Equal([("microphone", true)], a.RightsOf("https://ok.example"));
        Assert.Single(a.RightsJson());
    }
}

public class ReadingTests
{
    static Settings With(params (string, object)[] all)
    {
        var s = new Settings();
        foreach (var (k, v) in all) s[k] = v;
        return s;
    }

    [Fact]
    public void Nothing_is_put_into_pages_unless_asked() => Assert.Equal("", Reading.Css(new Settings()));

    [Theory]
    [InlineData("underline_links", "underline")]
    [InlineData("focus_highlight", "outline")]
    [InlineData("text_spacing", "letter-spacing")]
    public void Each_wish_has_its_rule(string name, string word) => Assert.Contains(word, Reading.Css(With((name, true))));

    [Fact]
    public void A_font_reaches_the_page() => Assert.Contains("Verdana", Reading.Css(With(("page_font", "Verdana"))));

    [Fact]
    public void Suggestions_are_only_asked_for_when_wanted()
    {
        Assert.Equal("", new Settings().SuggestUrl("tea"));
        Assert.EndsWith("q=t%26a%20b", With(("search_suggestions", true)).SuggestUrl("t&a b"));
        Assert.Equal("", With(("search_suggestions", true), ("search_engine", "startpage")).SuggestUrl("tea"));
    }

    [Theory]
    [InlineData("""["ka",["kathmandu","kabul "]]""", "kathmandu|kabul")]
    [InlineData("""["ka",["a",5,"b"],[],{"x":1}]""", "a|b")]
    [InlineData("<html>", "")]
    [InlineData("""{"a":1}""", "")]
    public void Answers_of_search_engines(string answer, string want) => Assert.Equal(want, string.Join('|', Settings.Suggested(answer)));
}

public class QrTests
{
    [Theory]
    [InlineData(10, 21)]
    [InlineData(60, 33)]
    public void Size_follows_the_text(int length, int least)
    {
        var q = Qr.Of(new string('a', length))!;
        Assert.True(q.GetLength(0) >= least);
        Assert.Equal(0, (q.GetLength(0) - 17) % 4);
        // The three corner marks.
        var n = q.GetLength(0);
        foreach (var (x, y) in new[] { (0, 0), (n - 7, 0), (0, n - 7) }) { Assert.True(q[x, y] && q[x + 3, y + 3] && q[x + 6, y + 6]); Assert.False(q[x + 1, y + 1]); }
    }
}

public class OwnRulesTests
{
    [Fact]
    public void Rules_of_the_person_are_a_list_of_their_own()
    {
        var at = Directory.CreateTempSubdirectory("bebrow-own").FullName;
        var files = new FilterFiles(at, Path.Combine(at, "filters"));
        Directory.CreateDirectory(Path.Combine(at, "filters"));
        Assert.Null(files.Own(" \n"));
        var b = new Blocker();
        b.Use([files.Own("||tracker.example^\nexample.org##.banner")!]);
        Assert.True(b.Blocks("https://tracker.example/x.js", "tracker.example", "example.org", Kind.Script));
        Assert.False(b.Blocks("https://good.example/x.js", "good.example", "example.org", Kind.Script));
    }
}
