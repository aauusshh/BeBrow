using System.Runtime.InteropServices;
using Bebrow.Kit;
using WebView2;

namespace Bebrow;

/// <summary>One process of the engine: what it is for, and which tabs' pages and frames it holds.</summary>
readonly record struct EngineProcess(int Pid, bool Renders, List<uint> Pages, List<uint> FramesOf)
{
    /// <summary>The one that all others hang on.</summary>
    public bool Main { get; init; }
}

/// <summary>The WebView2 Runtime, as shared by all tabs. It keeps its files in one folder of Bebrow's own.</summary>
sealed unsafe partial class Engine(string folder)
{
    // Linked into the program, so there is no loader file to go missing.
    [LibraryImport("WebView2LoaderStatic", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int CreateCoreWebView2EnvironmentWithOptions(string? runtime, string folder, nint options, ICoreWebView2CreateCoreWebView2EnvironmentCompletedHandler* done);
    [LibraryImport("WebView2LoaderStatic", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetAvailableCoreWebView2BrowserVersionString(string? runtime, char** version);
    [LibraryImport("WebView2LoaderStatic")]
    private static partial int CompareBrowserVersions(char* a, char* b, int* result);

    ICoreWebView2Environment* _env;
    ICoreWebView2Environment8* _env8;
    ICoreWebView2Environment10* _env10;
    ICoreWebView2Environment13* _env13;
    ICoreWebView2Environment15* _env15;
    readonly List<Action> _waiting = [];
    List<int> _seen = [];
    /// <summary>Processes of the engine, as last counted, that still run.</summary>
    public int Left => _seen.Count(pid =>
    {
        var h = Win.OpenProcess(0x1000, 0, (uint)pid);
        if (h == 0) return false;
        long made, ended, a, b;
        var ok = Win.GetProcessTimes(h, &made, &ended, &a, &b) != 0;
        Win.CloseHandle(h);
        return ok && ended == 0;
    });
    bool _starting;

#if TESTS
    /// <summary>Sends every host name to the test site. Not in the program that people get.</summary>
    public static string ForTests = "";
#endif

    public string Folder => folder;
    public string Version { get; private set; } = "";
    public bool Ready => _env is not null;
    public bool Extensions { get; private set; }
    /// <summary>A newer runtime is installed. It is used after a restart of Bebrow.</summary>
    public Action? NewVersion;
    /// <summary>The runtime could not start. The number is Windows' reason.</summary>
    public Action<int>? Failed;

    /// <summary>The installed runtime's version, or an empty text when there is none.</summary>
    public static string Installed()
    {
        char* v = null;
        return GetAvailableCoreWebView2BrowserVersionString(null, &v) >= 0 ? Com.Take(v) : "";
    }

    /// <summary>
    /// The switches Bebrow gives the engine. Nothing here takes a protection away, and nothing may:
    /// see the test Switches_never_weaken_the_engine.
    /// </summary>
    public static string Arguments(Settings s)
    {
        var a = new List<string> { "--no-pings" };
#if TESTS
        a.Add(ForTests);
#endif
        if (s.On("block_third_party_cookies")) a.Add("--test-third-party-cookie-phaseout");
        // Bebrow holds sound back itself. Without this switch the engine would do so too, whatever the setting says.
        if (!s.On("sound_needs_click")) a.Add("--autoplay-policy=no-user-gesture-required");
        if (s.Text("hardware_acceleration") == "off") a.Add("--disable-gpu");
        return string.Join(' ', a);
    }

    /// <summary>Choices that WebView2 has no call for, such as spell checking on or off. The engine reads them from its own settings
    /// file, which lies in Bebrow's folder, so it is written there before the start, and only when it has changed.</summary>
    void Prefer(Settings s)
    {
        var file = Path.Combine(folder, "EBWebView", "Default", "Preferences");
        try
        {
            // Not there on the first start. The engine has to make it, or it sets up no languages for spelling.
            if (!File.Exists(file) || Json.TryParse(File.ReadAllText(file)) is not JsonMap all) return;
            JsonMap In(params string[] path)
            {
                var at = all;
                foreach (var p in path) { if (at.Map(p) is not { } next) at[p] = next = []; at = next; }
                return at;
            }
            var changed = false;
            void Set(object value, object usual, params string[] path)
            {
                var (at, name) = (In(path[..^1]), path[^1]);
                if ((at.GetValueOrDefault(name) ?? usual).Equals(value)) return;
                at[name] = value;
                changed = true;
            }
            Set(s.On("spellcheck"), true, "browser", "enable_spellchecking");
            Set(s.Number("minimum_text"), 0.0, "webkit", "webprefs", "minimum_font_size");
            Set(s.On("less_motion") ? "none" : "allowed", "allowed", "settings", "a11y", "animation_policy"); // moving pictures (GIF)
            if (changed) File.WriteAllText(file, Json.Write(all));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public void Start(Settings settings, bool extensions)
    {
        if (_starting) return;
        _starting = true;
        Extensions = extensions;
        Prefer(settings);
        var options = EngineOptions.Pointer(new EngineOptions(Arguments(settings), extensions));
        using var done = Com.On<ICoreWebView2CreateCoreWebView2EnvironmentCompletedHandler>((hr, env) => Started((int)hr, (void*)env));
        var r = CreateCoreWebView2EnvironmentWithOptions(null, folder, options, done);
        Marshal.Release(options);
        if (r < 0) Started(r, null);
    }

    void Started(int hr, void* env)
    {
        if (hr < 0 || env is null)
        {
            _starting = false;
            Failed?.Invoke(hr);
            return;
        }
        Trace.Mark("engine ready");
        Marshal.AddRef((nint)env);
        _env = (ICoreWebView2Environment*)env;
        _env8 = Com.As<ICoreWebView2Environment8>(env);
        _env10 = Com.As<ICoreWebView2Environment10>(env);
        _env13 = Com.As<ICoreWebView2Environment13>(env);
        _env15 = Com.As<ICoreWebView2Environment15>(env);
        char* v;
        _env->get_BrowserVersionString(&v);
        Version = Com.Take(v);
        long token;
        using (var h = Com.On<ICoreWebView2NewBrowserVersionAvailableEventHandler>((_, _) => NewVersion?.Invoke())) _env->add_NewBrowserVersionAvailable(h, &token);
        foreach (var a in _waiting.ToArray()) a();
        _waiting.Clear();
    }

    /// <summary>Runs something as soon as the engine is there.</summary>
    public void When(Action a)
    {
        if (Ready) a(); else _waiting.Add(a);
    }

    /// <summary>Lets go of the engine, so that a new one can start. For when its process ended.</summary>
    public void Reset()
    {
        Com.Release(_env);
        Com.Release(_env8);
        Com.Release(_env10);
        Com.Release(_env13);
        Com.Release(_env15);
        _env = null;
        _env8 = null;
        _env10 = null;
        _env13 = null;
        _env15 = null;
        _starting = false;
    }

    /// <summary>Makes a page in a window. The answer comes later, null if it did not work.</summary>
    public void MakePage(nint window, bool isPrivate, uint background, Action<Page?> done) => When(() =>
    {
        using var h = Com.On<ICoreWebView2CreateCoreWebView2ControllerCompletedHandler>((hr, c) =>
            done((int)hr < 0 || c == 0 ? null : new Page(this, (ICoreWebView2Controller*)c, isPrivate)));
        int r;
        if (_env10 is not null)
        {
            ICoreWebView2ControllerOptions* o;
            _env10->CreateCoreWebView2ControllerOptions(&o);
            // Only the private one is named: the engine keeps a named profile in a folder of another name than its own settings.
            if (isPrivate) fixed (char* name = "Private") o->put_ProfileName(name);
            o->put_IsInPrivateModeEnabled(isPrivate ? 1 : 0);
            var o3 = Com.As<ICoreWebView2ControllerOptions3>(o);
            if (o3 is not null) o3->put_DefaultBackgroundColor(new() { A = 255, R = (byte)(background >> 16), G = (byte)(background >> 8), B = (byte)background });
            Com.Release(o3);
            r = _env10->CreateCoreWebView2ControllerWithOptions(window, o, h);
            Com.Release(o);
        }
        else r = isPrivate ? -1 : _env->CreateCoreWebView2Controller(window, h);
        if (r < 0) done(null);
    });

    /// <summary>The answer a blocked request gets instead of its contents.</summary>
    public ICoreWebView2WebResourceResponse* Refusal()
    {
        ICoreWebView2WebResourceResponse* r;
        fixed (char* why = "Blocked by Bebrow", none = "") return _env->CreateWebResourceResponse(null, 403, why, none, &r) < 0 ? null : r;
    }

    public ICoreWebView2WebResourceResponse* Answer(ReadOnlySpan<byte> body, int status, string headers)
    {
        nint stream;
        fixed (byte* p = body) stream = Win.SHCreateMemStream(p, (uint)body.Length);
        ICoreWebView2WebResourceResponse* r;
        fixed (char* why = "OK", h = headers) _env->CreateWebResourceResponse((void*)stream, status, why, h, &r);
        if (stream != 0) Marshal.Release(stream);
        return r;
    }

    public ICoreWebView2FindOptions* FindOptions()
    {
        ICoreWebView2FindOptions* o = null;
        if (_env15 is not null) _env15->CreateFindOptions(&o);
        return o;
    }

    /// <summary>Which processes there are and whose pages they hold.</summary>
    public void Processes(Action<List<EngineProcess>> tell)
    {
        void done(List<EngineProcess> all) { _seen = [.. all.Select(p => p.Pid)]; tell(all); }
        if (_env13 is null) { done(PlainProcesses()); return; }
        using var h = Com.On<ICoreWebView2GetProcessExtendedInfosCompletedHandler>((hr, c) => done((int)hr < 0 || c == 0 ? PlainProcesses() : Read((ICoreWebView2ProcessExtendedInfoCollection*)c)));
        if (_env13->GetProcessExtendedInfos(h) < 0) done(PlainProcesses());
    }

    static List<EngineProcess> Read(ICoreWebView2ProcessExtendedInfoCollection* all)
    {
        var got = new List<EngineProcess>();
        uint n;
        all->get_Count(&n);
        for (uint i = 0; i < n; i++)
        {
            ICoreWebView2ProcessExtendedInfo* x;
            if (all->GetValueAtIndex(i, &x) < 0) continue;
            ICoreWebView2ProcessInfo* info;
            x->get_ProcessInfo(&info);
            int pid;
            COREWEBVIEW2_PROCESS_KIND kind;
            info->get_ProcessId(&pid);
            info->get_Kind(&kind);
            var p = new EngineProcess(pid, kind == COREWEBVIEW2_PROCESS_KIND.COREWEBVIEW2_PROCESS_KIND_RENDERER, [], []) { Main = kind == COREWEBVIEW2_PROCESS_KIND.COREWEBVIEW2_PROCESS_KIND_BROWSER };
            ICoreWebView2FrameInfoCollection* frames;
            if (p.Renders && x->get_AssociatedFrameInfos(&frames) >= 0 && frames is not null)
            {
                ICoreWebView2FrameInfoCollectionIterator* it;
                frames->GetIterator(&it);
                int more;
                it->get_HasCurrent(&more);
                while (more != 0)
                {
                    ICoreWebView2FrameInfo* f;
                    it->GetCurrent(&f);
                    var (id, top) = (IdOf(f), TopOf(f));
                    if (top == id) p.Pages.Add(id); else if (!p.FramesOf.Contains(top)) p.FramesOf.Add(top);
                    Com.Release(f);
                    it->MoveNext(&more);
                }
                Com.Release(it);
                Com.Release(frames);
            }
            got.Add(p);
            Com.Release(info);
            Com.Release(x);
        }
        return got;
    }

    static uint IdOf(ICoreWebView2FrameInfo* f)
    {
        var f2 = Com.As<ICoreWebView2FrameInfo2>(f);
        uint id = 0;
        if (f2 is not null) f2->get_FrameId(&id);
        Com.Release(f2);
        return id;
    }

    static uint TopOf(ICoreWebView2FrameInfo* f)
    {
        var id = IdOf(f);
        var f2 = Com.As<ICoreWebView2FrameInfo2>(f);
        if (f2 is null) return id;
        ICoreWebView2FrameInfo* parent;
        if (f2->get_ParentFrameInfo(&parent) >= 0 && parent is not null)
        {
            id = TopOf(parent);
            Com.Release(parent);
        }
        Com.Release(f2);
        return id;
    }

    List<EngineProcess> PlainProcesses()
    {
        var got = new List<EngineProcess>();
        ICoreWebView2ProcessInfoCollection* all;
        if (_env8 is null || _env8->GetProcessInfos(&all) < 0) return got;
        uint n;
        all->get_Count(&n);
        for (uint i = 0; i < n; i++)
        {
            ICoreWebView2ProcessInfo* info;
            all->GetValueAtIndex(i, &info);
            int pid;
            COREWEBVIEW2_PROCESS_KIND kind;
            info->get_ProcessId(&pid);
            info->get_Kind(&kind);
            got.Add(new(pid, kind == COREWEBVIEW2_PROCESS_KIND.COREWEBVIEW2_PROCESS_KIND_RENDERER, [], []));
            Com.Release(info);
        }
        Com.Release(all);
        return got;
    }
}
