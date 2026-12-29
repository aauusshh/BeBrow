using Bebrow.Kit;
using WebView2;
using A = Bebrow.Address;

namespace Bebrow;

sealed unsafe partial class MainWindow
{
    // -- tabs ---------------------------------------------------------------------------------------------------------

    void Take(Tab t, int? at = null)
    {
        var pinned = Tabs.Count(x => x.Pinned);
        var i = at ?? Tabs.Count;
        i = t.Pinned ? Math.Min(i, pinned) : Math.Max(i, pinned);
        Tabs.Insert(Math.Clamp(i, 0, Tabs.Count), t);
        Settle(t);
    }

    public Tab NewTab(string? url = null, bool background = false, Tab? after = null, bool quiet = false)
    {
        // A site with a window of its own has one tab. Everything else belongs into a window with tabs.
        if (App.Length > 0 && Tabs.Count > 0)
        {
            var other = Browser.Windows.FirstOrDefault(w => w.Kept) ?? Browser.NewWindow(false, blank: false);
            var there = other.NewTab(url, background);
            if (!background) other.Raise();
            return there;
        }
        var t = new Tab(Browser, this, Private);
        if (after is { Pinned: false, Group: { } its } && Tabs.Contains(after)) t.Group = its; // a link opened from a tab of a group stays in the group
        Take(t, after is not null && Tabs.Contains(after) ? PlaceAfter(after) : null);
        if (!string.IsNullOrEmpty(url))
        {
            if (background && !Browser.Manager.RoomForOne()) t.WaitWith(url); else t.Load(url);
        }
        if (background)
        {
            Sync();
            Browser.Manager.Nudge();
        }
        else
        {
            ShowTab(t);
            if (t.Blank && !quiet) FocusAddress();
        }
        Browser.SaveSoon();
        return t;
    }

    /// <summary>The tab takes its place but its page is not made until someone looks at it.</summary>
    public Tab RestoreTab(JsonMap data, int? at = null)
    {
        var t = new Tab(Browser, this, Private);
        t.FromJson(data);
        Take(t, at);
        if (t.Group is not null) Gather();
        return t;
    }

    /// <summary>Behind a tab, and not between the two that are shown side by side.</summary>
    int PlaceAfter(Tab t) => Tabs.IndexOf(t) + (t.Partner is { } p && Tabs.IndexOf(p) == Tabs.IndexOf(t) + 1 ? 2 : 1);

    /// <param name="passing">The person may be on the way to another tab, so a sleeping one gets a moment.</param>
    public void ShowTab(Tab t, bool passing = false)
    {
        if (!Tabs.Contains(t)) return;
        if (_fullPage) LeaveFull();
        var before = Current;
        if (before != t)
        {
            CloseFind(false);
            Status.Hide();
            if (_unsent is not null) KeepOpen();
        }
        Current = t;
        if (t.Group is { Closed: true } closed) closed.Closed = false;
        foreach (var x in Tabs.Where(x => x.Visible && x != t && x != t.Partner).ToArray()) x.SetVisible(false);
        if (passing && !t.Awake && !t.Blank)
        {
            t.Visible = true; // so it is not put to sleep, and drawn as the one in front
            ShowCurrent();
            Later.After(250, () => Arrive(t, before));
        }
        else Arrive(t, before);
    }

    void Arrive(Tab t, Tab? before)
    {
        if (t != Current || t.Gone) return;
        t.SetVisible(true);
        Beside?.SetVisible(true);
        ShowCurrent();
        if (before != t && !t.Blank && Address.Box.HasFocus) FocusPage();
        Browser.Manager.Nudge();
        Browser.SaveSoon();
    }

    /// <summary>Shows what belongs to the tab in front: its page, a notice, or the new tab page.</summary>
    void ShowCurrent()
    {
        if (Current is not { } t) return;
        var problem = t.Problem is not null;
        var blank = t.Blank;
        var changed = Notice.Visible != problem || NewPage.Visible != blank;
        if (problem) Notice.Show(t, t.Problem!); else Notice.Forget();
        (Notice.Visible, NewPage.Visible) = (problem, blank);
        if (blank) NewPage.Refresh();
        t.ShowPage();
        Beside?.ShowPage();
        Arrange();
        ShowQuestion();
        GuestChanged();
        Sync();
        if (changed) Told(Root, What.Structure);
    }

    /// <summary>Brings the strip, buttons and title in line with the current tab.</summary>
    public void Sync()
    {
        if (Hwnd == 0 || _closing) return;
        Strip.Sync();
        if (Current is not { } t) return;
        Win.SetWindowTextW(Hwnd, $"{t.Label} - {Name}{(Private ? " (private)" : "")}");
        SyncButtons();
        Address.ShowUrl(t.Problem is { Url.Length: > 0 } p ? p.Url : t.Url);
        var web = t.Web;
        var here = A.IsThisComputer(t.Host);
        var failed = t.Problem is { Kind: not "certificate" };
        var secure = (!t.Url.StartsWith("http:", StringComparison.Ordinal) || here) && t.Problem?.Kind != "certificate";
        _site.Name = A.ShownHost(t.Host) == A.ShownHost(A.Host(App)) ? t.Label : $"{t.Label}, on {A.ShownHost(t.Host)}"; // another site says who it is
        var s = Address.Site;
        s.Enabled = web && !failed;
        s.Icon = t.Blank ? "search" : failed ? "globe" : !web || here ? t.Internal ? "settings" : "document" : secure ? "lock" : "warning";
        s.Color = t.Blank || !web || failed ? p => p.Soft : secure ? null : p => p.Danger;
        s.Name = !web ? "" : failed ? "The page did not load" : here ? "This page comes from this computer. Choices for this site" : secure ? "Connection is encrypted. Choices for this site" : "Connection is not encrypted. Choices for this site";
        Address.Star.Visible = web;
        Address.Shield.Visible = web;
        RefreshStar();
        SyncShield();
        Address.Place(Canvas, ((Element)Address).Box);
        Redraw();
    }

    void SyncButtons()
    {
        if (Current is not { } t) return;
        _back.Enabled = t.CanBack;
        _forward.Enabled = t.CanForward;
        _reload.Icon = t.Loading ? "stop" : "reload";
        (_reload.Name, _reload.Keys) = t.Loading ? ("Stop", "Esc") : ("Reload", "Ctrl+R");
        _reload.Enabled = !t.Blank;
        Redraw(_bar.Box);
    }

    public void HistoryChanged(Tab t) { if (t == Current) SyncButtons(); else if (t.InSide) TabChanged(t); }

    readonly HashSet<Tab> _changed = [];
    public void TabChanged(Tab t)
    {
        // Many small changes arrive together while a page loads. Draw them once.
        if (_changed.Count == 0) Later.Run(() =>
        {
            var all = _changed.ToArray();
            _changed.Clear();
            if (Hwnd == 0 || _closing) return;
            if (Current is not null && all.Contains(Current)) Sync(); else Strip.Update();
            if (all.Any(x => x.InSide)) Sidebar.Refresh();
        });
        _changed.Add(t);
    }

    public void AddressChanged(Tab t)
    {
        // The new tab page gives way as soon as there is an address.
        if (t == Current && NewPage.Visible != t.Blank) ShowCurrent();
        if (t == Current || t.InSide) TabChanged(t);
        Browser.SaveSoon();
    }

    public void ViewChanged(Tab t)
    {
        if (t.InSide) Sidebar.ViewChanged(t);
        else if (t == Current) ShowCurrent();
        else if (t == Beside) { t.ShowPage(); Redraw(); }
    }

    public void PageMade(Tab t)
    {
        if (t.Page is not { } p) return;
        if (t.InSide) Sidebar.PageMade(t);
        else if (t == Current)
        {
            p.Place(Half(t));
            t.ShowPage();
            if (Active && !Address.Box.HasFocus && !Sidebar.HasKeys && Panel is null && Finder is null) p.Focus();
        }
        else if (t == Beside) { p.Place(Half(t)); t.ShowPage(); }
        else { p.Place(Area); p.Visible = false; }
    }

    public void PageDone(Tab t)
    {
        Trace.Mark("first page loaded");
        if (Private) return;
        OfferPasswords(t);
    }

    public void GoToTab(Tab t)
    {
        if (t.InSide) t.Window.Sidebar.ShowTab(t); else t.Window.ShowTab(t);
        if (t.Window != this) t.Window.Raise();
    }

    public void MoveTab(Tab t, int to)
    {
        var pinned = Tabs.Count(x => x.Pinned);
        to = t.Pinned ? Math.Clamp(to, 0, pinned - 1) : Math.Clamp(to, pinned, Tabs.Count - 1);
        var from = Tabs.IndexOf(t);
        if (from < 0 || from == to) return;
        to = Groups.Over(Numbers, id => AllGroups.First(g => g.Id == id).Closed, from, to);
        Tabs.RemoveAt(from);
        Tabs.Insert(to, t);
        Settle(t);
        Gather();
        to = Tabs.IndexOf(t);
        Arrange();
        Strip.Sync();
        if (Strip.For(t) is { } e) Announce($"{e.Name}, {to + 1} of {Tabs.Count}");
        Browser.SaveSoon();
    }

    /// <summary>Closes a tab, but not silently when text was typed into it that would be lost.</summary>
    public void AskClose(Tab t)
    {
        if (!Tabs.Contains(t)) return;
        if (_unsent == t || t.Page is null || t.Level != Level.Live || t.Problem is not null) { CloseTab(t); return; }
        t.CheckUnsaved(_ =>
        {
            if (!Tabs.Contains(t)) return;
            if (!t.Form) { ClosePolitely(t); return; }
            ShowTab(t);
            _unsent = t;
            Info.Ask("You typed something on this page that has not been sent. Closing the tab loses it.", [("Close tab", () => CloseTab(t)), ("Keep it open", KeepOpen)], KeepOpen);
        });
    }

    /// <summary>Lets the page object, as editors do that have not saved yet. One that does not answer is closed.</summary>
    void ClosePolitely(Tab t)
    {
        if (t.Page is not { } p) { CloseTab(t); return; }
        t.Stayed = false;
        var before = t.Messages;
        // The page's own question comes as a message; when there is none, the answer comes at once.
        p.Command("Page.close", "{}", _ => { });
        Later.After(1500, () => { if (Tabs.Contains(t) && t.Page == p && t.Messages == before) CloseTab(t); });
    }

    /// <summary>Takes the tab to a window of its own, page and all. Nothing reloads.</summary>
    public void MoveOut(Tab t)
    {
        if (!Tabs.Contains(t) || Tabs.Count < 2) return;
        if (t == Beside) EndSplit();
        Part(t);
        t.Group = null;
        var i = Tabs.IndexOf(t);
        if (t == Current) ShowTab(i + 1 < Tabs.Count ? Tabs[i + 1] : Tabs[i - 1]);
        Tabs.Remove(t);
        Sync();
        var w = Browser.NewWindow(Private, blank: false);
        t.MoveTo(w);
        w.Take(t);
        w.ShowTab(t);
        Browser.SaveSoon();
    }

    /// <summary>Closes several at once. Pinned tabs and tabs with unsent text stay.</summary>
    public void CloseThese(IEnumerable<Tab> tabs, Action? done = null)
    {
        var kept = 0;
        var all = tabs.Where(t => Tabs.Contains(t) && !t.Pinned).ToArray();
        var left = all.Length;
        foreach (var t in all)
            t.CheckUnsaved(_ =>
            {
                if (t is not { Form: true, Page: not null }) CloseTab(t);
                else kept++;
                if (--left > 0) return;
                done?.Invoke();
                if (kept > 0) Toast.Say($"{kept} {(kept > 1 ? "tabs" : "tab")} stayed open: text there has not been sent");
            });
    }

    void KeepOpen()
    {
        _unsent = null;
        Info.Hide();
        ShowQuestion();
        FocusPage();
    }

    public void CloseTab(Tab t)
    {
        if (t.InSide) { Sidebar.Closed(t); return; }
        if (!Tabs.Contains(t)) return;
        if (_unsent == t) { _unsent = null; Info.Hide(); }
        var i = Tabs.IndexOf(t);
        if (!t.Blank)
        {
            Closed.Add((i, t.ToJson()));
            if (Closed.Count > 100) Closed.RemoveAt(0);
        }
        if (t == Current)
        {
            var others = Tabs.Where(x => x != t).ToList();
            if (others.Count == 0 && App.Length > 0) { Later.Run(AskCloseWindow); return; }
            if (others.Count == 0) NewTab();
            else
            {
                // Back to the tab this one came from, or a neighbour, one that is awake first: closing a tab should not cost a reload.
                var near = Tabs.Skip(i + 1).Concat(Tabs.Take(i).Reverse()).ToList();
                near = [.. near.OrderBy(x => x.Group is { Closed: true })]; // a group that was closed up stays closed
                ShowTab(t.Opener is { Gone: false } o && Tabs.Contains(o) ? o : t.Partner is { Gone: false } q && Tabs.Contains(q) ? q : near.Take(2).FirstOrDefault(x => x.Awake) ?? near[0]);
            }
        }
        var beside = t == Beside;
        Tabs.Remove(t);
        t.Dispose();
        if (beside) ShowCurrent();
        Sync();
        Browser.SaveSoon();
        Browser.Manager.Nudge();
    }

    public void Reopen()
    {
        if (Closed.Count == 0) { Toast.Say("No recently closed tabs in this window"); return; }
        var (i, data) = Closed[^1];
        Closed.RemoveAt(Closed.Count - 1);
        ShowTab(RestoreTab(data, i));
    }

    public void StepTab(int by)
    {
        var seen = Seen;
        if (Current is not null && seen.Count > 1) ShowTab(seen[(seen.IndexOf(Current) + by + seen.Count) % seen.Count], true);
    }

    /// <summary>The tabs that are not in a closed group.</summary>
    List<Tab> Seen => [.. Tabs.Where(t => t.Group is not { Closed: true } || t == Current)];

    void Nth(int n)
    {
        var seen = Seen;
        if (n < 0) n += seen.Count;
        if (n >= 0 && n < seen.Count) ShowTab(seen[n]);
    }

    public void SleepOthers()
    {
        foreach (var t in Browser.Tabs.Where(t => !t.Visible && t.Awake && t.Page is not null).ToArray()) Browser.Manager.SleepNow(t);
        Later.After(700, () => Browser.Manager.Measure());
    }

    public void SleepOne(Tab t)
    {
        var why = Manager.WhyAwake(t);
        if (why.Length > 0) Toast.Say($"This tab stays awake: {why}");
        else { Browser.Manager.SleepNow(t); Later.After(700, () => Browser.Manager.Measure()); }
    }

    public void Pin(Tab t)
    {
        if (t.Partner is not null) { if (t == Current || t == Beside) EndSplit(); Part(t); }
        t.Pinned = !t.Pinned;
        t.Group = null;
        Tabs.Remove(t);
        Tabs.Insert(Tabs.Count(x => x.Pinned), t);
        Sync();
        Browser.SaveSoon();
    }

    /// <summary>Everything worth knowing about a tab, for its tooltip.</summary>
    public string Describe(Tab t)
    {
        var lines = new List<string> { t.Label };
        if (!t.Blank)
        {
            var where = A.Display(t.Url);
            if (where != t.Label) lines.Add(where.Length > 90 ? where[..90] + "…" : where);
            if (!t.Awake && !t.Making)
            {
                lines.Add("Asleep" + (t.SleepReason.Length > 0 ? $": {t.SleepReason}" : ". It loads when you open it"));
                if (t.Freed > 0) lines.Add($"Gave back about {A.Bytes(t.Freed)}");
            }
            else
            {
                if (t.Cost.Memory > 0) lines.Add($"{A.Bytes(t.Cost.Memory)}, CPU {t.Cost.Cpu:0}%" + (t.Cost.SharedBy > 1 ? $" (process shared by {t.Cost.SharedBy} tabs)" : ""));
                if (t.Level == Level.Frozen) lines.Add($"Paused: {t.SleepReason}");
                else if (Manager.WhyAwake(t) is { Length: > 0 } why) lines.Add($"Kept awake: {why}");
                if (t.Blocked > 0) lines.Add($"{t.Blocked} ads and trackers blocked");
            }
        }
        return string.Join('\n', lines);
    }

    // -- going places ------------------------------------------------------------------------------------------------------------

    public void Go(string text, bool newTab)
    {
        var url = A.FromTyped(text, Browser.Settings.SearchUrl);
        if (url.Length == 0) return;
        OpenUrl(url, newTab, !text.Contains("://", StringComparison.Ordinal) && url.StartsWith("https:", StringComparison.Ordinal));
    }

    public void OpenUrl(string url, bool newTab = false, bool bare = false)
    {
        if (newTab || Current is null) NewTab(url);
        else
        {
            Current.Load(url, bare);
            ShowCurrent();
        }
        FocusPage();
    }

    public void OpenInternal(string page)
    {
        var url = $"bebrow://{page}/";
        var there = Tabs.FirstOrDefault(t => t.Url.StartsWith($"bebrow://{page.Split('/')[0]}/", StringComparison.Ordinal));
        if (there is not null) { ShowTab(there); if (there.Url != url) there.Load(url); }
        else if (Current is { Blank: true }) OpenUrl(url);
        else NewTab(url);
        FocusPage();
    }

    bool _refocus;

    public void FocusPage()
    {
        if (Current is { Problem: null, Page: { Gone: false } p } && !NewPage.Visible) { Focus(null, false); p.Focus(); }
        else
        {
            Focus(NewPage.Visible ? null : Stops().FirstOrDefault(e => Notice.All.Contains(e)), false);
            // Out of the address field. The page takes the keyboard as soon as it is made.
            if (FocusElement is null && Win.GetFocus() != Hwnd) Win.SetFocus(Hwnd);
        }
    }

    /// <summary>The page has the keyboard now, so nothing in BeBrow's own part shows it.</summary>
    public void PageGotFocus(Tab t)
    {
        if (t == Beside) OtherHalf(t);
        Sidebar.HasKeys = t.InSide;
        if (FocusElement is not null && FocusElement is not TextBox) Focus(null, false);
        CloseFlyout();
        Menu.Open?.CloseAll();
    }

    /// <summary>The Tab key went past the last thing in the page.</summary>
    public void FocusFromPage(bool back)
    {
        var stops = Stops();
        if (stops.Count == 0) return;
        Win.SetFocus(Hwnd);
        // After the page comes the sidebar, and then the window from its beginning.
        Focus(back ? stops.LastOrDefault(e => !Sidebar.Has(e)) ?? stops[^1] : stops.Find(Sidebar.Has) ?? stops[0]);
    }

    protected override bool LeaveByTab(bool back) => !(FocusElement is { } at && Sidebar.Has(at) || back && Stops().Exists(Sidebar.Has)) && IntoPage(back);

    protected override bool Crosses(Element to, bool back)
    {
        if (Sidebar.Step(back)) return true;
        return FocusElement is { } from && Sidebar.Has(from) != Sidebar.Has(to) && Sidebar.Has(from) == back && IntoPage(back);
    }

    bool IntoPage(bool back)
    {
        if (Current is not { Problem: null, Page: { Gone: false } p } || NewPage.Visible) return false;
        Focus(null, false);
        p.Focus(back, true);
        return true;
    }

    public void FocusAddress()
    {
        if (_full) LeaveFull(); // there is no address bar in full screen
        Address.SelectAll();
    }

    public void GoBack() { if (Current is { CanBack: true } t) t.Back(); }
    public void GoForward() { if (Current is { CanForward: true } t) t.Forward(); }

    /// <summary>The page before or after this one, in a tab behind it.</summary>
    void OpenStop(int by)
    {
        if (Current is not { } t) return;
        var (all, at) = t.Trail();
        if (at + by >= 0 && at + by < all.Count) NewTab(all[at + by].Url, true, t);
    }

    void ReloadOrStop()
    {
        if (Current is not { } t) return;
        if (t.Loading) t.StopLoading(); else t.Reload();
    }

    public void LeaveProblem()
    {
        if (Current is not { } t) return;
        if (t.CanBack) t.Back(); else CloseTab(t);
    }

    public void TryHttp()
    {
        if (Current?.Problem is not { } p) return;
        Browser.Unencrypted.Add(A.Host(p.Url));
        OpenUrl("http://" + p.Url["https://".Length..]);
    }

    void Escape()
    {
        if (_full) LeaveFull();
        else if (_unsent is not null) KeepOpen();
        else if (Finder is not null) CloseFind();
        else if (Current is { Loading: true } t) t.StopLoading();
    }

    /// <summary>A page wants a window or tab of its own.</summary>
    public void OpenRequested(Tab from, NewWindow w, Action<Page?> answer)
    {
        if (w.Url.StartsWith("bebrow:", StringComparison.Ordinal)) { answer(null); return; }
        if (!w.ByPerson)
        {
            answer(null);
            Toast.Say($"{A.ShownHost(from.Host)} tried to open a window", "Open it", () => NewTab(w.Url, after: from), 8);
            return;
        }
        if (Browser.Settings.BlockingOn(from.Host) && Browser.Blocker.Blocks(w.Url, A.Host(w.Url), from.Host, Kind.Popup, from.Rules)) { answer(null); BlockedChanged(from); return; }
        if (App.Length > 0 && !w.Small) { answer(null); NewTab(w.Url); return; } // log-ins in small windows stay here
        var background = !w.Small && !Win.Shift && (Win.GetAsyncKeyState(0x11) < 0 || MiddleClicked());
        if (background && !Browser.Manager.RoomForOne())
        {
            answer(null);
            NewTab(w.Url, true, from);
            return;
        }
        var t = new Tab(Browser, this, Private);
        if (from is { Pinned: false, Group: { } its }) t.Group = its;
        Take(t, Tabs.Contains(from) ? PlaceAfter(from) : null);
        if (w.Small) // as log-ins with another account do
        {
            t.Opener = from;
            from.ChildrenOpen++;
        }
        if (from.Guest is { } app)
        {
            app.Adopt(t); // what a page of a connected app opens belongs to the app too, and is held to the same
            (t.GuestActs, t.GuestSaves, t.GuestAgrees, t.GuestRefused) = (from.GuestActs, from.GuestSaves, from.GuestAgrees, from.GuestRefused);
        }
        t.MakeFor(w.Url, answer);
        if (background)
        {
            Sync();
            Browser.Manager.Nudge();
        }
        else ShowTab(t);
        Browser.SaveSoon();
    }

    /// <summary>Was the middle button what opened this? Windows remembers a press since the last time it was asked.</summary>
    static bool MiddleClicked() => Win.GetAsyncKeyState(0x04) != 0;

    public void OnlyDownloaded(Tab t)
    {
        // The tab was opened for something that turned out to be a file. No page will come.
        t.Loading = false;
        Later.Run(() =>
        {
            if (t.InSide) { Sidebar.Closed(t); return; }
            if (!Tabs.Contains(t)) return;
            if (Tabs.Count == 1) NewTab();
            var url = t.Url;
            CloseTab(t);
            if (Closed.Count > 0 && Closed[^1].Data.Text("url") == url) Closed.RemoveAt(Closed.Count - 1);
        });
    }

    // -- closing the window ------------------------------------------------------------------------------------------------------------

    public void AskCloseWindow()
    {
        if (_closing) return;
        if (Browser.Expected) { _mayClose = false; return; }
        if (!_mayClose && Everything.Any(t => t.Page is not null && t.Level == Level.Live))
        {
            LookForUnsent(Everything, () => { _mayClose = true; AskCloseWindow(); });
            return;
        }
        _mayClose = false;
        if (Browser.Windows.Count == 1) DownloadsMayStop(() => Browser.WindowClosing(this)); else Browser.WindowClosing(this);
    }

    public void AskQuit() => BeforeClosing(() => Browser.Quit());

    /// <summary>Asks about typed text and running downloads, then goes on.</summary>
    public void BeforeClosing(Action go) => LookForUnsent([.. Browser.Tabs], () => DownloadsMayStop(go));

    void DownloadsMayStop(Action go)
    {
        var n = Browser.Downloads.Active.Count();
        if (n == 0) { go(); return; }
        Dialog.Ask(this, "Downloads are not finished", $"{n} {(n > 1 ? "downloads" : "download")} will stop if you close BeBrow.", "", [("Keep open", null), ("Close anyway", go)]);
    }

    /// <summary>Asks the live pages about typed text, then carries on closing or lets the person decide.</summary>
    void LookForUnsent(IReadOnlyList<Tab> tabs, Action go)
    {
        var live = tabs.Where(t => t.Page is not null && t.Level == Level.Live && t.Problem is null).ToList();
        var left = live.Count;
        if (left == 0) { go(); return; }
        var wishes = Browser.Wishes;
        foreach (var t in live)
            t.CheckUnsaved(_ =>
            {
                if (--left > 0) return;
                if (Browser.Wishes != wishes) return; // somebody opened a link meanwhile, so BeBrow is still wanted
                var unsent = live.Where(x => x is { Form: true, Page: not null, Level: Level.Live }).ToList();
                if (unsent.Count == 0) { go(); return; }
                GoToTab(unsent[0]);
                Dialog.Ask(unsent[0].Window, "Text not sent", unsent.Count == 1 ? "You typed something on this page that has not been sent." : $"You typed something on {unsent.Count} pages that has not been sent.",
                    "Your tabs come back next time. What you typed does not.", [("Keep open", null), ("Close anyway", go)]);
            });
    }

    /// <summary>Takes the window apart. The session was saved before.</summary>
    public void Dismantle()
    {
        if (_closing) return;
        _closing = true;
        var m = Browser.Manager;
        m.Measured -= Figures;
        m.Slept -= OnSlept;
        m.Quieted -= Quieted;
        Browser.Downloads.Changed -= DownloadsChanged;
        Browser.Downloads.Started -= DownloadStarted;
        Browser.Downloads.Finished -= DownloadFinished;
        Toast.Hide();
        Status.Hide();
        Finder?.Close();
        CloseFlyout();
        if (Hwnd != 0) Win.ShowWindow(Hwnd, 0);
        Sidebar.Dispose();
        foreach (var t in Tabs.ToArray()) t.Dispose();
        Tabs.Clear();
        Current = null;
        Close();
    }
}
