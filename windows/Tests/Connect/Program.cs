using System.Reflection;
using Bebrow.Connecting;

namespace Bebrow.Tests;

sealed class Wrong(string why) : Exception(why);

static class Program
{
    /// <summary>The folder of the whole project.</summary>
    public static string Root { get; private set; } = "";

    static string Text(string name) => new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(name)!).ReadToEnd();

    static async Task<int> Main(string[] args)
    {
        string Option(string name, string otherwise) => args.FirstOrDefault(a => a.StartsWith($"--{name}=", StringComparison.Ordinal)) is { } a ? a[(name.Length + 3)..] : otherwise;
        if (args.Contains("--bridge"))
        {
            await new Bridge(Console.OpenStandardInput(), Console.OpenStandardOutput(), Text("tools.json"), "0.0", () => Gate.Enter(Environment.GetEnvironmentVariable("BEBROW_CONNECT")!)).Run();
            return 0;
        }
        var server = Path.GetFullPath(Option("server", "shared/testsite.py"));
        Root = Path.GetDirectoryName(Path.GetDirectoryName(server))!;
        if (Option("serve", "") is { Length: > 0 } folder) return await Serve(folder, Option("browser", "chromium"), int.Parse(Option("port", "0")), Option("person", "yes"));

        if (Option("real", "") is { Length: > 0 } list) return await RealSites.Run(list, Option("out", "real"), Option("browser", "chromium"), int.Parse(Option("many", "4")), Text("eyes.js"), Text("connect.json"), args.Contains("--headed"));

        Scene.WaysIn();
        var only = Option("only", "");
        var chosen = Scene.All.Where(s => only.Length == 0 || only.Split(',').Any(o => s.Name.Contains(o, StringComparison.OrdinalIgnoreCase))).ToList();
        int failed = 0, many = Math.Min(int.Parse(Option("many", "4")), chosen.Count);
        var next = -1;
        // Each line has a browser and a test site of its own, so they can run side by side.
        await Task.WhenAll(Enumerable.Range(0, many).Select(async _ =>
        {
            var site = TestSite.Start(server, Option("python", "python3"));
            try
            {
                using var browser = await Chromium.Start(Option("browser", "chromium"), site.Port);
                for (int i; (i = Interlocked.Increment(ref next)) < chosen.Count;)
                {
                    var (name, run) = chosen[i];
                    await site.Reset();
                    var room = new ChromiumRoom(browser);
                    foreach (var t in browser.Tabs.ToArray()) room.Close(t);
                    await browser.Send("Storage.clearCookies", []);
                    browser.CountAnew();
                    var began = Environment.TickCount64;
                    var scene = new Scene(room, site, Text("eyes.js"), Text("connect.json"));
                    try
                    {
                        await run(scene).WaitAsync(TimeSpan.FromSeconds(90));
                        Console.WriteLine($"ok      {name}  {(Environment.TickCount64 - began) / 1000.0:0.0} s");
                    }
                    catch (Exception e)
                    {
                        Interlocked.Increment(ref failed);
                        Console.WriteLine($"FAILED  {name}: {(e is Wrong ? e.Message : e.ToString())}");
                    }
                }
            }
            finally { site.Stop(); }
        }));
        Console.WriteLine($"{chosen.Count} scenes, {failed} failed");
        return failed > 0 ? 1 : 0;
    }

    /// <summary>Plays a running BeBrow for any AI app, with a person who always gives the same answer.</summary>
    static async Task<int> Serve(string folder, string browser, int port, string person)
    {
        Directory.CreateDirectory(folder);
        using var chromium = await Chromium.Start(browser, port);
        var room = new ChromiumRoom(chromium);
        room.Answers = c =>
        {
            var answer = person == "any" && c.Buttons.Any(b => b.Id == Card.Any) ? Card.Any : person == "no" ? Card.No : Card.Yes;
            Console.WriteLine($"asked: {c.Title} | {c.Quote} | {c.Reason} -> {answer}");
            return answer;
        };
        using var gate = new Gate(folder, name => { Console.WriteLine($"connected: {name}"); var w = new Worker(new(new(Text("connect.json"))), room, Text("eyes.js"), name.Length > 0 ? name : "An app"); room.Cards.Clear(); return w.Call; });
        Console.WriteLine($"ready: {gate.File}");
        await Task.Delay(Timeout.Infinite);
        return 0;
    }
}
