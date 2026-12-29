using System.Diagnostics;
using Bebrow.Kit;

namespace Bebrow;

/// <summary>Looks for a newer Bebrow, checks it, and hands it to the installer when the person says so. Where to look and which
/// key to trust is in update.json in the program folder. Without that file nothing is asked, and the settings say how to get
/// a new version by hand.</summary>
static class Updates
{
    public const string Page = "https://github.com/aauusshh/BeBrow";
    public const string News = Page + "/blob/main/CHANGELOG.md";
    const double Day = 20 * 3600; // a little less, so that somebody who starts Bebrow every morning gets a look every morning

    static Browser _b = null!;
    static string _url = "", _key = "";
    static UpdateFile? _found;
    static bool _busy, _ready, _waits;
    static JsonMap _kept = [];
    static int _round; // counts the starts, so that an answer which comes late does not reach the next Bebrow in the same process

    /// <summary>Where update.json is. The tests have a folder of their own.</summary>
    public static string Place { get; set; } = AppContext.BaseDirectory;

    /// <summary>Has this Bebrow come to its updates yet? They start last.</summary>
    public static bool StartedFor(Browser b) => _b == b;

    public static bool Possible => _url.Length > 0;
    public static bool Ready => _ready;
    public static bool Busy => _busy;
    public static string Status { get; private set; } = "";
    public static UpdateFile? Found => _found;
    static string Folder => Path.Combine(_b.Folder, "update");
    static string Setup => Path.Combine(Folder, "BebrowSetup.exe");
    static string Notes => Path.Combine(Folder, "state.json");
    static string Agent => $"Bebrow/{Browser.Version} (update)";
    static Version Now => Version.TryParse(Browser.Version, out var v) ? v : new(0, 0);

    public static void Start(Browser b)
    {
        (_b, _url, _key, _found, _busy, _ready, _waits) = (b, "", "", null, false, false, false);
        var round = ++_round;
        if (Files.ReadJson(Path.Combine(Place, "update.json")) is JsonMap m && UpdateFile.Allowed(m.Text("url")) && m.Text("key").Length > 0) (_url, _key) = (m.Text("url"), m.Text("key"));
        _kept = Files.ReadJson(Notes) as JsonMap ?? [];
        Status = Plain;
        if (!Possible) return;
        TakeUp(round);
        Later.After(60_000, () => { if (round == _round) Check(false); });
        Later.Every(3600_000, () => { if (round == _round) { Check(false); Offer(); } });
    }

    static string Plain
    {
        get
        {
            if (_kept.Number("checked") is not (> 0 and var at)) return $"You have version {Browser.Version}.";
            return $"You have version {Browser.Version}. Bebrow last looked for a newer one on {DateTimeOffset.FromUnixTimeSeconds((long)at).ToLocalTime():d MMM yyyy, HH:mm}.";
        }
    }

    static void Say(string text)
    {
        Status = text;
        _b.Pages.Push("update", new JsonMap { ["text"] = text, ["ready"] = _ready, ["busy"] = _busy });
    }

    static void Keep()
    {
        try { Files.WriteJson(Notes, _kept); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // then it looks once more than it has to
    }

    static void Drop(string path)
    {
        try { File.Delete(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // the installer may still be closing
    }

    /// <summary>What was fetched before the last time Bebrow closed: still to be installed, installed by now, or of no use.</summary>
    static void TakeUp(int round)
    {
        var text = _kept.Text("update");
        if (text.Length == 0) { if (File.Exists(Setup)) Later.After(5000, () => { if (round == _round && !_busy && !_ready) Drop(Setup); }); return; }
        UpdateFile? had = null;
        try { had = UpdateFile.Read(text, _key); }
        catch (UpdateFile.NotTrusted) { }
        if (had is null || had.Version <= Now)
        {
            _kept.Remove("update");
            Keep();
            Later.After(5000, () => { if (round == _round && !_busy && !_ready) Drop(Setup); });
            if (had?.Version == Now) Later.After(1500, () => { if (round == _round) _b.Front?.Toast.Say($"Bebrow is now version {Browser.Version}", "What is new", () => _b.Front?.NewTab(News), 12); });
            return;
        }
        var path = Setup;
        _busy = true;
        Task.Run(() =>
        {
            var fits = false;
            try { fits = File.Exists(path) && had.Fits(path); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            Later.Run(() =>
            {
                if (round != _round) return;
                _busy = false;
                if (fits) { (_found, _ready) = (had, true); Say(ReadyText); Offer(); }
                else { _kept.Remove("update"); _kept.Remove("checked"); Keep(); }
            });
        });
    }

    static string ReadyText => $"Version {_found!.Version} is ready to install.{(_found.Notes.Length > 0 ? " New: " + _found.Notes : "")}";

    /// <param name="asked">The person pressed the button, so say what comes of it. Otherwise only an update that is there makes itself heard.</param>
    public static void Check(bool asked)
    {
        if (_busy || !Possible || _b.Quitting) return;
        if (!asked && (!_b.Settings.On("check_updates") || Library.Now - _kept.Number("checked") is >= 0 and < Day)) return;
        _busy = true;
        if (asked) Say("Looking for a newer version…"); else Say(Status);
        var (round, had, path, url, key) = (_round, _ready ? _found : null, Setup, _url, _key);
        void Tell(string text) => Later.Run(() => { if (round == _round && _busy) Say(text); });
        Task.Run(() =>
        {
            var said = "";
            var refused = false; // worth a word even when nobody asked
            var away = false;
            UpdateFile? found = null;
            var signed = "";
            try
            {
                signed = Net.Text(url, Agent, 1 << 16);
                found = UpdateFile.Read(signed, key);
                if (found.Version <= Now) found = null;
                else if (!(had?.Sha256 == found.Sha256 && File.Exists(path)))
                {
                    var (what, last) = ($"Getting version {found.Version}…", 0L);
                    Tell(what);
                    var beside = path + ".tmp";
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    try
                    {
                        using (var to = File.Create(beside))
                            Net.Fetch(found.Url, to, Agent, found.Size, (n, _) => { var part = n * 20 / found.Size * 5; if (part > last) Tell($"{what} {last = part}%"); });
                        if (!found.Fits(beside)) throw new UpdateFile.NotTrusted("the file is not the one that was announced");
                        File.Move(beside, path, true);
                    }
                    finally { Drop(beside); }
                }
            }
            catch (UpdateFile.NotTrusted e) { (found, refused, said) = (null, true, $"Bebrow did not take an update, because {e.Message}. Nothing was changed. The newest version is also on Bebrow's page."); }
            catch (Net.Failed e) when (e.Away) { (found, away, said) = (null, true, "Bebrow could not reach the internet. Nothing was changed, and it will look again by itself."); }
            catch (Net.Failed e) { (found, said) = (null, $"That did not work: {e.Message}. Nothing was changed, and Bebrow will look again by itself."); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { (found, said) = (null, $"The new version could not be saved: {e.Message.TrimEnd('.')}. Nothing was changed."); }
            Later.Run(() =>
            {
                if (round != _round) return;
                _busy = false;
                if (!away) _kept["checked"] = (double)Library.Now;
                if (found is not null) { (_found, _ready, _kept["update"]) = (found, true, signed); }
                if (!away || found is not null) Keep();
                if (_ready) Say(asked && said.Length > 0 ? said : ReadyText);
                else if (said.Length > 0) Say(asked || refused ? said : Plain);
                else Say(asked ? $"You have the newest version, {Browser.Version}." : Plain);
                if (!asked) Offer();
            });
        });
    }

    /// <summary>A line under the toolbar, once a day at most. It waits while something else is asked there, or a video fills the screen.</summary>
    static void Offer()
    {
        if (!_ready || _b.Quitting || Library.Now - _kept.Number("offered") is >= 0 and < Day) return;
        if (_b.Front is not { Minimised: false, IsFull: false } w || w.Info.Visible)
        {
            if (_waits) return;
            _waits = true;
            var round = _round;
            Later.After(30_000, () => { if (round == _round) { _waits = false; Offer(); } });
            return;
        }
        _kept["offered"] = (double)Library.Now;
        Keep();
        w.Info.Ask($"Bebrow {_found!.Version} is ready. Your tabs come back after the restart.", [("What is new", () => w.NewTab(News)), ("Later", w.Info.Hide), ("Update and restart", () => Install(w))], w.Info.Hide);
    }

    /// <summary>Asks about typed text, running downloads and other profiles, closes Bebrow and starts the installer.</summary>
    public static void Install(MainWindow w)
    {
        if (!_ready || _busy || _found is null) return;
        w.BeforeClosing(() =>
        {
            var others = Profiles.All().Prepend("").Where(n => n != Profiles.Mine && Program.IsRunning(n.Length > 0 ? Profiles.DataOf(n) : Files.Data)).ToList();
            if (Program.OwnFolder) others.Clear(); // a data folder given by hand: nothing to do with the profiles
            if (others.Count == 0) { Go([]); return; }
            Dialog.Ask(w, "Your other profiles close too", $"{string.Join(", ", others.Select(Profiles.Shown))}: the windows close for the update and open again.", "Text you typed there and did not send is lost.", [("Cancel", null), ("Update and restart", () => Go(others))]);
        });
    }

    static void Go(IReadOnlyList<string> others)
    {
        // Check once more: the file lay on the disk for a while.
        var right = false;
        try { right = File.Exists(Setup) && _found!.Fits(Setup); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (!right)
        {
            (_ready, _found) = (false, null);
            _kept.Remove("update");
            _kept.Remove("checked");
            Keep();
            Drop(Setup);
            foreach (var x in _b.EachWindow) x.Info.Hide();
            Say("The new version was changed or removed on this computer, so Bebrow did not install it. Press the button to get it again.");
            _b.Front?.Toast.Say("The update was not installed. The file had been changed.", seconds: 8);
            return;
        }
        var start = new ProcessStartInfo(Setup) { UseShellExecute = false };
        start.ArgumentList.Add("/update");
        start.ArgumentList.Add($"/to={AppContext.BaseDirectory.TrimEnd('\\')}");
        start.ArgumentList.Add($"/wait={Environment.ProcessId}");
        // What to open again. An installer that does not know this opens the first profile.
        start.ArgumentList.Add("/again=" + Program.Own);
        foreach (var n in others) start.ArgumentList.Add(n.Length > 0 ? $"/again=--profile={n}" : "/again=");
        try { Process.Start(start)?.Dispose(); }
        catch (System.ComponentModel.Win32Exception) { Say("Windows did not start the installer. You can get the new version from Bebrow's page and open it yourself."); return; }
        _b.Quit();
    }
}
