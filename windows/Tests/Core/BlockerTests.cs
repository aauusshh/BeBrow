using System.Diagnostics;
using Xunit;

namespace Bebrow.Tests;

public sealed class RealLists : IDisposable
{
    readonly Scratch _f = new();
    public Blocker Blocker { get; } = new();

    public RealLists()
    {
        foreach (var name in (string[])["easylist", "easyprivacy"]) File.WriteAllBytes(_f[name + ".list"], FilterList.Compile(Scratch.List(name)));
        Blocker.Use(new FilterFiles(_f.Folder, _f["none"]).Open(["easylist", "easyprivacy"]));
    }

    public void Dispose() => _f.Dispose();
}

public class BlockerTests(RealLists real) : IClassFixture<RealLists>
{
    const string Rules = """
        [Adblock Plus 2.0]
        ! Title: test
        ||ads.example^
        ||tracker.example^$third-party
        ||cdn.example/banner/*$image
        @@||ads.example/allowed.js$script
        @@||partner.example^$document
        @@||quiet.example^$generichide
        /ad-[0-9]{3}\.js/$script
        -banner-ad.
        |https://start.example/ad|
        ||only.example/x.js$domain=news.example|~sport.news.example
        ||vital.example^$important
        @@||vital.example^
        ||pop.example/go$popup
        /Track.gif$match-case
        ||csp.example^$csp=script-src
        ##.sponsored
        ##.box > .ad
        ##div[data-ad]
        site.example##.promo
        site.example#@#.sponsored
        site.example#?#div:-abp-has(.x)
        ~plain.example##.not-plain
        """;

    static Blocker Small(string rules = Rules)
    {
        using var f = new Scratch();
        File.WriteAllBytes(f["t.list"], FilterList.Compile(rules));
        var b = new Blocker();
        b.Use([FilterList.Open(f["t.list"])!]);
        return b;
    }

    static bool Ask(Blocker b, string url, string page, Kind kind) => b.Blocks(url, Address.Host(url), page, kind, b.ForPage($"https://{page}/"));

    [Theory]
    [InlineData("https://ads.example/x.js", "news.example", Kind.Script, true)]
    [InlineData("https://sub.ads.example/x.gif", "news.example", Kind.Image, true)]
    [InlineData("https://badads.example/x.gif", "news.example", Kind.Image, false)]
    [InlineData("https://ads.example/allowed.js", "news.example", Kind.Script, false)] // an exception beats a host rule
    [InlineData("https://ads.example/app.js", "ads.example", Kind.Script, false)] // visiting a blocked host itself still works
    [InlineData("https://tracker.example/t.js", "news.example", Kind.Script, true)]
    [InlineData("https://tracker.example/t.js", "tracker.example", Kind.Script, false)] // first party
    [InlineData("https://a.tracker.example/t.js", "b.tracker.example", Kind.Script, false)]
    [InlineData("https://cdn.example/banner/1.png", "news.example", Kind.Image, true)]
    [InlineData("https://cdn.example/banner/1.js", "news.example", Kind.Script, false)] // other kind
    [InlineData("https://news.example/story.js", "news.example", Kind.Script, false)]
    [InlineData("https://ads.example/x.js", "partner.example", Kind.Script, false)] // whole page allowed
    [InlineData("https://x.example/ad-123.js", "news.example", Kind.Script, true)] // regular expression
    [InlineData("https://x.example/ad-12.js", "news.example", Kind.Script, false)]
    [InlineData("https://x.example/my-banner-ad.png", "news.example", Kind.Image, true)]
    [InlineData("https://start.example/ad", "news.example", Kind.Image, true)]
    [InlineData("https://start.example/ads", "news.example", Kind.Image, false)]
    [InlineData("https://only.example/x.js", "news.example", Kind.Script, true)]
    [InlineData("https://only.example/x.js", "www.news.example", Kind.Script, true)]
    [InlineData("https://only.example/x.js", "sport.news.example", Kind.Script, false)]
    [InlineData("https://only.example/x.js", "other.example", Kind.Script, false)]
    [InlineData("https://vital.example/x.js", "news.example", Kind.Script, true)] // important beats an exception
    [InlineData("https://pop.example/go", "news.example", Kind.Popup, true)]
    [InlineData("https://pop.example/go", "news.example", Kind.Image, false)]
    [InlineData("https://x.example/Track.gif", "news.example", Kind.Image, true)]
    [InlineData("https://x.example/track.gif", "news.example", Kind.Image, false)]
    [InlineData("https://csp.example/x.js", "news.example", Kind.Script, false)] // cannot be done, so not done wrongly
    [InlineData("https://news.example/?u=https://ads.example/", "news.example", Kind.Image, false)] // only the real host counts
    [InlineData("https://ads.example@news.example/x", "other.example", Kind.Image, false)]
    public void Small_rules(string url, string page, Kind kind, bool blocked) => Assert.Equal(blocked, Ask(Small(), url, page, kind));

    [Fact]
    public void Hiding_rules()
    {
        var b = Small();
        Assert.Contains(".promo{", b.PageCss("www.site.example"));
        Assert.Contains("div[data-ad]{", b.PageCss("other.example"));
        Assert.DoesNotContain(".promo{", b.PageCss("other.example"));
        Assert.Contains(".sponsored{", b.CssForNames("other.example", ["sponsored", "text"], []));
        Assert.DoesNotContain(".sponsored{", b.CssForNames("site.example", ["sponsored"], []));
        Assert.Contains(".box > .ad{", b.CssForNames("other.example", ["box"], []));
        Assert.DoesNotContain("-abp-", b.PageCss("site.example"));
        var quiet = b.ForPage("https://quiet.example/");
        Assert.True(quiet.NoGeneralHiding);
        Assert.Equal("", b.CssForNames("quiet.example", ["sponsored"], [], quiet));
        Assert.Contains(".not-plain{", b.CssForNames("x.example", ["not-plain"], []));
        Assert.DoesNotContain(".not-plain{", b.CssForNames("plain.example", ["not-plain"], []));
    }

    [Theory]
    [InlineData("https://securepubads.g.doubleclick.net/tag/js/gpt.js", true)]
    [InlineData("https://pagead2.googlesyndication.com/pagead/js/adsbygoogle.js", true)]
    [InlineData("https://www.google-analytics.com/analytics.js", true)]
    [InlineData("https://connect.facebook.net/en_US/fbevents.js", true)]
    [InlineData("https://static.hotjar.com/c/hotjar-1.js", true)]
    [InlineData("https://cdn.jsdelivr.net/npm/vue@3/dist/vue.global.js", false)]
    [InlineData("https://code.jquery.com/jquery-3.7.1.min.js", false)]
    [InlineData("https://fonts.gstatic.com/s/inter/v1/x.woff2", false)]
    public void Real_lists(string url, bool blocked) => Assert.Equal(blocked, Ask(real.Blocker, url, "www.example-news.org", Kind.Script));

    [Fact]
    public void Frames_of_advertisers_are_blocked() =>
        Assert.True(real.Blocker.Blocks("http://ad.doubleclick.net/adframe", "ad.doubleclick.net", "a.test", Kind.Subdocument));

    [Fact]
    public void Real_lists_are_complete() => Assert.True(real.Blocker.Rules > 100_000);

    /// <summary>shared/rules/blocking.tsv holds answers of Brave's engine for the same lists: address, page, kind, blocked.</summary>
    [Fact]
    public void Answers_like_the_engine_version_0_1_used()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "rules", "blocking.tsv");
        var wrong = new List<string>();
        var n = 0;
        foreach (var line in File.ReadLines(path))
        {
            var p = line.Split('\t');
            n++;
            var kind = p[2] switch { "script" => Kind.Script, "image" => Kind.Image, "xmlhttprequest" => Kind.Xhr, "subdocument" => Kind.Subdocument, "stylesheet" => Kind.Stylesheet, _ => Kind.Other };
            if (real.Blocker.Blocks(p[0], Address.Host(p[0]), p[1], kind) != (p[3] == "1")) wrong.Add(line);
        }
        Assert.True(n > 2000);
        Assert.True(wrong.Count <= n / 1000, $"{wrong.Count} of {n} differ:\n" + string.Join("\n", wrong.Take(20)));
    }

    [Fact]
    public void Matching_is_fast()
    {
        const int n = 20000;
        var urls = Enumerable.Range(0, n).Select(i => $"https://cdn{i}.example.net/lib/app{i}.js?v={i}&x=abcdef").ToArray();
        real.Blocker.Blocks(urls[0], "cdn0.example.net", "news.example", Kind.Script);
        var w = Stopwatch.StartNew();
        for (var i = 0; i < n; i++) real.Blocker.Blocks(urls[i], $"cdn{i}.example.net", "news.example", Kind.Script);
        Assert.True(w.Elapsed.TotalMicroseconds / n < 200, $"{w.Elapsed.TotalMicroseconds / n:0.0} µs each"); // normally under 10
    }

    [Fact]
    public void Refuses_things_that_are_not_lists_and_damaged_files()
    {
        using var f = new Scratch();
        var files = new FilterFiles(f["shipped"], f["new"]);
        var good = Rules + string.Concat(Enumerable.Repeat("\n! padding", 200));
        Assert.False(files.Store("easylist", "<!doctype html><html>Sign in to the hotel network" + new string(' ', 2000), DateTime.UtcNow));
        Assert.False(files.Store("easylist", "", DateTime.UtcNow));
        Assert.True(files.Store("easylist", good, new(2026, 1, 1)));
        Assert.True(files.Store("easylist", good, new(2026, 1, 2)));
        files.Tidy();
        var one = Assert.Single(Directory.GetFiles(f["new"], "*.list"));
        Assert.Single(files.Open(["easylist", "easyprivacy"]));
        Assert.Equal(new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds(), files.When("easylist"));
        foreach (var bad in (byte[][])[[1, 2, 3], new byte[5000], [.. FilterList.Compile(good)[..^50]]])
        {
            File.WriteAllBytes(f["bad.list"], bad);
            Assert.Null(FilterList.Open(f["bad.list"]));
        }
    }

    [Theory]
    [InlineData("www.bbc.co.uk", "bbc.co.uk")]
    [InlineData("a.b.example.org", "example.org")]
    [InlineData("someone.github.io", "someone.github.io")]
    [InlineData("192.168.1.10", "192.168.1.10")]
    [InlineData("localhost", "localhost")]
    public void Site(string host, string site) => Assert.Equal(site, Blocker.Site(host));
}
