using Xunit;

namespace Bebrow.Tests;

public class AnswersTests
{
    static readonly string Shared = Path.Combine(AppContext.BaseDirectory, "answers");
    static readonly Answers A = new(name => File.ReadAllBytes(Path.Combine(Shared, name)));
    static readonly JsonMap All = Scratch.Rules("answers.json");
    public static IEnumerable<object[]> Pages() => Enumerable.Range(0, All.List("pages").Count).Select(i => new object[] { i });
    public static IEnumerable<object[]> Frames() => All.List("frames").OfType<JsonList>().Select(l => new[] { l[0]!, l[1]! });

    [Theory, MemberData(nameof(Pages))]
    public void A_page_gets_the_rules_about_it(int i)
    {
        var c = (JsonMap)All.List("pages")[i]!;
        var look = new Look([.. c.List("names").OfType<string>()], c.Flag("refuses"), c.Flag("hint"), 0);
        Assert.Equal(c.Flag("script"), A.InPage(c.Text("host"), look).Length > 0);
        var names = (Json.TryParse($"[{string.Join(',', A.Rules(c.Text("host"), look))}]") as JsonList)!.OfType<JsonMap>().Select(r => r.Text("name")).ToList();
        foreach (var wanted in c.List("rules").OfType<string>()) Assert.Contains(wanted, names);
        Assert.True(names.Count < 80);
    }

    [Theory, MemberData(nameof(Frames))]
    public void Only_frames_that_can_hold_a_notice_are_touched(string url, bool wanted) => Assert.Equal(wanted, A.InFrame(url).Length > 0);

    [Fact]
    public void What_a_look_answers_is_read()
    {
        var look = Answers.Read("{\"names\":[\"#a\",\".b\"],\"refuses\":true,\"hint\":false,\"many\":12}")!.Value;
        Assert.Equal((2, true, false, 12), (look.Names.Count, look.Refuses, look.Hint, look.Many));
        Assert.Null(Answers.Read("null"));
        Assert.Contains("=== 7)", A.Probe(7));
    }

    [Fact]
    public void Hiding_from_an_older_version_is_kept()
    {
        using var t = new Scratch();
        var file = Path.Combine(t.Folder, "settings.json");
        File.WriteAllText(file, "{\"block_cookie_notices\":true}");
        Assert.Equal("hide", new Settings(file).Text("cookie_notices"));
        File.WriteAllText(file, "{\"block_cookie_notices\":true,\"cookie_notices\":\"\"}");
        Assert.Equal("", new Settings(file).Text("cookie_notices"));
    }
}
