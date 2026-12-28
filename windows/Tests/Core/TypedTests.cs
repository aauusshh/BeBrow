using Xunit;

namespace Bebrow.Tests;

public class TypedTests
{
    static readonly JsonMap All = Scratch.Rules("typed.json");
    public static IEnumerable<object[]> Sums() => All.List("sums").OfType<JsonList>().Select(l => new[] { l[0]!, l[1]! });
    public static IEnumerable<object[]> Searches() => All.List("searches").OfType<JsonList>().Select(l => new[] { l[0]!, l[1]!, l[2]! });

    [Theory, MemberData(nameof(Sums))]
    public void Sums_are_worked_out(string text, string answer) => Assert.Equal(answer, Typed.Sum(text));

    [Theory, MemberData(nameof(Searches))]
    public void Short_words_search_where_they_should(string text, string word, string address) => Assert.Equal((word, address), Typed.Search(text, All.Text("words")));

    [Fact]
    public void Deep_nonsense_ends()
    {
        Assert.Equal("", Typed.Sum(new string('(', 90) + "1"));
        Assert.Equal("", Typed.Sum("1+" + new string('-', 90) + "1"));
    }

    [Fact]
    public void The_words_that_come_with_it_work()
    {
        var s = new Settings();
        Assert.Equal(4, Typed.Words(s.Text("search_words")).Count());
        Assert.Contains("youtube.com", Typed.Search("yt music", s.Text("search_words")).Address);
    }
}
