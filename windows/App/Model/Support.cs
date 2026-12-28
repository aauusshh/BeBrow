using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using Bebrow.Kit;

namespace Bebrow;

static class Clock
{
    /// <summary>Seconds that only go forward.</summary>
    public static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
}

/// <summary>Files built into the program.</summary>
static class Built
{
    public static byte[] Bytes(string name)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);
        var b = new byte[s.Length];
        s.ReadExactly(b);
        return b;
    }
    public static string Text(string name) => System.Text.Encoding.UTF8.GetString(Bytes(name));
    public static bool Has(string name) => Assembly.GetExecutingAssembly().GetManifestResourceInfo(name) is not null;
}

static class Scripts
{
    static string? _page, _quiet, _reader, _readability, _popup;
    public static string Page => _page ??= Built.Text("page.js");
    public static string Quiet => _quiet ??= Built.Text("quiet.js");
    public static string Reader => _reader ??= Built.Text("reader.js");
    public static string Popup => _popup ??= Built.Text("popup.js");
    /// <summary>One that is only needed now and then: captions, hints, caret, aloud, pick or outline.</summary>
    public static string Now(string name) => Built.Text(name + ".js");
    public static string Readability => _readability ??= Built.Text("Readability.js");
}

/// <summary>Memory and processor time of a process, from Windows.</summary>
sealed unsafe partial class WindowsProcesses : IProcessReader
{
    struct Memory2
    {
        public uint Size, Faults; public nuint PeakWorkingSet, WorkingSet, A, B, C, D, Pagefile, PeakPagefile, Private, PrivateWorkingSet; public ulong SharedCommit;
    }

    public (long Memory, double Seconds, long Present)? Read(int pid)
    {
        var h = Win.OpenProcess(0x1000, 0, (uint)pid); // limited information, also for sandboxed processes
        if (h == 0) return null;
        try
        {
            var m = new Memory2 { Size = (uint)sizeof(Memory2) };
            // Memory that only this process has. Older Windows does not know the newer structure.
            if (Win.GetProcessMemoryInfo(h, &m, (uint)sizeof(Memory2)) == 0)
            {
                m.Size = 80;
                if (Win.GetProcessMemoryInfo(h, &m, 80) == 0) return null;
            }
            long created, exited, kernel, user;
            if (Win.GetProcessTimes(h, &created, &exited, &kernel, &user) == 0) return null;
            return ((long)m.Private, (kernel + user) / 1e7, (long)m.PrivateWorkingSet);
        }
        finally { Win.CloseHandle(h); }
    }

    public static string? PathOf(int pid)
    {
        var h = Win.OpenProcess(0x1000, 0, (uint)pid);
        if (h == 0) return null;
        char* s = stackalloc char[1024];
        uint n = 1024;
        var ok = Win.QueryFullProcessImageNameW(h, 0, s, &n);
        Win.CloseHandle(h);
        return ok == 0 ? null : new string(s, 0, (int)n);
    }
}

/// <summary>Finds out how big a picture is before loading it, for lite mode. The request waits while the server is
/// asked for the size alone. Small pictures then load; large ones become a button that says what they would cost.</summary>
sealed class LitePictures(Browser b)
{
    readonly Dictionary<string, long> _sizes = []; // -1: the server did not say
    readonly HashSet<string> _allowed = [];
    readonly Dictionary<string, List<Action<bool>>> _asking = [];

    bool Small(long size) => size >= 0 && size <= b.Settings.Number("lite_image_kb") * 1024;

    /// <summary>True: may load. False: too large. Null: not known yet.</summary>
    public bool? Known(string url) => _allowed.Contains(url) ? true : _sizes.TryGetValue(url, out var n) ? Small(n) : null;
    public long SizeOf(string url) => _sizes.GetValueOrDefault(url, -1);
    public void Allow(string url) => _allowed.Add(url);

    public void Ask(string url, Action<bool> answer)
    {
        if (_asking.TryGetValue(url, out var waiting)) { waiting.Add(answer); return; }
        _asking[url] = [answer];
        Task.Run(() =>
        {
            long size;
            // Without cookies, and saying no more than that a picture is wanted.
            try { size = Net.Fetch(url, null, "Mozilla/5.0", 0, headers: "Accept: image/*\r\n"); }
            catch (Net.Failed) { size = -1; }
            Later.Run(() =>
            {
                if (_sizes.Count > 3000) _sizes.Clear();
                _sizes[url] = size;
                if (!_asking.Remove(url, out var all)) return;
                foreach (var a in all) a(Small(size));
            });
        });
    }
}

/// <summary>Keeps the filter lists up to date. The lists come straight from the people who maintain them, nothing about
/// the person is sent, and it can be switched off.</summary>
sealed class ListUpdater(Browser b, FilterFiles files, string folder)
{
    const double Every = 4 * 24 * 3600;
    bool _busy;
    public string Status { get; private set; } = "";
    public Action? StatusChanged;

    string[] Keys => ["easylist", "easyprivacy", .. b.Settings.Text("cookie_notices") == "hide" ? new[] { "cookies" } : []];

    /// <summary>Puts the lists to use. They are compiled files that are looked up in place, so this takes about a millisecond.</summary>
    public void Load()
    {
        var all = files.Open(Keys);
        try { if (files.Own(b.Settings.Text("own_rules")) is { } own) all.Add(own); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        b.Blocker.Use(all);
    }

    public void Start()
    {
        Later.After(20_000, Check);
        Later.Every(6 * 3600 * 1000, Check);
    }

    public double LastUpdate => Keys.Min(files.When);
    public string VersionOf(string key) => files.VersionOf(key);

    void Check()
    {
        if (b.Settings.On("auto_update_lists") && Library.Now - LastUpdate > Every) UpdateNow();
    }

    void Say(string s)
    {
        Status = s;
        StatusChanged?.Invoke();
    }

    public void UpdateNow()
    {
        if (_busy) return;
        _busy = true;
        Say("Updating filter lists…");
        var wanted = Blocker.Sources.Where(s => Keys.Contains(s.Key)).ToArray();
        Task.Run(() =>
        {
            var failed = 0;
            foreach (var s in wanted)
            {
                try
                {
                    Directory.CreateDirectory(folder);
                    if (!files.Store(s.Key, Net.Text(s.Url, $"Bebrow/{Browser.Version} (filter list update)"), DateTime.UtcNow)) failed++;
                }
                catch (Exception e) when (e is Net.Failed or IOException or UnauthorizedAccessException) { failed++; }
            }
            Later.Run(() =>
            {
                _busy = false;
                if (failed < wanted.Length) Load();
                Say(failed > 0 ? "Could not reach the list servers. The current lists stay in use." : "Filter lists are up to date.");
            });
        });
    }
}
