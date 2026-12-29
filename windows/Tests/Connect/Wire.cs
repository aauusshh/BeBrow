using System.Diagnostics;
using System.IO.Pipes;
using Bebrow.Connecting;

namespace Bebrow.Tests;

/// <summary>A Bebrow that can be reached the way the real one can, but with a plain pipe.</summary>
sealed class Gate : IDisposable
{
    readonly CancellationTokenSource _end = new();
    public Door Door { get; }
    public string File { get; }

    public Gate(string folder, Func<string, Func<string, JsonMap, CancellationToken, Task<Reply>>> hello)
    {
        Door = Door.New(OperatingSystem.IsWindows() ? @"\\.\pipe\bebrow-test-" : Path.Combine(folder, "bebrow-"));
        File = Path.Combine(folder, "connect.json");
        System.IO.File.WriteAllText(File, Door.Write());
        _ = Task.Run(async () =>
        {
            while (!_end.IsCancellationRequested)
            {
                var pipe = new NamedPipeServerStream(Door.Pipe.Replace(@"\\.\pipe\", ""), PipeDirection.InOut, 8, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                try { await pipe.WaitForConnectionAsync(_end.Token); }
                catch (OperationCanceledException) { pipe.Dispose(); return; }
                _ = Line.Serve(pipe, Door.Secret, hello, _end.Token);
            }
        });
    }

    /// <summary>Goes in, as Bebrow.exe --mcp does.</summary>
    public static async Task<(Stream, string)> Enter(string file)
    {
        if (Door.Read(await System.IO.File.ReadAllTextAsync(file)) is not { } door) throw new IOException("no door");
        var pipe = new NamedPipeClientStream(".", door.Pipe.Replace(@"\\.\pipe\", ""), PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(1000);
        return (pipe, door.Secret);
    }

    public void Dispose() { _end.Cancel(); System.IO.File.Delete(File); }
}

partial class Scene
{
    public static void WaysIn() { Add(WrongSecret); Add(BothBridges); }

    static async Task WrongSecret(Scene s)
    {
        var folder = Directory.CreateTempSubdirectory("connect-wire-").FullName;
        var called = 0;
        using var gate = new Gate(folder, _ => { called++; return (_, _, _) => Task.FromResult(new Reply("in")); });
        foreach (var hello in (string[])["{\"hello\":1,\"secret\":\"guess\"}", "{\"hello\":1}", "GET / HTTP/1.1", "{\"id\":1,\"tool\":\"read\",\"with\":{}}", new string('x', 5 << 20)])
        {
            var (pipe, _) = await Gate.Enter(gate.File);
            using (pipe)
            {
                try
                {
                    await pipe.WriteAsync(System.Text.Encoding.UTF8.GetBytes(hello + "\n{\"id\":2,\"tool\":\"read\",\"with\":{}}\n"));
                    Same(await pipe.ReadAsync(new byte[100]).AsTask().WaitAsync(TimeSpan.FromSeconds(8)), 0);
                }
                catch (IOException) { } // hung up on
            }
        }
        Same(called, 0);
    }

    static async Task BothBridges(Scene s)
    {
        await s.Show("<h1>Tea</h1><button onclick=\"this.textContent='Loaded'\">Load</button><button>Send</button>", open: false);
        var folder = Directory.CreateTempSubdirectory("connect-wire-").FullName;
        var names = new List<string>();
        var me = Environment.ProcessPath!;
        var dll = Path.Combine(AppContext.BaseDirectory, "ConnectScenes.dll");
        foreach (var (program, args) in ((string, string[])[])[("node", [Path.Combine(Program.Root, "connect/server/index.js")]), Path.GetFileNameWithoutExtension(me) == "dotnet" ? (me, [dll, "--bridge"]) : (me, ["--bridge"])])
        {
            // Bebrow is closed: the app still starts, and is told what to do.
            using (var app = new McpApp(program, args, Path.Combine(folder, "nothing.json")))
            {
                var hi = (await app.Ask("initialize", new() { ["protocolVersion"] = "2025-06-18", ["capabilities"] = new JsonMap(), ["clientInfo"] = new JsonMap { ["name"] = "claude-ai", ["version"] = "0.1" } })).Map("result")!;
                Same(hi.Text("protocolVersion"), "2025-06-18");
                Check(hi.Map("capabilities")!.ContainsKey("tools") && hi.Map("serverInfo")!.Text("name") == "bebrow" && hi.Text("instructions").Length > 100);
                await app.Tell(new() { ["method"] = "notifications/initialized" });
                Same((await app.Ask("tools/list")).Map("result")!.List("tools").Count, 6);
                var closed = (await app.Ask("tools/call", new() { ["name"] = "read", ["arguments"] = new JsonMap() })).Map("result")!;
                Check(closed.Flag("isError") && ((JsonMap)closed.List("content")[0]!).Text("text").Contains("Ask the person to open Bebrow"));
                Same(await app.End(), 0);
            }
            // Bebrow ended without tidying up: its door is written down, and nobody is behind it. The program lives on and says so.
            File.WriteAllText(Path.Combine(folder, "left.json"), Door.New(Path.Combine(folder, "nobody-")).Write());
            using (var app = new McpApp(program, args, Path.Combine(folder, "left.json")))
            {
                await app.Ask("initialize", new() { ["protocolVersion"] = "2025-06-18" });
                for (var i = 0; i < 2; i++) Has(Json.Write(await app.Ask("tools/call", new() { ["name"] = "read", ["arguments"] = new JsonMap() })), "Ask the person to open Bebrow");
                Same(await app.End(), 0);
            }
            // Bebrow was updated and the extension was not: Bebrow's list counts. A damaged one does not.
            if (program == "node")
                foreach (var (text, name) in new[] { ("{\"instructions\":\"Newer words\",\"tools\":[{\"name\":\"newer\",\"inputSchema\":{\"type\":\"object\"}}]}", "newer"), ("{\"instructions\":\"Newer words\",\"tools\":[{\"name\"", "open"), ("{\"tools\":[]}", "open") })
                {
                    File.WriteAllText(Path.Combine(folder, "connect-tools.json"), text);
                    using var app = new McpApp(program, args, Path.Combine(folder, "nothing.json"));
                    var hi = (await app.Ask("initialize", new() { ["protocolVersion"] = "2025-06-18" })).Map("result")!;
                    Same(hi.Text("instructions") == "Newer words", name == "newer");
                    Same(((JsonMap)(await app.Ask("tools/list")).Map("result")!.List("tools")[0]!).Text("name"), name);
                    Same(await app.End(), 0);
                    File.Delete(Path.Combine(folder, "connect-tools.json"));
                }
            // Bebrow is starting, or has just closed and opens again: the step waits a little, and the connection stays the same.
            using (var app = new McpApp(program, args, Path.Combine(folder, "connect.json")))
            {
                await app.Ask("initialize", new() { ["protocolVersion"] = "2025-06-18", ["clientInfo"] = new JsonMap { ["name"] = "early", ["version"] = "1" } });
                for (var i = 0; i < 2; i++)
                {
                    var asked = app.Ask("tools/call", new() { ["name"] = "tabs", ["arguments"] = new JsonMap() });
                    await Task.Delay(1500);
                    Check(!asked.IsCompleted);
                    using (new Gate(folder, n => s.Worker.Call))
                    {
                        var r = (await asked).Map("result")!;
                        Check(!r.Flag("isError"), Json.Write(r));
                    }
                    await Task.Delay(300);
                }
                Same(await app.End(), 0);
            }
            using var gate = new Gate(folder, n => { names.Add(n); return s.Worker.Call; });
            using (var app = new McpApp(program, args, gate.File))
            {
                await app.Ask("initialize", new() { ["protocolVersion"] = "1999-01-01", ["clientInfo"] = new JsonMap { ["name"] = "some-app", ["title"] = "Some app", ["version"] = "2" } });
                await app.Tell(new() { ["method"] = "notifications/initialized" });
                Same((await app.Ask("ping", id: "abc")).Map("result")!.Count, 0);
                Same((int)(await app.Ask("resources/list")).Map("error")!.Number("code"), -32601);
                Same((int)(await app.Ask("tools/call", new() { ["name"] = "format_disk" })).Map("error")!.Number("code"), -32602);
                var page = (await app.Ask("tools/call", new() { ["name"] = "open", ["arguments"] = new JsonMap { ["url"] = "http://shop.example/scene" } })).Map("result")!;
                Has(((JsonMap)page.List("content")[0]!).Text("text"), "# Tea", "button Load]");
                Check(!page.ContainsKey("isError") && !page.ContainsKey("resultType"));
                var steps = new JsonList { new JsonMap { ["click"] = "Load" } };
                Has(((JsonMap)(await app.Ask("tools/call", new() { ["name"] = "act", ["arguments"] = new JsonMap { ["steps"] = steps } })).Map("result")!.List("content")[0]!).Text("text"), "button Loaded]");
                var picture = (await app.Ask("tools/call", new() { ["name"] = "look" })).Map("result")!.List("content").OfType<JsonMap>().ToList();
                Check(picture[0].Text("type") == "image" && picture[0].Text("mimeType") == "image/jpeg" && picture[1].Text("text").Contains('×'));
                // A question stands open, and the app gives the call up.
                var away = new TaskCompletionSource();
                s.Room.Away = away.Task;
                await app.Tell(new() { ["id"] = 77.0, ["method"] = "tools/call", ["params"] = new JsonMap { ["name"] = "act", ["arguments"] = new JsonMap { ["steps"] = new JsonList { new JsonMap { ["click"] = "Send" } } } } });
                await Task.Delay(1200);
                await app.Tell(new() { ["method"] = "notifications/cancelled", ["params"] = new JsonMap { ["requestId"] = 77.0 } });
                Has(Json.Write(await app.Hear()), "cancelled");
                s.Room.Away = Task.CompletedTask;
            }
            using (var app = new McpApp(program, args, gate.File)) // the newer protocol, without a greeting
            {
                var meta = new JsonMap { ["io.modelcontextprotocol/protocolVersion"] = "2026-07-28", ["io.modelcontextprotocol/clientInfo"] = new JsonMap { ["name"] = "newer-app", ["version"] = "9" }, ["io.modelcontextprotocol/clientCapabilities"] = new JsonMap() };
                var found = (await app.Ask("server/discover", new() { ["_meta"] = meta })).Map("result")!;
                Check(found.Text("resultType") == "complete" && found.List("supportedVersions").Contains("2026-07-28") && found.Map("_meta")!.Map("io.modelcontextprotocol/serverInfo")!.Text("name") == "bebrow");
                var list = (await app.Ask("tools/list", new() { ["_meta"] = meta })).Map("result")!;
                Check(list.Text("resultType") == "complete" && list.List("tools").Count == 6 && list.Number("ttlMs") > 0);
                var read = (await app.Ask("tools/call", new() { ["_meta"] = meta, ["name"] = "read", ["arguments"] = new JsonMap() })).Map("result")!;
                Check(read.Text("resultType") == "complete" && ((JsonMap)read.List("content")[0]!).Text("text").Contains("# Tea"));
                var wrong = new JsonMap { ["io.modelcontextprotocol/protocolVersion"] = "2031-01-01" };
                Same((int)(await app.Ask("tools/list", new() { ["_meta"] = wrong })).Map("error")!.Number("code"), -32022);
                Same(await app.End(), 0);
            }
            Same(string.Join(",", names), "Some app 2,newer-app 9");
            names.Clear();
        }
    }
}
