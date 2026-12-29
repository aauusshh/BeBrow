using Bebrow.Kit;
using WebView2;

namespace Bebrow;

/// <summary>Why the page area shows a notice instead of a page.</summary>
sealed record Problem(string Kind, string Title, string Text, string Detail = "", string Url = "");

readonly record struct Stop(string Url, string Title);

/// <summary>A question of a page that waits for the person.</summary>
sealed class Question(string origin, COREWEBVIEW2_PERMISSION_KIND kind, Action<bool?> answer)
{
    public string Origin => origin;
    public COREWEBVIEW2_PERMISSION_KIND Kind => kind;
    public Action<bool?> Answer => answer;
}

/// <summary>One tab: its page, what it is doing, and what it must not lose.</summary>
sealed class Tab
{
    static int _ids;
    static readonly string Key = "b" + Guid.NewGuid().ToString("N"); // pages cannot guess this
    readonly Browser _b;

    public int Id { get; } = ++_ids;
    public bool Private { get; }
    public MainWindow Window { get; set; }
    public Page? Page { get; private set; }
    /// <summary>A page is on its way: the engine is still starting or making it.</summary>
    public bool Making { get; private set; }

    public string Url = "", Title = "";
    /// <summary>The page's own small picture, or the one kept from last time.</summary>
    public Picture? Icon { get => _icon ?? (Private || Blank || Internal ? null : _b.Icons.Of(Url)); set => _icon = value; }
    Picture? _icon;
    public bool Pinned, Visible, Reader;
    /// <summary>Its page is in the sidebar and not among the tabs.</summary>
    public bool InSide;
    /// <summary>The group it belongs to in its window, if any.</summary>
    public TabGroup? Group;
    /// <summary>The tab that is shown beside this one, and how much of the width the left one of the two has.</summary>
    public Tab? Partner;
    public double Share = 0.5;
    /// <summary>Its window is minimised, so nobody sees it.</summary>
    bool Away => Window.Minimised;
    /// <summary>The engine was told to spare memory for this page. Its scripts and its sound go on.</summary>
    public bool Lean { get; private set; }
    double _hiddenSince = Clock.Now;
    public bool Loading { get => _loading; set { if (value && !_loading) _movedAt = Clock.Now; _loading = value; } }
    bool _loading;
    double _movedAt;
    /// <summary>On its way: worth a sign in the tab. A paused page stands still, whatever is missing.</summary>
    public bool Moving => Loading && Problem is null && Level == Level.Live;
    public Level Level = Level.Asleep;
    public double LastActive = Clock.Now;
    public Cost Cost;
    public long Freed; // last measured memory before this tab was put to sleep
    public string SleepReason = "";
    public double? BusySince;
    public int Blocked;
    public Dictionary<string, int> BlockedHosts = [];
    public int Downloads;
    public bool Form, FilesGiven, Call, Small, Posted, Listening, Tools;
    /// <summary>The page is being read aloud; it has a text cursor.</summary>
    public bool Aloud { get; private set; }
    public bool Caret { get; private set; }
    /// <summary>A password field was used on this page.</summary>
    public bool PasswordSeen;
    public bool TypedWithoutScheme;
    public Problem? Problem;
    public List<Question> Questions = [];
    public int Messages;
    public bool Silenced, Stayed;
    /// <summary>The tab whose page opened this one as a small window.</summary>
    public Tab? Opener;
    public int ChildrenOpen;
    public PageRules Rules;

    // Pages before and after the ones the engine knows. They come from a sleep or an earlier session.
    readonly List<Stop> _past = [], _future = [];
    List<Stop> _native = [];
    int _at;
    Stop? _goingTo;
    (double X, double Y)? _scroll;
    bool _gone, _becameFile, _ownGo;
    string _visited = "", _navigating = "", _again = "", _seen = "";
    bool _stopped;
    double _zoomSet;

    public Tab(Browser b, MainWindow window, bool isPrivate) => (_b, Window, Private) = (b, window, isPrivate);

    // -- facts -----------------------------------------------------------------------------------------------

    public bool Blank => Url.Length == 0 && Problem is null;
    public string Host => Address.Host(Url);
    public bool Web => Url.StartsWith("http://", StringComparison.Ordinal) || Url.StartsWith("https://", StringComparison.Ordinal);
    public bool Internal => Url.StartsWith("bebrow:", StringComparison.Ordinal);
    public bool Awake => Level != Level.Asleep;
    public bool Audible => Page is { Gone: false } p && p.Audible;
    public bool Muted => Page is { Gone: false } p && p.Muted;
    public bool Gone => _gone;

    public string Label
    {
        get
        {
            if (Problem is { Kind: not "crash" } p) return Address.Host(p.Url) is { Length: > 0 } h ? h : p.Title;
            return Title.Length > 0 ? Title : Url.Length > 0 ? Address.Display(Url) : "New tab";
        }
    }

    public Why Keep
    {
        get
        {
            if (Page is null) return Why.None;
            var w = Why.None;
            if (Visible) w |= Why.Visible;
            if (Pinned) w |= Why.Pinned;
            if (Audible || Aloud) w |= Why.Audio;
            if (Downloads > 0) w |= Why.Download;
            if (Form) w |= Why.Form;
            if (FilesGiven) w |= Why.Files;
            if (_b.Granted(Origin, COREWEBVIEW2_PERMISSION_KIND.COREWEBVIEW2_PERMISSION_KIND_NOTIFICATIONS, Private) == true) w |= Why.Notify;
            if (Call || Listening) w |= Why.Call;
            if (Posted) w |= Why.Posted;
            if (ChildrenOpen > 0) w |= Why.Opener;
            // Many pages never finish: an advertisement or a counter hangs. Once a page is there, it gets this long for the rest.
            if (Loading && (_navigating.Length > 0 || Clock.Now - _movedAt < 20)) w |= Why.Loading;
            if (_b.Settings.Site(Host, "never_sleep") is true) w |= Why.Site;
            if (Tools) w |= Why.DevTools;
            if (Small) w |= Why.Small;
            if (Guest is not null) w |= Why.Guest;
            return w;
        }
    }

    public string Origin => Address.Split(Url).Origin;

    /// <summary>The connected app that uses this tab. It works while the person is in another program, so nothing is saved on it.</summary>
    public Guest? Guest { get => _guest; set { _guest = value; if (value is not null) Spare(false); } }
    Guest? _guest;
    /// <summary>The app has just clicked or typed. What the page does now is not the person's wish, so it gets no file, no
    /// permission and no other program out of it.</summary>
    public bool GuestActs;
    /// <summary>With that: files are let through, because the person chose that the app need not ask.</summary>
    public bool GuestSaves;
    /// <summary>And whether a question of the page with these words gets a yes, as its button would.</summary>
    public Func<string, bool>? GuestAgrees;
    public List<string> GuestRefused = [];
    public bool GuestStays;
    public readonly List<string> GuestHeard = [];

    bool RefuseGuest(string what)
    {
        if (!GuestActs) return false;
        if (!GuestRefused.Contains(what)) GuestRefused.Add(what);
        return true;
    }

    // -- the page -----------------------------------------------------------------------------------------------

    /// <summary>Has a page made, then runs <paramref name="then"/> on it, unless the tab was closed meanwhile.</summary>
    void Make(Action<Page> then)
    {
        if (Page is not null) { then(Page); return; }
        _then = then;
        if (Making) return;
        Making = true;
        _b.Engine.MakePage(Window.Hwnd, Private, Window.Look.Page, p =>
        {
            Making = false;
            if (p is null)
            {
                if (!_gone) Show(new("engine", "This page could not be opened", "The WebView2 Runtime did not make a page. Try again, or restart BeBrow.", "", Url));
                return;
            }
            if (_gone) { p.Dispose(); return; }
            Adopt(p);
            var go = _then;
            _then = null;
            go?.Invoke(p);
        });
    }

    Action<Page>? _then;

    void Adopt(Page p)
    {
        Page = p;
        Trace.Mark("page made");
        Level = Level.Live;
        var s = _b.Settings;
        p.Prepare(Window.Look.Page, s.On("smartscreen"), s.On("save_passwords"), s.On("save_addresses"));
        p.Scheme(_b.Scheme);
        p.Still = s.On("less_motion");
        if (s.On("captions")) p.Always(Scripts.Now("captions"));
        p.Always(Scripts.Page.Replace("KEY", Key).Replace("GPC", s.On("blocking") ? "true" : "false"));
        if (s.On("sound_needs_click")) p.Always(Scripts.Quiet);
        p.Visible = Visible && !Away;
        Lean = false;
        p.Starting = OnStarting;
        p.FrameStarting = url => !(Web && s.BlockingOn(PageHost) && Refused(url, Kind.Subdocument));
        p.Loading = OnContent;
        p.Completed = OnCompleted;
        p.TitleChanged = OnTitle;
        p.IconChanged = () => p.Icon(png => { if (Page == p && Picture.FromBytes(png) is { } i) { Icon = i; _b.Icons.Keep(this, png); Changed(); } });
        p.SourceChanged = OnSource;
        p.HistoryChanged = ReadHistory;
        p.AudioChanged = Changed;
        p.Requested = OnRequest;
        p.Says = OnSays;
        p.Asks = OnAsks;
        p.Crashed = (why, whole) =>
        {
            if (whole) Show(new("crash", "This tab stopped working", "The page's process ended. Your other tabs are not affected.", why, Url));
            else Window.Unresponsive(this);
        };
        p.Lost = _b.EngineLost;
        p.SignIn = (url, challenge, answer) => Window.SignIn(this, url, challenge, answer);
        p.OtherProgram = (url, _, answer) => { if (RefuseGuest("opening another program")) answer(false); else Window.OtherProgram(this, url, answer); };
        p.Hovered = text => Window.LinkHovered(this, text);
        p.Message = json => _b.PageMessage(this, json, Key);
        p.WindowAsked = (w, answer) => Window.OpenRequested(this, w, answer);
        p.Download = (t, answer) =>
        {
            _becameFile = Loading; // the engine may have reported the end of the visit already
            if (GuestActs && GuestSaves && Guest is { } app)
            {
                // Nobody might be there to answer a window that asks where to put it.
                if (app.Got.Count >= 20) { GuestRefused.Add("more than twenty files at once"); answer(null); t.Release(); } // a page that never stops would fill the disk
                else if (Bebrow.Downloads.RunsCode(t.SuggestedPath)) app.Hold(this, t, answer);
                else _b.Downloads.Handle(this, t, answer, ask: false);
            }
            else if (RefuseGuest("a download")) { answer(null); t.Release(); }
            else _b.Downloads.Handle(this, t, answer);
            if (_becameFile) return;
            if (p.Source is "" or "about:blank") Window.OnlyDownloaded(this); else StayHere(p);
        };
        p.LeadsNowhere = url => _b.Extensions.FromStore(this, url);
        p.MenuAsked = m => Window.PageMenu(this, m);
        p.CloseAsked = () => Window.CloseTab(this);
        p.FullScreenChanged = () => Window.PageFullScreen(this, p.FullScreen);
        p.KeyFirst = vk => InSide ? Window.SideKey(this, vk) : Window.Shortcut(vk) || Window.PageKey(vk);
        p.FocusLeaves = back => { if (InSide) Window.Sidebar.LeavePage(back); else Window.FocusFromPage(back); };
        p.GotFocus = () => Window.PageGotFocus(this);
        p.ZoomChanged = OnZoom;
        p.Found = (i, n) => Window.Found(this, i, n);
        Window.PageMade(this);
    }

    /// <summary>For a window that a page opened itself: the page is made first and filled by the engine.</summary>
    public void MakeFor(string url, Action<Page?> ready)
    {
        Url = url;
        Loading = true;
        Make(p => ready(p));
    }

    /// <summary>Brings the tab to life: first visit after a restore, or after a sleep.</summary>
    public void EnsurePage()
    {
        if (Page is not null || Making || Url.Length == 0) return;
        Loading = true;
        Make(Go);
        Changed();
    }

    void Go(Page p)
    {
        Trace.Mark("page set up");
        _ownGo = true;
        p.Messages = _b.Settings.LiteOn(Host);
        SetScripts(p, Url);
        var went = p.Go(Url);
        Trace.Mark("page told to go");
        if (!went) Show(new("load", "This is not an address BeBrow can open", Address.Display(Url), "", Url));
    }

    public void Load(string url, bool typedWithoutScheme = false)
    {
        TypedWithoutScheme = typedWithoutScheme;
        ClearProblem();
        Reader = false;
        if (Page is null && Url.Length > 0 && Url != url) _past.Add(new(Url, Title)); // the tab was asleep
        _future.Clear();
        _goingTo = null;
        Url = url;
        Title = "";
        Icon = null;
        Loading = true;
        if (Page is not null && Level != Level.Live) Wake();
        Make(Go);
        Window.AddressChanged(this);
        Changed();
    }

    /// <summary>Takes the address without loading it. The page loads when someone looks at the tab.</summary>
    public void WaitWith(string url)
    {
        Url = url;
        SleepReason = "waiting, because the live tab limit is reached. It loads when you open it";
        Changed();
    }

    public void Reload(bool skipCache = false)
    {
        Reader = false;
        var problem = Problem;
        ClearProblem();
        if (Page is null) EnsurePage();
        else if (problem is { Url.Length: > 0 } || problem?.Kind == "crash")
        {
            Url = problem.Url.Length > 0 ? problem.Url : Url;
            Loading = true;
            Go(Page);
            Changed();
        }
        else if (skipCache) Page.Command("Page.reload", "{\"ignoreCache\":true}");
        else Page.Reload();
    }

    public void StopLoading()
    {
        _stopped = true;
        Page?.Stop();
        Loading = false;
        Changed();
    }

    public void Show(Problem p)
    {
        Problem = p;
        Loading = false;
        Window.ViewChanged(this);
        Changed();
    }

    public void ClearProblem()
    {
        if (Problem is null) return;
        Problem = null;
        Window.ViewChanged(this);
    }

    void Changed() => Window.TabChanged(this);

    // -- back and forward ------------------------------------------------------------------------------------------

    public bool CanBack => (Page is { Gone: false } p && p.CanBack) || _past.Count > 0;
    public bool CanForward => (Page is { Gone: false } p && p.CanForward) || _future.Count > 0;

    void ReadHistory()
    {
        if (Page is not { } p) return;
        Window.HistoryChanged(this);
        p.Command("Page.getNavigationHistory", "{}", json =>
        {
            if (Page != p || _goingTo is not null || Json.TryParse(json) is not JsonMap m) return;
            _native = [.. m.List("entries").OfType<JsonMap>().Select(e => new Stop(e.Text("url"), e.Text("title")))];
            _at = (int)m.Number("currentIndex");
            Window.HistoryChanged(this);
            _b.SaveSoon();
        });
    }

    public void Back()
    {
        if (Page is { } p && p.CanBack) { ClearProblem(); p.Back(); return; }
        if (_past.Count == 0) return;
        var to = _past[^1];
        _past.RemoveAt(_past.Count - 1);
        _future.InsertRange(0, _native.Skip(_at + 1));
        _future.Insert(0, new(Url, Title));
        Jump(to);
    }

    public void Forward()
    {
        if (Page is { } p && p.CanForward) { ClearProblem(); p.Forward(); return; }
        if (_future.Count == 0) return;
        var to = _future[0];
        _future.RemoveAt(0);
        _past.AddRange(_native.Take(_at));
        _past.Add(new(Url, Title));
        Jump(to);
    }

    /// <summary>To a page the engine does not know. Its own list starts anew there, and BeBrow's lists go around it.</summary>
    void Jump(Stop to)
    {
        ClearProblem();
        _goingTo = to;
        (Url, Title, Loading) = (to.Url, to.Title, true);
        (_native, _at) = ([to], 0);
        Make(Go);
        Window.AddressChanged(this);
        Changed();
    }

    /// <summary>All stops of this tab and which one is showing, for the list under the back button and for saving.</summary>
    public (List<Stop> Stops, int At) Trail()
    {
        var now = new Stop(Url, Title);
        if (_native.Count == 0) return ([.. _past, now, .. _future], _past.Count);
        List<Stop> all = [.. _past, .. _native, .. _future];
        var at = Math.Clamp(_past.Count + _at, 0, all.Count - 1);
        all[at] = now;
        return (all, at);
    }

    public void JumpTo(int index)
    {
        var (all, at) = Trail();
        if (index < 0 || index >= all.Count || index == at) return;
        _past.Clear();
        _future.Clear();
        _past.AddRange(all.Take(index));
        _future.AddRange(all.Skip(index + 1));
        Jump(all[index]);
    }

    // -- choices that apply to the site ---------------------------------------------------------------------------------

    string PageHost => _navigating.Length > 0 ? Address.Host(_navigating) : Host;

    /// <returns>True when the page has to be asked for again, because scripts were just switched.</returns>
    bool SetScripts(Page p, string url)
    {
        var want = !url.StartsWith("http", StringComparison.Ordinal) || _b.Settings.JavaScriptOn(Address.Host(url));
        if (p.Scripts == want) return false;
        p.Scripts = want;
        return true;
    }

    void SetZoom(string url)
    {
        if (Page is null) return;
        var z = _b.Settings.Site(Address.Host(url), "zoom") as double? ?? UsualZoom;
        if (Math.Abs(Page.Zoom - z) <= 0.001) return;
        _zoomSet = z;
        Page.Zoom = z;
    }

    /// <summary>The size of pages where nothing else was chosen for the site.</summary>
    public double UsualZoom => _b.Settings.Number("page_zoom") / 100;

    /// <summary>A setting for reading changed, so the page takes it on without loading again.</summary>
    public void ReadAnew(string name)
    {
        if (Page is not { Gone: false } p) return;
        if (name == "page_zoom") { if (Url.Length > 0) SetZoom(Url); return; }
        p.Still = _b.Settings.On("less_motion");
        Darken(p, Url);
        if (Level == Level.Live && Web) p.Run(Asked("style", "reading", Reading.Css(_b.Settings)));
    }

    void Darken(Page p, string url) => p.Darkened = _b.Settings.On("dark_pages") && url.StartsWith("http", StringComparison.Ordinal) && _b.Settings.Site(Address.Host(url), "dark") is not false;

    public void Zoom(double z)
    {
        if (Page is null) return;
        z = Math.Clamp(Math.Round(z, 2), 0.25, 5);
        KeepZoom(z);
        Page.Zoom = z;
    }

    /// <summary>The engine's own zooming, by wheel or fingers. While a page loads it sets its own figure, which is not kept.</summary>
    void OnZoom()
    {
        if (Page is null || Loading) return;
        var z = Math.Round(Page.Zoom, 2);
        if (Math.Abs(z - _zoomSet) >= 0.005) KeepZoom(z);
    }

    void KeepZoom(double z)
    {
        _zoomSet = z;
        if (Web && !Private) _b.Settings.SetSite(Host, "zoom", Math.Abs(z - UsualZoom) < 0.005 ? null : z);
        Window.Zoomed(this, z);
    }

    /// <summary>Asks the page's script something. The answer is JSON text.</summary>
    static string Asked(string question, params string[] args) =>
        $"(()=>{{const d={{q:\"{question}\",a:[{string.Join(',', args.Select(Json.Quote))}]}};dispatchEvent(new CustomEvent(\"{Key}\",{{detail:d}}));return d.r??null}})()";

    void OnContent()
    {
        _navigating = "";
        _movedAt = Clock.Now;
        (Blocked, BlockedHosts) = (0, []);
        // What the page before had asked is of no interest any more, and would look like a question of this one.
        DenyQuestions();
        Window.PageLeft(this);
        if (Page is not { } p) return;
        SetZoom(p.Source);
        SayNo(p);
        if (Web && Reading.Css(_b.Settings) is { Length: > 0 } reading) p.Run(Asked("style", "reading", reading));
        if (!Web || !_b.Settings.BlockingOn(Host)) return;
        Rules = _b.Blocker.ForPage(Url);
        var css = _b.Blocker.PageCss(Host, Rules);
        if (css.Length > 0) p.Run(Asked("style", "ads", css));
    }

    // How often a notice was answered on this address without a pause. A site that asks again after every no is left alone.
    (string Url, int Times, double At) _noes;
    int _page; // counts the pages of this tab, so that a look meant for the one before does nothing

    /// <summary>Answers the page's cookie notice with no, for those who want that.</summary>
    void SayNo(Page p)
    {
        var page = ++_page;
        if (!Web || _b.Settings.Text("cookie_notices") != "no" || !p.Scripts || !_b.Settings.BlockingOn(Host)) return;
        var (url, host, many, went) = (Url, PageHost, -1, false);
        if (_noes.Url == url && _noes.Times >= 2 && Clock.Now - _noes.At < 60) return;
        var frames = new HashSet<string>();
        bool Here() => Page == p && !p.Gone && page == _page && Level == Level.Live;
        void Went()
        {
            if (went) return;
            went = true;
            _noes = (url, _noes.Url == url && Clock.Now - _noes.At < 60 ? _noes.Times + 1 : 1, Clock.Now);
        }
        foreach (var ms in Answers.Looks) Later.After(ms, () =>
        {
            if (!Here()) return;
            p.InFrames(address => frames.Contains(address) || _b.Answers.InFrame(address) is not { Length: > 0 } script ? "" : frames.Add(address) ? script : "", Went);
            if (went) return;
            p.Run(_b.Answers.Probe(many), answer =>
            {
                if (!Here() || went || Answers.Read(answer) is not { } look) return;
                many = look.Many;
                if (_b.Answers.InPage(host, look) is { Length: > 0 } script) p.Run(script, yes => { if (yes == "true") Went(); });
            });
        });
    }

    /// <summary>A second look once the page has its elements: general rules for the names it uses.</summary>
    void HideLeftovers()
    {
        if (Page is not { } p || Level != Level.Live || !Web || !_b.Settings.BlockingOn(Host) || Rules.NoGeneralHiding || Rules.AllowAll || Rules.NoHiding) return;
        var url = Url;
        p.Run(Asked("names"), answer =>
        {
            if (Page != p || Url != url || Json.TryParse(answer) is not JsonMap m) return;
            var css = _b.Blocker.CssForNames(Host, m.List("classes").OfType<string>(), m.List("ids").OfType<string>(), Rules);
            if (css.Length > 0) p.Run(Asked("style", "ads2", css));
        });
    }

    // -- every request ------------------------------------------------------------------------------------------------------

    bool Refused(string url, Kind kind)
    {
        var host = Address.Host(url);
        if (!_b.Blocker.Blocks(url, host, PageHost, kind, Rules)) return false;
        if (_navigating.Length > 0) return true; // the page being left says goodbye; that does not count for the next one
        Blocked++;
        _b.BlockedTotal++;
        BlockedHosts[host] = BlockedHosts.GetValueOrDefault(host) + 1;
        Window.BlockedChanged(this);
        return true;
    }

    static Kind KindOf(COREWEBVIEW2_WEB_RESOURCE_CONTEXT c) => (int)c switch
    {
        2 => Kind.Stylesheet, 3 => Kind.Image, 4 => Kind.Media, 5 => Kind.Font, 6 => Kind.Script, 7 or 8 => Kind.Xhr, 11 => Kind.WebSocket, 14 => Kind.Ping, _ => Kind.Other,
    };

    Request OnRequest(string url, COREWEBVIEW2_WEB_RESOURCE_CONTEXT context, bool fromWorker, string body)
    {
        if (url.StartsWith("bebrow:", StringComparison.Ordinal)) return _b.Pages.Serve(this, url, body);
        if (!url.StartsWith("http", StringComparison.Ordinal) && !url.StartsWith("ws", StringComparison.Ordinal)) return default;
        var s = _b.Settings;
        var host = PageHost;
        var lite = s.LiteOn(host);
        var pass = new Request { Privacy = s.On("blocking"), Lite = lite };
        if (context == COREWEBVIEW2_WEB_RESOURCE_CONTEXT.COREWEBVIEW2_WEB_RESOURCE_CONTEXT_DOCUMENT)
        {
            // The page itself, or a frame that FrameStarting did not see.
            var page = url == _navigating.Split('#')[0] || url == Url.Split('#')[0];
            return !page && s.BlockingOn(host) && Refused(url, Kind.Subdocument) ? new() { Refuse = true } : pass;
        }
        var kind = KindOf(context);
        if (s.BlockingOn(host) && Refused(url, kind)) return new() { Refuse = true };
        if (!lite) return pass;
        if (kind == Kind.Font) return new() { Refuse = true };
        if (kind == Kind.Image)
        {
            if (_b.Lite.Known(url) is { } known) { if (!known) { Hold(url); return new() { Refuse = true }; } }
            else return pass with { Wait = let => _b.Lite.Ask(url, ok => { if (!ok) Hold(url); let(ok); }) };
        }
        return pass;
    }

    void Hold(string url)
    {
        var size = _b.Lite.SizeOf(url);
        var ask = Asked("hold", url, size > 0 ? Address.Bytes(size) : "size unknown");
        // The element may not exist yet when the request is seen, so look again shortly after.
        foreach (var ms in (int[])[1, 400, 1800]) Later.After(ms, () => { if (Page is { Gone: false } p && Level == Level.Live) p.Run(ask); });
    }

    public void ShowPicture(string url)
    {
        _b.Lite.Allow(url);
        Page?.Run(Asked("show", url));
    }

    // -- sleeping -------------------------------------------------------------------------------------------------------------

    // For pages with scripts turned off, where BeBrow's own does not run either.
    const string Plain = "(()=>({form:[...document.querySelectorAll('textarea,input:not([type=hidden]):not([type=search]):not([type=password])')].some(e=>e.type==='checkbox'||e.type==='radio'?e.checked!==e.defaultChecked:e.value!==e.defaultValue&&e.value.trim()!==''),x:scrollX,y:scrollY}))()";

    /// <summary>Asks the page and its frames about unsaved text and calls, then says whether it may sleep.</summary>
    public void CheckUnsaved(Action<bool> then)
    {
        if (Page is not { } p || Level != Level.Live) { then(true); return; }
        var done = false;
        void Finish(bool certain)
        {
            if (done) return;
            done = true;
            then(certain && !Form && !FilesGiven && !Call && !Small);
        }
        bool form = false, files = false, call = false, small = false;
        void Add(string a)
        {
            if (Json.TryParse(a) is not JsonMap m) return;
            form |= m.Flag("form");
            files |= m.Flag("files");
            call |= m.Flag("call");
            small |= m.Flag("small");
            PasswordSeen |= m.Flag("password");
        }
        void All()
        {
            if (done || Page != p) return;
            (Form, FilesGiven, Call, Small) = (form, files, call, small);
            Finish(true);
        }
        p.Run(p.Scripts ? Asked("state") : Plain, a =>
        {
            if (done || Page != p) return;
            Add(a);
            var main = Json.TryParse(a) as JsonMap;
            if (main is not null) _scroll = (main.Number("x"), main.Number("y"));
            // Frames of the same site answered through the page. Only those of others have to be asked by themselves.
            if (p.Scripts && main?.Number("others") == 0) All();
            else p.RunInFrames(p.Scripts ? Asked("state") : Plain, all => { all.ForEach(Add); All(); });
        });
        // A page that does not answer may be busy with something. Leave it alone.
        Later.After(2000, () => Finish(false));
    }

    public void Freeze(string reason, Action<bool> then)
    {
        if (Page is not { } p || Level != Level.Live || Visible) { then(false); return; }
        p.Suspend(ok =>
        {
            if (!ok || Page != p || Visible) { if (ok && Page == p) p.Resume(); then(false); return; }
            Lean = false; // pausing does the same by itself, and resuming takes it back
            (Level, SleepReason, BusySince) = (Level.Frozen, reason, null);
            Changed();
            then(true);
        });
    }

    /// <summary>Ends the page and its process. What is needed to bring it back stays.</summary>
    public bool Discard(string reason)
    {
        if (Page is not { } p || Level == Level.Asleep || Visible) return false;
        // A shared process stays for the other tabs, so nothing can be claimed for it.
        Freed = Cost.SharedBy == 1 ? Cost.Memory : 0;
        var (all, at) = Trail();
        _past.Clear();
        _future.Clear();
        _past.AddRange(all.Take(at));
        _future.AddRange(all.Skip(at + 1));
        (_native, _at, _goingTo) = ([], 0, null);
        Page = null;
        p.Dispose();
        DenyQuestions();
        (Level, SleepReason, Loading, Cost, BusySince) = (Level.Asleep, reason, false, default, null);
        Changed();
        return true;
    }

    public void Wake()
    {
        LastActive = Clock.Now;
        Form = FilesGiven = Call = Small = false;
        if (Page is null) EnsurePage();
        else if (Level != Level.Live)
        {
            Page.Resume();
            Level = Level.Live;
        }
        if (Page is not null || Making) (Freed, SleepReason) = (0, "");
        Changed();
    }

    public void SetVisible(bool on)
    {
        LastActive = Clock.Now;
        Visible = on;
        if (on)
        {
            BusySince = null;
            Wake();
        }
        ShowPage();
    }

    /// <summary>Tells the engine whether the page can be seen. One that nobody sees need not be drawn, and that includes the
    /// page in front of a minimised window.</summary>
    public void ShowPage()
    {
        var seen = Visible && !Away && !Blank && Problem is null && !Window.Covered(this);
        if (!seen) { if (_hiddenSince == 0) _hiddenSince = Clock.Now; }
        else
        {
            _hiddenSince = 0;
            Spare(false);
        }
        if (Page is { Gone: false } p) p.Visible = seen;
    }

    /// <summary>A page behind the others that has to stay awake, for its music or because it is pinned, gives back what it can
    /// do without. Only after a moment, because going back and forth between two tabs should cost nothing.</summary>
    public void SpareWhenHidden()
    {
        if (Page is not null && Level == Level.Live && !Lean && !Loading && !Tools && _hiddenSince > 0 && Clock.Now - _hiddenSince >= 10) Spare(true);
    }

    /// <summary>The same for the page in front, once the person has been busy in another program for a minute, as with music
    /// that plays while they work. Not for a video that may be watched beside the work. It ends when they come back.</summary>
    public void SpareWhenAway()
    {
        if (Page is not { } p || !Visible || Level != Level.Live || Lean || Loading || Tools || Call || Window.AwaySeconds < 60) return;
        p.Run(WatchingVideo, a =>
        {
            if (a == "false" && Page == p && Visible && Window.AwaySeconds >= 60) Spare(true);
        });
    }

    /// <summary>What a heavy page needed only while it loaded goes back to the computer: half a minute later the page in front
    /// is asked once to stay small, for a moment only, and again every quarter of an hour. What it still uses stays.</summary>
    public void Settle()
    {
        if (Page is not { } p || !Visible || Level != Level.Live || Lean || Loading || Tools || Call || Cost.Memory < 120L << 20) return;
        if (_loadedAt == 0 || Clock.Now - _loadedAt < 30 || Clock.Now - _settledAt < 900) return;
        _settledAt = Clock.Now;
        p.Run(WatchingVideo, a =>
        {
            if (a != "false" || Page != p || !Visible || Lean) return;
            p.LowMemory = true;
            Later.After(1500, () => { if (Page == p && !p.Gone && !Lean) p.LowMemory = false; });
        });
    }

    double _loadedAt, _settledAt = double.MinValue;
    const string WatchingVideo = "[...document.querySelectorAll('video')].some(v=>!v.paused&&v.offsetWidth>200)";

    public void BackAgain()
    {
        if (Visible) Spare(false);
    }

    void Spare(bool on)
    {
        if (Lean == on || (on && Guest is not null) || Page is not { Gone: false } p) return;
        Lean = on;
        p.LowMemory = on;
    }

    // -- what the page tells -------------------------------------------------------------------------------------------------------

    void OnTitle()
    {
        if (Page is null || Problem is { Kind: not "crash" }) return;
        var title = Page.Title;
        if (title.Length > 0 && title != Page.Source && !title.StartsWith("bebrow:", StringComparison.Ordinal))
        {
            Title = title;
            if (!Private && Web) _b.Library.SetTitle(Url, title);
        }
        Changed();
    }

    void OnSource()
    {
        if (Page is null) return;
        var url = Page.Source;
        if (url is "" or "about:blank" && Url.Length > 0) return;
        if (Problem is not null) return;
        if (Url.StartsWith("view-source:", StringComparison.Ordinal) && Url["view-source:".Length..] == url) return; // the engine names only the page
        if (url != Url && Address.Host(url) != Host) Icon = null;
        if (url.Split('#')[0] != Url.Split('#')[0]) Title = "";
        Url = url;
        if (_navigating.Length == 0 && Title.Length == 0) OnTitle(); // the same page under another address: no title will come
        var address = url.Split('#')[0];
        if (address != _visited)
        {
            _visited = address;
            // A page counts as visited once it is there, or has been on its way for a while.
            _seen = Web && !Private ? address : "";
            if (_navigating.Length == 0) Seen(address); else Later.After(6000, () => Seen(address));
        }
        Window.AddressChanged(this);
        Changed();
        _b.SaveSoon();
    }

    void Seen(string address)
    {
        if (_seen != address || address.Length == 0) return;
        _seen = "";
        if (Problem is null) { var title = Title; _b.Later(() => { _b.Library.AddVisit(address, title); foreach (var w in _b.EachWindow) w.Sidebar.HistoryChanged(); }); }
    }

    /// <summary>The visit came to nothing and the page from before is still there, so the tab shows that one's address again.</summary>
    void StayHere(Page p)
    {
        if (p.Source is not { Length: > 0 } here || here == "about:blank" || here == Url) return;
        Url = here;
        Title = p.Title;
        Icon = null;
        p.IconChanged?.Invoke();
        Window.AddressChanged(this);
    }

    bool OnStarting(string url, bool byPerson, bool redirected, bool form)
    {
        var own = _ownGo;
        Trace.Mark("visit begins");
        if (!redirected) _ownGo = false;
        if (Shell.OtherProgramFor(Address.Split(url).Scheme) is { } program)
        {
            if (program.Length == 0 && !RefuseGuest("opening another program") && Visible) Window.NoProgramFor(Address.Split(url).Scheme);
            return true; // OtherProgram asks
        }
        if (url.StartsWith("bebrow:", StringComparison.Ordinal) && !own && !Internal) return false; // no web page may open BeBrow's own pages
        if (Page is not { } p) return false;
        if (SetScripts(p, url) && !form && !own)
        {
            // The switch works from the next start on, so start once more.
            Later.Run(() => { if (Page == p) { _ownGo = true; p.Go(url); } });
            return false;
        }
        if (_b.Settings.On("https_only") && Address.Split(url) is { Scheme: "http" } open && !Address.IsLocal(open.Host) && !_b.Unencrypted.Contains(open.Host))
        {
            var safe = "https" + url[4..];
            // Once with encryption. A site that sends the visit back to the open address, or a form, is for the person to decide.
            var again = !redirected && !form && _raised != safe;
            _raised = safe;
            Later.Run(() =>
            {
                if (Page != p) return;
                if (again) { _ownGo = true; p.Go(safe); }
                else { _raised = ""; p.Stop(); Explain(safe); }
            });
            return false;
        }
        if (!url.StartsWith(_raised, StringComparison.Ordinal)) _raised = "";
        p.Messages = _b.Settings.LiteOn(Address.Host(url));
        Darken(p, url);
        _navigating = url;
        _becameFile = false;
        if (!redirected)
        {
            if (!own) _goingTo = null;
            Posted = form;
            (Reader, Messages, Silenced, Form, FilesGiven, Call, Small, Listening, PasswordSeen) = (false, 0, false, false, false, false, false, false, false);
            Rules = url.StartsWith("http", StringComparison.Ordinal) ? _b.Blocker.ForPage(url) : default;
            DenyQuestions();
            ClearProblem();
            _stopped = false;
            if (Visible && !p.Visible) ShowPage();
        }
        Loading = true;
        Changed();
        return true;
    }

    void OnCompleted(LoadError? error)
    {
        var tried = _navigating;
        _navigating = "";
        Loading = false;
        (_loadedAt, _settledAt) = (Clock.Now, double.MinValue);
        if (Page is not { } p) return;
        if (_goingTo is not null)
        {
            // Only this page stays in the engine's list; the rest of the trail is BeBrow's.
            p.Command("Page.resetNavigationHistory", "{}", _ => { _goingTo = null; ReadHistory(); });
        }
        if (_becameFile)
        {
            _becameFile = false;
            if (p.Source is "" or "about:blank") Window.OnlyDownloaded(this); else StayHere(p);
            Changed();
            return;
        }
        if (error is { Certificate: false } cut && (int)cut.Status == 9 && !_stopped && !Posted && tried.Length > 0 && tried != _again && _b.ExtensionsJustMoved)
        {
            _again = tried; // once more, and only once
            Loading = true;
            _ownGo = true;
            p.Go(tried);
            return;
        }
        _again = "";
        // 14 and 9: stopped by the person, or replaced by another page. A bad certificate ends the same way.
        if (error is { } e && e.Http < 400 && (e.Certificate || (int)e.Status is not (14 or 9))) { Explain(e, tried); return; }
        if (error is { Http: 0 }) StayHere(p);
        else
        {
            if (Title.Length == 0) OnTitle();
            Seen(_seen);
        }
        SetZoom(p.Source);
        if (error is null || error.Value.Http >= 400)
        {
            if (Caret && Visible) PutCaret(p);
            HideLeftovers();
            Later.After(1500, HideLeftovers);
            if (_scroll is { } s && (s.X != 0 || s.Y != 0)) RestoreScroll(p, s, 6);
            _scroll = null;
        }
        _b.PageDone(this);
        Changed();
    }

    string _raised = ""; // the encrypted form of an address that came without encryption

    void Explain(string safe)
    {
        Url = safe;
        Loading = false;
        var host = Address.ShownHost(Address.Host(safe));
        Show(new("open", "This site has no encrypted connection", $"What you read and type at {host} could be seen and changed on the way. You chose to open sites only with encryption.", "", safe));
        Changed();
    }

    void Explain(LoadError e, string tried)
    {
        var url = Url = tried.Length > 0 ? tried : Url;
        _seen = _visited = "";
        (Blocked, BlockedHosts) = (0, []);
        var host = Address.ShownHost(Address.Host(url));
        if (host.Length == 0) host = "This page";
        if (e.Certificate)
        {
            var reason = (int)e.Status switch
            {
                1 => "The certificate it showed is for another site.",
                2 => "Its certificate has run out, or this computer's clock is wrong.",
                4 => "Its certificate was withdrawn.",
                5 => "Its certificate comes from nobody this computer trusts.",
                _ => "Someone may be intercepting the connection, or the site's certificate is out of date.",
            };
            if (_raised.Length > 0 && url.StartsWith(_raised, StringComparison.Ordinal)) { _raised = ""; Explain(url); return; } // it was never offered as an encrypted site
            Show(new("certificate", "The connection to this site is not safe", $"{host} could not prove that it is the real site, so BeBrow did not open it. {reason}", Words(e.Status), url));
            return;
        }
        if (_raised.Length > 0 && url.StartsWith(_raised, StringComparison.Ordinal) && (int)e.Status is not (11 or 13)) { _raised = ""; Explain(url); return; }
        var text = (int)e.Status switch
        {
            13 => $"No site was found at {host}. Check the spelling.",
            11 => "This computer is offline.",
            7 => $"{host} took too long to answer.",
            _ => $"{host} did not answer, or this computer is offline.",
        };
        Show(new("load", "This page did not load", text, Words(e.Status), url));
    }

    static string Words(COREWEBVIEW2_WEB_ERROR_STATUS s) => s == 0 ? "" : s.ToString().Replace("COREWEBVIEW2_WEB_ERROR_STATUS_", "").Replace('_', ' ').ToLowerInvariant();

    void RestoreScroll(Page p, (double X, double Y) to, int tries)
    {
        if (Page != p || Level != Level.Live || tries <= 0) return;
        p.Run(FormattableString.Invariant($"scrollTo({to.X},{to.Y});scrollY"), y =>
        {
            if (Json.TryParse(y) is double now && Math.Abs(now - to.Y) > 4) Later.After(250, () => RestoreScroll(p, to, tries - 1));
        });
    }

    void OnAsks(string origin, COREWEBVIEW2_PERMISSION_KIND kind, bool byPerson, Action<bool?> answer)
    {
        origin = Address.Split(origin).Origin;
        if (kind == COREWEBVIEW2_PERMISSION_KIND.COREWEBVIEW2_PERMISSION_KIND_AUTOPLAY)
        {
            answer(!_b.Settings.On("sound_needs_click") && !_b.Settings.LiteOn(Host));
            return;
        }
        if (kind == COREWEBVIEW2_PERMISSION_KIND.COREWEBVIEW2_PERMISSION_KIND_PERSISTENT_STORAGE)
        {
            // Only about what goes first when the disk is full. Other browsers decide this without a question too.
            answer(_b.Library.IsBookmarked(Url) || _b.Granted(origin, COREWEBVIEW2_PERMISSION_KIND.COREWEBVIEW2_PERMISSION_KIND_NOTIFICATIONS, Private) == true);
            return;
        }
        if (GuestActs && GuestSaves && kind == COREWEBVIEW2_PERMISSION_KIND.COREWEBVIEW2_PERMISSION_KIND_MULTIPLE_AUTOMATIC_DOWNLOADS) { answer(true); return; }
        if (RefuseGuest("a permission")) { answer(false); return; }
        void Give(bool? yes)
        {
            if (yes == true && kind is COREWEBVIEW2_PERMISSION_KIND.COREWEBVIEW2_PERMISSION_KIND_CAMERA or COREWEBVIEW2_PERMISSION_KIND.COREWEBVIEW2_PERMISSION_KIND_MICROPHONE) Listening = true;
            answer(yes);
        }
        if (_b.Granted(origin, kind, Private) is { } known) { Give(known); return; }
        Questions.Add(new(origin, kind, Give));
        Window.Asked(this);
    }

    public void DenyQuestions()
    {
        foreach (var q in Questions.ToArray()) q.Answer(false);
        Questions.Clear();
    }

    /// <summary>Shows a page's message. A tab in the background may not interrupt, and a page that keeps on talking can
    /// be told to stop.</summary>
    void OnSays(DialogKind kind, string origin, string text, string preset, Action<bool, string> answer)
    {
        var leaving = kind == DialogKind.Leave;
        if (GuestActs && (leaving || kind == DialogKind.Alert))
        {
            // Nobody may be there to answer. The app is told, and nothing that was typed is lost. A question of the page, with yes and no, stays the person's.
            if (leaving) GuestStays = Stayed = true; else GuestHeard.Add(text);
            answer(!leaving, "");
            return;
        }
        if (GuestActs && kind == DialogKind.Confirm && GuestAgrees?.Invoke(text) == true) { GuestHeard.Add(text + " (answered with OK)"); answer(true, ""); return; }
        if (Silenced || !(Visible || leaving)) { answer(leaving, ""); return; }
        Messages++;
        Window.PageDialog(this, kind, origin, text, preset, Messages > 1, (ok, said, silence) =>
        {
            Silenced = silence;
            Stayed = leaving && !ok;
            answer(ok, said);
        });
    }

    // -- actions ------------------------------------------------------------------------------------------------------------------------

    public void Mute(bool on)
    {
        if (Page is not null) Page.Muted = on;
    }

    public void ToggleReader(Action failed)
    {
        if (Page is not { } p) return;
        if (Reader) { Reload(); return; }
        p.Run("(()=>{" + Scripts.Readability + ";\nreturn " + Scripts.Reader.TrimEnd().TrimEnd(';')[Scripts.Reader.IndexOf("(() =>", StringComparison.Ordinal)..] + "})()", r =>
        {
            if (r == "\"ok\"") { Reader = true; Changed(); } else failed();
        });
    }

    /// <summary>Puts the page's video into a small window over everything else, or back. Answers "out", "back", "none", "frame"
    /// when the video belongs to another site inside this page, or "no" when the site does not allow it.</summary>
    // -- help with reading and with the keyboard ------------------------------------------------------------------------------

    /// <summary>Reads the page aloud, or stops. The answer comes at the end: "end", "stopped" or "voice" when there is none.</summary>
    public void ReadAloud(Action<string> done)
    {
        if (Page is not { } p || !p.Scripts) { done("none"); return; }
        if (Aloud) { Steer("stop"); return; }
        Aloud = true;
        var s = _b.Settings;
        var script = Scripts.Now("aloud").Replace("KEY", Key).Replace("VOICE", Json.Quote(s.Text("reading_voice"))).Replace("RATE", Json.Write(s.Number("reading_speed")));
        p.RunAndWait(script, a => { Aloud = false; Changed(); done(Json.TryParse(a) as string ?? "stopped"); });
        Changed();
    }

    /// <summary>pause, stop, next or back.</summary>
    public void Steer(string how) => Page?.Run($"dispatchEvent(new CustomEvent(\"{Key}-aloud\",{{detail:{Json.Quote(how)}}}))");

    public void ShowHints(Action<string> done)
    {
        if (Page is not { } p || !p.Scripts) { done("off"); return; }
        p.Focus();
        p.RunAndWait(Scripts.Now("hints"), a => done(Json.TryParse(a) as string ?? ""));
    }

    public void ToggleCaret()
    {
        if (Page is not { } p) return;
        Caret = !Caret;
        if (Caret) PutCaret(p); else p.Run($"dispatchEvent(new Event(\"{Key}-caret\"))");
    }

    void PutCaret(Page p)
    {
        p.Focus();
        p.Run(Scripts.Now("caret").Replace("KEY", Key));
    }

    /// <summary>The headings of the page: level and text.</summary>
    public void Outline(Action<List<(int Level, string Text)>> done)
    {
        if (Page is not { } p) { done([]); return; }
        p.Run(Scripts.Now("outline").Replace("TO", "-1"), a => done([.. (Json.TryParse(a) as JsonList ?? []).OfType<JsonList>().Where(h => h is [double, string]).Select(h => ((int)(double)h[0]!, (string)h[1]!))]));
    }

    public void GoToHeading(int i)
    {
        Page?.Focus();
        Page?.Run(Scripts.Now("outline").Replace("TO", i.ToString()));
    }

    /// <summary>The person points at something on the page. The answer is a style selector for it, or empty.</summary>
    public void Pick(Action<string> done)
    {
        if (Page is not { } p || !p.Scripts) { done(""); return; }
        p.Focus();
        p.RunAndWait(Scripts.Now("pick"), a => done(Json.TryParse(a) as string ?? ""));
    }

    /// <summary>Hides something now. The rule for the next visit is in the settings.</summary>
    public void HideNow(string selector) => Page?.Run(Asked("style", "picked", selector + "{display:none!important}"));

    public void SmallVideo(Action<string> done)
    {
        if (Page is not { } p) return;
        p.Command("Runtime.evaluate", Json.Write(new JsonMap { ["expression"] = Asked("small"), ["userGesture"] = true, ["awaitPromise"] = true, ["returnByValue"] = true }), a =>
        {
            var said = (Json.TryParse(a) as JsonMap)?.Map("result")?.Text("value") ?? "no";
            if (said is "out" or "back") Small = said == "out";
            done(said);
        });
    }

    /// <summary>The engine ended by itself. The tab sleeps and comes back with a new one.</summary>
    public void EngineGone()
    {
        if (Page is not { } p) return;
        var (all, at) = Trail();
        _past.Clear();
        _future.Clear();
        _past.AddRange(all.Take(at));
        _future.AddRange(all.Skip(at + 1));
        (_native, _at, _goingTo) = ([], 0, null);
        Page = null;
        Making = false;
        p.Dispose();
        DenyQuestions();
        (Level, Loading, Cost) = (Level.Asleep, false, default);
        Changed();
    }

    /// <summary>Moves the living page to another window. Nothing reloads.</summary>
    public void MoveTo(MainWindow w)
    {
        Window = w;
        Page?.MoveTo(w.Hwnd);
    }

    public void Dispose()
    {
        if (_gone) return;
        _gone = true;
        DenyQuestions();
        if (Partner is { } other) (Partner, other.Partner) = (null, null);
        if (Opener is not null) Opener.ChildrenOpen--;
        Opener = null;
        var p = Page;
        Page = null;
        Level = Level.Asleep;
        if (p is not null && Downloads > 0) _b.Downloads.Keep(this, p); else p?.Dispose();
        Icon?.Dispose();
        Icon = null;
    }

    // -- saving -----------------------------------------------------------------------------------------------------------------------------

    public JsonMap ToJson()
    {
        var m = new JsonMap { ["url"] = Url, ["title"] = Title };
        if (Pinned) m["pinned"] = true;
        if (Group is { } g) m["group"] = g.ToJson();
        var (all, at) = Trail();
        if (all.Count > 1)
        {
            // Enough to go back a good way, without a file that grows for ever.
            var from = Math.Max(0, at - 25);
            var list = new JsonList();
            list.AddRange(all.Skip(from).Take(at - from + 15).Select(x => new JsonMap { ["url"] = x.Url, ["title"] = x.Title }));
            m["trail"] = list;
            m["at"] = (double)(at - from);
        }
        return m;
    }

    public void FromJson(JsonMap m)
    {
        Url = m.Text("url");
        Title = m.Text("title");
        Pinned = m.Flag("pinned");
        if (!Pinned && m.Map("group") is { } g) Group = Window.GroupFrom(g);
        var trail = m.List("trail").OfType<JsonMap>().Select(x => new Stop(x.Text("url"), x.Text("title"))).ToList();
        var at = (int)m.Number("at", -1);
        if (at < 0 || at >= trail.Count) return;
        _past.AddRange(trail.Take(at));
        _future.AddRange(trail.Skip(at + 1));
    }
}
