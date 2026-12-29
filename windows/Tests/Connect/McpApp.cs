using System.Diagnostics;
using Bebrow.Connecting;

namespace Bebrow.Tests;

/// <summary>Plays an AI app: starts a program and talks to it in the Model Context Protocol.</summary>
sealed class McpApp : IDisposable
{
    readonly Process _p;
    readonly Lines _lines;
    int _id;
    /// <summary>How long an answer may take, in seconds.</summary>
    public int Patience { get; init; } = 30;

    /// <param name="door">Where to look for Bebrow. "" for the ordinary place.</param>
    public McpApp(string program, string[] args, string door = "")
    {
        var start = new ProcessStartInfo(program) { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var a in args) start.ArgumentList.Add(a);
        if (door.Length > 0) start.Environment["BEBROW_CONNECT"] = door;
        _p = Process.Start(start)!;
        _lines = new(_p.StandardOutput.BaseStream, _p.StandardInput.BaseStream);
    }

    public Task Tell(JsonMap m) { m["jsonrpc"] = "2.0"; return _lines.Say(m); }

    public async Task<JsonMap> Hear() => Json.Parse(await _lines.Next().WaitAsync(TimeSpan.FromSeconds(Patience)) ?? throw new Wrong("the program ended")) as JsonMap ?? throw new Wrong("that is no object");

    public async Task<JsonMap> Ask(string method, JsonMap? with = null, object? id = null)
    {
        id ??= (double)++_id;
        await Tell(new() { ["id"] = id, ["method"] = method, ["params"] = with ?? [] });
        var a = await Hear();
        Scene.Same(Json.Write(a["id"]), Json.Write(id));
        Scene.Same(a.Text("jsonrpc"), "2.0");
        return a;
    }

    /// <summary>Ends as apps do: by closing the program's input.</summary>
    public async Task<int> End() { _p.StandardInput.Close(); await _p.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)); return _p.ExitCode; }
    public void Dispose() { try { _p.Kill(true); } catch (InvalidOperationException) { } _p.Dispose(); }
}
