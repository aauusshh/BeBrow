using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using Bebrow.Connecting;
using Bebrow.Kit;

namespace Bebrow.Tests;

/// <summary>
/// The real BeBrow with the real internet, used by a connected app, for whole tasks on real websites:
///     BebrowTests.exe --drive=folder [--real=sites.txt]
/// Files called 1.json, 2.json … in the folder hold lists of steps: what the app asks for, and what the person answers when
/// BeBrow asks. For each comes one with the same number and .out.json. The app is a program outside that starts the
/// connector out of the package that the Claude app installs, and speaks as that app does. Nothing in here is part of BeBrow.
/// With a list of sites, each is read once and compared with what the engine shows, see Tests/Connect/RealSites.cs.
/// </summary>
static class Drive
{
    public static int Run(string folder, string sites)
    {
        Directory.CreateDirectory(folder);
        Engine.ForTests = Environment.GetEnvironmentVariable("BEBROW_EXTRA") ?? "";
        CrashNote.Watch(Path.Combine(Runner.Out, "crashes.txt"));
        Win.OleInitialize(0);
        Win.SetCurrentProcessExplicitAppUserModelID("Bebrow.Tests");
        Surface.Crash = Program.Log;
        Later.Start();
        SynchronizationContext.SetSynchronizationContext(new Runner.OnWindowThread());
        Later.Run(() => _ = Go(folder, sites));
        Win.Loop();
        return 0;
    }

    static async Task Go(string folder, string sites)
    {
        try
        {
            var t = new Tester();
            await t.Start(s => s["connect_on"] = true);
            if (sites.Length > 0) await Read(t, sites);
            else await Listen(t, folder);
            await t.Stop();
        }
        catch (Exception e) { Console.WriteLine(e); }
        Process.GetCurrentProcess().Kill(false);
    }

    static async Task Read(Tester t, string sites)
    {
        var g = new Guest(t.B.Connections, new Caller("Test app", "", "", "", false), "Test app");
        var all = RealSites.Sites(sites);
        for (var i = 0; i < all.Count; i++)
        {
            var tab = g.New();
            g.Show(tab);
            g.Window!.Raise();
            await RealSites.Read(tab, all[i], i, Runner.Out, Connections.Script, Built.Text("connect.json"));
            g.Close(tab);
        }
    }

    static async Task Listen(Tester t, string folder)
    {
        McpApp? app = null;
        for (var n = 1; ; n++)
        {
            var path = Path.Combine(folder, $"{n}.json");
            for (var waited = 0; !File.Exists(path); waited++)
            {
                if (File.Exists(Path.Combine(folder, "end")) || waited > 7 * 60 * 25) return; // 25 minutes without anything to do
                await Task.Delay(143);
            }
            var results = new JsonList();
            foreach (var step in ((JsonList)Json.Parse(await File.ReadAllTextAsync(path))!).OfType<JsonMap>())
            {
                try { results.Add(await Do(step)); }
                catch (Exception e) { results.Add(new JsonMap { ["error"] = e.ToString() }); }
            }
            await File.WriteAllTextAsync(path[..^5] + ".tmp", Json.Write(results));
            File.Move(path[..^5] + ".tmp", path[..^5] + ".out.json", true);
        }

        async Task<JsonMap> Do(JsonMap step)
        {
            if (step.Text("trust").Length > 0)
            {
                foreach (var a in t.B.Connections.Allowed) t.B.Connections.Let(a.Key, step.Text("trust"));
                return new() { ["trust"] = t.B.Connections.Allowed.Count };
            }
            if (step.Map("files") is { } some)
            {
                // The folder that apps may upload from, with these files in it.
                var place = t.NewFolder("for sites");
                foreach (var (name, text) in some) File.WriteAllText(Path.Combine(place, name), (string)text!);
                t.B.Connections.Folder = place;
                return new() { ["files"] = some.Count };
            }
            if (step.Flag("fresh"))
            {
                // A new talk: the app starts again, and its window is closed.
                if (app is not null) { await app.End(); app = null; }
                await Task.Delay(500);
                while (t.B.Windows.Count > 1) { t.B.Windows[^1].AskCloseWindow(); await Task.Delay(300); }
                return new() { ["fresh"] = true };
            }
            var its = t.B.EachWindow.FirstOrDefault(w => w.Guest is not null);
            if (step.Text("js").Length > 0) return new() { ["js"] = its?.Current is { } c ? await Tester.Js(c, step.Text("js")) : null };
            if (step.Flag("shot"))
            {
                var file = Path.Combine(folder, "shot.png");
                if (its is not null) { its.Raise(); await Task.Delay(400); Tester.Picture(its.Outside, file); }
                return new() { ["png"] = File.Exists(file) ? Convert.ToBase64String(await File.ReadAllBytesAsync(file)) : "" };
            }
            if (app is null)
            {
                var place = t.NewFolder("extension");
                using (var zip = new ZipArchive(new MemoryStream(Bundle.Make(n => Built.Bytes("connect/" + n), Browser.Version)))) zip.ExtractToDirectory(place);
                app = new McpApp("node", [Path.Combine(place, "server", "index.js")]) { Patience = 240 };
                await app.Ask("initialize", new() { ["protocolVersion"] = "2025-06-18", ["capabilities"] = new JsonMap(), ["clientInfo"] = new JsonMap { ["name"] = "test-app", ["title"] = "Test app", ["version"] = "1" } });
                await app.Tell(new() { ["method"] = "notifications/initialized" });
            }
            var clock = Stopwatch.StartNew();
            var call = app.Ask("tools/call", new() { ["name"] = step.Text("tool"), ["arguments"] = step.Map("with") ?? [] });
            var asked = new JsonList();
            var wanted = step.List("yes").OfType<string>().ToList();
            while (!call.IsCompleted)
            {
                if (t.B.EachWindow.FirstOrDefault(w => w.Guests is { Visible: true, Card: not null, Ready: true }) is { } w)
                {
                    var card = w.Guests.Card!;
                    // The person lets the app onto sites, and says yes to anything else only where the step tells so.
                    var site = card.Title.Contains("use BeBrow?") || card.Title.Contains(" use ") || card.Title.Contains("click and type on") || card.Title.Contains("open this address");
                    var answer = site || wanted.Any(card.Title.Contains) ? Card.Yes : Card.No;
                    asked.Add($"{card.Title} | {card.Quote} | {card.Reason} -> {answer}");
                    w.Guests.Press(answer);
                }
                await Task.Delay(40);
            }
            var a_ = await call;
            var told = a_.Map("result") is { } r ? string.Join("\n", r.List("content").OfType<JsonMap>().Select(c => c.Text("type") == "image" ? $"[picture, {c.Text("data").Length} letters]" : c.Text("text"))) : Json.Write(a_);
            return new() { ["told"] = told, ["ms"] = (double)clock.ElapsedMilliseconds, ["asked"] = asked, ["bad"] = a_.Map("result")?.Flag("isError") ?? true };
        }
    }
}
