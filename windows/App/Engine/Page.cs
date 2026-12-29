using System.Runtime.InteropServices;
using Bebrow.Kit;
using WebView2;

namespace Bebrow;

enum DialogKind { Alert, Confirm, Prompt, Leave }
readonly record struct LoadError(COREWEBVIEW2_WEB_ERROR_STATUS Status, bool Certificate, int Http);
readonly record struct NewWindow(string Url, bool ByPerson, bool Small);

/// <summary>One live page. This is the only class that talks to WebView2 about pages; everything above it is Bebrow's own.</summary>
sealed unsafe class Page : IDisposable
{
    ICoreWebView2Controller* _c;
    ICoreWebView2* _w;
    ICoreWebView2Settings* _s;
    readonly Engine _engine;
    readonly List<nint> _frames = []; // ICoreWebView2Frame2*
    ICoreWebView2Find* _find;
    bool _visible = true, _certificateError;
    COREWEBVIEW2_WEB_ERROR_STATUS _certificateWhy;
    ulong _navigation;

    public bool Private { get; }
    uint _id;
    /// <summary>The engine's number for the page. It has none until the first address was asked for.</summary>
    public uint Id
    {
        get
        {
            if (_id != 0 || _w is null) return _id;
            var w20 = As<ICoreWebView2_20>();
            uint id = 0;
            if (w20 is not null) w20->get_FrameId(&id);
            Com.Release(w20);
            return _id = id;
        }
    }

    // What happens in the page. Every one of these runs on the window thread.
    public Action? TitleChanged, IconChanged, SourceChanged, HistoryChanged, AudioChanged, CloseAsked, FullScreenChanged, GotFocus, ZoomChanged;
    /// <summary>(address, started by the person, a redirect, sends a form). False stops it.</summary>
    public Func<string, bool, bool, bool, bool>? Starting;
    /// <summary>(address of the frame) False stops it.</summary>
    public Func<string, bool>? FrameStarting;
    public Action? Loading;
    public Action<LoadError?>? Completed;
    public Action<string, bool>? Crashed; // why, the page's own process
    public Action? Lost;
    /// <summary>(address, what for, from a worker, the body when it is for Bebrow itself)</summary>
    public Func<string, COREWEBVIEW2_WEB_RESOURCE_CONTEXT, bool, string, Request>? Requested;
    public Action<DialogKind, string, string, string, Action<bool, string>>? Says;
    public Action<string, COREWEBVIEW2_PERMISSION_KIND, bool, Action<bool?>>? Asks;
    public Action<string, string, Action<string?, string>>? SignIn;
    public Action<string, string, Action<bool>>? OtherProgram;
    public Action<string>? Hovered, Message;
    public Action<NewWindow, Action<Page?>>? WindowAsked;
    public Action<Transfer, Action<string?>>? Download;
    /// <summary>(address) True: there is no such file, so nothing is to be fetched.</summary>
    public Func<string, bool>? LeadsNowhere;
    public Action<MenuRequest>? MenuAsked;
    public Func<int, bool>? KeyFirst;
    public Action<bool>? FocusLeaves; // back
    public Action<int, int>? Found; // which, of how many

    public Page(Engine engine, ICoreWebView2Controller* c, bool isPrivate)
    {
        (_engine, Private) = (engine, isPrivate);
        _c = c;
        Marshal.AddRef((nint)c);
        ICoreWebView2* w;
        c->get_CoreWebView2(&w);
        _w = w;
        ICoreWebView2Settings* s;
        w->get_Settings(&s);
        _s = s;
        Listen();
    }

    public bool Gone => _w is null;

    T* As<T>() where T : unmanaged, IComType => Com.As<T>(_w);

    // -- settings ------------------------------------------------------------------------------------------

    /// <summary>What never changes: Bebrow draws its own menus, bars and questions, and pages get no way into the program.</summary>
    public void Prepare(uint background, bool smartScreen, bool passwords, bool addresses)
    {
        _s->put_AreDefaultScriptDialogsEnabled(0);
        _s->put_AreHostObjectsAllowed(0);
        _s->put_IsWebMessageEnabled(0);
        _s->put_IsStatusBarEnabled(0);
        _s->put_IsBuiltInErrorPageEnabled(0);
        _s->put_AreDevToolsEnabled(1);
        var s3 = Com.As<ICoreWebView2Settings3>(_s);
        if (s3 is not null) s3->put_AreBrowserAcceleratorKeysEnabled(0);
        Com.Release(s3);
        Reputation = smartScreen;
        Saves(passwords, addresses);
        Ground(_arrived ? White : background);
    }

    const uint White = 0xFFFFFFFF;
    uint _ground = White;
    bool _arrived; // a page is there

    /// <summary>The colour behind a page. It has the colour of the window while the tab is still empty, so that nothing flashes
    /// in the dark, and is white under every page, as in other browsers: many sites have dark text and count on that. Pages
    /// that say they can be dark get a dark ground from the engine.</summary>
    void Ground(uint colour)
    {
        if (colour == _ground) return;
        _ground = colour;
        var c2 = Com.As<ICoreWebView2Controller2>(_c);
        if (c2 is not null) c2->put_DefaultBackgroundColor(new() { A = 255, R = (byte)(colour >> 16), G = (byte)(colour >> 8), B = (byte)colour });
        Com.Release(c2);
    }

    /// <summary>The engine's own store of passwords and addresses. Never in a private window.</summary>
    public void Saves(bool passwords, bool addresses)
    {
        var s4 = Com.As<ICoreWebView2Settings4>(_s);
        if (s4 is null) return;
        s4->put_IsPasswordAutosaveEnabled(passwords && !Private ? 1 : 0);
        s4->put_IsGeneralAutofillEnabled(addresses && !Private ? 1 : 0);
        Com.Release(s4);
    }

    /// <summary>Microsoft Defender SmartScreen, for pages and downloads.</summary>
    public bool Reputation
    {
        get { var s8 = Com.As<ICoreWebView2Settings8>(_s); int on = 0; if (s8 is not null) s8->get_IsReputationCheckingRequired(&on); Com.Release(s8); return on != 0; }
        set { var s8 = Com.As<ICoreWebView2Settings8>(_s); if (s8 is not null) s8->put_IsReputationCheckingRequired(value ? 1 : 0); Com.Release(s8); }
    }

    public bool Scripts
    {
        get { int on; _s->get_IsScriptEnabled(&on); return on != 0; }
        set => _s->put_IsScriptEnabled(value ? 1 : 0);
    }

    public bool Messages { set => _s->put_IsWebMessageEnabled(value ? 1 : 0); }

    ICoreWebView2Profile* Profile()
    {
        var w13 = As<ICoreWebView2_13>();
        if (w13 is null) return null;
        ICoreWebView2Profile* p;
        w13->get_Profile(&p);
        Com.Release(w13);
        return p;
    }

    /// <summary>Light, dark, or as Windows is set. Pages with a dark look of their own follow at once.</summary>
    public void Scheme(string theme)
    {
        var p = Profile();
        if (p is null) return;
        p->put_PreferredColorScheme(theme switch
        {
            "light" => COREWEBVIEW2_PREFERRED_COLOR_SCHEME.COREWEBVIEW2_PREFERRED_COLOR_SCHEME_LIGHT,
            "dark" => COREWEBVIEW2_PREFERRED_COLOR_SCHEME.COREWEBVIEW2_PREFERRED_COLOR_SCHEME_DARK,
            _ => COREWEBVIEW2_PREFERRED_COLOR_SCHEME.COREWEBVIEW2_PREFERRED_COLOR_SCHEME_AUTO,
        });
        Com.Release(p);
    }

    public void ClearData(bool cookies, bool cache, bool passwords, double since, Action done)
    {
        var p = Profile();
        var p2 = Com.As<ICoreWebView2Profile2>(p);
        Com.Release(p);
        if (p2 is null) { done(); return; }
        COREWEBVIEW2_BROWSING_DATA_KINDS k = 0;
        if (cookies) k |= COREWEBVIEW2_BROWSING_DATA_KINDS.COREWEBVIEW2_BROWSING_DATA_KINDS_ALL_SITE;
        if (cache) k |= COREWEBVIEW2_BROWSING_DATA_KINDS.COREWEBVIEW2_BROWSING_DATA_KINDS_DISK_CACHE;
        if (passwords) k |= COREWEBVIEW2_BROWSING_DATA_KINDS.COREWEBVIEW2_BROWSING_DATA_KINDS_PASSWORD_AUTOSAVE | COREWEBVIEW2_BROWSING_DATA_KINDS.COREWEBVIEW2_BROWSING_DATA_KINDS_GENERAL_AUTOFILL;
        // The engine keeps a history of its own, for colouring visited links.
        k |= COREWEBVIEW2_BROWSING_DATA_KINDS.COREWEBVIEW2_BROWSING_DATA_KINDS_BROWSING_HISTORY | COREWEBVIEW2_BROWSING_DATA_KINDS.COREWEBVIEW2_BROWSING_DATA_KINDS_DOWNLOAD_HISTORY;
        using var h = Com.Done<ICoreWebView2ClearBrowsingDataCompletedHandler>(_ => done());
        var hr = since > 0 ? p2->ClearBrowsingDataInTimeRange(k, since, Library.Now + 60, h) : p2->ClearBrowsingData(k, h);
        Com.Release(p2);
        if (hr < 0) done();
    }

    /// <summary>Extensions of this profile: name, id, on.</summary>
    public void Extensions(Action<List<(string Id, string Name, bool On)>> done)
    {
        var p = Profile();
        var p7 = Com.As<ICoreWebView2Profile7>(p);
        Com.Release(p);
        if (p7 is null) { done([]); return; }
        using var h = Com.On<ICoreWebView2ProfileGetBrowserExtensionsCompletedHandler>((hr, l) =>
        {
            var got = new List<(string, string, bool)>();
            Each((ICoreWebView2BrowserExtensionList*)l, (id, name, on, _) => got.Add((id, name, on)));
            done(got);
        });
        if (p7->GetBrowserExtensions(h) < 0) done([]);
        Com.Release(p7);
    }

    delegate void ExtensionSeen(string id, string name, bool on, ICoreWebView2BrowserExtension* e);
    static void Each(ICoreWebView2BrowserExtensionList* l, ExtensionSeen f)
    {
        if (l is null) return;
        uint n;
        l->get_Count(&n);
        for (uint i = 0; i < n; i++)
        {
            ICoreWebView2BrowserExtension* e;
            l->GetValueAtIndex(i, &e);
            char* id, name;
            int on;
            e->get_Id(&id);
            e->get_Name(&name);
            e->get_IsEnabled(&on);
            f(Com.Take(id), Com.Take(name), on != 0, e);
            Com.Release(e);
        }
    }

    /// <summary>Adds an unpacked extension. The answer is an error in words, or empty, and the id it got.</summary>
    public void AddExtension(string path, Action<string, string> done)
    {
        var p = Profile();
        var p7 = Com.As<ICoreWebView2Profile7>(p);
        Com.Release(p);
        if (p7 is null) { done("This version of the WebView2 Runtime has no extensions.", ""); return; }
        using var h = Com.On<ICoreWebView2ProfileAddBrowserExtensionCompletedHandler>((hr, x) =>
        {
            if ((int)hr < 0 || x == 0) { done($"The engine did not accept this extension (0x{(int)hr:X8}).", ""); return; }
            char* id;
            ((ICoreWebView2BrowserExtension*)x)->get_Id(&id);
            done("", Com.Take(id));
        });
        int r;
        fixed (char* s = path) r = p7->AddBrowserExtension(s, h);
        Com.Release(p7);
        if (r < 0) done($"The engine did not accept this extension (0x{r:X8}).", "");
    }

    /// <summary>Takes an extension out of the engine.</summary>
    public void RemoveExtension(string id, Action done)
    {
        var p = Profile();
        var p7 = Com.As<ICoreWebView2Profile7>(p);
        Com.Release(p);
        if (p7 is null) { done(); return; }
        using var h = Com.On<ICoreWebView2ProfileGetBrowserExtensionsCompletedHandler>((hr, l) =>
        {
            var there = false;
            Each((ICoreWebView2BrowserExtensionList*)l, (x, _, _, e) =>
            {
                if (x != id) return;
                there = true;
                Marshal.AddRef((nint)e); // until the answer
                using var d = Com.Done<ICoreWebView2BrowserExtensionRemoveCompletedHandler>(_ => { Com.Release(e); done(); });
                e->Remove(d);
            });
            if (!there) done();
        });
        p7->GetBrowserExtensions(h);
        Com.Release(p7);
    }

    // -- place in the window -----------------------------------------------------------------------------------

    public void Place(Rect r) => _c->put_Bounds(new() { left = r.Left, top = r.Top, right = r.Right, bottom = r.Bottom });
    public void Moved() => _c->NotifyParentWindowPositionChanged();
    public void MoveTo(nint window) => _c->put_ParentWindow(window);

    public bool Visible
    {
        get => _visible;
        set
        {
            _visible = value;
            _c->put_IsVisible(value ? 1 : 0);
        }
    }

#if TESTS
    /// <summary>What happened last, for a test that fails.</summary>
    public static readonly List<string> Story = [];
#endif
    [System.Diagnostics.Conditional("TESTS")]
    public static void Jot(string what)
    {
#if TESTS
        if (Story.Count > 400) Story.RemoveRange(0, 200);
        Story.Add($"{Environment.TickCount64 % 1000000} {what}");
#endif
    }

    public void Focus(bool back = false, bool byTab = false)
    {
        Jot("page is given the keyboard");
        _c->MoveFocus(!byTab ? COREWEBVIEW2_MOVE_FOCUS_REASON.COREWEBVIEW2_MOVE_FOCUS_REASON_PROGRAMMATIC : back ? COREWEBVIEW2_MOVE_FOCUS_REASON.COREWEBVIEW2_MOVE_FOCUS_REASON_PREVIOUS : COREWEBVIEW2_MOVE_FOCUS_REASON.COREWEBVIEW2_MOVE_FOCUS_REASON_NEXT);
    }

    public double Zoom
    {
        get { double z; _c->get_ZoomFactor(&z); return z; }
        set => _c->put_ZoomFactor(value);
    }

    // -- going places -------------------------------------------------------------------------------------------

    public bool Go(string url)
    {
        fixed (char* p = url) return _w->Navigate(p) >= 0;
    }
    public void Show(string html) { fixed (char* p = html) _w->NavigateToString(p); }
    public void Reload() => _w->Reload();
    public void Stop() => _w->Stop();
    public void Back() => _w->GoBack();
    public void Forward() => _w->GoForward();
    public bool CanBack { get { int b; _w->get_CanGoBack(&b); return b != 0; } }
    public bool CanForward { get { int b; _w->get_CanGoForward(&b); return b != 0; } }
    public string Source { get { char* p; _w->get_Source(&p); return Com.Take(p); } }
    public string Title { get { char* p; _w->get_DocumentTitle(&p); return Com.Take(p); } }

    public bool Audible { get { var w8 = As<ICoreWebView2_8>(); int b = 0; if (w8 is not null) w8->get_IsDocumentPlayingAudio(&b); Com.Release(w8); return b != 0; } }
    public bool Muted
    {
        get { var w8 = As<ICoreWebView2_8>(); int b = 0; if (w8 is not null) w8->get_IsMuted(&b); Com.Release(w8); return b != 0; }
        set { var w8 = As<ICoreWebView2_8>(); if (w8 is not null) w8->put_IsMuted(value ? 1 : 0); Com.Release(w8); }
    }

    public bool FullScreen { get { int b; _w->get_ContainsFullScreenElement(&b); return b != 0; } }

    /// <summary>Pauses the page: no scripts, no timers, and memory it can spare goes back. Only while hidden.</summary>
    public void Suspend(Action<bool> done)
    {
        var w3 = As<ICoreWebView2_3>();
        if (w3 is null) { done(false); return; }
        using var h = Com.On<ICoreWebView2TrySuspendCompletedHandler>((hr, ok) => done((int)hr >= 0 && (int)ok != 0));
        var r = w3->TrySuspend(h);
        Com.Release(w3);
        if (r < 0) done(false);
    }

    public void Resume()
    {
        var w3 = As<ICoreWebView2_3>();
        if (w3 is not null) w3->Resume();
        Com.Release(w3);
    }

    public bool LowMemory
    {
        set
        {
            var w19 = As<ICoreWebView2_19>();
            if (w19 is not null) w19->put_MemoryUsageTargetLevel(value ? COREWEBVIEW2_MEMORY_USAGE_TARGET_LEVEL.COREWEBVIEW2_MEMORY_USAGE_TARGET_LEVEL_LOW : COREWEBVIEW2_MEMORY_USAGE_TARGET_LEVEL.COREWEBVIEW2_MEMORY_USAGE_TARGET_LEVEL_NORMAL);
            Com.Release(w19);
        }
    }

    // -- scripts ---------------------------------------------------------------------------------------------------

    /// <summary>Runs in every document of this tab before the page's own scripts, frames included.</summary>
    public void Always(string script)
    {
        using var h = Com.On<ICoreWebView2AddScriptToExecuteOnDocumentCreatedCompletedHandler>((_, _) => { });
        fixed (char* p = script) _w->AddScriptToExecuteOnDocumentCreated(p, h);
    }

    /// <summary>The answer is JSON text; "null" when the script failed or gave nothing.
    /// ExecuteScript counts as a click by the person, which would let the page open windows and play sound. This way does not.</summary>
    public void Run(string script, Action<string>? done = null)
    {
        if (_w is null) return;
        if (!Scripts) { RunPlain(script, done); return; }
        Command("Runtime.evaluate", $"{{\"expression\":{Json.Quote(script)},\"returnByValue\":true,\"userGesture\":false}}", done is null ? null : r =>
        {
            var m = Json.TryParse(r) as JsonMap;
            done(m?.Map("exceptionDetails") is null && m?.Map("result")?.GetValueOrDefault("value") is { } v ? Json.Write(v) : "null");
        });
    }

    /// <summary>For scripts that answer later, such as when the person has chosen something. "null" when the page went away.</summary>
    public void RunAndWait(string script, Action<string> done)
    {
        if (_w is null || !Scripts) { done("null"); return; }
        Command("Runtime.evaluate", $"{{\"expression\":{Json.Quote(script)},\"returnByValue\":true,\"awaitPromise\":true,\"userGesture\":true}}", r =>
        {
            var m = Json.TryParse(r) as JsonMap;
            done(m?.Map("exceptionDetails") is null && m?.Map("result")?.GetValueOrDefault("value") is { } v ? Json.Write(v) : "null");
        });
    }

    /// <summary>Dark colours for pages that have none of their own. The engine works them out.</summary>
    public bool Darkened
    {
        get => _dark;
        set
        {
            if (_dark == value) return;
            _dark = value;
            Command("Emulation.setAutoDarkModeOverride", value ? "{\"enabled\":true}" : "{}");
        }
    }
    bool _dark;

    /// <summary>Tells pages that the person wants little movement, as Windows' own switch does.</summary>
    public bool Still
    {
        set
        {
            if (_still == value) return;
            _still = value;
            Command("Emulation.setEmulatedMedia", value ? "{\"features\":[{\"name\":\"prefers-reduced-motion\",\"value\":\"reduce\"}]}" : "{\"features\":[]}");
        }
    }
    bool _still;

    /// <summary>For pages whose own scripts are off.</summary>
    void RunPlain(string script, Action<string>? done)
    {
        using var h = Com.On<ICoreWebView2ExecuteScriptCompletedHandler>((hr, r) => done?.Invoke((int)hr < 0 || r == 0 ? "null" : new string((char*)r)));
        fixed (char* p = script)
            if (_w->ExecuteScript(p, h) < 0) done?.Invoke("null");
    }

    /// <summary>In every frame of the page, and in frames of those. All answers together. The frames take this as a click.</summary>
    public void RunInFrames(string script, Action<List<string>> done)
    {
        var got = new List<string>();
        var left = _frames.Count;
        if (_w is null || left == 0) { done(got); return; }
        void One(string r)
        {
            got.Add(r);
            if (--left == 0) done(got);
        }
        foreach (var f in _frames.ToArray())
        {
            using var h = Com.On<ICoreWebView2ExecuteScriptCompletedHandler>((hr, r) => One((int)hr < 0 || r == 0 ? "null" : new string((char*)r)));
            fixed (char* p = script)
                if (((ICoreWebView2Frame2*)f)->ExecuteScript(p, h) < 0) One("null");
        }
    }

    /// <summary>Asks for the address of every frame and runs in it what is given back for that address.</summary>
    public void InFrames(Func<string, string> script, Action ran)
    {
        if (_w is null) return;
        foreach (var f in _frames.ToArray())
        {
            using var h = Com.On<ICoreWebView2ExecuteScriptCompletedHandler>((hr, r) =>
            {
                if ((int)hr < 0 || r == 0 || !_frames.Contains(f) || Json.TryParse(new string((char*)r)) is not string address || script(address) is not { Length: > 0 } todo) return;
                fixed (char* p = todo) if (((ICoreWebView2Frame2*)f)->ExecuteScript(p, null) >= 0) ran();
            });
            fixed (char* p = "location.href") ((ICoreWebView2Frame2*)f)->ExecuteScript(p, h);
        }
    }

    public void Tell(string json) { fixed (char* p = json) _w->PostWebMessageAsJson(p); }

    /// <summary>A command of the engine's developer protocol.</summary>
    public void Command(string method, string json, Action<string>? done = null)
    {
        // The answer is passed on a moment later: the engine crashes when a page is closed inside this call of its own.
        using var h = Com.On<ICoreWebView2CallDevToolsProtocolMethodCompletedHandler>((hr, r) =>
        {
            if (done is null) return;
            var answer = (int)hr < 0 || r == 0 ? "" : new string((char*)r);
            Later.Run(() => done(answer));
        });
        fixed (char* m = method, p = json)
            if (_w->CallDevToolsProtocolMethod(m, p, h) < 0) done?.Invoke("");
    }

    /// <summary>An event of the engine's developer protocol, by its name and with what it says. Only those that were asked for.</summary>
    public Action<string, string>? Happened;
    readonly Dictionary<string, nint> _hears = [];

    public void Hear(string method)
    {
        if (_hears.ContainsKey(method)) return;
        ICoreWebView2DevToolsProtocolEventReceiver* r;
        fixed (char* m = method) if (_w->GetDevToolsProtocolEventReceiver(m, &r) < 0) return;
        long t;
        using (var h = Com.On<ICoreWebView2DevToolsProtocolEventReceivedEventHandler>((_, a) =>
        {
            char* p;
            ((ICoreWebView2DevToolsProtocolEventReceivedEventArgs*)a)->get_ParameterObjectAsJson(&p);
            var said = Com.Take(p);
            Later.Run(() => Happened?.Invoke(method, said));
        })) r->add_DevToolsProtocolEventReceived(h, &t);
        _hears[method] = (nint)r;
    }

    // -- things to do with a page --------------------------------------------------------------------------------------

    public void DevTools() => _w->OpenDevToolsWindow();

    public bool Print()
    {
        var w16 = As<ICoreWebView2_16>();
        if (w16 is null) return false;
        var r = w16->ShowPrintUI(COREWEBVIEW2_PRINT_DIALOG_KIND.COREWEBVIEW2_PRINT_DIALOG_KIND_BROWSER);
        Com.Release(w16);
        return r >= 0;
    }

    public void SavePdf(string path, Action<bool> done)
    {
        var w7 = As<ICoreWebView2_7>();
        if (w7 is null) { done(false); return; }
        using var h = Com.On<ICoreWebView2PrintToPdfCompletedHandler>((hr, ok) => done((int)hr >= 0 && (int)ok != 0));
        int r;
        fixed (char* p = path) r = w7->PrintToPdf(p, null, h);
        Com.Release(w7);
        if (r < 0) done(false);
    }

    public void SaveAs(Action<bool> done)
    {
        var w25 = As<ICoreWebView2_25>();
        if (w25 is null) { done(false); return; }
        using var h = Com.On<ICoreWebView2ShowSaveAsUICompletedHandler>((hr, r) => done((int)hr >= 0 && (int)r == 0));
        if (w25->ShowSaveAsUI(h) < 0) done(false);
        Com.Release(w25);
    }

    /// <summary>The page as a PNG picture. For the tests.</summary>
    public void Picture(Action<byte[]> done)
    {
        var stream = Win.SHCreateMemStream(null, 0);
        using var h = Com.Done<ICoreWebView2CapturePreviewCompletedHandler>(hr =>
        {
            done(hr < 0 ? [] : Win.ReadStream(stream));
            Marshal.Release(stream);
        });
        _w->CapturePreview(COREWEBVIEW2_CAPTURE_PREVIEW_IMAGE_FORMAT.COREWEBVIEW2_CAPTURE_PREVIEW_IMAGE_FORMAT_PNG, (void*)stream, h);
    }

    /// <summary>The page's small picture as a PNG file, empty when it has none.</summary>
    public void Icon(Action<byte[]> done)
    {
        var w15 = As<ICoreWebView2_15>();
        if (w15 is null) { done([]); return; }
        char* uri = null;
        w15->get_FaviconUri(&uri);
        if (Com.Take(uri).Length == 0) { Com.Release(w15); done([]); return; } // or the engine sends a globe of its own, black on black at night
        using var h = Com.On<ICoreWebView2GetFaviconCompletedHandler>((hr, s) => done((int)hr < 0 || s == 0 ? [] : Win.ReadStream(s)));
        if (w15->GetFavicon(COREWEBVIEW2_FAVICON_IMAGE_FORMAT.COREWEBVIEW2_FAVICON_IMAGE_FORMAT_PNG, h) < 0) done([]);
        Com.Release(w15);
    }

    // -- find -------------------------------------------------------------------------------------------------------------

    string _term = "";

    public void Find(string text, bool back)
    {
        if (_find is null)
        {
            var w28 = As<ICoreWebView2_28>();
            if (w28 is null) { PlainFind(text, back); return; }
            ICoreWebView2Find* f;
            w28->get_Find(&f);
            Com.Release(w28);
            _find = f;
            long t;
            using (var h = Com.On<ICoreWebView2FindMatchCountChangedEventHandler>((_, _) => FoundNow())) f->add_MatchCountChanged(h, &t);
            using (var h = Com.On<ICoreWebView2FindActiveMatchIndexChangedEventHandler>((_, _) => FoundNow())) f->add_ActiveMatchIndexChanged(h, &t);
        }
        if (text == _term && text.Length > 0)
        {
            if (back) _find->FindPrevious(); else _find->FindNext();
            return;
        }
        _find->Stop();
        _term = text;
        if (text.Length == 0) { Found?.Invoke(0, 0); return; }
        var o = _engine.FindOptions();
        fixed (char* p = text) o->put_FindTerm(p);
        o->put_SuppressDefaultFindDialog(1);
        o->put_ShouldHighlightAllMatches(1);
        using (var h = Com.Done<ICoreWebView2FindStartCompletedHandler>(_ => FoundNow())) _find->Start(o, h);
        Com.Release(o);
    }

    void FoundNow()
    {
        if (_find is null) return;
        int i, n;
        _find->get_ActiveMatchIndex(&i);
        _find->get_MatchCount(&n);
        Found?.Invoke(Math.Max(0, i), n);
    }

    void PlainFind(string text, bool back) =>
        Run($"window.find({Json.Quote(text)},false,{(back ? "true" : "false")},true)", r => Found?.Invoke(r == "true" ? 1 : 0, r == "true" ? 1 : 0));

    public void StopFind()
    {
        _term = "";
        if (_find is not null) _find->Stop();
    }

    // -- what the page tells ------------------------------------------------------------------------------------------------

    void Listen()
    {
        long t;
        using (var h = Com.On<ICoreWebView2NavigationStartingEventHandler>((_, a) => OnStarting((ICoreWebView2NavigationStartingEventArgs*)a, false))) _w->add_NavigationStarting(h, &t);
        using (var h = Com.On<ICoreWebView2NavigationStartingEventHandler>((_, a) => OnStarting((ICoreWebView2NavigationStartingEventArgs*)a, true))) _w->add_FrameNavigationStarting(h, &t);
        using (var h = Com.On<ICoreWebView2ContentLoadingEventHandler>((_, _) => { Jot("content"); Trace.Mark("page arrives"); _arrived = true; Ground(White); Loading?.Invoke(); })) _w->add_ContentLoading(h, &t);
        using (var h = Com.On<ICoreWebView2SourceChangedEventHandler>((_, _) => SourceChanged?.Invoke())) _w->add_SourceChanged(h, &t);
        using (var h = Com.On<ICoreWebView2HistoryChangedEventHandler>((_, _) => HistoryChanged?.Invoke())) _w->add_HistoryChanged(h, &t);
        using (var h = Com.On<ICoreWebView2DocumentTitleChangedEventHandler>((_, _) => TitleChanged?.Invoke())) _w->add_DocumentTitleChanged(h, &t);
        using (var h = Com.On<ICoreWebView2NavigationCompletedEventHandler>((_, a) => OnCompleted((ICoreWebView2NavigationCompletedEventArgs*)a))) _w->add_NavigationCompleted(h, &t);
        using (var h = Com.On<ICoreWebView2ScriptDialogOpeningEventHandler>((_, a) => OnDialog((ICoreWebView2ScriptDialogOpeningEventArgs*)a))) _w->add_ScriptDialogOpening(h, &t);
        using (var h = Com.On<ICoreWebView2PermissionRequestedEventHandler>((_, a) => OnPermission((ICoreWebView2PermissionRequestedEventArgs*)a))) _w->add_PermissionRequested(h, &t);
        using (var h = Com.On<ICoreWebView2ProcessFailedEventHandler>((_, a) => OnFailed((ICoreWebView2ProcessFailedEventArgs*)a))) _w->add_ProcessFailed(h, &t);
        using (var h = Com.On<ICoreWebView2WebMessageReceivedEventHandler>((_, a) => OnMessage((ICoreWebView2WebMessageReceivedEventArgs*)a))) _w->add_WebMessageReceived(h, &t);
        using (var h = Com.On<ICoreWebView2NewWindowRequestedEventHandler>((_, a) => OnNewWindow((ICoreWebView2NewWindowRequestedEventArgs*)a))) _w->add_NewWindowRequested(h, &t);
        using (var h = Com.On<ICoreWebView2ContainsFullScreenElementChangedEventHandler>((_, _) => FullScreenChanged?.Invoke())) _w->add_ContainsFullScreenElementChanged(h, &t);
        using (var h = Com.On<ICoreWebView2WindowCloseRequestedEventHandler>((_, _) => CloseAsked?.Invoke())) _w->add_WindowCloseRequested(h, &t);
        using (var h = Com.On<ICoreWebView2WebResourceRequestedEventHandler>((_, a) => OnRequest((ICoreWebView2WebResourceRequestedEventArgs*)a))) _w->add_WebResourceRequested(h, &t);

        using (var h = Com.On<ICoreWebView2AcceleratorKeyPressedEventHandler>((_, a) => OnKey((ICoreWebView2AcceleratorKeyPressedEventArgs*)a))) _c->add_AcceleratorKeyPressed(h, &t);
        using (var h = Com.On<ICoreWebView2FocusChangedEventHandler>((_, _) => { Jot("page has the keyboard"); GotFocus?.Invoke(); })) _c->add_GotFocus(h, &t);
        using (var h = Com.On<ICoreWebView2MoveFocusRequestedEventHandler>((_, a) => OnFocusLeaves((ICoreWebView2MoveFocusRequestedEventArgs*)a))) _c->add_MoveFocusRequested(h, &t);
        using (var h = Com.On<ICoreWebView2ZoomFactorChangedEventHandler>((_, _) => ZoomChanged?.Invoke())) _c->add_ZoomFactorChanged(h, &t);

        if (As<ICoreWebView2_4>() is var w4 && w4 is not null)
        {
            using (var h = Com.On<ICoreWebView2FrameCreatedEventHandler>((_, a) =>
            {
                ICoreWebView2Frame* f;
                ((ICoreWebView2FrameCreatedEventArgs*)a)->get_Frame(&f);
                Remember(f);
            })) w4->add_FrameCreated(h, &t);
            using (var h = Com.On<ICoreWebView2DownloadStartingEventHandler>((_, a) => OnDownload((ICoreWebView2DownloadStartingEventArgs*)a))) w4->add_DownloadStarting(h, &t);
            Com.Release(w4);
        }
        if (As<ICoreWebView2_8>() is var w8 && w8 is not null)
        {
            using (var h = Com.On<ICoreWebView2IsDocumentPlayingAudioChangedEventHandler>((_, _) => AudioChanged?.Invoke())) w8->add_IsDocumentPlayingAudioChanged(h, &t);
            using (var h = Com.On<ICoreWebView2IsMutedChangedEventHandler>((_, _) => AudioChanged?.Invoke())) w8->add_IsMutedChanged(h, &t);
            Com.Release(w8);
        }
        if (As<ICoreWebView2_10>() is var w10 && w10 is not null)
        {
            using (var h = Com.On<ICoreWebView2BasicAuthenticationRequestedEventHandler>((_, a) => OnSignIn((ICoreWebView2BasicAuthenticationRequestedEventArgs*)a))) w10->add_BasicAuthenticationRequested(h, &t);
            Com.Release(w10);
        }
        if (As<ICoreWebView2_11>() is var w11 && w11 is not null)
        {
            using (var h = Com.On<ICoreWebView2ContextMenuRequestedEventHandler>((_, a) => OnMenu((ICoreWebView2ContextMenuRequestedEventArgs*)a))) w11->add_ContextMenuRequested(h, &t);
            Com.Release(w11);
        }
        if (As<ICoreWebView2_12>() is var w12 && w12 is not null)
        {
            using (var h = Com.On<ICoreWebView2StatusBarTextChangedEventHandler>((_, _) =>
            {
                var w = As<ICoreWebView2_12>();
                char* s;
                w->get_StatusBarText(&s);
                Com.Release(w);
                Hovered?.Invoke(Com.Take(s));
            })) w12->add_StatusBarTextChanged(h, &t);
            Com.Release(w12);
        }
        if (As<ICoreWebView2_14>() is var w14 && w14 is not null)
        {
            using (var h = Com.On<ICoreWebView2ServerCertificateErrorDetectedEventHandler>((_, a) =>
            {
                // There is deliberately no way past this, for the person or for the page.
                COREWEBVIEW2_WEB_ERROR_STATUS why;
                ((ICoreWebView2ServerCertificateErrorDetectedEventArgs*)a)->get_ErrorStatus(&why);
                _certificateWhy = why;
                ((ICoreWebView2ServerCertificateErrorDetectedEventArgs*)a)->put_Action(COREWEBVIEW2_SERVER_CERTIFICATE_ERROR_ACTION.COREWEBVIEW2_SERVER_CERTIFICATE_ERROR_ACTION_CANCEL);
                _certificateError = true;
            })) w14->add_ServerCertificateErrorDetected(h, &t);
            Com.Release(w14);
        }
        if (As<ICoreWebView2_15>() is var w15 && w15 is not null)
        {
            using (var h = Com.On<ICoreWebView2FaviconChangedEventHandler>((_, _) => IconChanged?.Invoke())) w15->add_FaviconChanged(h, &t);
            Com.Release(w15);
        }
        if (As<ICoreWebView2_18>() is var w18 && w18 is not null)
        {
            using (var h = Com.On<ICoreWebView2LaunchingExternalUriSchemeEventHandler>((_, a) => OnOtherProgram((ICoreWebView2LaunchingExternalUriSchemeEventArgs*)a))) w18->add_LaunchingExternalUriScheme(h, &t);
            Com.Release(w18);
        }
        const COREWEBVIEW2_WEB_RESOURCE_CONTEXT all = COREWEBVIEW2_WEB_RESOURCE_CONTEXT.COREWEBVIEW2_WEB_RESOURCE_CONTEXT_ALL;
        if (As<ICoreWebView2_22>() is var w22 && w22 is not null)
        {
            fixed (char* any = "*") w22->AddWebResourceRequestedFilterWithRequestSourceKinds(any, all, COREWEBVIEW2_WEB_RESOURCE_REQUEST_SOURCE_KINDS.COREWEBVIEW2_WEB_RESOURCE_REQUEST_SOURCE_KINDS_ALL);
            Com.Release(w22);
        }
        else fixed (char* any = "*") _w->AddWebResourceRequestedFilter(any, all);
    }

    void Remember(ICoreWebView2Frame* f)
    {
        var f2 = Com.As<ICoreWebView2Frame2>(f);
        long t;
        if (f2 is not null)
        {
            var mine = (nint)f2;
            _frames.Add(mine);
            // Not released inside its own event, or the engine would go on with an object that is gone.
            using var h = Com.On<ICoreWebView2FrameDestroyedEventHandler>((_, _) => { if (_frames.Remove(mine)) Later.Run(() => Com.Release((void*)mine)); });
            f->add_Destroyed(h, &t);
        }
        var f7 = Com.As<ICoreWebView2Frame7>(f);
        if (f7 is not null)
        {
            using var h = Com.On<ICoreWebView2FrameChildFrameCreatedEventHandler>((_, a) =>
            {
                ICoreWebView2Frame* kid;
                ((ICoreWebView2FrameCreatedEventArgs*)a)->get_Frame(&kid);
                Remember(kid);
            });
            f7->add_FrameCreated(h, &t);
        }
        Com.Release(f7);
        Com.Release(f);
    }

    void OnStarting(ICoreWebView2NavigationStartingEventArgs* a, bool frame)
    {
        char* u;
        a->get_Uri(&u);
        var url = Com.Take(u);
        int person, again;
        a->get_IsUserInitiated(&person);
        a->get_IsRedirected(&again);
        if (frame)
        {
            if (FrameStarting?.Invoke(url) == false) a->put_Cancel(1);
            return;
        }
        ulong id;
        a->get_NavigationId(&id);
        _navigation = id;
        if (again == 0) _certificateError = false;
        Jot($"starting {id} {url} person {person} redirect {again}");
        var form = false;
        ICoreWebView2HttpRequestHeaders* headers;
        if (a->get_RequestHeaders(&headers) >= 0 && headers is not null)
        {
            int has;
            fixed (char* n = "Content-Type") headers->Contains(n, &has);
            form = has != 0;
            Com.Release(headers);
        }
        if (Starting?.Invoke(url, person != 0, again != 0, form) == false) a->put_Cancel(1);
    }

    void OnCompleted(ICoreWebView2NavigationCompletedEventArgs* a)
    {
        ulong id;
        a->get_NavigationId(&id);
        int ok, http = 0;
        COREWEBVIEW2_WEB_ERROR_STATUS why;
        a->get_IsSuccess(&ok);
        a->get_WebErrorStatus(&why);
        Jot($"completed {id} of {_navigation}, ok {ok}, status {(int)why}");
        if (id != _navigation) return; // an older one, replaced since
        var a2 = Com.As<ICoreWebView2NavigationCompletedEventArgs2>(a);
        if (a2 is not null) a2->get_HttpStatusCode(&http);
        Com.Release(a2);
        Completed?.Invoke(ok != 0 ? null : new(_certificateError ? _certificateWhy : why, _certificateError || why is >= COREWEBVIEW2_WEB_ERROR_STATUS.COREWEBVIEW2_WEB_ERROR_STATUS_CERTIFICATE_COMMON_NAME_IS_INCORRECT and <= COREWEBVIEW2_WEB_ERROR_STATUS.COREWEBVIEW2_WEB_ERROR_STATUS_CERTIFICATE_IS_INVALID, http));
    }

    void OnRequest(ICoreWebView2WebResourceRequestedEventArgs* a)
    {
        if (Requested is null) return;
        Trace.Mark("first request");
        ICoreWebView2WebResourceRequest* r;
        a->get_Request(&r);
        char* u;
        r->get_Uri(&u);
        COREWEBVIEW2_WEB_RESOURCE_CONTEXT kind;
        a->get_ResourceContext(&kind);
        var a2 = Com.As<ICoreWebView2WebResourceRequestedEventArgs2>(a);
        COREWEBVIEW2_WEB_RESOURCE_REQUEST_SOURCE_KINDS from = COREWEBVIEW2_WEB_RESOURCE_REQUEST_SOURCE_KINDS.COREWEBVIEW2_WEB_RESOURCE_REQUEST_SOURCE_KINDS_DOCUMENT;
        if (a2 is not null) a2->get_RequestedSourceKind(&from);
        Com.Release(a2);
        var url = Com.Take(u);
        var body = "";
        void* content;
        if (url.StartsWith("bebrow:", StringComparison.Ordinal) && r->get_Content(&content) >= 0 && content is not null)
        {
            body = System.Text.Encoding.UTF8.GetString(Win.ReadStream((nint)content));
            Com.Release(content);
        }
        var answer = Requested(url, kind, from != COREWEBVIEW2_WEB_RESOURCE_REQUEST_SOURCE_KINDS.COREWEBVIEW2_WEB_RESOURCE_REQUEST_SOURCE_KINDS_DOCUMENT, body);
        if (answer.Refuse)
        {
            var no = _engine.Refusal();
            a->put_Response(no);
            Com.Release(no);
        }
        else if (answer.Body is { } data)
        {
            var yes = _engine.Answer(data, answer.Status, answer.Headers);
            a->put_Response(yes);
            Com.Release(yes);
        }
        else
        {
            if (answer.Privacy || answer.Lite)
            {
                ICoreWebView2HttpRequestHeaders* h;
                r->get_Headers(&h);
                if (answer.Privacy) fixed (char* n = "Sec-GPC", v = "1") h->SetHeader(n, v);
                if (answer.Lite) fixed (char* n = "Save-Data", v = "on") h->SetHeader(n, v);
                Com.Release(h);
            }
            if (answer.Wait is { } wait)
            {
                ICoreWebView2Deferral* d;
                if (a->GetDeferral(&d) >= 0)
                {
                    var w = new Waiting(d, a);
                    var args = (nint)a;
                    wait(let =>
                    {
                        if (w.Open && !let && !Gone)
                        {
                            var no = _engine.Refusal();
                            ((ICoreWebView2WebResourceRequestedEventArgs*)args)->put_Response(no);
                            Com.Release(no);
                        }
                        w.Dispose();
                    });
                }
            }
        }
        Com.Release(r);
    }

    void OnDialog(ICoreWebView2ScriptDialogOpeningEventArgs* a)
    {
        if (Says is null) return;
        char* u, m, x;
        COREWEBVIEW2_SCRIPT_DIALOG_KIND got;
        a->get_Uri(&u);
        a->get_Message(&m);
        a->get_DefaultText(&x);
        a->get_Kind(&got);
        var k = got;
        ICoreWebView2Deferral* d;
        a->GetDeferral(&d);
        var w = new Waiting(d, a);
        var args = (nint)a;
        Says((DialogKind)(int)k, Com.Take(u), Com.Take(m), Com.Take(x), (yes, text) =>
        {
            if (w.Open && yes)
            {
                var e = (ICoreWebView2ScriptDialogOpeningEventArgs*)args;
                if (k == COREWEBVIEW2_SCRIPT_DIALOG_KIND.COREWEBVIEW2_SCRIPT_DIALOG_KIND_PROMPT) fixed (char* p = text) e->put_ResultText(p);
                e->Accept();
            }
            w.Dispose();
        });
    }

    void OnPermission(ICoreWebView2PermissionRequestedEventArgs* a)
    {
        if (Asks is null) return;
        char* u;
        a->get_Uri(&u);
        COREWEBVIEW2_PERMISSION_KIND k;
        a->get_PermissionKind(&k);
        int person;
        a->get_IsUserInitiated(&person);
        ICoreWebView2Deferral* d;
        a->GetDeferral(&d);
        // Answers are kept by Bebrow until it closes, not by the engine for ever.
        var a3 = Com.As<ICoreWebView2PermissionRequestedEventArgs3>(a);
        if (a3 is not null) a3->put_SavesInProfile(0);
        Com.Release(a3);
        var w = new Waiting(d, a);
        var args = (nint)a;
        Asks(Com.Take(u), k, person != 0, yes =>
        {
            if (w.Open) ((ICoreWebView2PermissionRequestedEventArgs*)args)->put_State(yes switch
            {
                true => COREWEBVIEW2_PERMISSION_STATE.COREWEBVIEW2_PERMISSION_STATE_ALLOW, false => COREWEBVIEW2_PERMISSION_STATE.COREWEBVIEW2_PERMISSION_STATE_DENY, _ => COREWEBVIEW2_PERMISSION_STATE.COREWEBVIEW2_PERMISSION_STATE_DEFAULT,
            });
            w.Dispose();
        });
    }

    void OnSignIn(ICoreWebView2BasicAuthenticationRequestedEventArgs* a)
    {
        if (SignIn is null) return;
        char* u, c;
        a->get_Uri(&u);
        a->get_Challenge(&c);
        ICoreWebView2Deferral* d;
        a->GetDeferral(&d);
        var w = new Waiting(d, a);
        var args = (nint)a;
        SignIn(Com.Take(u), Com.Take(c), (name, password) =>
        {
            if (w.Open)
            {
                var e = (ICoreWebView2BasicAuthenticationRequestedEventArgs*)args;
                if (name is null) e->put_Cancel(1);
                else
                {
                    ICoreWebView2BasicAuthenticationResponse* r;
                    e->get_Response(&r);
                    fixed (char* n = name, p = password)
                    {
                        r->put_UserName(n);
                        r->put_Password(p);
                    }
                    Com.Release(r);
                }
            }
            w.Dispose();
        });
    }

    void OnOtherProgram(ICoreWebView2LaunchingExternalUriSchemeEventArgs* a)
    {
        char* u, o;
        a->get_Uri(&u);
        a->get_InitiatingOrigin(&o);
        var (url, origin) = (Com.Take(u), Com.Take(o));
        if (OtherProgram is null) { a->put_Cancel(1); return; }
        ICoreWebView2Deferral* d;
        a->GetDeferral(&d);
        a->put_Cancel(1); // unless the person says yes
        var w = new Waiting(d, a);
        var args = (nint)a;
        OtherProgram(url, origin, yes =>
        {
            if (w.Open && yes) ((ICoreWebView2LaunchingExternalUriSchemeEventArgs*)args)->put_Cancel(0);
            w.Dispose();
        });
    }

    void OnNewWindow(ICoreWebView2NewWindowRequestedEventArgs* a)
    {
        char* u;
        a->get_Uri(&u);
        int person;
        a->get_IsUserInitiated(&person);
        a->put_Handled(1); // never a window that Bebrow did not make
        ICoreWebView2WindowFeatures* f;
        int size = 0;
        if (a->get_WindowFeatures(&f) >= 0 && f is not null)
        {
            f->get_HasSize(&size);
            Com.Release(f);
        }
        if (WindowAsked is null) return;
        ICoreWebView2Deferral* d;
        a->GetDeferral(&d);
        var w = new Waiting(d, a);
        var args = (nint)a;
        WindowAsked(new(Com.Take(u), person != 0, size != 0), page =>
        {
            if (w.Open && page is { Gone: false }) ((ICoreWebView2NewWindowRequestedEventArgs*)args)->put_NewWindow(page._w);
            w.Dispose();
        });
    }

    void OnDownload(ICoreWebView2DownloadStartingEventArgs* a)
    {
        ICoreWebView2DownloadOperation* o;
        a->get_DownloadOperation(&o);
        if (LeadsNowhere is not null)
        {
            char* u;
            o->get_Uri(&u);
            var from = Com.Take(u);
            Jot($"download {from}");
            if (LeadsNowhere(from)) { a->put_Cancel(1); a->put_Handled(1); Com.Release(o); return; }
        }
        a->put_Handled(1); // Bebrow has its own list
        char* p;
        a->get_ResultFilePath(&p);
        var transfer = new Transfer(o, Com.Take(p));
        if (Download is null) { a->put_Cancel(1); return; }
        ICoreWebView2Deferral* d;
        a->GetDeferral(&d);
        var w = new Waiting(d, a);
        var args = (nint)a;
        Download(transfer, path =>
        {
            if (w.Open)
            {
                var e = (ICoreWebView2DownloadStartingEventArgs*)args;
                if (path is null) e->put_Cancel(1);
                else fixed (char* to = path) e->put_ResultFilePath(to);
            }
            w.Dispose();
        });
    }

    void OnMenu(ICoreWebView2ContextMenuRequestedEventArgs* a)
    {
        if (MenuAsked is null) return;
        ICoreWebView2Deferral* d;
        a->GetDeferral(&d);
        a->put_Handled(1);
        MenuAsked(new MenuRequest(a, new Waiting(d, a), _c));
    }

    void OnMessage(ICoreWebView2WebMessageReceivedEventArgs* a)
    {
        char* m;
        if (a->get_WebMessageAsJson(&m) >= 0) Message?.Invoke(Com.Take(m));
    }

    void OnKey(ICoreWebView2AcceleratorKeyPressedEventArgs* a)
    {
        COREWEBVIEW2_KEY_EVENT_KIND k;
        a->get_KeyEventKind(&k);
        if (k is not (COREWEBVIEW2_KEY_EVENT_KIND.COREWEBVIEW2_KEY_EVENT_KIND_KEY_DOWN or COREWEBVIEW2_KEY_EVENT_KIND.COREWEBVIEW2_KEY_EVENT_KIND_SYSTEM_KEY_DOWN)) return;
        uint vk;
        a->get_VirtualKey(&vk);
        if (KeyFirst?.Invoke((int)vk) == true) a->put_Handled(1);
    }

    void OnFocusLeaves(ICoreWebView2MoveFocusRequestedEventArgs* a)
    {
        COREWEBVIEW2_MOVE_FOCUS_REASON r;
        a->get_Reason(&r);
        a->put_Handled(1);
        FocusLeaves?.Invoke(r == COREWEBVIEW2_MOVE_FOCUS_REASON.COREWEBVIEW2_MOVE_FOCUS_REASON_PREVIOUS);
    }

    void OnFailed(ICoreWebView2ProcessFailedEventArgs* a)
    {
        COREWEBVIEW2_PROCESS_FAILED_KIND k;
        a->get_ProcessFailedKind(&k);
        var detail = "";
        var a2 = Com.As<ICoreWebView2ProcessFailedEventArgs2>(a);
        if (a2 is not null)
        {
            int code;
            COREWEBVIEW2_PROCESS_FAILED_REASON why;
            a2->get_ExitCode(&code);
            a2->get_Reason(&why);
            detail = $"{why.ToString()["COREWEBVIEW2_PROCESS_FAILED_REASON_".Length..].Replace('_', ' ').ToLowerInvariant()}, code 0x{code:X}";
            Com.Release(a2);
        }
        if (k == COREWEBVIEW2_PROCESS_FAILED_KIND.COREWEBVIEW2_PROCESS_FAILED_KIND_BROWSER_PROCESS_EXITED) Lost?.Invoke();
        else if (k == COREWEBVIEW2_PROCESS_FAILED_KIND.COREWEBVIEW2_PROCESS_FAILED_KIND_RENDER_PROCESS_EXITED) Crashed?.Invoke(detail, true);
        else if (k == COREWEBVIEW2_PROCESS_FAILED_KIND.COREWEBVIEW2_PROCESS_FAILED_KIND_RENDER_PROCESS_UNRESPONSIVE) Crashed?.Invoke(detail, false);
    }

    /// <summary>Ends the page and its process now.</summary>
    public void Dispose()
    {
        if (_w is null) return;
        TitleChanged = IconChanged = SourceChanged = HistoryChanged = AudioChanged = CloseAsked = FullScreenChanged = GotFocus = ZoomChanged = Loading = Lost = null;
        (Starting, FrameStarting, Completed, Crashed, Requested, Says, Asks, SignIn, OtherProgram, Hovered, Message, WindowAsked, Download, MenuAsked, KeyFirst, FocusLeaves, Found) =
            (null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null);
        foreach (var f in _frames) Com.Release((void*)f);
        _frames.Clear();
        Happened = null;
        foreach (var r in _hears.Values) Com.Release((void*)r);
        _hears.Clear();
        Com.Release(_find);
        var (c, w, s) = ((nint)_c, (nint)_w, (nint)_s);
        _find = null;
        _w = null;
        _s = null;
        _c = null;
        ((ICoreWebView2Controller*)c)->Close();
        Com.Release((void*)s);
        Com.Release((void*)w);
        Com.Release((void*)c);
    }
}

/// <summary>What to do with a request of a page.</summary>
readonly record struct Request
{
    public bool Refuse { get; init; }
    public bool Privacy { get; init; }
    public bool Lite { get; init; }
    public byte[]? Body { get; init; }
    public int Status { get; init; }
    public string Headers { get; init; }
    /// <summary>Hold the request until the action given here is called with yes or no.</summary>
    public Action<Action<bool>>? Wait { get; init; }
}

/// <summary>A file on its way.</summary>
sealed unsafe class Transfer
{
    ICoreWebView2DownloadOperation* _o;
    public string SuggestedPath { get; }
    public string Url { get; }
    public Action? Progress, StateChanged;

    public Transfer(ICoreWebView2DownloadOperation* o, string path)
    {
        _o = o;
        SuggestedPath = path;
        char* u;
        o->get_Uri(&u);
        Url = Com.Take(u);
        long t;
        using (var h = Com.On<ICoreWebView2BytesReceivedChangedEventHandler>((_, _) => Progress?.Invoke())) o->add_BytesReceivedChanged(h, &t);
        using (var h = Com.On<ICoreWebView2StateChangedEventHandler>((_, _) => StateChanged?.Invoke())) o->add_StateChanged(h, &t);
    }

    public long Total { get { long n; _o->get_TotalBytesToReceive(&n); return n; } }
    public long Received { get { long n; _o->get_BytesReceived(&n); return n; } }
    public COREWEBVIEW2_DOWNLOAD_STATE State { get { COREWEBVIEW2_DOWNLOAD_STATE s; _o->get_State(&s); return s; } }
    public COREWEBVIEW2_DOWNLOAD_INTERRUPT_REASON Why { get { COREWEBVIEW2_DOWNLOAD_INTERRUPT_REASON r; _o->get_InterruptReason(&r); return r; } }
    public string Path { get { char* p; _o->get_ResultFilePath(&p); return Com.Take(p); } }
    public bool CanResume { get { int b; _o->get_CanResume(&b); return b != 0; } }
    public void Cancel() => _o->Cancel();
    public void Pause() => _o->Pause();
    public void Resume() => _o->Resume();
    public void Release()
    {
        Com.Release(_o);
        _o = null;
    }
}

/// <summary>A right click in a page: what is under the mouse, and the engine's own commands for it.</summary>
sealed unsafe class MenuRequest
{
    readonly Waiting _w;
    readonly nint _args;
    public string Link = "", Picture = "", Selection = "", LinkText = "";
    public bool IsPicture, IsMedia, Editable;
    public int X, Y;
    /// <summary>The engine's commands by name: id, text, whether it can be used now.</summary>
    public Dictionary<string, (int Id, string Label, bool Enabled)> Commands { get; } = [];
    /// <summary>The marked word is not spelled right.</summary>
    public bool Misspelled { get; private set; }
    /// <summary>Entries that extensions add.</summary>
    public List<(int Id, string Label)> Extensions { get; } = [];
#if TESTS
    public static readonly List<string> Last = [];
#endif

    public MenuRequest(ICoreWebView2ContextMenuRequestedEventArgs* a, Waiting w, ICoreWebView2Controller* _)
    {
        (_w, _args) = (w, (nint)a);
        POINT at;
        a->get_Location(&at);
        (X, Y) = (at.x, at.y);
        ICoreWebView2ContextMenuTarget* t;
        a->get_ContextMenuTarget(&t);
        int b;
        char* s;
        t->get_HasLinkUri(&b);
        if (b != 0) { t->get_LinkUri(&s); Link = Com.Take(s); t->get_LinkText(&s); LinkText = Com.Take(s); }
        t->get_HasSelection(&b);
        if (b != 0) { t->get_SelectionText(&s); Selection = Com.Take(s); }
        t->get_IsEditable(&b);
        Editable = b != 0;
        COREWEBVIEW2_CONTEXT_MENU_TARGET_KIND k;
        t->get_Kind(&k);
        IsPicture = k == COREWEBVIEW2_CONTEXT_MENU_TARGET_KIND.COREWEBVIEW2_CONTEXT_MENU_TARGET_KIND_IMAGE;
        IsMedia = k is COREWEBVIEW2_CONTEXT_MENU_TARGET_KIND.COREWEBVIEW2_CONTEXT_MENU_TARGET_KIND_AUDIO or COREWEBVIEW2_CONTEXT_MENU_TARGET_KIND.COREWEBVIEW2_CONTEXT_MENU_TARGET_KIND_VIDEO;
        t->get_HasSourceUri(&b);
        if (b != 0) { t->get_SourceUri(&s); Picture = Com.Take(s); }
        Com.Release(t);
        ICoreWebView2ContextMenuItemCollection* items;
        a->get_MenuItems(&items);
        Read(items);
        Com.Release(items);
    }

    void Read(ICoreWebView2ContextMenuItemCollection* items)
    {
        uint n;
        items->get_Count(&n);
        for (uint i = 0; i < n; i++)
        {
            ICoreWebView2ContextMenuItem* m;
            items->GetValueAtIndex(i, &m);
            char* s;
            int id, on;
            COREWEBVIEW2_CONTEXT_MENU_ITEM_KIND kind;
            m->get_Name(&s);
            var name = Com.Take(s);
            m->get_Label(&s);
            var label = Com.Take(s);
            m->get_CommandId(&id);
            m->get_IsEnabled(&on);
            m->get_Kind(&kind);
#if TESTS
            if (i == 0) Last.Clear();
            Last.Add($"{name}|{label}|{id}|{on}|{(int)kind}");
#endif
            if (name.StartsWith("spellcheck", StringComparison.OrdinalIgnoreCase)) Misspelled = true;
            else if (name.StartsWith("extension", StringComparison.OrdinalIgnoreCase)) Extensions.Add((id, label));
            else Commands.TryAdd(name, (id, label.Replace("&", ""), on != 0));
            Com.Release(m);
        }
    }

    /// <summary>Has the engine carry out one of its commands.</summary>
    public void Do(int command)
    {
        if (_w.Open) ((ICoreWebView2ContextMenuRequestedEventArgs*)_args)->put_SelectedCommandId(command);
        _w.Dispose();
    }

    public void Nothing() => _w.Dispose();
}
