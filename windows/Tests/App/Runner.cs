using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using Bebrow.Kit;

namespace Bebrow.Tests;

/// <summary>A test that cannot run here says why. It counts as skipped, never as passed.</summary>
sealed class Skipped(string why) : Exception(why);
sealed class Wrong(string why) : Exception(why);

/// <summary>
/// Runs every test in this process, against the real window, the real engine and a test site on this computer:
///     BebrowTests.exe --server=shared\testsite.py --out=results [--only=words,words] [--part=1/2]
/// Each test gets a Bebrow of its own with an empty data folder.
/// </summary>
static class Runner
{
    static readonly List<(string Name, Func<Tester, Task> Run)> Tests = [];
    public static string Out { get; private set; } = "";
    public static TestSite Site { get; private set; } = null!;
    static string _now = "";
    static double _since;
    static readonly StringBuilder Report = new();
    static int _failed;
    static bool real;

    public static void Add(Func<Tester, Task> test, [CallerArgumentExpression(nameof(test))] string name = "") => Tests.Add((name[(name.LastIndexOf('.') + 1)..], test));

    [STAThread]
    static int Main(string[] args)
    {
        string Option(string name, string otherwise = "") => args.FirstOrDefault(a => a.StartsWith($"--{name}=", StringComparison.Ordinal)) is { } a ? a[(name.Length + 3)..] : otherwise;
        Out = Path.GetFullPath(Option("out", "results"));
        Directory.CreateDirectory(Out);
        _file = Option("results", "results.txt");
        var only = Option("only").Split(',', StringSplitOptions.RemoveEmptyEntries);
        real = Environment.GetEnvironmentVariable("BEBROW_REAL") == "1";
        if (real) DayTests.All();
        else
        {
        SleepTests.All();
        BlockingTests.All();
        SessionTests.All();
        PrivacyTests.All();
        ExtensionTests.All();
        EverydayTests.All();
        PageTests.All();
        NewTests.All();
        UpdateTests.All();
        LookTests.All();
        }
        var chosen = Tests.Where(t => only.Length == 0 || only.Any(o => t.Name.Contains(o, StringComparison.OrdinalIgnoreCase))).ToList();
        // For two machines side by side: --part=1/2 and --part=2/2.
        if (Option("part").Split('/') is [var which, var of]) chosen = [.. chosen.Where((_, i) => i % int.Parse(of) == int.Parse(which) - 1)];
        // After a crash the rest goes on in a new process.
        if (Option("after") is { Length: > 0 } last) chosen = [.. chosen.SkipWhile(t => t.Name != last).Skip(1)];
        if (args.Contains("--list")) { foreach (var t in Tests) Console.WriteLine(t.Name); return 0; }

        if (args.Contains("--browse")) return Browse(Option("data"), Option("engine"));

        Site = TestSite.Start(Option("server", "testsite.py"), Option("python", "python"));
        Engine.ForTests = real ? Environment.GetEnvironmentVariable("BEBROW_EXTRA") ?? "" : ($"--host-resolver-rules=\"MAP * 127.0.0.1:{Site.Port}, EXCLUDE 127.0.0.1\" --use-fake-device-for-media-stream {Option("engine")}");
        CrashNote.Watch(Path.Combine(Out, "crashes.txt"));
        Win.OleInitialize(0);
        Win.SetCurrentProcessExplicitAppUserModelID("Bebrow.Tests");
        Surface.Crash = Program.Log;
        Later.Start();
        SynchronizationContext.SetSynchronizationContext(new OnWindowThread());
        new Thread(Watch) { IsBackground = true }.Start();
        Later.Run(() => _ = Go(chosen));
        Win.Loop();
        Site.Stop();
        Write();
        Console.WriteLine($"{chosen.Count} tests, {_failed} failed");
        // The engine's processes and threads are of no interest any more.
        Process.GetCurrentProcess().Kill(false);
        return _failed;
    }

    /// <summary>An ordinary Bebrow that a script can look into: for the check of real sites, see bench/sites.py.</summary>
    static int Browse(string folder, string engine)
    {
        Engine.ForTests = $"--remote-debugging-port=9333 {engine}";
        CrashNote.Watch(Path.Combine(Out, "crashes.txt"));
        Win.OleInitialize(0);
        Surface.Crash = Program.Log;
        Later.Start();
        var b = new Browser(folder) { Ended = () => Win.PostQuitMessage(0) };
        Tester.Calm(b.Settings);
        b.Start(["https://example.com/"], false);
        Win.Loop();
        return 0;
    }

    static string _file = "results.txt";
    static void Write() => File.WriteAllText(Path.Combine(Out, _file), Report.ToString());

    /// <summary>For long tests: they are not stuck yet.</summary>
    public static void StillGoing() => _since = Clock.Now;

    static void Say(string line)
    {
        lock (Report) Report.AppendLine(line);
        Console.WriteLine(line);
        Write();
    }

    /// <summary>A test that stops the whole window thread cannot be ended from inside.</summary>
    static void Watch()
    {
        while (true)
        {
            Thread.Sleep(1000);
            if (_now.Length == 0 || Clock.Now - _since < 100) continue;
            Say($"STUCK  {_now}");
            Site.Stop();
            Environment.Exit(99);
        }
    }

    static async Task Go(List<(string Name, Func<Tester, Task> Run)> chosen)
    {
        try
        {
            foreach (var (name, run) in chosen)
            {
                (_since, _now) = (Clock.Now, name);
                File.WriteAllText(Path.Combine(Out, "now.txt"), name);
                var t = new Tester();
                Program.Errors.Clear();
                Page.Story.Clear();
                var began = Clock.Now;
                var said = "ok";
                try
                {
                    await Site.Reset();
                    var test = run(t);
                    if (await Task.WhenAny(test, Task.Delay(real ? 200_000 : 75_000)) != test) throw new Wrong("took longer than 75 seconds");
                    await test;
                    if (Program.Errors.Count > 0 && !t.ErrorsExpected) throw new Wrong("errors inside Bebrow: " + string.Join("\n", Program.Errors));
                }
                catch (Skipped e) { said = "SKIP   " + e.Message; }
                catch (Exception e)
                {
                    said = "FAIL   " + (e is Wrong ? e.Message : e.ToString());
                    _failed++;
                    try { t.Shot("fail-" + name); } catch (Exception x) { said += "\n(no picture: " + x.Message + ")"; }
                    said += "\n   last: " + string.Join("\n         ", Page.Story.TakeLast(14));
                    if (Program.Errors.Count > 0 && e is Wrong) said += "\nerrors inside Bebrow: " + string.Join("\n", Program.Errors);
                }
                try { await t.End(); }
                catch (Exception e) { if (said == "ok") { said = "FAIL   at the end: " + e; _failed++; } }
                Say($"{name,-70} {Clock.Now - began,5:F1} s  {said}");
            }
        }
        catch (Exception e) { Say("RUNNER " + e); _failed++; }
        _now = "";
        File.Delete(Path.Combine(Out, "now.txt"));
        Win.PostQuitMessage(0);
    }

    sealed class OnWindowThread : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) => Later.Run(() => d(state));
        public override void Send(SendOrPostCallback d, object? state) => d(state);
        public override SynchronizationContext CreateCopy() => this;
    }
}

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
