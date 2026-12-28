using System.Diagnostics;
using System.Text;

namespace Bebrow.Tests;

/// <summary>The test site: a Python program that answers for every host name. See shared/testsite.py.</summary>
sealed class TestSite
{
    readonly Process _p;
    readonly HttpClient _http = new(new HttpClientHandler { UseProxy = false });
    public int Port { get; }
    public string Local => $"http://127.0.0.1:{Port}";

    TestSite(Process p, int port) => (_p, Port) = (p, port);

    public static TestSite Start(string script, string python)
    {
        var p = Process.Start(new ProcessStartInfo(python) { ArgumentList = { script, "--port", "0", "--control" }, RedirectStandardOutput = true, UseShellExecute = false })!;
        var line = p.StandardOutput.ReadLine() ?? "";
        return new(p, int.Parse(line["serving on ".Length..]));
    }

    public void Stop() { try { _p.Kill(true); } catch (InvalidOperationException) { } }

    async Task<string> Ask(string what, JsonMap ask)
    {
        var r = await _http.PostAsync($"{Local}/__control/{what}", new StringContent(Json.Write(ask), Encoding.UTF8, "application/json"));
        return await r.Content.ReadAsStringAsync();
    }

    public Task Reset() => Ask("reset", []);

    public Task Page(string path, string body, string type = "text/html; charset=utf-8", string login = "", int status = 200, double wait = 0, JsonMap? headers = null) => Page(path, Encoding.UTF8.GetBytes(body), type, login, status, wait, headers);

    public Task Page(string path, byte[] body, string type, string login = "", int status = 200, double wait = 0, JsonMap? headers = null)
    {
        var m = new JsonMap { ["path"] = path, ["type"] = type, ["data"] = Convert.ToBase64String(body), ["login"] = login, ["status"] = (double)status, ["wait"] = wait };
        if (headers is not null) m["headers"] = headers;
        return Ask("page", m);
    }

    /// <summary>What was asked for since the last reset, host and path.</summary>
    public async Task<List<string>> Asked(string part = "") => [.. ((JsonMap)Json.Parse(await Ask("log", []))!).List("requests").OfType<string>().Where(r => r.Contains(part))];
    public async Task<List<string>> Logins() => [.. ((JsonMap)Json.Parse(await Ask("log", []))!).List("logins").OfType<string>()];
}
