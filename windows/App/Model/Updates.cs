using System.Diagnostics;
using Bebrow.Kit;

namespace Bebrow;

/// <summary>Looks for a newer Bebrow, checks it, and hands it to the installer. Where to look and which key to trust is
/// in update.json in the program folder. Without that file there are no updates and nothing is asked.</summary>
static class Updates
{
    static Browser _b = null!;
    static string _url = "", _key = "";
    static UpdateFile? _found;
    static string? _file;
    static bool _busy;

    public static bool Possible => _url.Length > 0;
    public static bool Ready => _file is not null;
    public static string Status { get; private set; } = "";
    public static UpdateFile? Found => _found;
    static string Folder => Path.Combine(_b.Folder, "update");

    public static void Start(Browser b)
    {
        _b = b;
        if (Files.ReadJson(Path.Combine(AppContext.BaseDirectory, "update.json")) is JsonMap m && UpdateFile.Allowed(m.Text("url")) && m.Text("key").Length > 0) (_url, _key) = (m.Text("url"), m.Text("key"));
        Status = $"This is version {Browser.Version}";
        CleanUp();
        if (!Possible) return;
        Later.After(60_000, () => Check(false));
        Later.Every(24 * 3600 * 1000, () => Check(false));
    }

    static void CleanUp()
    {
        try { if (Directory.Exists(Folder)) Directory.Delete(Folder, true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // the installer may still be running
    }

    static void Say(string text)
    {
        Status = text;
        _b.Pages.Push("update", new JsonMap { ["text"] = text, ["ready"] = Ready });
    }

    static Version Now => Version.TryParse(Browser.Version, out var v) ? v : new(0, 0);

    /// <param name="asked">The person pressed the button, so say what comes of it.</param>
    public static void Check(bool asked)
    {
        if (_busy || !Possible || Ready || (!asked && !_b.Settings.On("check_updates"))) return;
        _busy = true;
        if (asked) Say("Looking for a newer version…");
        var folder = Folder;
        Task.Run(() =>
        {
            string said;
            UpdateFile? found = null;
            string? file = null;
            try
            {
                found = UpdateFile.Read(Net.Text(_url, $"Bebrow/{Browser.Version} (update check)", 1 << 16), _key);
                if (found.Version <= Now) (found, said) = (null, "Bebrow is up to date.");
                else
                {
                    Later.Run(() => Say("Getting the new version…"));
                    Directory.CreateDirectory(folder);
                    var path = Path.Combine(folder, "BebrowSetup.exe");
                    using (var to = File.Create(path)) Net.Fetch(found.Url, to, $"Bebrow/{Browser.Version} (update)", found.Size);
                    if (!found.Fits(path))
                    {
                        File.Delete(path);
                        throw new UpdateFile.NotTrusted("the file is not the one that was announced");
                    }
                    (file, said) = (path, $"Version {found.Version} is ready.");
                }
            }
            catch (UpdateFile.NotTrusted e) { (found, said) = (null, $"The update was not installed: {e.Message}."); }
            catch (Exception e) when (e is Net.Failed or IOException or UnauthorizedAccessException) { (found, said) = (null, $"Could not look for updates: {e.Message.TrimEnd('.')}."); }
            Later.Run(() =>
            {
                _busy = false;
                (_found, _file) = (found, file);
                Say(said);
                if (Ready && !asked && _b.Front is { } w) w.Info.Ask($"Bebrow {_found!.Version} is ready. Your tabs come back after the restart.", [("Later", w.Info.Hide), ("Update and restart", () => Install(w))], w.Info.Hide);
            });
        });
    }

    public static void Install(MainWindow w)
    {
        if (_file is null || _found is null) return;
        // Check once more: the file lay on the disk for a while.
        if (!File.Exists(_file) || !_found.Fits(_file)) { _file = null; Say("The file was changed or removed. Please check again."); return; }
        var start = new ProcessStartInfo(_file) { UseShellExecute = false };
        start.ArgumentList.Add("/update");
        start.ArgumentList.Add($"/to={AppContext.BaseDirectory.TrimEnd('\\')}");
        start.ArgumentList.Add($"/wait={Environment.ProcessId}");
        try { Process.Start(start); }
        catch (System.ComponentModel.Win32Exception) { Say("Windows did not start the installer."); return; }
        _b.Quit();
    }
}
