using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using Xunit;

namespace Bebrow.Tests;

public sealed class Scratch : IDisposable
{
    public string Folder { get; } = Directory.CreateTempSubdirectory("bebrow-test-").FullName;
    public string this[string name] => Path.Combine(Folder, name);
    public void Dispose()
    {
        try { Directory.Delete(Folder, true); } catch (IOException) { }
    }

    public static JsonMap Rules(string name) => (JsonMap)Json.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "rules", name)))!;

    public static string List(string name)
    {
        using var gz = new GZipStream(File.OpenRead(Path.Combine(AppContext.BaseDirectory, "lists", name + ".txt.gz")), CompressionMode.Decompress);
        return new StreamReader(gz).ReadToEnd();
    }
}

public class SleepTests
{
    const double Now = 10_000;

    static SleepConfig Config(JsonMap basis, JsonMap? change)
    {
        double Get(string k, double d) => change?.ContainsKey(k) == true ? change.Number(k) : basis.Number(k, d);
        return new()
        {
            Enabled = change?.Flag("enabled", true) ?? true,
            FreezeAfter = Get("freeze_after", 0), DiscardAfter = Get("discard_after", 0), LiveLimit = (int)Get("live_limit", 5), LimitGrace = Get("limit_grace", 15),
            BusyAfter = change?.ContainsKey("busy_after") == true && change["busy_after"] is null ? null : Get("busy_after", 20),
            MemoryBudget = (long)Get("memory_budget", 0),
        };
    }

    public static IEnumerable<object[]> Cases() => Scratch.Rules("sleep.json").List("cases").Select(c => new object[] { ((JsonMap)c!).Text("name") });

    [Theory, MemberData(nameof(Cases))]
    public void Shared_case(string name)
    {
        var all = Scratch.Rules("sleep.json");
        var one = (JsonMap)all.List("cases").First(c => ((JsonMap)c!).Text("name") == name)!;
        var tabs = one.List("tabs").Cast<JsonMap>().Select(t => new TabInfo((int)t.Number("id"), Enum.Parse<Level>(t.Text("level", "live"), true), Now - t.Number("idle"),
            t.List("keep").Aggregate(Why.None, (w, k) => w | Enum.Parse<Why>((string)k!, true)), (long)t.Number("memory"),
            t.ContainsKey("busy") ? Now - t.Number("busy") : null)).ToList();
        var got = Sleep.Plan(tabs, Now, Config(all.Map("config")!, one.Map("config"))).ToDictionary(a => a.Tab.ToString(), a => a.To.ToString().ToLowerInvariant());
        var want = one.Map("to")!.ToDictionary(x => x.Key, x => (string)x.Value!);
        Assert.Equal(want.OrderBy(x => x.Key), got.OrderBy(x => x.Key));
    }

    [Fact]
    public void Every_protection_beats_timers_limit_budget_and_busy_rule()
    {
        var strict = new SleepConfig { FreezeAfter = 1, DiscardAfter = 2, LiveLimit = 1, LimitGrace = 0, BusyAfter = 1, MemoryBudget = 1 };
        foreach (var why in Enum.GetValues<Why>().Where(w => w != Why.None))
        {
            TabInfo[] tabs = [new(1, Level.Live, Now - 5000, why, 1_000_000_000, Now - 500), new(2, Level.Live, Now, Why.Visible)];
            Assert.DoesNotContain(Sleep.Plan(tabs, Now, strict), a => a.Tab == 1);
            Assert.NotEmpty(why.Say());
        }
    }

    [Fact]
    public void Battery_only_ever_tightens()
    {
        var b = new SleepConfig { FreezeAfter = 10, DiscardAfter = 100, LiveLimit = 2 }.OnBattery();
        Assert.Equal((10, 100, 2), (b.FreezeAfter, b.DiscardAfter, b.LiveLimit));
        b = new SleepConfig().OnBattery();
        Assert.Equal((30, 300, 3), (b.FreezeAfter, b.DiscardAfter, b.LiveLimit));
    }

    [Fact]
    public void Reason_is_given() => Assert.NotEmpty(Sleep.Plan([new(1, Level.Live, Now - 121)], Now, new())[0].Reason);
}

public class AddressTests
{
    [Fact]
    public void Typed_text()
    {
        foreach (JsonList x in Scratch.Rules("addresses.json").List("typed").Cast<JsonList>())
            Assert.Equal(((string)x[1]!).TrimEnd('/'), Address.FromTyped((string)x[0]!, "https://search.example/?q=%s").TrimEnd('/'));
    }

    [Fact]
    public void Shown()
    {
        foreach (JsonList x in Scratch.Rules("addresses.json").List("shown").Cast<JsonList>()) Assert.Equal((string)x[1]!, Address.Display((string)x[0]!));
    }

    [Theory]
    [InlineData("sub.example.co.uk/path", true)]
    [InlineData("hello world.com", false)]
    [InlineData("user:pass", false)]
    [InlineData("a..b", false)]
    [InlineData(".hidden.txt", false)]
    [InlineData("[::1]:8080/x", true)]
    public void Looks_like_address(string text, bool yes) => Assert.Equal(yes, Address.LooksLikeAddress(text));

    [Fact]
    public void Bytes()
    {
        Assert.Equal("150 MB", Address.Bytes(150 << 20));
        Assert.Equal("3.0 GB", Address.Bytes(3.0 * (1 << 30)));
        Assert.Equal("4 KB", Address.Bytes(4096));
    }

    [Theory]
    [InlineData("https://a.example/x%20y", "a.example/x%20y")]
    [InlineData("https://a.example/%E2%80%AEgpj.exe", "a.example/%E2%80%AEgpj.exe")] // a mark that turns the reading direction
    [InlineData("https://a.example/caf%C3%A9", "a.example/café")]
    [InlineData("about:blank", "about:blank")]
    [InlineData("https://a.example\\@b.example/", "a.example\\@b.example/")]
    public void Tricky_paths(string url, string shown) => Assert.Equal(shown, Address.Display(url));

    [Fact]
    public void Arguments()
    {
        using var s = new Scratch();
        File.WriteAllText(s["my page.html"], "");
        Assert.StartsWith("file:///", Address.FromArgument(s["my page.html"]));
        Assert.Contains("my%20page.html", Address.FromArgument(s["my page.html"]));
        Assert.Equal("https://example.org", Address.FromArgument("example.org"));
        Assert.Equal("", Address.FromArgument("--no-sandbox"));
    }
}

public class SettingsTests
{
    [Fact]
    public void Defaults_match_the_promise()
    {
        var s = new Settings();
        Assert.Equal("auto", s.Text("live_tabs"));
        Assert.True(s.On("blocking") && s.On("block_third_party_cookies") && s.On("smartscreen") && s.On("sound_needs_click"));
        Assert.False(s.On("save_passwords") || s.On("save_addresses") || s.Text("cookie_notices").Length > 0);
        Assert.Contains("duckduckgo", s.SearchUrl);
    }

    [Fact]
    public void Saved_and_read_back()
    {
        using var f = new Scratch();
        var s = new Settings(f["s.json"]) { ["theme"] = "dark", ["live_tab_limit"] = 9.0 };
        s.SetSite("www.Example.org", "lite", true);
        s.SetSite("example.org", "zoom", 1.25);
        s.Save();
        var t = new Settings(f["s.json"]);
        Assert.Equal("dark", t.Text("theme"));
        Assert.Equal(9, t.Number("live_tab_limit"));
        Assert.True(t.LiteOn("sub.example.org"));
        Assert.Equal(1.25, t.Site("example.org", "zoom"));
        t.ForgetSite("example.org");
        Assert.Empty(t.SitesJson());
    }

    [Theory]
    [InlineData(1.9, 5), InlineData(3.9, 5), InlineData(7.4, 8), InlineData(8.0, 8), InlineData(15.4, 16), InlineData(16.02, 16), InlineData(31.7, 32), InlineData(127.8, 50)]
    public void Live_tabs_follow_the_memory_of_the_computer(double gigabytes, int tabs) => Assert.Equal(tabs, Settings.Fitting(gigabytes * (1L << 30)));

    [Fact]
    public void Live_tabs_can_be_chosen()
    {
        var s = new Settings();
        Assert.Equal(Settings.FitsHere, s.LiveLimit);
        Assert.InRange(s.LiveLimit, 5, 50);
        s["live_tab_limit"] = 5.0; // the number that is there already, picked on purpose
        Assert.Equal(("number", 5), (s.Text("live_tabs"), s.LiveLimit));
        s["live_tabs"] = "all";
        Assert.Equal(int.MaxValue, s.SleepRules(false).LiveLimit);
        Assert.Equal(3, s.SleepRules(true).LiveLimit);
        s["live_tabs"] = "auto";
        Assert.Equal(Settings.FitsHere, s.SleepRules(false).LiveLimit);
    }

    [Theory] // files written before there was a choice held 5 for everybody who had never touched it
    [InlineData("{\"live_tab_limit\":9}", "number"), InlineData("{\"live_tab_limit\":5}", "auto"), InlineData("{}", "auto")]
    [InlineData("{\"live_tab_limit\":5,\"live_tabs\":\"number\"}", "number"), InlineData("{\"live_tab_limit\":9,\"live_tabs\":\"all\"}", "all")]
    public void A_chosen_number_of_live_tabs_is_kept(string file, string mode)
    {
        using var f = new Scratch();
        File.WriteAllText(f["s.json"], file);
        Assert.Equal(mode, new Settings(f["s.json"]).Text("live_tabs"));
    }

    [Fact]
    public void No_limit_lets_only_time_put_tabs_to_sleep()
    {
        var c = new Settings { ["live_tabs"] = "all" }.SleepRules(false);
        List<TabInfo> tabs = [.. Enumerable.Range(0, 300).Select(i => new TabInfo(i, Level.Live, 1000 - 60))];
        Assert.Empty(Sleep.Plan(tabs, 1000, c));
        Assert.Equal(300, Sleep.Plan(tabs, 1000 + 900, c).Count(a => a.To == Level.Asleep));
    }

    [Fact]
    public void Bad_values_are_corrected()
    {
        var s = new Settings { ["live_tab_limit"] = 9999.0 };
        Assert.Equal(500, s.Number("live_tab_limit"));
        s["live_tab_limit"] = double.NaN;
        Assert.Equal(5, s.Number("live_tab_limit"));
        s["theme"] = "purple";
        Assert.Equal("system", s.Text("theme"));
        s["blocking"] = "no";
        Assert.True(s.On("blocking"));
    }

    [Fact]
    public void Damaged_file_gives_working_settings()
    {
        using var f = new Scratch();
        File.WriteAllText(f["s.json"], "{ not json");
        Assert.Equal("system", new Settings(f["s.json"]).Text("theme"));
        Assert.True(File.Exists(f["s.damaged"]));
    }

    [Fact]
    public void Change_signal_only_on_change()
    {
        var s = new Settings();
        var seen = new List<string>();
        s.Changed += seen.Add;
        s["theme"] = "dark";
        s["theme"] = "dark";
        Assert.Equal(["theme"], seen);
        s.Reset();
        Assert.Equal(["theme", "theme"], seen);
        s["live_tab_limit"] = 9.0;
        s.Reset();
        Assert.Equal("auto", s.Text("live_tabs"));
    }

    [Fact]
    public void Site_choice_reaches_subdomains_but_not_other_sites()
    {
        var s = new Settings();
        s.SetSite("example.org", "javascript", false);
        Assert.False(s.JavaScriptOn("a.b.example.org"));
        Assert.True(s.JavaScriptOn("badexample.org") && s.JavaScriptOn("org"));
        s.SetSite("example.org", "nonsense", true);
        s.SetSite("example.org", "lite", "yes");
        Assert.Single(s.SitesJson().Map("example.org")!);
    }

    [Fact]
    public void A_site_cannot_turn_blocking_on_when_the_main_switch_is_off()
    {
        var s = new Settings { ["blocking"] = false };
        s.SetSite("example.org", "blocking", true);
        Assert.False(s.BlockingOn("example.org"));
        s["blocking"] = true;
        s.SetSite("example.org", "blocking", false);
        Assert.False(s.BlockingOn("example.org"));
    }

    [Theory]
    [InlineData("https://x.example/?q=%s", true)]
    [InlineData("https://x.example/", false)]
    [InlineData("javascript:alert('%s')", false)]
    public void Custom_search_must_be_usable(string url, bool used)
    {
        var s = new Settings { ["search_engine"] = "custom", ["custom_search_url"] = url };
        Assert.Equal(used, s.SearchUrl == url);
    }

    [Fact]
    public void Battery_rules()
    {
        var s = new Settings { ["live_tab_limit"] = 5.0 };
        Assert.Equal(5, s.SleepRules(false).LiveLimit);
        Assert.Equal(3, s.SleepRules(true).LiveLimit);
        s["battery_mode"] = "off";
        Assert.Equal(5, s.SleepRules(true).LiveLimit);
        s["freeze_minutes"] = 30.0; // freeing memory cannot come before pausing
        Assert.Equal(1800, s.SleepRules(false).DiscardAfter);
    }
}

public class SessionTests
{
    static JsonList Windows(params string[] urls) => [new JsonMap { ["tabs"] = new JsonList().With(urls.Select(u => new JsonMap { ["url"] = u })) }];

    [Fact]
    public void Round_trip_and_crash()
    {
        using var f = new Scratch();
        var a = new SessionStore(f.Folder);
        Assert.False(a.Begin());
        a.Save(Windows("https://a.example/"));
        var b = new SessionStore(f.Folder);
        Assert.True(b.Begin()); // a never said goodbye
        Assert.Equal(1, SessionStore.TabCount(b.Load()));
        b.End();
        Assert.False(new SessionStore(f.Folder).Begin());
    }

    [Fact]
    public void Damaged_file_falls_back_to_copy()
    {
        using var f = new Scratch();
        var a = new SessionStore(f.Folder);
        a.Save(Windows("https://a.example/", "https://b.example/"));
        a.KeepCopy();
        File.WriteAllText(f["session.json"], "{\"version\":1,\"windows\":[{\"ta");
        Assert.Equal(2, SessionStore.TabCount(a.Load()));
    }

    [Fact]
    public void Empty_session_does_not_push_out_good_copies()
    {
        using var f = new Scratch();
        var a = new SessionStore(f.Folder);
        a.Save(Windows("https://a.example/"));
        a.KeepCopy();
        a.Save([]);
        a.KeepCopy();
        Assert.Single(a.Backups());
    }

    [Fact]
    public void Old_copies_are_limited_and_dated()
    {
        using var f = new Scratch();
        var a = new SessionStore(f.Folder);
        for (var i = 0; i < 10; i++)
        {
            a.Save(Windows($"https://{i}.example/"));
            File.SetLastWriteTime(f["session.json"], new DateTime(2026, 1, 1).AddHours(i));
            a.KeepCopy();
        }
        Assert.Equal(SessionStore.Copies, a.Backups().Count);
        Assert.Equal(new DateTime(2026, 1, 1, 9, 0, 0), SessionStore.When(a.Backups()[0]));
        a.Forget();
        Assert.Null(a.Load());
        Assert.Empty(a.Backups());
    }

    [Fact]
    public void Valid()
    {
        Assert.False(SessionStore.Valid(null));
        Assert.False(SessionStore.Valid(Json.Parse("{\"version\":2,\"windows\":[]}")));
        Assert.False(SessionStore.Valid(Json.Parse("{\"version\":1,\"windows\":[5]}")));
        Assert.True(SessionStore.Valid(Json.Parse("{\"version\":1,\"windows\":[]}")));
    }
}

static class More
{
    public static JsonList With(this JsonList list, IEnumerable<object?> items)
    {
        list.AddRange(items);
        return list;
    }
}

public class JsonTests
{
    [Fact]
    public void There_and_back()
    {
        const string text = "{\"a\":[1,2.5,-3e2,true,false,null],\"b\":{\"c\":\"\\u00e9 \\\"q\\\" \\n\"},\"d\":[]}";
        var once = Json.Parse(text);
        Assert.Equal(Json.Write(once), Json.Write(Json.Parse(Json.Write(once))));
        Assert.Equal("é \"q\" \n", ((JsonMap)once!).Map("b")!.Text("c"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("[1,]")]
    [InlineData("{\"a\" 1}")]
    [InlineData("nul")]
    [InlineData("\"abc")]
    [InlineData("[1] x")]
    [InlineData("1.2.3")]
    public void Nonsense(string text) => Assert.Null(Json.TryParse(text));

    [Fact]
    public void Too_deep_is_refused_not_a_crash() => Assert.Null(Json.TryParse(new string('[', 100_000)));

    [Fact]
    public void Script_can_hold_it() => Assert.DoesNotContain("</script>", Json.Quote("</script>"));
}

public class MeterTests
{
    sealed class Fake(Dictionary<int, (long, double)> table) : IProcessReader
    {
        public (long Memory, double Seconds, long Present)? Read(int pid) => table.TryGetValue(pid, out var x) ? (x.Item1, x.Item2, x.Item1 / 2) : null;
    }

    [Fact]
    public void Shared_process_is_labelled_not_divided()
    {
        var m = new Meter(new Fake(new() { [1] = (100, 0), [11] = (40, 0), [12] = (60, 0), [13] = (8, 0) }), () => 1);
        var s = m.Sample(1, [11, 12, 13], [new(11, [1, 2], []), new(12, [3], [])]);
        Assert.Equal((40, 2), (s.Tabs[1].Memory, s.Tabs[1].SharedBy));
        Assert.Equal((40, 2), (s.Tabs[2].Memory, s.Tabs[2].SharedBy));
        Assert.Equal((60, 1), (s.Tabs[3].Memory, s.Tabs[3].SharedBy));
        Assert.Equal((100, 8, 1, 208), (s.Core.Memory, s.Helpers.Memory, s.HelperCount, s.Total));
    }

    [Fact]
    public void Frames_go_to_their_tab_when_it_is_the_only_one()
    {
        var m = new Meter(new Fake(new() { [1] = (1, 0), [5] = (10, 0), [6] = (20, 0), [7] = (30, 0) }), () => 1);
        var s = m.Sample(1, [5, 6, 7], [new(5, [], [1]), new(6, [], [1]), new(7, [], [1, 2])]);
        Assert.Equal(30, s.Frames[1].Memory);
        Assert.Equal(30, s.Helpers.Memory);
    }

    [Fact]
    public void Processor_use_and_processes_that_end()
    {
        var table = new Dictionary<int, (long, double)> { [1] = (1, 0), [2] = (1, 10) };
        var now = 0.0;
        var m = new Meter(new Fake(table), () => now);
        m.Sample(1, [2], [new(2, [7], [])]);
        now = 2;
        table[2] = (1, 11);
        Assert.Equal(50, m.Sample(1, [2], [new(2, [7], [])]).Tabs[7].Cpu, 3);
        table.Remove(2);
        Assert.Empty(m.Sample(1, [2], [new(2, [7], [])]).Tabs);
    }
}

public class TidyTests
{
    [Fact]
    public void Same_sites_come_together() =>
        Assert.Equal([0, 2, 5, 1, 4, 3], Tidy.BySite(["a", "b", "A", "c", "b", "a"]));

    [Theory]
    [InlineData(-1, "1,3")]
    [InlineData(3, "0,1")]
    public void Of_the_same_page_one_stays(int front, string close) =>
        Assert.Equal(close, string.Join(',', Tidy.Twice(["https://a.test/", "https://a.test/#part", "https://b.test/", "https://a.test/", "", "", "https://c.test/#/one", "https://c.test/#/two"], front)));
}
