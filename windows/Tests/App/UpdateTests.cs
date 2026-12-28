using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Bebrow.Kit;
using static Bebrow.Tests.Tester;

namespace Bebrow.Tests;

/// <summary>Bebrow finds a new version of itself, and takes only the right file. The key is made anew for each run and is nobody's.
/// What the installer does with the file is in install.ps1.</summary>
static class UpdateTests
{
    public static void All()
    {
        Runner.Add(New_version_is_fetched_once_and_offered_once_a_day);
        Runner.Add(Wrong_updates_are_refused);
        Runner.Add(No_internet_and_broken_downloads_stay_calm);
        Runner.Add(Update_changed_on_the_disk_is_not_installed);
        Runner.Add(Update_asks_about_typed_text_first);
        Runner.Add(After_the_update_Bebrow_says_so_once);
        Runner.Add(Update_buttons_cannot_be_mistaken);
    }

    static readonly ECDsa Key = ECDsa.Create(ECCurve.NamedCurves.nistP256), Stranger = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    static readonly byte[] File1 = [.. Enumerable.Range(0, 300_000).Select(i => (byte)(i * 7 >> 3))];

    static string Signed(string version = "99.0.0", byte[]? about = null, string url = "", ECDsa? key = null)
    {
        about ??= File1;
        return UpdateFile.Write(new()
        {
            ["version"] = version, ["url"] = url.Length > 0 ? url : Site.Local + "/BebrowSetup.exe", ["size"] = (double)about.Length, ["sha256"] = Convert.ToHexStringLower(SHA256.HashData(about)), ["notes"] = "A bell that rings.\nAnd a whistle.",
        }, key ?? Key);
    }

    static Task Offer(string text) => Site.Page("/update.json", text, "text/plain");
    static Task Setup(byte[] file, int status = 200) => Site.Page("/BebrowSetup.exe", file, "application/octet-stream", status: status);

    static async Task Start(Tester t, string? url = null, Action<Settings>? set = null)
    {
        if (t.Folder.Length == 0 || !File.Exists(Path.Combine(Updates.Place, "update.json")) || url is not null)
        {
            Updates.Place = t.NewFolder("program");
            File.WriteAllText(Path.Combine(Updates.Place, "update.json"), Json.Write(new JsonMap { ["url"] = url ?? Site.Local + "/update.json", ["key"] = Convert.ToBase64String(Key.ExportSubjectPublicKeyInfo()) }));
        }
        await t.Start(set);
        await Until(() => Updates.StartedFor(t.B), "the part for updates");
        Check(Updates.Possible);
    }

    static async Task<string> Look()
    {
        Updates.Check(true);
        await Until(() => !Updates.Busy, "an answer", 40);
        return Updates.Status;
    }

    static async Task<Tab> Settings(Tester t, string part)
    {
        t.W.OpenInternal("settings/" + part);
        var tab = t.W.Current!;
        await Until(() => tab.Page is not null && !tab.Loading, "the settings", 15);
        return tab;
    }

    static string Kept(Tester t) => Path.Combine(t.Folder, "update", "BebrowSetup.exe");
    static async Task<int> Fetched() => (await Site.Asked("/BebrowSetup.exe")).Count;

    static async Task New_version_is_fetched_once_and_offered_once_a_day(Tester t)
    {
        try
        {
            await Offer(Signed());
            await Setup(File1);
            await Start(t);
            var page = await Settings(t, "about");
            await Until(() => Is(page, "!!document.querySelector('#update button')"), "the button", 10);
            Same(await Str(page, "document.querySelector('#update button').textContent"), "Look for a new version");
            Check((await Str(page, "document.querySelector('#update').textContent")).Contains($"You have version {Browser.Version}."));
            await Click(page, "document.querySelector('#update button')");
            await Until(() => Updates.Ready, "the new version", 20);
            await Until(async () => await Str(page, "document.querySelector('#update button').textContent") == "Update and restart", "the other button", 5);
            Check((await Str(page, "document.querySelector('#update').textContent")).Contains("Version 99.0.0 is ready to install. New: A bell that rings. And a whistle."));
            Check(File.ReadAllBytes(Kept(t)).AsSpan().SequenceEqual(File1));
            Check(t.W.Commands().Any(c => c.Text == "Update to Bebrow 99.0.0"), "it is in the menu");
            await Wait(300);
            t.Shot("update-ready");
            Same(await Fetched(), 1);
            Check(t.Question.Length == 0, "whoever pressed the button is not asked again");
            // The next start knows it still, says so, and does not fetch it again.
            await t.Stop();
            await Start(t);
            await t.Asked("Bebrow 99.0.0 is ready");
            Check(Updates.Ready);
            t.Shot("update-offered");
            t.Answer("Later");
            Same((await Look())[..31], "Version 99.0.0 is ready to inst");
            Same(await Fetched(), 1);
            await t.Stop();
            await Start(t);
            await Until(() => Updates.Ready, "the version that waits");
            await Wait(500);
            Check(t.Question.Length == 0, "once a day is enough");
            // One that is newer still takes its place.
            byte[] other = [1, 2, 3, .. File1];
            await Offer(Signed("99.0.1", other));
            await Setup(other);
            Check((await Look()).StartsWith("Version 99.0.1 is ready", StringComparison.Ordinal), Updates.Status);
            Check(File.ReadAllBytes(Kept(t)).AsSpan().SequenceEqual(other));
        }
        finally { Updates.Place = AppContext.BaseDirectory; }
    }

    static async Task Wrong_updates_are_refused(Tester t)
    {
        try
        {
            await Start(t);
            await Setup(File1);
            async Task No(string what, string text, string says)
            {
                await Offer(text);
                var said = await Look();
                Check(said.Contains(says, StringComparison.Ordinal), $"{what}: {said}");
                Check(!Updates.Ready && Updates.Found is null && !Directory.EnumerateFiles(Path.Combine(t.Folder, "update"), "Bebrow*").Any(), what);
            }
            const string refused = "Bebrow did not take an update, because ";
            await No("another key", Signed(key: Stranger), refused + "the signature does not fit");
            var m = (JsonMap)Json.Parse(Signed())!;
            m["payload"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Convert.FromBase64String(m.Text("payload"))).Replace("99.0.0", "99.0.1")));
            await No("a changed description", Json.Write(m), refused + "the signature does not fit");
            await No("a page instead", "<html>Sign in to the hotel's network</html>", refused + "the answer is not an update file");
            await No("no encryption", Signed(url: "http://example.com/BebrowSetup.exe"), refused + "the update is not on a secure server");
            Same(await Fetched(), 0, "nothing was fetched for any of these");
            await No("an older version", Signed("0.0.9"), $"You have the newest version, {Browser.Version}.");
            await No("the same version", Signed(Browser.Version), "You have the newest version");
            Same(await Fetched(), 0);
            var changed = File1.ToArray();
            changed[200_000] ^= 1;
            await Setup(changed);
            await No("a changed file", Signed(), refused + "the file is not the one that was announced");
            await Setup(File1[..^1]);
            await No("a shorter file", Signed(), refused + "the file is not the one that was announced");
            await Setup([.. File1, 0]);
            await No("a longer file", Signed(), "the file is larger than expected");
            // A right one after all of these is taken.
            await Offer(Signed());
            await Setup(File1);
            Check((await Look()).StartsWith("Version 99.0.0 is ready", StringComparison.Ordinal), Updates.Status);
            Check(!t.B.Quitting && t.W.Info is { Visible: false });
        }
        finally { Updates.Place = AppContext.BaseDirectory; }
    }

    static async Task No_internet_and_broken_downloads_stay_calm(Tester t)
    {
        // A server that promises the whole file and hangs up in the middle.
        using var breaks = new TcpListener(IPAddress.Loopback, 0);
        breaks.Start();
        _ = Task.Run(async () =>
        {
            while (true)
            {
                using var c = await breaks.AcceptTcpClientAsync();
                var s = c.GetStream();
                var asked = new StreamReader(s, leaveOpen: true);
                while (await asked.ReadLineAsync() is { Length: > 0 }) { }
                await s.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {File1.Length}\r\nConnection: close\r\n\r\n"));
                await s.WriteAsync(File1.AsMemory(0, 100_000));
                await s.FlushAsync();
            }
        });
        // A port where nobody listens.
        var nobody = new TcpListener(IPAddress.Loopback, 0);
        nobody.Start();
        var port = ((IPEndPoint)nobody.LocalEndpoint).Port;
        nobody.Stop();
        try
        {
            await Start(t, $"http://127.0.0.1:{port}/update.json");
            Same(await Look(), "Bebrow could not reach the internet. Nothing was changed, and it will look again by itself.");
            Check(!File.Exists(Path.Combine(t.Folder, "update", "state.json")), "it looks again soon");
            Check(t.Question.Length == 0 && t.W.Toast.Text.Length == 0, "nobody is disturbed");
            await t.Stop();
            await Start(t, Site.Local + "/update.json");
            await Site.Page("/update.json", "gone", "text/plain", status: 404);
            Same(await Look(), "That did not work: the server answered 404. Nothing was changed, and Bebrow will look again by itself.");
            await Offer(Signed(url: $"http://127.0.0.1:{((IPEndPoint)breaks.LocalEndpoint).Port}/BebrowSetup.exe"));
            var said = await Look();
            Check(said.StartsWith("That did not work: ", StringComparison.Ordinal) && said.Contains("Nothing was changed"), said);
            Check(!Updates.Ready && !Directory.EnumerateFiles(Path.Combine(t.Folder, "update"), "Bebrow*").Any(), "no half file stays");
        }
        finally { Updates.Place = AppContext.BaseDirectory; }
    }

    static async Task Update_changed_on_the_disk_is_not_installed(Tester t)
    {
        try
        {
            await Offer(Signed());
            await Setup(File1);
            await Start(t);
            await Look();
            Check(Updates.Ready);
            var bytes = File.ReadAllBytes(Kept(t));
            bytes[5] ^= 1;
            File.WriteAllBytes(Kept(t), bytes);
            Updates.Install(t.W);
            await Until(() => !Updates.Ready, "the file to be looked at again", 5);
            Check(!t.B.Quitting && !File.Exists(Kept(t)));
            Check(Updates.Status.Contains("was changed or removed"), Updates.Status);
            // And at a start.
            await Look();
            Check(Updates.Ready);
            await t.Stop();
            File.WriteAllBytes(Kept(t), bytes);
            await Start(t);
            await Until(() => !Updates.Busy, "the file to be looked at", 5);
            Check(!Updates.Ready && t.Question.Length == 0);
        }
        finally { Updates.Place = AppContext.BaseDirectory; }
    }

    static async Task Update_asks_about_typed_text_first(Tester t)
    {
        try
        {
            await Offer(Signed());
            await Setup(File1);
            await Site.Page("/letter", "<title>Letter</title><textarea id=a rows=5 cols=40></textarea>");
            await Start(t);
            await Look();
            var tab = await t.Open(Site.Local + "/letter");
            await t.Type(tab, "document.getElementById('a')", "Dear");
            Updates.Install(t.W);
            await Until(() => Dialog.Front is { Title: "Text not sent" }, "the question about the text", 5);
            Press(Dialog.Front!.Root, "Keep open");
            await Wait(300);
            Check(!t.B.Quitting && Updates.Ready && Dialog.Front is null);
        }
        finally { Updates.Place = AppContext.BaseDirectory; }
    }

    static async Task After_the_update_Bebrow_says_so_once(Tester t)
    {
        try
        {
            var folder = t.NewFolder();
            Directory.CreateDirectory(Path.Combine(folder, "update"));
            File.WriteAllText(Path.Combine(folder, "update", "state.json"), Json.Write(new JsonMap { ["update"] = Signed(Browser.Version) }));
            Updates.Place = t.NewFolder("program");
            File.WriteAllText(Path.Combine(Updates.Place, "update.json"), Json.Write(new JsonMap { ["url"] = Site.Local + "/update.json", ["key"] = Convert.ToBase64String(Key.ExportSubjectPublicKeyInfo()) }));
            await t.StartIn(folder, Calm);
            await Until(() => t.W.Toast.Text == $"Bebrow is now version {Browser.Version}", "the word about it", 8);
            Check(!Updates.Ready);
            t.Shot("update-done");
            await t.Stop();
            await t.StartIn(folder, Calm);
            await Until(() => Updates.StartedFor(t.B), "the part for updates");
            await Wait(2500);
            Check(t.W.Toast.Text.Length == 0, t.W.Toast.Text);
        }
        finally { Updates.Place = AppContext.BaseDirectory; }
    }

    static async Task Update_buttons_cannot_be_mistaken(Tester t)
    {
        await t.Start();
        await Until(() => Updates.StartedFor(t.B), "the part for updates");
        Check(!Updates.Possible, "there is no update.json beside the tests");
        var page = await Settings(t, "about");
        await Until(() => Is(page, "document.body.textContent.includes(\"Open Bebrow's page\")"), "the way to a new version by hand", 10);
        await Wait(300);
        t.Shot("update-by-hand");
        page = await Settings(t, "privacy");
        await Until(() => Is(page, "document.body.textContent.includes('Refresh lists')"), "the button of the lists", 10);
        Check(!await Is(page, "[...document.querySelectorAll('button')].some(b => /update/i.test(b.textContent))"), "no button here speaks of an update");
        await Click(page, "[...document.querySelectorAll('.row a')].find(a => a.textContent === 'About')");
        await Until(async () => t.W.Current is { Page: not null } now && await Str(now, "document.querySelector('h1')?.textContent ?? ''") == "About", "the page about Bebrow", 10);
    }
}
