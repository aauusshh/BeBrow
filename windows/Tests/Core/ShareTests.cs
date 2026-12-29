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

    /// <summary>Four computers work and write into a real folder at the very same time, while a copying service leaves half-written
    /// files and second copies about. No bookmark may be lost, come back after it was removed, or stand there twice.</summary>
    [Fact]
    public async Task Computers_that_write_at_the_same_moment_lose_nothing()
    {
        using var t = new Scratch();
        const int pcs = 4, rounds = 60;
        var files = Enumerable.Range(0, pcs).Select(i => new Computer { Id = Share.NewId(), Name = "PC" + i }).ToArray();
        var here = files.Select(_ => new Dictionary<string, Entry>()).ToArray();
        var clock = 1000L;
        List<Computer> Others(int i)
        {
            var found = new List<Computer>();
            foreach (var f in Directory.EnumerateFiles(t.Folder, "Bebrow on *.json").ToList()) if (Computer.Read(Files.ReadJson(f)) is { } c) found.Add(c);
            return Share.Newest(found, files[i].Id);
        }
        void Look(int i)
        {
            var now = (double)Interlocked.Increment(ref clock);
            var others = Others(i);
            Share.Notice(files[i].Marks, here[i].Values, now);
            Share.Take(files[i].Marks, others);
            var (add, change, remove) = Share.Steps(files[i].Marks, here[i].Values);
            foreach (var e in add.Concat(change)) here[i][e.Url] = e;
            foreach (var u in remove) here[i].Remove(u);
            files[i].When = now;
            try { Files.WriteJson(Path.Combine(t.Folder, Share.FileName(files[i].Name, files[i].Id)), files[i].ToJson()); }
            catch (IOException) { } // held by a reader for long: told at the next look, as in BeBrow itself
        }
        using var stop = new CancellationTokenSource();
        var copier = Task.Run(() =>
        {
            var r = new Random(5);
            for (var n = 0; !stop.IsCancellationRequested; n++)
                foreach (var f in Directory.EnumerateFiles(t.Folder, "BeBrow on PC*).json").ToList())
                {
                    if (Files.ReadJson(f) is not JsonMap m) continue;
                    var text = Json.Write(m);
                    try { File.WriteAllText(f.Replace(").json", $") conflicted copy {n % 3}.json"), n % 2 == 0 ? text : text[..r.Next(text.Length)]); }
                    catch (IOException) { } // somebody reads it at this moment
                }
        });
        await Task.WhenAll(Enumerable.Range(0, pcs).Select(i => Task.Run(() =>
        {
            for (var n = 0; n < rounds; n++)
            {
                var url = $"https://pc{i}.example/{n}";
                here[i][url] = new(url, $"Page {n}", n, 1, "F" + n % 3);
                here[i]["https://same.example/"] = new("https://same.example/", $"by {i}, {n}", n, 1);
                Look(i);
                if (n % 5 == 4) here[i].Remove($"https://pc{i}.example/{n - 1}"); // thought better of it
            }
            Look(i);
        })));
        stop.Cancel();
        await copier;
        for (var i = 0; i < pcs * 3; i++) Look(i % pcs);
        var wanted = Enumerable.Range(0, pcs).SelectMany(i => Enumerable.Range(0, rounds).Where(n => n % 5 != 3).Select(n => $"https://pc{i}.example/{n}")).Append("https://same.example/").Order(StringComparer.Ordinal);
        foreach (var h in here)
        {
            Assert.Equal(wanted, h.Keys.Order(StringComparer.Ordinal));
            Assert.Equal(here[0]["https://same.example/"].Title, h["https://same.example/"].Title);
            Assert.All(h, e => Assert.True(e.Key == "https://same.example/" || e.Value.Title == "Page " + e.Key.Split('/')[^1]));
        }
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
