namespace Bebrow.Connecting;

public interface ITab : IPage
{
    /// <summary>The number an app calls it by. Never used again for another tab.</summary>
    int Id { get; }
    string Title { get; }
    /// <summary>The one its window shows.</summary>
    bool Shown { get; }
}

/// <summary>A question for the person, shown in Bebrow. The app outside cannot answer it.</summary>
public sealed record Card(string Title, string Quote, string Reason, params (string Id, string Text)[] Buttons)
{
    public const string Yes = "yes", Any = "any", Always = "always", No = "no";
    /// <summary>Which tab it is about, 0 for none.</summary>
    public int Tab { get; init; }
}

/// <summary>What the person lets one app do without a question, set in Bebrow's settings. Deleting, paying, accounts, banks,
/// government sites, the network at home and pages with orders to AI programs are not touched by any of it: see <see cref="Guard"/>.</summary>
public enum Trust
{
    /// <summary>Every new site is asked about.</summary>
    Ask,
    /// <summary>Any site may be read, and clicking and typing is asked about.</summary>
    Read,
    /// <summary>Ordinary sites may be read and used.</summary>
    Use,
    /// <summary>The same, and sending, posting, forms, uploads and downloads there ask nothing either. See <see cref="Guard.Covers"/>.</summary>
    All,
}

/// <summary>A file that came to the person's folder for downloads because of the app, or is still on its way.</summary>
/// <param name="Progress">How far it is, or its size, or what went wrong.</param>
public sealed record Saved(string Name, string Progress, bool Busy, bool There);

/// <summary>What Bebrow gives a connected app: a window of its own, and somebody to ask.</summary>
public interface IRoom
{
    /// <summary>The tabs the app has. It never hears of any other, only how many there are.</summary>
    IReadOnlyList<ITab> Tabs { get; }
    ITab? Current { get; }
    int Others { get; }
    /// <summary>A new empty tab in the app's own window, which is opened if there is none.</summary>
    ITab New();
    /// <summary>Brings the tab to the front of its window, without taking the keyboard from the person. False when the tab is
    /// in a window of the person's, and another one is in front there.</summary>
    bool Show(ITab tab);
    void Close(ITab tab);
    /// <summary>The tab the person is looking at, that could be handed over.</summary>
    ITab? Theirs { get; }
    /// <returns>The same tab, with the number the app calls it by.</returns>
    ITab Take(ITab tab);
    Task<string> Ask(Card card, CancellationToken stop);
    /// <summary>Whether the person lets this app connect at all. "" for yes, otherwise what the app is told.</summary>
    Task<string> Admit(CancellationToken stop);
    /// <summary>What the app is doing, for the line at the top of its window.</summary>
    void Say(string text);
    /// <summary>The person's choice for this app. Looked up each time, so that a change counts at once.</summary>
    Trust Trust { get; }
    /// <summary>Whether the person said “Always allow on this site” and has not taken it back.</summary>
    bool Always(string site);
    /// <summary>Whether Bebrow can tell this app again next time. If not, nothing is kept for it.</summary>
    bool Lasting { get; }
    /// <summary>Keeps the person's “Always allow on this site”.</summary>
    void Keep(string site);
    /// <summary>The folder that files may be uploaded from.</summary>
    Shelf Shelf { get; }
    /// <summary>The person looks for that folder, in a window of Windows. False when they chose none.</summary>
    Task<bool> ChooseFolder();
    /// <summary>Files that the app's tabs saved, until <see cref="Told"/>.</summary>
    IReadOnlyList<Saved> Files { get; }
    /// <summary>The app knows of those that are not on their way any more.</summary>
    void Told();
    /// <summary>The name of a program that a page wants to save and that waits for the person's word, or "".</summary>
    string Waiting { get; }
    /// <summary>The person's word on it.</summary>
    void Save(bool yes);
}

/// <summary>What comes back to the app.</summary>
public sealed record Reply(string Text, string Picture = "", bool Failed = false);

/// <summary>
/// One connected app at work. It asks for a step, <see cref="Guard"/> says how far that may go, the person answers in Bebrow
/// where a question is due, and only then a hand moves. Whatever the app is told by a page, it cannot get around this.
/// </summary>
public sealed class Worker(Guard guard, IRoom room, string script, string app)
{
    /// <summary>What an app reads of a page at once, in characters. Three or four of them make a token.</summary>
    public const int First = 6000, More = 14000;
    /// <summary>The Claude app gives up on a call after four minutes, so a question that takes longer is picked up by the next one.</summary>
    public TimeSpan Patience { get; set; } = TimeSpan.FromSeconds(170);
    /// <summary>Longest wait for a page to come to rest, in milliseconds.</summary>
    public int PagePatience { get; set; } = 8000;

    sealed class State(ITab tab, Hands hands)
    {
        public ITab Tab => tab;
        public Hands Hands => hands;
        public Outline? Page;
        public (double Scale, double Left, double Top) Picture = (0, 0, 0);
    }

    readonly List<string> _handed = [];
    /// <summary>What was typed since the last click, to see whether the page kept it.</summary>
    readonly List<(Control Field, string Text)> _typed = [];
    readonly Dictionary<int, State> _states = [];
    /// <summary>Sites the person let the app use, true for clicking and typing, false for reading.</summary>
    readonly Dictionary<string, bool> _sites = new(StringComparer.Ordinal);
    readonly HashSet<string> _also = new(StringComparer.Ordinal), _links = new(StringComparer.Ordinal), _been = new(StringComparer.Ordinal);
    readonly SemaphoreSlim _turn = new(1);
    bool _anywhere, _wary;
    CancellationTokenSource _all = new();
    CancellationTokenSource? _one;
    Task<Reply>? _open;
    string _waitsFor = "";
    CancellationToken _stop;

    public bool Stopped { get; private set; }

    /// <summary>The person pressed Stop. Whatever runs ends now, and nothing else begins until they say so.</summary>
    public void Stop() { Stopped = true; _all.Cancel(); }
    public void GoOn() { Stopped = false; _all = new(); }
    /// <summary>The app's window was closed: it begins anew, with no permission left.</summary>
    public void Forget()
    {
        _all.Cancel();
        _all = new();
        Stopped = false;
        (_anywhere, _wary) = (false, false);
        _knows = false;
        _sites.Clear(); _also.Clear(); _links.Clear(); _been.Clear(); _states.Clear();
    }

    /// <summary>One site is asked about again from now on.</summary>
    public void Forget(string site) { _sites.Remove(site); _been.Remove(site); _also.RemoveWhere(k => k.EndsWith(" " + site, StringComparison.Ordinal)); }

    const string StoppedWords = "The person pressed Stop in Bebrow. Do nothing more there until they tell you to go on. They also have to press “Go on” in Bebrow's window.";

    public async Task<Reply> Call(string tool, JsonMap with, CancellationToken cancel)
    {
        if (Stopped) return new(StoppedWords, Failed: true);
        await _turn.WaitAsync(cancel);
        try
        {
            if (tool == "wait" && _open is { } still) return await Until(still, cancel);
            if (_open is { } left)
            {
                _one!.Cancel(); // the app went on to something else, so the old question goes
                await left;
                _open = null;
            }
            _one = CancellationTokenSource.CreateLinkedTokenSource(_all.Token);
            return await Until(Run(tool, with, _one.Token), cancel);
        }
        finally { _turn.Release(); }
    }

    async Task<Reply> Until(Task<Reply> work, CancellationToken cancel)
    {
        _open = null;
        using var end = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        var time = Task.Delay(Patience, end.Token);
        await Task.WhenAny(work, time);
        if (cancel.IsCancellationRequested) { _one!.Cancel(); return await work; }
        if (!work.IsCompleted)
        {
            _open = work;
            return new(_waitsFor.Length > 0 ? $"Bebrow is asking the person: “{_waitsFor}” They have not answered yet. Tell them, then call wait."
                : "This takes long. The page may show a message that waits for the person in Bebrow's window. Call wait to go on, or tell them.");
        }
        end.Cancel();
        return await work;
    }

    async Task<Reply> Run(string tool, JsonMap with, CancellationToken stop)
    {
        _stop = stop;
        try
        {
            _waitsFor = $"Let {app} use Bebrow?";
            if (await room.Admit(stop) is { Length: > 0 } no) return new(no, Failed: true);
            _waitsFor = "";
            return tool switch
            {
                "open" => await Open(with),
                "read" => await Read(with),
                "act" => await Act(with),
                "look" => await Picture(with),
                "tabs" => await Tabs(with),
                "wait" => await Wait(with),
                _ => new($"There is no tool called {tool}.", Failed: true),
            };
        }
        catch (Ended e) { return new(e.Message, Failed: true); }
        catch (OperationCanceledException) { return new(Stopped ? StoppedWords : "This was cancelled.", Failed: true); }
        finally
        {
            foreach (var t in room.Tabs) End(t);
            if (room.Waiting.Length > 0) room.Save(false);
            room.Say("");
        }
    }

    // -- the person ---------------------------------------------------------------------------------------------------------

    async Task<string> Ask(Card card)
    {
        (_waitsFor, var was) = (card.Title, _waitsFor);
        var acting = _states.Values.Where(s => s.Tab.Acting).ToList();
        foreach (var s in acting) s.Tab.Acting = false; // what happens now is the person's doing
        var answer = await room.Ask(card, _stop);
        _waitsFor = was;
        _stop.ThrowIfCancellationRequested();
        foreach (var s in acting) s.Tab.Acting = true;
        return answer;
    }

    static string Shown(string url) => Address.ShownHost(Address.Host(url));
    static string Site(string url) => Blocker.Site(Address.Host(url));

    /// <summary>Whether the app may be on a site now without a question.</summary>
    /// <param name="use">To click and type there, not only to read.</param>
    bool May(string url, bool use)
    {
        var (site, host) = (Site(url), Address.Host(url));
        if (_sites.TryGetValue(site, out var may) && (may || !use)) return true;
        // Whatever was chosen: the network at home, clicking on a government site, and everything after a page with orders to AI programs is asked about.
        if (_wary || Guard.Inward(host) || (use && guard.Rules.Official(host))) return false;
        return room.Always(site) || (!use && _anywhere) || room.Trust is Trust.Use or Trust.All || (room.Trust == Trust.Read && !use);
    }

    /// <summary>Lets the app onto a site, asking when that is due.</summary>
    /// <param name="use">To click and type there, not only to read.</param>
    /// <param name="given">The address is a link the app was shown, not one it put together.</param>
    async Task Enter(string url, bool use, bool given)
    {
        var (site, host) = (Site(url), Address.Host(url));
        var inward = Guard.Inward(host);
        if (May(url, use))
        {
            if (use || given || _sites.ContainsKey(site) || room.Always(site) || !_been.Add(site)) return;
            if (room.Trust switch { Trust.All => true, Trust.Ask => guard.Simple(url), _ => guard.Ordinary(url) }) return;
            // An address the AI put together could carry words from a page to a stranger, so the person sees it whole.
            _been.Remove(site);
            if (await Ask(new($"Let {app} open this address?", Guard.Shorten(url, 600), "It is not a link from a page, and it holds more than a name.", (Card.Yes, "Open it"), (Card.No, "No"))) != Card.Yes) throw new Ended($"The person does not want {Shown(url)} opened like that.");
            _been.Add(site);
            return;
        }
        var what = use && May(url, false) ? $"Let {app} click and type on {Shown(url)}?" : $"Let {app} use {Shown(url)}?";
        var why = inward ? "This is on your own computer or network. " : guard.Rules.Official(host) ? "This looks like a government site, so every button there asks as well. " : "";
        var buttons = new List<(string, string)> { (Card.Yes, "Allow") };
        var plain = !_wary && !inward && !guard.Rules.Official(host);
        if (plain && room.Lasting) buttons.Add((Card.Always, "Always allow on this site"));
        if (!use && !_wary && !inward && room.Trust == Trust.Ask) buttons.Add((Card.Any, "Allow reading any site"));
        buttons.Add((Card.No, "No"));
        var answer = await Ask(new(what, guard.Simple(url) || use ? "" : Guard.Shorten(url, 600), why + "It reads and clicks there with your sign-in, until you close this window. Sending and deleting still ask, and paying stays yours.", [.. buttons]));
        if (answer == Card.Any) { _anywhere = true; _been.Add(site); }
        else if (answer == Card.Always && plain) room.Keep(site);
        else if (answer == Card.Yes) _sites[site] = true;
        else throw new Ended($"The person does not want you to use {Shown(url)}. Do not try to get there another way.");
    }

    /// <summary>“Do everything without asking”, as long as no page tried to give orders to the AI.</summary>
    bool Everything => room.Trust == Trust.All && !_wary;

    /// <summary>From here on the page moves because of the app. It gets no permission and no other program out of that, and a
    /// file only after a yes, or when the person chose that nothing asks.</summary>
    void Begin(ITab tab, string url, bool file = false)
    {
        tab.Saving = Everything && guard.ForAddress(url).Access == Access.Open && !guard.Rules.Official(Address.Host(url)) && !Guard.Inward(Address.Host(url));
        // “Send it now?” of a page is answered as its button would be. Not in a language that the word lists do not know.
        tab.Agrees = tab.Saving && _states.GetValueOrDefault(tab.Id)?.Page is { } page && guard.Rules.Knows(page.Language) ? guard.Harmless : null;
        tab.Acting = !file || tab.Saving;
    }

    static void End(ITab tab) => (tab.Acting, tab.Saving, tab.Agrees) = (false, false, null);

    /// <summary>Asks when a question is due. Throws when the answer is no.</summary>
    /// <param name="c">What the step is about, if it is a control. It is marked on the page.</param>
    /// <param name="at">The click goes to this place of the window, so nothing may scroll for the mark.</param>
    async Task Permit(Ruling ruling, State s, Control? c, string title, string quote, (double, double)? at = null)
    {
        if (ruling.Leave == Leave.Never) throw new Ended(ruling.Reason);
        if (ruling.Leave == Leave.Free) return;
        await Enter(s.Tab.Url, true, true);
        var key = ruling.Key.Length > 0 ? ruling.Key + " " + Site(s.Tab.Url) : "";
        if (ruling.Leave == Leave.Site && (key.Length == 0 || _also.Contains(key))) return;
        var r = c?.Ref ?? 0;
        if (Everything && ruling.Eased != Eased.No && guard.Covers(ruling, s.Page!, r > 0 ? await s.Hands.Around(r) : new("", [], false))) return;
        if (r > 0) await s.Hands.Point(r, at);
        try
        {
            var site = ruling.Leave == Leave.Site && !_wary;
            var answer = await Ask(new(title, quote, ruling.Reason, site ? [(Card.Yes, "Allow once"), (Card.Any, "Allow on this site"), (Card.No, "No")] : [(Card.Yes, "Allow"), (Card.No, "No")]) { Tab = s.Tab.Id });
            if (answer == Card.Any && site) _also.Add(key);
            if (answer is not (Card.Yes or Card.Any)) throw new Ended("The person said no to this step. Do not try it another way.");
        }
        finally { if (r > 0 && !_stop.IsCancellationRequested) await s.Hands.Unpoint(); }
    }

    /// <summary>The step belongs to the person: it is marked on the page, and the app waits.</summary>
    async Task HandOver(Ruling ruling, State s, Control c)
    {
        await Enter(s.Tab.Url, true, true);
        await s.Hands.Point(c.Ref);
        try
        {
            var answer = await Ask(new($"{ruling.Reason} It is marked on the page: do it there if you want it.", c.Name, "", (Card.Yes, "Done, go on"), (Card.No, "Leave it out")) { Tab = s.Tab.Id });
            if (answer != Card.Yes) throw new Ended("That step is the person's own, and they want to leave it out.");
            _handed.Add(c.Named());
        }
        finally { if (!_stop.IsCancellationRequested) await s.Hands.Unpoint(); }
    }

    // -- seeing ---------------------------------------------------------------------------------------------------------------

    State Of(ITab tab)
    {
        if (!_states.TryGetValue(tab.Id, out var s)) _states[tab.Id] = s = new(tab, new(tab, script, guard.Rules) { Patience = PagePatience });
        s.Hands.Stop = _stop;
        return s;
    }

    State Chosen(JsonMap with)
    {
        var id = (int)with.Number("tab");
        var tab = id > 0 ? room.Tabs.FirstOrDefault(t => t.Id == id) : room.Current;
        return tab is null ? throw new Ended(id > 0 ? $"There is no tab {id}. Call tabs to see which there are." : "No page is open yet. Use open first.") : Of(tab);
    }

    /// <summary>Reads the page, if it is one the app may be on.</summary>
    async Task<Outline> See(State s)
    {
        for (var tries = 0; tries < 6; tries++)
        {
            _stop.ThrowIfCancellationRequested();
            if (s.Tab.Gone) throw new Ended("The tab was closed.");
            var url = s.Tab.Url;
            var none = url.Length == 0 || url == "about:blank";
            if (s.Tab.Trouble.Length > 0 && !Address.Split(url).IsWeb) throw new Ended($"There is no page to read: {s.Tab.Trouble}"); // the engine's own page about it
            if (!none && guard.ForAddress(url) is { Access: Access.Closed or Access.Person } shut) throw new Ended(shut.Reason);
            if (s.Tab.Trouble.Length > 0) throw new Ended($"There is no page to read: {s.Tab.Trouble}");
            if (none) throw new Ended(s.Tab.Loading ? "The page has not begun to load yet. Call wait with some seconds, then read." : "This tab is empty. Use open.");
            if (!May(url, false))
            {
                if (Guard.Inward(Address.Host(url)) && s.Page is { } from && !Guard.Inward(Address.Host(from.Url))) throw new Ended("The page led to an address on the person's own computer or network. Bebrow does not read that.");
                await Enter(url, false, true);
                continue; // it may have moved while the question stood
            }
            _been.Add(Site(url));
            var page = await s.Hands.Look() ?? throw new Ended("The page does not answer. It may show a message that waits for the person in Bebrow's window.");
            if (!May(page.Url, false)) continue;
            if (guard.ForPage(page) is (Access.Closed, var closed)) throw new Ended(closed);
            if (page.Trick.Length > 0 && !_wary)
            {
                var answer = await Ask(new($"This page holds {(page.TrickHidden ? "hidden " : "")}text that gives orders to AI programs. Let {app} read it?", page.Trick, "If you do, Bebrow asks before every step from now on.", (Card.Yes, "Let it read, ask me each time"), (Card.No, "No")) { Tab = s.Tab.Id });
                if (answer != Card.Yes) throw new Ended("This page holds text that tries to give orders to AI programs. The person does not want you to read it.");
                (_wary, _anywhere) = (true, false);
            }
            foreach (var c in page.Controls.Values) if (c.Href.Length > 0 && _links.Count < 50_000) _links.Add(c.Href);
            return page;
        }
        throw new Ended("The page keeps moving to other addresses.");
    }

    /// <summary>What a page says is marked as such, and it cannot end the mark itself.</summary>
    static string Wrap(string text) => "<page>\n" + text.Replace("</page", "< /page", StringComparison.OrdinalIgnoreCase) + "</page>";

    string Note(Outline page) => guard.ForPage(page) is (Access.Person, var why) ? why + "\n" : guard.Checks(page) ? "This site first checks whether a person is there. That is the person's to do, in Bebrow's window. Do not try it yourself. Tell them, or use another site.\n" : "";

    /// <summary>Many sites look at the browser for a few seconds before they show the page. That passes by itself, so it is waited for. Nothing is pressed.</summary>
    async Task<Outline> Through(State s, Outline page)
    {
        for (var i = 0; i < 16 && guard.Checks(page); i++)
        {
            await Task.Delay(500, _stop);
            await s.Hands.Settle();
            page = await See(s);
        }
        return page;
    }

    // -- the tools --------------------------------------------------------------------------------------------------------------

    async Task<Reply> Open(JsonMap with)
    {
        var url = with.Text("url").Trim();
        if (url is "back" or "forward" or "reload")
        {
            var here = Chosen(with);
            room.Show(here.Tab);
            Begin(here.Tab, here.Tab.Url);
            if (!here.Tab.Turn(url)) return new($"There is no page to go {url} to.", Failed: true);
            await here.Hands.Settle();
            End(here.Tab);
            if (here.Tab.Stays()) return new(Kept, Failed: true);
            here.Page = await Through(here, await See(here));
            return new(Note(here.Page) + Wrap(with.Text("find") is { Length: > 0 } sought ? here.Page.Find(sought, here.Tab.Id, First) : here.Page.Say(here.Tab.Id, First)));
        }
        if (Address.Split(url).Scheme.Length == 0 && Address.LooksLikeAddress(url)) url = (Address.IsLocal(Address.Split("http://" + url).Host) ? "http://" : "https://") + url;
        var id = (int)with.Number("tab");
        var tab = id > 0 || !with.Flag("new") ? room.Current is null && id == 0 ? null : Chosen(with).Tab : null;
        var given = _links.Contains(url);
        // Whoever comes from a page is judged by that page; an address the AI was told in the chat comes from nowhere.
        var ruling = guard.Go(url, given && tab is not null ? tab.Url : "", _wary);
        if (ruling.Leave == Leave.Never) return new(ruling.Reason, Failed: true);
        if (guard.ForAddress(url) is { Access: Access.Person }) given = true; // only opened for the person to sign in
        room.Say($"Opening {Shown(url)}");
        await Enter(url, false, given);
        if (ruling.Leave == Leave.Each && !(Everything && ruling.Eased != Eased.No && May(url, true)) && await Ask(new($"Let {app} open this address?", Guard.Shorten(url, 600), ruling.Reason, (Card.Yes, "Open it"), (Card.No, "No"))) != Card.Yes) throw new Ended("The person said no to this address. Do not try it another way.");
        tab ??= room.New();
        var s = Of(tab);
        room.Show(tab);
        var (was, no) = (tab.Url, "");
        var doc = was.Length > 0 && Guard.Bare(was) != Guard.Bare(url) ? await s.Hands.Doc() : "";
        Begin(tab, url);
        tab.Go(url);
        try { await s.Hands.Settle(); }
        catch (Ended) when (tab.Gone && !_stop.IsCancellationRequested) { } // an empty tab closes by itself when only a file came
        // Behind an address there may be a file. Then no page comes, and the old one stands there as if nothing had happened.
        if (tab.Gone) no = tab.Refused();
        for (var i = 0; i < 40 && !tab.Gone && doc.Length > 0 && tab.Url == was && tab.Trouble.Length == 0 && !Came() && (no = tab.Refused()).Length == 0 && await s.Hands.Doc() == doc; i++) await Task.Delay(100, _stop);
        End(tab);
        await Files(s);
        if (no.Length > 0) return new($"No page came from there: Bebrow refused {no}, because the person was not asked. Tell them what you wanted to fetch.", Failed: true);
        if (Came() && (tab.Gone || tab.Url == was)) return new(Knows(s) + "That address is a file, so no page came.\n" + Wrap(Saved()));
        if (tab.Gone) throw new Ended("The tab was closed.");
        bool Came() => room.Files.Count > 0 || room.Waiting.Length > 0 || _files.Count > 0;
        var kept = "";
        if (tab.Stays())
        {
            kept = $"Something typed in tab {tab.Id} is not saved there, so that page stays and this opened in a new tab.\n";
            tab = room.New();
            s = Of(tab);
            room.Show(tab);
            Begin(tab, url);
            tab.Go(url);
            await s.Hands.Settle();
            End(tab);
            await Files(s);
        }
        s.Page = await Through(s, await See(s));
        return new(kept + Knows(s) + Note(s.Page) + Wrap(Saved() + Said(s) + (with.Text("find") is { Length: > 0 } find ? s.Page.Find(find, tab.Id, First) : s.Page.Say(tab.Id, First))));
    }

    const string Kept = "Something typed in this page is not saved, so Bebrow did not leave it. Open an address with new, or ask the person to leave the page in Bebrow's window.";

    /// <summary>What came of files after a step. A program waits for the person's word whatever they chose, because it can do anything
    /// once it is opened. For the rest the app hears where it is, so a small file gets the time to arrive.</summary>
    async Task Files(State s)
    {
        for (var i = 0; i < 10 && room.Waiting is { Length: > 0 } program; i++)
        {
            var yes = await Ask(new($"Let {app} save the program “{Guard.Shorten(Guard.Plain(program), 80)}”?", $"from {Shown(s.Tab.Url)}", "A program can do anything on your computer once it is opened. It is only saved now, not opened.", (Card.Yes, "Save it"), (Card.No, "No")) { Tab = s.Tab.Gone ? 0 : s.Tab.Id }) == Card.Yes;
            room.Save(yes);
            if (!yes) _files.Add($"The person did not want the program “{Guard.Shorten(Guard.Plain(program), 80)}” saved.");
            await Task.Delay(200, _stop);
        }
        for (var i = 0; i < 40 && room.Files.Any(f => f.Busy); i++) await Task.Delay(150, _stop);
    }

    readonly List<string> _files = [];

    /// <summary>In words what became of files, once for each. Their names come from strangers, so this stands with the page.</summary>
    string Saved()
    {
        var all = room.Files.Take(12).Select(f => $"“{Guard.Shorten(Guard.Clean(Guard.Plain(f.Name), guard.Rules), 100)}” " + (f.Busy ? $"is on its way, {f.Progress}; wait tells when it is there" : f.There ? $"is in the person's download folder, {f.Progress}" : $"did not come. {f.Progress}")).Concat(_files).ToList();
        room.Told();
        _files.Clear();
        return all.Count == 0 ? "" : $"(saved by Bebrow: {string.Join("; ", all)})\n";
    }

    /// <summary>What the page said in a small window of its own. Those are a stranger's words like all others of the page.</summary>
    string Said(State s)
    {
        var said = Guard.Shorten(Guard.Clean(Guard.Plain(s.Tab.Heard()), guard.Rules), 600);
        return said.Length == 0 ? "" : guard.Rules.Trick(said).Length > 0 ? "(the page showed a message with orders to AI programs, left out here)\n" : $"(the page showed a message: “{said}”)\n";
    }

    async Task<Reply> Read(JsonMap with)
    {
        var s = Chosen(with);
        room.Say($"Reading {Shown(s.Tab.Url)}");
        s.Page = await See(s);
        var id = s.Tab.Id;
        var from = (int)with.Number("from");
        var picked = from == 0 && s.Page.Picked.Length > 0 ? $"(the person has selected: {Guard.Shorten(s.Page.Picked, 2000)})\n" : "";
        return new(Knows(s) + Note(s.Page) + Wrap(picked + (with.Text("find") is { Length: > 0 } find ? s.Page.Find(find, id, More) : s.Page.Say(id, More, from))));
    }

    bool _knows;
    /// <summary>Many apps ask in the chat as well before they send something. When the person chose that nothing has to ask, the app hears it once.</summary>
    string Knows(State s)
    {
        if (_knows || !Everything) return "";
        _knows = true;
        return "In Bebrow's settings the person chose that you do what they ask for without asking again: typing, sending, forms, uploads and downloads. Deleting, agreeing and government sites still ask them in Bebrow, and paying and signing in are theirs.\n";
    }

    async Task<Reply> Picture(JsonMap with)
    {
        var s = Chosen(with);
        room.Say($"Looking at {Shown(s.Tab.Url)}");
        if (!room.Show(s.Tab)) return new(Behind, Failed: true);
        s.Page = await See(s);
        var r = (int)with.Number("of");
        var (data, scale, left, top, w, h) = await s.Hands.Picture(r);
        if (data.Length == 0) return new(r > 0 ? $"There is no picture of {r}: it is gone or cannot be seen." : "There is no picture of this tab right now.", Failed: true);
        s.Picture = (scale, left, top);
        return new($"tab {s.Tab.Id}, {w}×{h}. A click on [x, y] counts in this picture.", data);
    }

    const string Behind = "This tab is in a window of the person's, and they have another one in front there. Ask them to bring it to the front.";

    async Task<Reply> Tabs(JsonMap with)
    {
        if (with.Flag("take"))
        {
            if (room.Theirs is not { } theirs) return new("The person has no web page in front in Bebrow that could be handed over.", Failed: true);
            if (guard.ForAddress(theirs.Url) is { Access: Access.Closed or Access.Person } shut) return new(shut.Reason, Failed: true);
            var url = theirs.Url;
            if (await Ask(new($"Let {app} use the tab you have open?", Guard.Shorten(theirs.Title, 120), $"It reads and clicks on {Shown(url)} with your sign-in. Your other tabs stay closed to it.", (Card.Yes, "Allow"), (Card.No, "No"))) != Card.Yes) throw new Ended("The person does not want to hand over their tab.");
            if (theirs.Gone || Site(theirs.Url) != Site(url)) return new("The tab went somewhere else in the meantime. Try again.", Failed: true);
            _sites[Site(url)] = true;
            var s = Of(room.Take(theirs));
            s.Page = await See(s);
            var picked = s.Page.Picked.Length > 0 ? $"(the person has selected: {Guard.Shorten(s.Page.Picked, 2000)})\n" : "";
            return new(Note(s.Page) + Wrap(picked + s.Page.Say(s.Tab.Id, First)));
        }
        if ((int)with.Number("close") is > 0 and var id)
        {
            if (room.Tabs.FirstOrDefault(t => t.Id == id) is not { } gone) return new($"There is no tab {id}.", Failed: true);
            _states.Remove(id);
            room.Close(gone);
        }
        if ((int)with.Number("show") is > 0 and var to && room.Tabs.FirstOrDefault(t => t.Id == to) is { } wanted) room.Show(wanted);
        var lines = room.Tabs.Select(t => $"{t.Id}: {Guard.Shorten(Guard.Plain(t.Title), 80)} | {Guard.Shorten(Guard.Bare(t.Url), 100)}{(t == room.Current ? " (in front)" : "")}").ToList();
        var others = room.Others;
        var rest = others == 0 ? "" : $"The person has {others} other {(others == 1 ? "tab" : "tabs")} that you cannot see. With take they can hand over the one in front.";
        return new((lines.Count == 0 ? "You have no tabs yet.\n" : Wrap(string.Join('\n', lines) + "\n") + "\n") + rest);
    }

    async Task<Reply> Wait(JsonMap with)
    {
        var s = Chosen(with);
        var text = with.Text("text");
        var seconds = Math.Clamp(with.Number("seconds", text.Length > 0 ? 20 : 3), .5, 60);
        room.Say("Waiting for the page");
        var before = s.Page;
        var words = string.Join(' ', Rules.Words(text));
        var end = Environment.TickCount64 + (long)(seconds * 1000);
        if (words.Length > 0)
            while (true)
            {
                var now = await See(s);
                if (now.Holds(words))
                {
                    s.Page = now;
                    var fresh = before is not null && before.Doc == now.Doc && !before.Holds(words);
                    return new($"“{Guard.Shorten(text, 80)}” is there.\n" + Wrap(fresh ? now.Since(before, s.Tab.Id, First) : now.Find(text, s.Tab.Id, First)));
                }
                if (Environment.TickCount64 >= end) break;
                await Task.Delay((int)Math.Clamp(end - Environment.TickCount64, 1, 400), _stop);
            }
        else if (room.Files.Any(f => f.Busy)) while (Environment.TickCount64 < end && room.Files.Any(f => f.Busy)) await Task.Delay(200, _stop);
        else await Task.Delay((int)(seconds * 1000), _stop);
        s.Page = await See(s);
        return new((text.Length > 0 ? $"“{Guard.Shorten(text, 80)}” did not appear in {seconds:0} seconds.\n" : "") + Wrap(Saved() + s.Page.Since(before, s.Tab.Id, First)));
    }

    // -- acting -----------------------------------------------------------------------------------------------------------------------

    async Task<Reply> Act(JsonMap with)
    {
        var s = Chosen(with);
        var steps = with.List("steps").OfType<JsonMap>().ToList();
        if (steps.Count == 0) return new("There are no steps in this call.", Failed: true);
        if (steps.Count > 40) return new("That is too many steps for one call. Forty are the most.", Failed: true);
        if (!room.Show(s.Tab)) return new(Behind, Failed: true);
        var told = s.Page;
        var had = room.Tabs.Select(t => t.Id).ToHashSet();
        s.Page = await See(s);
        // Numbers hold for the page they were given out on.
        if (told is null || told.Doc != s.Page.Doc)
        {
            var stale = told is null ? "You have not read this page yet, so nothing was done. Here it is." : "The page was loaded anew since you read it, so nothing was done.";
            return new(stale + "\n" + Wrap(s.Page.Say(s.Tab.Id, First)), Failed: true);
        }
        var doc = s.Page.Doc;
        var done = 0;
        var trouble = "";
        _handed.Clear();
        _typed.Clear();
        try
        {
            JsonMap? before = null;
            foreach (var step in steps)
            {
                // Suggestions come a moment after the words, and Enter or an arrow is meant for them.
                if (before is not null && before.ContainsKey("type") && step.Text("press") is "Enter" or "ArrowDown") { await Task.Delay(600, _stop); await s.Hands.Settle(); }
                before = step;
                // After a new page, names still say what is meant, numbers do not.
                if (s.Page!.Doc != doc && (Numbered(step, "click") || Numbered(step, "in") || Numbered(step, "hover"))) { trouble = "A new page came, and its numbers are different."; break; }
                if (!step.ContainsKey("type")) await Retype(s);
                await One(s, step);
                done++;
            }
            await s.Hands.Settle();
            await Retype(s);
        }
        catch (Ended e) { trouble = e.Message; }
        await s.Hands.Settle();
        foreach (var t in room.Tabs) End(t); // also those that this step opened
        await Files(s);
        var refused = s.Tab.Refused();
        var heard = Saved() + Said(s);
        // A click may have opened a new tab. The work goes on there.
        var opened = room.Tabs.LastOrDefault(t => !had.Contains(t.Id));
        if (opened is not null) { room.Show(opened); s = Of(opened); await s.Hands.Settle(); told = null; }
        var said = (trouble.Length > 0 ? $"{(steps.Count > 1 ? $"Did {done} of {steps.Count} steps. " : "")}{trouble}\n" : "Done.\n")
            + (_handed.Count > 0 ? $"{string.Join(", ", _handed.Select(h => $"“{h}”"))}: not done by you but left to the person, who says to go on. The page shows whether they did it.\n" : "")
            + (s.Tab.Stays() ? Kept + "\n" : "")
            + (refused.Length > 0 ? $"Bebrow refused {refused}, because it came from this step and not from the person.\n" : "")
            + (opened is not null ? $"This opened tab {opened.Id}.\n" : "");
        try
        {
            s.Page = await See(s);
            // The address is a new one, but the page still shows what it had: its new contents are on their way.
            for (var i = 0; i < 12 && trouble.Length == 0 && told is not null && told.Doc == s.Page.Doc && told.Url != s.Page.Url && s.Page.Fresh(told) == 0; i++)
            {
                await Task.Delay(250, _stop);
                if ((await See(s)) is var next && next.Fresh(s.Page) > 0) await s.Hands.Settle();
                s.Page = await See(s);
            }
        }
        catch (Ended e) { return new(said + e.Message, Failed: true); }
        return new(said + Note(s.Page) + Wrap(heard + (with.Text("find") is { Length: > 0 } find ? s.Page.Find(find, s.Tab.Id, First) : s.Page.Since(told, s.Tab.Id, First))), Failed: trouble.Length > 0);
    }

    /// <summary>What an app means by “12”, 12, “640,380” or a name.</summary>
    static object? Meant(object? said)
    {
        if (said is not string s) return said;
        s = s.Trim().Trim('[', ']').Trim();
        if (s.Length is > 0 and < 7 && s.All(char.IsAsciiDigit)) return double.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
        var spot = s.Split(',', StringSplitOptions.TrimEntries);
        if (spot.Length == 2 && spot.All(p => p.Length is > 0 and < 8 && p.All(ch => char.IsAsciiDigit(ch) || ch == '.')) && double.TryParse(spot[0], System.Globalization.CultureInfo.InvariantCulture, out var x) && double.TryParse(spot[1], System.Globalization.CultureInfo.InvariantCulture, out var y)) return new JsonList { x, y };
        return s;
    }

    static bool Numbered(JsonMap step, string key) => Meant(step.GetValueOrDefault(key)) is double;

    async Task One(State s, JsonMap step)
    {
        _stop.ThrowIfCancellationRequested();
        if (step.ContainsKey("click")) await Click(s, step["click"]);
        else if (step.ContainsKey("type")) await Type(s, await Find(s, step.GetValueOrDefault("in"), "field"), step.Text("type"), step.Flag("enter"), step.Flag("add"));
        else if (step.ContainsKey("upload")) await Upload(s, step.GetValueOrDefault("in"), step.Text("upload"));
        else if (step.ContainsKey("choose")) await Choose(s, await Find(s, step.GetValueOrDefault("in"), "choice"), step.Text("choose"));
        else if (step.ContainsKey("press")) await Press(s, step.Text("press"));
        else if (step.ContainsKey("scroll"))
        {
            if (await s.Hands.Scroll(Math.Clamp(step.Number("scroll", 1), -20, 20)) == 0) throw new Ended("The page does not scroll further.");
            await s.Hands.Settle();
        }
        else if (step.ContainsKey("hover"))
        {
            var c = await Find(s, step["hover"], "");
            var (_, x, y, why) = await Reach(s, c);
            if (why.Length > 0) throw new Ended(Cannot(c, why));
            await Permit(new(Leave.Site), s, null, "", "");
            await s.Hands.Hover(x, y);
            await s.Hands.Settle();
        }
        else throw new Ended("A step needs one of click, type, choose, upload, press, scroll or hover.");
    }

    /// <summary>The control that is meant: by its number, or by its name when only one has it.</summary>
    async Task<Control> Find(State s, object? what, string kind)
    {
        var quoted = what is string q && !q.Contains('[') ? q.Trim() : "";
        what = Meant(what);
        if (what is double n)
        {
            var numbered = s.Page!.Controls.GetValueOrDefault((int)n);
            // “15” can be control 15, or a day or the page of a list that is called 15.
            var alsoCalled = quoted.Length == 0 ? [] : s.Page!.Controls.Values.Where(o => o.Name == quoted && o.Ref != (int)n && (kind.Length == 0 || o.Kind == kind)).ToList();
            if (alsoCalled.Count == 1 && numbered is null) return alsoCalled[0];
            if (alsoCalled.Count > 0) throw new Ended($"“{quoted}” could be {(numbered is null ? "" : $"number {n:0}, {numbered.Say(Site(s.Tab.Url))}, or ")}{(alsoCalled.Count == 1 ? "" : "any of ")}{string.Join(", ", alsoCalled.Take(8).Select(Dated))}. Say the {(numbered is { Name.Length: > 0 } ? "name of the first or the number of the other" : "number")}{(alsoCalled.Any(o => o.Also.Length > 0) ? ", or the date" : "")}.");
            return numbered ?? throw new Ended($"There is no control {n:0} on this page.");
        }
        string Dated(Control o) => (o with { Numbered = true }).Say(Site(s.Tab.Url)) + (o.Also.Length > 0 && o.Also != Control.FromIcon ? $" ({Guard.Shorten(o.Also, 60)})" : "");
        if (what is not string name || string.Join(' ', Rules.Words(name)) is not { Length: > 0 } want) throw new Ended(kind == "field" ? "Say in which field, with in." : "Say which control is meant, by its number or name.");
        // Suggestions, calendars and layers come a moment after the step before, so a name that is not there yet gets some time.
        for (var i = 0; i < 9; i++)
        {
            if (i > 1) await Task.Delay(300);
            if (i > 0) s.Page = await See(s);
            var all = s.Page!.Controls.Values.Where(c => kind.Length == 0 || c.Kind == kind).ToList();
            foreach (var called in (Func<Control, string>[])[c => c.Name, c => c.Also, c => c.Before]) // what is written on it goes before what the code calls it, and that before the words in front of it
            // From word to word: “Go” is not in “Logo”, and not the beginning of “Google”.
            foreach (var f in (Func<string, bool>[])[x => x == want, x => $"{x} ".StartsWith(want + " ", StringComparison.Ordinal), x => want.Length > 3 && x.StartsWith(want, StringComparison.Ordinal), x => $" {x} ".Contains($" {want} ", StringComparison.Ordinal), x => want.Length > 3 && $" {x}".Contains(" " + want, StringComparison.Ordinal)])
            {
                var hits = all.Where(c => f(string.Join(' ', Rules.Words(called(c))))).ToList();
                // Two links with the same name and address are one thing to a person.
                if (hits.Count > 1 && hits.All(h => h.Kind == "link" && h.Href == hits[0].Href)) hits = [hits[0]];
                if (hits.Count == 1) return hits[0];
                if (hits.Count > 1) throw new Ended($"“{Guard.Shorten(name, 60)}” could be any of {string.Join(", ", hits.Take(8).Select(h => h.Say(Site(s.Tab.Url))))}. Use a number.");
            }
        }
        // What comes closest, so that the app need not read the whole page again.
        string Few(IEnumerable<Control> some) => string.Join(" ", some.Take(8).Select(c => (c with { Numbered = true, Options = [], State = Guard.Shorten(c.State, 40), Name = Guard.Shorten(c.Name, 80) }).Say(Site(s.Tab.Url))));
        bool Alike(string there) => Rules.Words(there) is var t && Rules.Words(name).Any(w => w.Length > 2 && t.Contains(w));
        var others = kind.Length == 0 ? [] : s.Page!.Controls.Values.Where(c => c.Kind == kind).ToList();
        var alike = s.Page!.Controls.Values.Where(c => c.Kind != kind && Alike(c.Name)).OrderByDescending(c => Rules.Words(c.Name).Count(Rules.Words(name).Contains)).ThenBy(c => c.Name.Length).ToList();
        throw new Ended($"There is no {(kind.Length > 0 ? kind : "control")} called “{Guard.Shorten(name, 60)}” on this page."
            + (others.Count > 0 ? $" There {(others.Count == 1 ? "is" : "are")} {Few(others)}{(others.Count > 8 ? " and more" : "")}." : "") + (alike.Count > 0 && others.Count < 8 ? $" {(kind.Length > 0 ? "This may open one" : "Close to it")}: {Few(alike.Take(3))}." : ""));
    }

    /// <summary>In words for the app, with the buttons of what is in the way, so that it can be closed without looking again.</summary>
    static string InTheWay(State s, Control c)
    {
        var (name, inside, frame) = s.Hands.Over;
        var buttons = inside.Select(r => s.Page!.Controls.GetValueOrDefault(r)).OfType<Control>().Select(b => (b with { Numbered = true }).Say(Site(s.Tab.Url))).ToList();
        if (frame.Length > 0) return $"A part from {(frame == "?" ? "another site" : frame)} lies over “{Guard.Shorten(c.Name, 60)}”. Bebrow does not read parts from other sites; look shows a picture of it.{(buttons.Count > 0 ? $" Around it: {string.Join(" ", buttons)}." : "")}";
        if (name.Length == 0 && buttons.Count == 0) return Cannot(c, "covered");
        return $"Something lies over “{Guard.Shorten(c.Name, 60)}”{(name.Length > 0 ? $": “{name}”" : "")}. {(buttons.Count > 0 ? $"In it: {string.Join(" ", buttons)}. " : "")}Close it first.";
    }

    static string Cannot(Control c, string why) => why switch
    {
        "hidden" => $"“{Guard.Shorten(c.Name, 60)}” cannot be seen right now. Something may have to be opened first.",
        "covered" => $"Something lies over “{Guard.Shorten(c.Name, 60)}”, perhaps a notice. Deal with that first.",
        _ => $"“{Guard.Shorten(c.Name, 60)}” is gone.",
    };

    static string Quote(Control c) => Guard.Shorten(c.Name, 200) + (c.Also.Length > 0 && c.Also != c.Name ? $" ({Guard.Shorten(c.Also, 80)})" : "");

    async Task Click(State s, object? what, int tries = 0)
    {
        if (Meant(what) is JsonList { Count: 2 } spot && spot[0] is double px && spot[1] is double py) { await ClickAt(s, px, py); return; }
        var named = await Find(s, what, "");
        var (c, _, _, trouble) = await Reach(s, named);
        if (trouble == "hidden") throw new Ended(Cannot(c, trouble));
        var ruling = guard.Click(c, s.Page!, _wary);
        if (c.Kind == "file" && Everything) throw new Ended("That takes a file. Use an upload step, with the name of the file.");
        if (ruling.Leave == Leave.Yours) { await HandOver(ruling, s, c); await After(s); return; }
        if (trouble.Length > 0) throw new Ended(trouble == "covered" ? InTheWay(s, c) : Cannot(c, trouble));
        if (c.Kind == "link") await Follow(s, c, ruling); else await Permit(ruling, s, c, c.Name.Length > 0 ? $"Let {app} press “{Guard.Shorten(c.Name, 60)}”?" : $"Let {app} press this button?", c.Also.Length > 0 ? Quote(c) : "");

        room.Say($"{(c.Kind == "link" ? "Opening" : "Pressing")} “{Guard.Shorten(c.Name, 60)}”");
        Begin(s.Tab, s.Tab.Url, ruling.Does == Rules.Does.File); // a file the person said yes to may come
        var field = 0;
        try
        {
            // Where nothing asks, no window for choosing a file may open either: nobody might be there to close it.
            if (Everything && c.Kind != "link") (field, _) = await s.Hands.Choosing(async () => { await PressOn(s, c); await After(s); }, 0);
            else { await PressOn(s, c); await After(s); }
        }
        // A calendar that gets its prices a moment later has other buttons then. What has this name now is looked at from the
        // beginning, with every rule. Not after a question, because the person said yes to what stood there.
        catch (Changed) when (tries < 2 && ruling.Leave is Leave.Free or Leave.Site && Meant(what) is string)
        {
            await s.Hands.Settle();
            s.Page = await See(s);
            await Click(s, what, tries + 1);
            return;
        }
        if (field != 0) throw new Ended($"“{Guard.Shorten(c.Name, 60)}” asks for a file, and none was given. Use an upload step in its place, with the name of the file.");
    }

    /// <summary>Where a control is, once it stands still. Some pages build themselves a second time after loading and put a new
    /// control in the place of the old one. That one counts as the same if nothing about it is different.</summary>
    async Task<(Control Control, double X, double Y, string Why)> Reach(State s, Control c)
    {
        for (var tries = 0; ; tries++)
        {
            var (now, x, y, why) = await s.Hands.Still(c.Ref);
            if (now is not null) return (now, x, y, why);
            if (tries < 2)
            {
                await Task.Delay(200, _stop);
                s.Page = await See(s);
                if (s.Page.Controls.Values.Where(o => o.Same(c)).ToList() is [var next] && next.Ref != c.Ref) { c = next; continue; }
            }
            throw new Ended(Cannot(c, "gone"));
        }
    }

    /// <summary>Presses a control exactly once. Whatever comes before the press is tried again when the page moves; after the
    /// press nothing is, because a second one could send something twice.</summary>
    async Task<Control> PressOn(State s, Control c)
    {
        for (var tries = 0; ; tries++)
        {
            var (now, x, y, why) = await Reach(s, c);
            // The page may have moved something else under the hand, or changed the button while the question stood.
            if (!now.Same(c)) throw new Changed();
            if (why.Length > 0) throw new Ended(why == "covered" ? InTheWay(s, now) : Cannot(now, why));
            if (await s.Hands.Press(now.Ref, x, y)) return now;
            if (tries == 2) throw new Ended($"“{Guard.Shorten(c.Name, 60)}” does not hold still or is covered as soon as the mouse is there, so nothing was clicked. Try again in a moment.");
            await Task.Delay(250, _stop);
        }
    }

    /// <summary>A link leads somewhere else: that place needs its own permission before anything is loaded from it.</summary>
    async Task Follow(State s, Control c, Ruling ruling, (double, double)? at = null)
    {
        if (ruling.Leave == Leave.Never) throw new Ended(ruling.Reason);
        if (!Guard.SameSite(c.Href, s.Tab.Url) && guard.ForAddress(c.Href).Access == Access.Open) await Enter(c.Href, false, true);
        if (ruling.Leave == Leave.Each) await Permit(ruling, s, c, $"Let {app} open the link “{Guard.Shorten(c.Name, 60)}”?", Guard.Shorten(c.Href, 300), at);
    }

    async Task ClickAt(State s, double px, double py)
    {
        if (s.Picture.Scale <= 0) throw new Ended("Places count in a picture. Take one with look first.");
        double x = s.Picture.Left + px / s.Picture.Scale, y = s.Picture.Top + py / s.Picture.Scale;
        var c = await s.Hands.At(x, y) ?? throw new Ended("There is nothing at that place.");
        if (c.Kind == "frame") throw new Ended("That is a part of the page from another site. Bebrow does not click there.");
        // A drawing or a map has no names. The person sees where the click goes.
        var ruling = c.Kind == "spot" ? guard.ForPage(s.Page!) is { Access: Access.Person } p ? new(Leave.Yours, p.Reason) : new Ruling(_wary ? Leave.Each : Leave.Site, "The page does not say what is at this place.", Key: "nameless", Eased: Eased.Plain) : guard.Click(c, s.Page!, _wary);
        if (ruling.Leave == Leave.Yours) { await HandOver(ruling, s, c); await After(s); return; }
        if (c.Kind == "link") await Follow(s, c, ruling, (x, y));
        else await Permit(ruling, s, c, c.Name.Length > 0 ? $"Let {app} press “{Guard.Shorten(c.Name, 60)}”?" : $"Let {app} click on this place?", c.Name.Length > 0 ? Quote(c) : "", (x, y));
        if (await s.Hands.At(x, y) is not { } now || now.Ref != c.Ref || !now.Same(c)) throw new Changed();
        room.Say("Clicking");
        Begin(s.Tab, s.Tab.Url, ruling.Does == Rules.Does.File);
        if (!await s.Hands.Press(c.Ref, x, y)) throw new Ended("The click did not reach that place.");
        await After(s);
    }

    /// <summary>What a click changed counts for the next step, so the page is read again. That happens on this computer and costs nothing.</summary>
    async Task After(State s)
    {
        await s.Hands.Settle();
        s.Page = await See(s);
    }

    async Task Type(State s, Control field, string text, bool enter, bool add)
    {
        text = string.Concat(text.Where(ch => !Rules.Hidden(ch) && (ch >= ' ' || ch is '\n' or '\t'))).Replace("\t", " ");
        var (c, _, _, trouble) = await Reach(s, field);
        var ruling = guard.Type(c, s.Page!, text, enter, _wary);
        if (ruling.Leave == Leave.Yours) { await HandOver(ruling, s, c); return; }
        if (trouble.Length > 0) throw new Ended(trouble == "covered" ? InTheWay(s, c) : Cannot(c, trouble));
        // The person sees every word that is about to be sent, whole.
        await Permit(ruling, s, c, $"Let {app} type this{(enter ? " and press Enter" : "")}?", text);
        room.Say($"Typing into “{Guard.Shorten(c.Name, 60)}”");
        Begin(s.Tab, s.Tab.Url);
        for (var tries = 0; ; tries++)
        {
            // A click into a field and words in it can be repeated without harm. Enter cannot, so it comes last and once.
            var now = await PressOn(s, c);
            var (bad, again) = await s.Hands.Type(now, text, add);
            if (bad.Length == 0) break;
            if (again && await Instead(s, c, text, enter, ruling) is { } large) { c = large; break; }
            if (!again || tries > 0) throw new Ended(bad);
            await s.Hands.Settle();
            if (await Instead(s, c, text, enter, ruling) is { } late) { c = late; break; }
        }
        if (!enter) { if (text.Length > 0) _typed.Add((c, text)); return; }
        if (await s.Hands.Focused() is not { Kind: "field" } on || on.Name != c.Name || on.Type != c.Type || on.Personal != c.Personal) throw new Ended("The words are typed, but the page took the keyboard away, so Enter was not pressed.");
        await s.Hands.Key("Enter");
        await After(s);
    }

    /// <summary>When a larger field opened over the one that was clicked, the words go there, as they would for a person who just
    /// goes on typing. Not when that one is for something else, such as a password.</summary>
    async Task<Control?> Instead(State s, Control c, string text, bool enter, Ruling given)
    {
        if (await s.Hands.Instead(c.Ref) is not { Personal: false } f || guard.Type(f, s.Page!, text, enter, _wary).Leave != given.Leave) return null;
        return await s.Hands.Kept(f.Ref, text) || (await s.Hands.Type(f, text, false)).Bad.Length == 0 ? f : null;
    }

    /// <summary>A page that puts a new field in the place of the one that was just filled in leaves it empty. The same words go
    /// into it once more, which the person has allowed already. Nothing is pressed by this.</summary>
    async Task Retype(State s)
    {
        var all = _typed.ToArray();
        _typed.Clear();
        foreach (var (field, text) in all)
        {
            if (await s.Hands.Instead(field.Ref) is not null) { await Instead(s, field, text, false, guard.Type(field, s.Page!, text, false, _wary)); continue; }
            if (await s.Hands.Kept(field.Ref, text)) continue;
            s.Page = await See(s);
            if (s.Page.Controls.Values.Where(o => o.Same(field)).ToList() is not [{ State.Length: 0, Disabled: false, ReadOnly: false } next]) continue;
            await s.Hands.Type(await PressOn(s, next), text, false);
        }
    }

    /// <summary>Gives files from the folder the person chose to the page. The app says their names and never a place, and the window
    /// for choosing a file does not open.</summary>
    async Task Upload(State s, object? where, string what)
    {
        Control c;
        if (where is null && s.Page!.Controls.Values.Where(o => o.Kind == "file").ToList() is { Count: 1 } only) c = only[0];
        else if (where is null) throw new Ended("Say with in which field takes the file, or which button opens the window for choosing one.");
        else
            try { c = await Find(s, where, ""); }
            // The engine writes “Choose file” on the field in the person's language. The page does not know that word.
            catch (Ended) when (where is string && s.Page!.Controls.Values.Where(o => o.Kind == "file").ToList() is { Count: 1 }) { c = s.Page.Controls.Values.First(o => o.Kind == "file"); }
        var (now, _, _, trouble) = await Reach(s, c);
        c = now;
        var ruling = guard.Upload(c, s.Page!, _wary);
        if (ruling.Leave == Leave.Never) throw new Ended(ruling.Reason);
        if (ruling.Leave == Leave.Yours) { await HandOver(ruling, s, c); await After(s); return; }
        if (!room.Shelf.There)
        {
            var pick = await Ask(new($"{app} wants to upload a file. Which folder may it take files from?", what.Length > 0 ? Guard.Shorten(Guard.Plain(what), 200) : "", "Only files that lie directly in that folder can be uploaded, by any app you allow. You choose it once and can change it in the settings, under Connected apps.", (Card.Yes, "Choose a folder…"), (Card.No, "No")) { Tab = s.Tab.Id });
            if (pick != Card.Yes || !await room.ChooseFolder() || !room.Shelf.There) throw new Ended("There is no folder yet that the person lets apps upload from. They can choose one in Bebrow's settings, under Connected apps, or choose the file on the page themselves.");
        }
        var names = what.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var there = room.Shelf.Names();
        string Holds() => there.Count == 0 ? "The folder for uploads is empty. The person has to put the file there." : $"The folder for uploads holds: {string.Join(" | ", there.Take(40).Select(n => Guard.Shorten(Guard.Plain(n), 100)))}{(there.Count > 40 ? $" and {there.Count - 40} more" : "")}.";
        if (names.Length == 0) throw new Ended("Say the name of a file. " + Holds());
        var paths = names.Select(room.Shelf.Find).ToArray();
        if (Array.IndexOf(paths, "") is >= 0 and var none) throw new Ended($"There is no file “{Guard.Shorten(Guard.Plain(names[none]), 100)}” there. {Holds()}");
        if (c.Kind != "file" && trouble.Length > 0) throw new Ended(trouble == "covered" ? InTheWay(s, c) : Cannot(c, trouble));
        await Permit(ruling, s, c, $"Let {app} give {(names.Length == 1 ? "this file" : $"these {names.Length} files")} to {Shown(s.Tab.Url)}?", string.Join(", ", paths.Select(Path.GetFileName)));
        room.Say($"Uploading “{Guard.Shorten(Path.GetFileName(paths[0]), 60)}”");
        Begin(s.Tab, s.Tab.Url);
        if (c.Kind == "file")
        {
            if (await s.Hands.Fill(c.Ref, paths) is { Length: > 0 } bad) throw new Ended(bad);
        }
        else
        {
            var (field, several) = await s.Hands.Choosing(() => PressOn(s, c), 5000);
            if (field == 0) throw new Ended($"“{Guard.Shorten(c.Name, 60)}” was pressed, but no window for choosing a file came from it, so nothing was uploaded. Perhaps it opened a menu.");
            if (!several && paths.Length > 1) throw new Ended("The page takes one file only here, so nothing was uploaded.");
            if (!await s.Hands.Give(field, paths)) throw new Ended("The page did not take the file.");
        }
        await After(s);
    }

    async Task Choose(State s, Control list, string option)
    {
        var (c, _, _, _) = await Reach(s, list);
        await Permit(guard.Choose(c, s.Page!, _wary), s, c, $"Let {app} choose this in “{Guard.Shorten(c.Name, 60)}”?", Guard.Shorten(Guard.Plain(option), 80));
        room.Say($"Choosing in “{Guard.Shorten(c.Name, 60)}”");
        Begin(s.Tab, s.Tab.Url);
        if (!await s.Hands.Choose(c.Ref, option)) throw new Ended($"“{Guard.Shorten(c.Name, 60)}” has no choice called “{Guard.Shorten(option, 60)}”.");
        await After(s);
    }

    async Task Press(State s, string key)
    {
        var on = await s.Hands.Focused();
        var ruling = guard.Key(key, on, s.Page!, _wary);
        if (ruling.Leave == Leave.Yours) { await HandOver(ruling, s, on!); await After(s); return; }
        var holds = on is { Kind: "field", State.Length: > 0 } && key == "Enter" ? on.State : "";
        await Permit(ruling, s, on, $"Let {app} press {Guard.Shorten(Guard.Plain(key), 20)}?", holds.Length > 0 ? holds : on is { Name.Length: > 0 } ? $"on “{Guard.Shorten(on.Name, 60)}”" : "");
        if (ruling.Leave != Leave.Site && (await s.Hands.Focused())?.Ref != on?.Ref) throw new Ended("The page changed, so no key was pressed.");
        room.Say($"Pressing {Guard.Shorten(Guard.Plain(key), 20)}");
        Begin(s.Tab, s.Tab.Url);
        if (!await s.Hands.Key(key)) throw new Ended($"There is no key called “{Guard.Shorten(key, 20)}”.");
        await After(s);
    }
}
