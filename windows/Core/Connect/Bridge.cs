namespace Bebrow.Connecting;

/// <summary>
/// “Bebrow.exe --mcp”: what an AI app starts to reach the running BeBrow. It speaks the Model Context Protocol, in its version
/// with a greeting and in the one without, and hands each step on through the pipe. It decides nothing. The extension for the
/// Claude app does the same in connect/server/index.js, because that app brings Node and starts such extensions by itself.
/// </summary>
public sealed class Bridge
{
    const string Meta = "io.modelcontextprotocol/";
    static readonly string[] Old = ["2025-11-25", "2025-06-18", "2025-03-26", "2024-11-05"];
    const string Newest = "2026-07-28";
    public const string Closed = "BeBrow is not open, or connected apps are switched off there. Ask the person to open BeBrow and to switch on “Let AI apps on this computer use BeBrow” in its settings, under Connected apps.";

    readonly Lines _app;
    readonly JsonMap _own, _me;
    readonly Func<Task<(Stream Pipe, string Secret)>> _open;
    readonly Dictionary<double, TaskCompletionSource<Reply>> _waiting = [];
    readonly Dictionary<string, double> _calls = [];
    string _client = "";
    double _next;
    Task<Lines>? _line;

    /// <param name="tools">connect/server/tools.json.</param>
    /// <param name="open">Goes to the running BeBrow. Throws an IOException when there is none.</param>
    public Bridge(Stream input, Stream output, string tools, string version, Func<Task<(Stream Pipe, string Secret)>> open)
    {
        (_app, _own, _open) = (new(input, output), (JsonMap)Json.Parse(tools)!, open);
        _me = new() { ["name"] = "bebrow", ["title"] = "BeBrow", ["version"] = version };
    }

    public async Task Run()
    {
        while (await _app.Next() is { } line)
        {
            if (line.Trim().Length == 0) continue;
            if (Json.TryParse(line) is not JsonMap m) { await _app.Say(new() { ["jsonrpc"] = "2.0", ["id"] = null, ["error"] = Error(-32700, "Parse error") }); continue; }
            if (m.Text("method") == "notifications/cancelled") Cancel(Json.Write(m.Map("params")?.GetValueOrDefault("requestId")));
            else if (m.Text("method").Length > 0 && m.GetValueOrDefault("id") is { } id) _ = Answer(id, m.Text("method"), m.Map("params") ?? []);
        }
    }

    static JsonMap Error(int code, string message, JsonMap? data = null)
    {
        var e = new JsonMap { ["code"] = code, ["message"] = message };
        if (data is not null) e["data"] = data;
        return e;
    }

    async Task Answer(object id, string method, JsonMap with)
    {
        var answer = new JsonMap { ["jsonrpc"] = "2.0", ["id"] = id };
        var version = with.Map("_meta")?.Text(Meta + "protocolVersion") ?? "";
        if (version.Length > 0 && version != Newest) answer["error"] = Error(-32022, "Unsupported protocol version", new() { ["supported"] = new JsonList { Newest }, ["requested"] = version });
        else
        {
            if ((with.Map("clientInfo") ?? with.Map("_meta")?.Map(Meta + "clientInfo")) is { } c) _client = $"{c.Text("title", c.Text("name"))} {c.Text("version")}".Trim();
            JsonMap? result = method switch
            {
                "initialize" => new()
                {
                    ["protocolVersion"] = Old.Contains(with.Text("protocolVersion")) ? with.Text("protocolVersion") : Old[0],
                    ["capabilities"] = new JsonMap { ["tools"] = new JsonMap() }, ["serverInfo"] = _me, ["instructions"] = _own.Text("instructions"),
                },
                "server/discover" => new()
                {
                    ["supportedVersions"] = new JsonList { Newest }, ["capabilities"] = new JsonMap { ["tools"] = new JsonMap() }, ["instructions"] = _own.Text("instructions"),
                    ["ttlMs"] = 3600000, ["cacheScope"] = "public", ["_meta"] = new JsonMap { [Meta + "serverInfo"] = _me },
                },
                "ping" => [],
                "tools/list" when version.Length > 0 => new() { ["tools"] = _own.List("tools"), ["ttlMs"] = 3600000, ["cacheScope"] = "public" },
                "tools/list" => new() { ["tools"] = _own.List("tools") },
                "tools/call" when _own.List("tools").OfType<JsonMap>().Any(t => t.Text("name") == with.Text("name")) => await Call(Json.Write(id), with.Text("name"), with.Map("arguments") ?? []),
                _ => null,
            };
            if (result is null) answer["error"] = method == "tools/call" ? Error(-32602, $"Unknown tool: {with.Text("name")}") : Error(-32601, $"Method not found: {method}");
            else
            {
                if (version.Length > 0 || method == "server/discover") result["resultType"] = "complete";
                answer["result"] = result;
            }
        }
        try { await _app.Say(answer); }
        catch (Exception e) when (e is IOException or ObjectDisposedException) { }
    }

    // -- BeBrow ---------------------------------------------------------------------------------------------------------------

    async Task<JsonMap> Call(string asked, string tool, JsonMap input)
    {
        Reply r;
        var wait = new TaskCompletionSource<Reply>(TaskCreationOptions.RunContinuationsAsynchronously);
        double id;
        lock (_waiting) id = ++_next;
        try
        {
            // Opened with the first step, not with the app: an app that only starts leaves BeBrow in peace.
            Task<Lines> line;
            lock (_waiting) line = _line ??= Connect();
            var to = await line;
            lock (_waiting) (_waiting[id], _calls[asked]) = (wait, id);
            await to.Say(new() { ["id"] = id, ["tool"] = tool, ["with"] = input });
            r = await wait.Task;
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or UnauthorizedAccessException or TimeoutException)
        {
            lock (_waiting) _line = null;
            r = new(Closed, Failed: true);
        }
        lock (_waiting) { _waiting.Remove(id); _calls.Remove(asked); }
        var content = new JsonList();
        if (r.Picture.Length > 0) content.Add(new JsonMap { ["type"] = "image", ["data"] = r.Picture, ["mimeType"] = "image/jpeg" });
        content.Add(new JsonMap { ["type"] = "text", ["text"] = r.Text });
        var result = new JsonMap { ["content"] = content };
        if (r.Failed) result["isError"] = true;
        return result;
    }

    async Task<Lines> Connect()
    {
        Stream? pipe = null;
        var secret = "";
        // BeBrow may be starting just now, or a new version is being put in, so it gets a few seconds.
        for (var until = Environment.TickCount64 + 4000; pipe is null; )
            try { (pipe, secret) = await _open(); }
            catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException && Environment.TickCount64 < until) { await Task.Delay(250); }
        var line = new Lines(pipe, pipe);
        await line.Say(new() { ["hello"] = 1, ["secret"] = secret, ["client"] = _client });
        if (Json.TryParse(await line.Next()) is not JsonMap m || !m.Flag("ok")) throw new IOException("not let in");
        _ = Task.Run(async () =>
        {
            try
            {
                while (await line.Next() is { } l)
                    if (Json.TryParse(l) is JsonMap a)
                    {
                        TaskCompletionSource<Reply>? to;
                        lock (_waiting) _waiting.TryGetValue(a.Number("id"), out to);
                        to?.TrySetResult(new(a.Text("text"), a.Text("picture"), a.Flag("failed")));
                    }
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException) { }
            lock (_waiting)
            {
                _line = null;
                foreach (var w in _waiting.Values) w.TrySetResult(new("BeBrow was closed, or the connection was ended there.", Failed: true));
            }
        });
        return line;
    }

    void Cancel(string asked)
    {
        double id;
        Task<Lines>? line;
        lock (_waiting) { if (!_calls.TryGetValue(asked, out id)) return; line = _line; }
        if (line is { IsCompletedSuccessfully: true }) _ = line.Result.Say(new() { ["cancel"] = id });
    }
}
