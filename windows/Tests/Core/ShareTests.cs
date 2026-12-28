using Xunit;

namespace Bebrow.Tests;

public class ShareTests
{
    static readonly JsonMap All = Scratch.Rules("share.json");
    public static IEnumerable<object[]> Cases() => All.List("cases").Select(c => new object[] { ((JsonMap)c!).Text("name") });

    static Dictionary<string, Mark> Marks(JsonMap? m) => (m ?? []).ToDictionary(x => x.Key, x => ((JsonList)x.Value!) is [double gone] ? new Mark("", "", 0, gone, true)
        : new Mark((string)((JsonList)x.Value!)[0]!, (string)((JsonList)x.Value!)[1]!, (double)((JsonList)x.Value!)[2]!, (double)((JsonList)x.Value!)[3]!, false), StringComparer.Ordinal);
    static List<Entry> Here(JsonMap c) => [.. c.List("here").OfType<JsonList>().Select(e => new Entry((string)e[0]!, (string)e[1]!, (double)e[3]!, 1, (string)e[2]!))];

    [Theory, MemberData(nameof(Cases))]
    public void Bookmarks_of_several_computers(string name)
    {
        var c = All.List("cases").OfType<JsonMap>().Single(x => x.Text("name") == name);
        var (known, here, now) = (Marks(c.Map("known")), Here(c), c.Number("now", 1000));
        List<Computer> others = [.. c.List("others").OfType<JsonMap>().Select(o => new Computer { Marks = Marks(o) })];
        if (c.Flag("join")) Share.Join(known, here, others, now); else Share.Notice(known, here, now);
        Share.Take(known, others);
        Assert.Equal(Marks(c.Map("after")).OrderBy(x => x.Key, StringComparer.Ordinal), known.OrderBy(x => x.Key, StringComparer.Ordinal));
        var (add, change, remove) = Share.Steps(known, here);
        var todo = c.Map("do")!;
        Assert.Equal(todo.List("add"), add.Select(e => e.Url));
        Assert.Equal(todo.List("change"), change.Select(e => e.Url));
        Assert.Equal(todo.List("remove"), remove);
    }

    /// <summary>Three computers change things at random and look into the folder at random. In the end all have the same.</summary>
    [Fact]
    public void All_computers_come_to_the_same_end()
    {
        for (var seed = 0; seed < 40; seed++)
        {
            var r = new Random(seed);
            var here = Enumerable.Range(0, 3).Select(_ => new Dictionary<string, Entry>()).ToArray();
            var files = Enumerable.Range(0, 3).Select(i => new Computer { Id = Share.NewId(), Name = "PC" + i }).ToArray();
            var joined = new bool[3];
            double now = 1000;
            void Look(int i)
            {
                var others = files.Where((f, j) => j != i && joined[j]).Select(f => Computer.Read(Json.Parse(Json.Write(f.ToJson())))!).ToList();
                if (joined[i]) Share.Notice(files[i].Marks, here[i].Values, now + i * 7); else Share.Join(files[i].Marks, here[i].Values, others, now);
                joined[i] = true;
                Share.Take(files[i].Marks, others);
                var (add, change, remove) = Share.Steps(files[i].Marks, here[i].Values);
                foreach (var e in add.Concat(change)) here[i][e.Url] = e;
                foreach (var u in remove) here[i].Remove(u);
            }
            for (var step = 0; step < 200; step++, now += r.Next(1, 50))
            {
                var i = r.Next(3);
                var url = $"https://{r.Next(12)}.example/";
                switch (r.Next(4))
                {
                    case 0: here[i][url] = new(url, "t" + r.Next(5), now, 1, "f" + r.Next(3)); break;
                    case 1: here[i].Remove(url); break;
                    default: Look(i); break;
                }
            }
            for (var i = 0; i < 9; i++) { Look(i % 3); now++; }
            Assert.Equal(Said(here[0]), Said(here[1]));
            Assert.Equal(Said(here[0]), Said(here[2]));
        }
        static List<string> Said(Dictionary<string, Entry> all) => [.. all.Values.Select(e => $"{e.Url} {e.Title} {e.Folder}").Order(StringComparer.Ordinal)];
    }

    [Fact]
    public void Many_gone_at_once_are_noticed()
    {
        var known = Enumerable.Range(0, 30).ToDictionary(i => $"https://{i}.example/", _ => new Mark("t", "", 1, 1, false));
        List<Entry> Left(int n) => [.. known.Keys.Take(n).Select(u => new Entry(u, "t", 1))];
        Assert.True(Share.ManyGone(known, []));
        Assert.True(Share.ManyGone(known, Left(14)));
        Assert.False(Share.ManyGone(known, Left(15)));
        Assert.False(Share.ManyGone(known.Take(8).ToDictionary(), []));
    }

    [Fact]
    public void What_others_wrote_is_checked()
    {
        var id = Share.NewId();
        Assert.True(Share.IsId(id));
        Assert.Null(Computer.Read(null));
        Assert.Null(Computer.Read(Json.Parse("{\"bebrow\":1,\"id\":\"../../x\"}")));
        Assert.Null(Computer.Read(Json.Parse($"{{\"bebrow\":2,\"id\":\"{id}\"}}")));
        var c = Computer.Read(Json.Parse($$$"""
            {"bebrow":1,"id":"{{{id}}}","name":"Lap\ntop","when":5,"bookmarks":{"javascript:alert(1)":{"title":"x","changed":5},"https://a.example/":{"title":"A\u0007","folder":7,"added":-3,"changed":5},
             "https://b.example/":{"changed":"soon"},"https://c.example/":7,"file:///etc/passwd":{"changed":5}},"tabs":[{"url":"data:text/html,x"},{"url":"https://t.example/","title":"T"},5],
             "sent":[{"key":"{{{id}}}","to":"{{{id}}}","url":"file:///C:/x.exe"},{"key":"{{{id}}}","to":"{{{id}}}","url":"https://s.example/","title":"S","when":9}]}
            """))!;
        Assert.Equal("Lap top", c.Name);
        Assert.Equal(new Mark("A", "", 5, 5, false), Assert.Single(c.Marks).Value);
        Assert.Equal("https://t.example/", Assert.Single(c.Tabs).Url);
        Assert.Equal("https://s.example/", Assert.Single(c.Sent).Url);
        Assert.Equal($"Bebrow on A-B-C ({id}).json", Share.FileName("A/B:C", id));
    }

    [Fact]
    public void A_sent_page_arrives_once_and_only_where_it_should()
    {
        var (a, b, key) = (Share.NewId(), Share.NewId(), Share.NewId());
        Computer from = new() { Id = a, Name = "A", Sent = [new(key, b, "https://x.example/", "X", 100)] };
        Assert.Equal("https://x.example/", Assert.Single(Share.Arrived([from], b, [], 200)).Page.Url);
        Assert.Empty(Share.Arrived([from], a, [], 200));
        Assert.Empty(Share.Arrived([from], b, [key], 200));
        Assert.Empty(Share.Arrived([from], b, [], 1e8));
        Assert.Equal(Share.MostSent, Share.Kept(Enumerable.Range(0, 50).Select(i => new Sent(key, b, "https://x.example/", "", i)), 100).Count);
        Computer twin = new() { Id = a, Name = "A", When = 9 };
        Assert.Same(twin, Assert.Single(Share.Newest([from, twin, new() { Id = b }], b)));
    }
}
