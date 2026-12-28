using System.Security.Cryptography;
using System.Text;

namespace Bebrow.Connecting;

/// <summary>Where a running Bebrow can be reached: a pipe with a name nobody can guess, and a secret to say first. Both are new
/// each time, and only this Windows account can read the file they stand in.</summary>
public sealed record Door(string Pipe, string Secret)
{
    public static Door New(string before) => new(before + RandomNumberGenerator.GetHexString(32, true), RandomNumberGenerator.GetHexString(64, true));
    public string Write() => Json.Write(new JsonMap { ["pipe"] = Pipe, ["secret"] = Secret });
    public static Door? Read(string text) => Json.TryParse(text) is JsonMap m && m.Text("pipe").Length > 0 && m.Text("secret").Length > 0 ? new(m.Text("pipe"), m.Text("secret")) : null;
}

/// <summary>Lines of text in both directions, one JSON object in each.</summary>
public sealed class Lines(Stream input, Stream output) : IDisposable
{
    /// <summary>No honest message is longer.</summary>
    const int Most = 4 << 20;
    static readonly UTF8Encoding Utf8 = new(false);
    readonly StreamReader _in = new(input, Utf8, false, 1 << 14);
    readonly SemaphoreSlim _one = new(1);

    /// <summary>The next line, or null at the end or when the other side sends more than it should.</summary>
    public async Task<string?> Next(CancellationToken stop = default)
    {
        var s = new StringBuilder();
        var one = new char[1 << 14];
        while (true)
        {
            if (_left.Length > 0)
            {
                var end = _left.IndexOf('\n');
                if (end >= 0)
                {
                    s.Append(_left, 0, end);
                    _left = _left[(end + 1)..];
                    return s.ToString().TrimEnd('\r');
                }
                s.Append(_left);
                _left = "";
                if (s.Length > Most) return null;
            }
            var n = await _in.ReadAsync(one.AsMemory(), stop);
            if (n == 0) return s.Length > 0 ? s.ToString() : null;
            _left = new(one, 0, n);
        }
    }

    string _left = "";

    public async Task Say(JsonMap m)
    {
        var bytes = Utf8.GetBytes(Json.Write(m) + "\n");
        await _one.WaitAsync();
        try { await output.WriteAsync(bytes); await output.FlushAsync(); }
        finally { _one.Release(); }
    }

    public void Dispose() { _in.Dispose(); output.Dispose(); }
}

/// <summary>Bebrow's end of one connection.</summary>
public static class Line
{
    /// <summary>Serves until the other side leaves.</summary>
    /// <param name="hello">The app said the secret. It gives its own name, which proves nothing. Returns what answers its calls.</param>
    public static async Task Serve(Stream pipe, string secret, Func<string, Func<string, JsonMap, CancellationToken, Task<Reply>>> hello, CancellationToken stop)
    {
        using var lines = new Lines(pipe, pipe);
        using var gone = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var running = new Dictionary<double, CancellationTokenSource>();
        var left = new List<Task>();
        try
        {
            using (var hurry = CancellationTokenSource.CreateLinkedTokenSource(stop))
            {
                hurry.CancelAfter(5000);
                if (Json.TryParse(await lines.Next(hurry.Token)) is not JsonMap first || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(first.Text("secret")), Encoding.UTF8.GetBytes(secret))) return;
                var call = hello(Guard.Shorten(Guard.Plain(first.Text("client")), 60));
                await lines.Say(new() { ["ok"] = true });
                while (await lines.Next(gone.Token) is { } line)
                {
                    hurry.CancelAfter(Timeout.Infinite);
                    if (Json.TryParse(line) is not JsonMap m) break;
                    if (m.ContainsKey("cancel")) { lock (running) if (running.TryGetValue(m.Number("cancel"), out var c)) c.Cancel(); continue; }
                    var id = m.Number("id");
                    var own = CancellationTokenSource.CreateLinkedTokenSource(gone.Token);
                    lock (running) running[id] = own;
                    left.RemoveAll(t => t.IsCompleted);
                    left.Add(Answer(id, m.Text("tool"), m.Map("with") ?? [], own));
                }

                async Task Answer(double id, string tool, JsonMap with, CancellationTokenSource own)
                {
                    Reply r;
                    try { r = await call(tool, with, own.Token); }
                    catch (OperationCanceledException) { r = new("This was cancelled.", Failed: true); }
                    lock (running) running.Remove(id);
                    own.Dispose();
                    var m = new JsonMap { ["id"] = id, ["text"] = r.Text };
                    if (r.Picture.Length > 0) m["picture"] = r.Picture;
                    if (r.Failed) m["failed"] = true;
                    try { await lines.Say(m); }
                    catch (Exception e) when (e is IOException or ObjectDisposedException) { }
                }
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException) { }
        gone.Cancel();
        await Task.WhenAll(left);
    }
}
