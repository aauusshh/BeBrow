using Bebrow.Kit;
using WebView2;

namespace Bebrow;

sealed class Download
{
    public string Name = "", Path = "", Url = "", State = "active", Reason = "";
    public long Size, Received, Row;
    public bool Private;
    public Transfer? Transfer;
    public double Began = Clock.Now;
    double _at;
    long _had;
    public double Speed { get; private set; }

    public bool Active => State is "active" or "paused";
    public bool Exists => State == "done" && File.Exists(Path);
    public bool RunsCode => Downloads.RunsCode(Path);

    public void Measure()
    {
        if (Clock.Now - _at < 0.8) return;
        if (_at > 0) Speed = Speed == 0 ? (Received - _had) / (Clock.Now - _at) : Speed * .6 + (Received - _had) / (Clock.Now - _at) * .4;
        (_at, _had) = (Clock.Now, Received);
    }

    /// <summary>How far it is, in words.</summary>
    public string Progress
    {
        get
        {
            var of = Size > 0 ? $"{Address.Bytes(Received)} of {Address.Bytes(Size)}" : Address.Bytes(Received);
            return State switch
            {
                "active" => Speed > 0 && Size > Received ? $"{of}, {Left((Size - Received) / Speed)} left" : of,
                "paused" => $"Paused at {of}",
                "done" => Exists ? Address.Bytes(Size) : "Moved or deleted",
                "cancelled" => "Cancelled",
                _ => Reason.Length > 0 ? $"Failed: {Reason}" : "Failed",
            };
        }
    }

    static string Left(double s) => s < 60 ? $"{Math.Max(1, Math.Round(s)):0} s" : s < 3600 ? $"{Math.Round(s / 60):0} min" : $"{s / 3600:0.0} h";
}

/// <summary>Downloads: where they go, how far they are, and which tab they belong to.</summary>
sealed class Downloads
{
    // Opening one of these runs it.
    static readonly HashSet<string> Code = [.. (".exe .msi .bat .cmd .com .scr .ps1 .vbs .js .jse .wsf .hta .lnk .reg .jar .app .dmg .pkg .command .sh .run " +
        ".deb .rpm .appimage .desktop .py .pyw .dll .cpl .msix .appx .iso .img .docm .xlsm .pptm .msc .pif .url .vhd .vhdx .appinstaller .msixbundle " +
        ".scf .library-ms .search-ms .searchconnector-ms .settingcontent-ms .chm .wsh .vbe .vb .jnlp .application .gadget .inf .xll .xlam .xltm " +
        ".xlsb .dotm .potm .ppam .ppsm .sldm .one .slk .msp .mst .ps1xml .psm1 .psd1 .psc1 .ws .wsc " +
        ".sct .ocx .theme .themepack .diagcab .rdp .job .iqy .contact .website .bash .zsh .ksh .csh .fish .rb " +
        ".pl .workflow .action .terminal .scpt .applescript .mpkg .xpi .crx .flatpakref .snap .service").Split(' ')];

    readonly Browser _b;
    public List<Download> Items { get; } = [];
    public Action? Changed;
    public Action<Download>? Started, Finished;
    /// <summary>"Save link as…" asks once, whatever the setting says.</summary>
    public bool AskNext;

    public Downloads(Browser b) => _b = b;

    public static bool RunsCode(string path) => Code.Contains(System.IO.Path.GetExtension(path).ToLowerInvariant());

    /// <summary>The list of earlier downloads. Read when it is first needed, not at the start.</summary>
    public void Load()
    {
        foreach (var r in _b.Library.Downloads())
        {
            var state = r.State;
            if (state is "active" or "paused") // was cut off by a crash or a quick exit
            {
                state = "failed";
                _b.Library.UpdateDownload(r.Id, r.Size, state);
            }
            Items.Add(new() { Name = System.IO.Path.GetFileName(r.Path), Path = r.Path, Url = r.Url, Size = r.Size, Received = state == "done" ? r.Size : 0, State = state, Row = r.Id });
        }
        Changed?.Invoke();
    }

    public string Folder => _b.Settings.Text("download_dir") is { Length: > 0 } d && Directory.Exists(d) ? d : Shell.DownloadsFolder;
    public IEnumerable<Download> Active => Items.Where(d => d.Active);

    /// <param name="ask">Whether the person may be asked where to put it.</param>
    public void Handle(Tab tab, Transfer t, Action<string?> answer, bool ask = true)
    {
        var folder = Folder;
        try { Directory.CreateDirectory(folder); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        var name = SafeName(System.IO.Path.GetFileName(t.SuggestedPath));
        ask &= AskNext || _b.Settings.On("ask_download_location");
        AskNext = false;
        if (!ask) { Begin(tab, t, Free(folder, name), answer); return; }
        // A file window runs its own loop, so not inside the engine's call.
        Later.Run(() =>
        {
            var to = Shell.AskSave(tab.Window.Hwnd, "Save file", folder, name);
            if (to is null)
            {
                answer(null);
                t.Release();
                return;
            }
            Begin(tab, t, to, answer);
        });
    }

    /// <summary>A name without characters that Windows does not allow or that hide what the file is.</summary>
    public static string SafeName(string name)
    {
        var bad = System.IO.Path.GetInvalidFileNameChars();
        var s = new string([.. name.Where(c => !char.IsControl(c) && c is not ('\u202A' or '\u202B' or '\u202D' or '\u202E' or '\u2066' or '\u2067' or '\u2068' or '\u200E' or '\u200F')).Select(c => bad.Contains(c) ? '_' : c)]).Trim().TrimEnd('.');
        return s.Length == 0 ? "download" : s;
    }

    /// <summary>A path that does not exist yet: name.txt, name (1).txt and so on.</summary>
    public string Free(string folder, string name)
    {
        var path = System.IO.Path.Combine(folder, name);
        var stem = System.IO.Path.GetFileNameWithoutExtension(name);
        var end = System.IO.Path.GetExtension(name);
        for (var i = 1; File.Exists(path) || Directory.Exists(path) || Active.Any(d => d.Path.Equals(path, StringComparison.OrdinalIgnoreCase)); i++) path = System.IO.Path.Combine(folder, $"{stem} ({i}){end}");
        return path;
    }

    void Begin(Tab tab, Transfer t, string path, Action<string?> answer)
    {
        var d = new Download { Name = System.IO.Path.GetFileName(path), Path = path, Url = t.Url, Size = Math.Max(0, t.Total), Transfer = t, Private = tab.Private };
        if (!d.Private) d.Row = _b.Library.AddDownload(d.Url, d.Path, d.Size, "active");
        Items.Insert(0, d);
        tab.Guest?.Got.Add(d);
        tab.Downloads++;
        t.Progress = () =>
        {
            (d.Received, d.Size) = (t.Received, Math.Max(0, t.Total));
            d.Measure();
            Changed?.Invoke();
        };
        t.StateChanged = () => Update(tab, d, t);
        answer(path);
        Started?.Invoke(d);
        Changed?.Invoke();
    }

    void Update(Tab tab, Download d, Transfer t)
    {
        if (!d.Active) return;
        switch (t.State)
        {
            case COREWEBVIEW2_DOWNLOAD_STATE.COREWEBVIEW2_DOWNLOAD_STATE_COMPLETED:
                d.State = "done";
                d.Received = d.Size = Math.Max(t.Received, t.Total);
                break;
            case COREWEBVIEW2_DOWNLOAD_STATE.COREWEBVIEW2_DOWNLOAD_STATE_INTERRUPTED:
                var why = (int)t.Why;
                if (t.Why == COREWEBVIEW2_DOWNLOAD_INTERRUPT_REASON.COREWEBVIEW2_DOWNLOAD_INTERRUPT_REASON_USER_PAUSED) d.State = "paused";
                else if (t.Why is COREWEBVIEW2_DOWNLOAD_INTERRUPT_REASON.COREWEBVIEW2_DOWNLOAD_INTERRUPT_REASON_USER_CANCELED or COREWEBVIEW2_DOWNLOAD_INTERRUPT_REASON.COREWEBVIEW2_DOWNLOAD_INTERRUPT_REASON_USER_SHUTDOWN) d.State = "cancelled";
                else (d.State, d.Reason) = ("failed", Words(t.Why));
                _ = why;
                break;
            default: d.State = "active"; break;
        }
        if (!d.Active)
        {
            d.Transfer = null;
            if (d.Row != 0) _b.Library.UpdateDownload(d.Row, d.Size, d.State);
            tab.Downloads = Math.Max(0, tab.Downloads - 1);
            Later.Run(() => { t.Release(); LetGo(tab); });
            if (d.State == "done") Finished?.Invoke(d);
        }
        Changed?.Invoke();
    }

    static string Words(COREWEBVIEW2_DOWNLOAD_INTERRUPT_REASON r) => r.ToString()["COREWEBVIEW2_DOWNLOAD_INTERRUPT_REASON_".Length..] switch
    {
        "FILE_MALICIOUS" => "Microsoft SmartScreen reports it as dangerous",
        "FILE_BLOCKED_BY_POLICY" or "FILE_SECURITY_CHECK_FAILED" => "Windows did not allow it",
        "FILE_NO_SPACE" => "the disk is full",
        "FILE_ACCESS_DENIED" or "FILE_FAILED" => "the folder cannot be written to",
        "FILE_NAME_TOO_LONG" => "the name is too long",
        var s when s.StartsWith("NETWORK", StringComparison.Ordinal) => "the connection broke off",
        var s when s.StartsWith("SERVER", StringComparison.Ordinal) => "the server did not send it",
        var s => s.Replace('_', ' ').ToLowerInvariant(),
    };

    /// <summary>The engine drops a page's downloads together with the page. So the empty page of a closed tab stays, out of
    /// sight, until its files are there.</summary>
    public void Keep(Tab tab, Page p)
    {
        _kept[tab] = p;
        p.Visible = false;
        p.Muted = true;
        p.MoveTo(-3); // to no window
        if (p.Source is not ("" or "about:blank")) p.Go("about:blank");
    }

    public void LetGo(Tab tab)
    {
        if (tab.Downloads == 0 && _kept.Remove(tab, out var p)) p.Dispose();
    }

    readonly Dictionary<Tab, Page> _kept = [];

    /// <summary>BeBrow is closing.</summary>
    public void DropPages()
    {
        foreach (var p in _kept.Values) p.Dispose();
        _kept.Clear();
    }

    public void Cancel(Download d) => d.Transfer?.Cancel();

    public void TogglePause(Download d)
    {
        if (d.Transfer is not { } t) return;
        if (d.State == "paused") t.Resume(); else t.Pause();
    }

    /// <summary>The last private window closed. Its downloads leave the list, the files stay.</summary>
    public void DropPrivate()
    {
        foreach (var d in Items.Where(d => d.Private).ToArray())
        {
            Cancel(d);
            Items.Remove(d);
        }
        Changed?.Invoke();
    }

    public void Forget(Download d)
    {
        if (d.Active || !Items.Remove(d)) return;
        _b.Library.RemoveDownload(d.Row);
        Changed?.Invoke();
    }

    public void Clear()
    {
        Items.RemoveAll(d => !d.Active);
        _b.Library.ClearDownloads();
        Changed?.Invoke();
    }
}
