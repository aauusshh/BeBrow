using Bebrow.Kit;
using WebView2;
using A = Bebrow.Address;
using P = WebView2.COREWEBVIEW2_PERMISSION_KIND;

namespace Bebrow;

sealed unsafe partial class MainWindow
{
    // -- keyboard ----------------------------------------------------------------------------------------------------------

    /// <summary>Shortcuts that work wherever the keyboard is: in the page, the toolbar or a panel.</summary>
    public override bool Shortcut(int vk)
    {
        if (KeyNames.Of(vk, Win.Ctrl, Win.Alt, Win.Shift) is not { } keys) return false;
        if (Browser.KeysWanted is { } wanted)
        {
            if (Current is not { Internal: true }) Browser.KeysWanted = null; // the settings are gone
            else if (keys is "Esc" or "Tab" or "Shift+Tab") return false; // the page stops waiting
            else { Later.Run(() => wanted(keys)); return true; }
        }
        var run = keys is ['C', 't', 'r', 'l', '+', >= '1' and <= '9' and var n] ? () => Nth(n == '9' ? -1 : n - '1') : Browser.Keys.Of(keys) is { } id ? Command(id) : null;
        if (run is null) return false;
        // The engine waits for this answer while a key is pressed, so act after giving it.
        Later.Run(() => { if (Hwnd != 0) run(); });
        return true;
    }

    /// <summary>What a command does, by its name in shared/rules/keys.json. Null when it has nothing to do here, and then the page gets the keys.</summary>
    Action? Command(string id)
    {
        var t = Current;
        var s = Browser.Settings;
        return id switch
        {
            "new_tab" => () => NewTab(),
            "new_window" => () => Browser.NewWindow(),
            "private_window" => () => Browser.NewWindow(true),
            "close_tab" => () => { if (t is not null) AskClose(t); },
            "close_window" => AskCloseWindow,
            "reopen_tab" => Reopen,
            "next_tab" => () => StepTab(1),
            "previous_tab" => () => StepTab(-1),
            "tab_left" when t is not null => () => MoveTab(t, Tabs.IndexOf(t) - 1),
            "tab_right" when t is not null => () => MoveTab(t, Tabs.IndexOf(t) + 1),
            "search_tabs" => SearchTabs,
            "duplicate_tab" when t is { Blank: false } => () => ShowTab(RestoreTab(t.ToJson(), Tabs.IndexOf(t) + 1)),
            "pin_tab" when t is not null => () => Pin(t),
            "group_tab" when t is { Pinned: false, Blank: false } => () => EditGroup(NewGroup([t])),
            "mute_tab" => ToggleMute,
            "sleep_others" => SleepOthers,
            "costs" => () => ToggleCosts(),
            "address" => FocusAddress,
            "back" => GoBack,
            "forward" => GoForward,
            "home" => OpenUrlHome,
            "reload" => () => t?.Reload(),
            "reload_all" => () => t?.Reload(true),
            "find" => () => OpenFind(),
            "find_next" => () => { if (Finder is null) OpenFind(); else FindText(Finder.Box.Text, false, false); },
            "find_previous" => () => { if (Finder is null) OpenFind(); else FindText(Finder.Box.Text, true, false); },
            "zoom_in" => () => Zoom(1),
            "zoom_out" => () => Zoom(-1),
            "zoom_usual" => () => Zoom(0),
            "full_screen" => ToggleFull,
            "bookmark" => ToggleBookmark,
            "bookmark_all" => BookmarkAll,
            "read_later" when t is { Web: true } => () => ReadLater(t.Url, t.Label),
            "bookmarks" => () => OpenInternal("bookmarks"),
            "bookmarks_bar" => () => s["bookmarks_bar"] = !Marks.Wanted,
            "sidebar" when Sidebar.Can => () => Sidebar.Toggle(),
            "history" => () => OpenInternal("history"),
            "downloads" => () => ToggleDownloads(),
            "split" => ToggleSplit,
            "swap_sides" => SwapSides,
            "other_side" when Beside is { } other => () => { OtherHalf(other); FocusPage(); },
            "reader" => ToggleReader,
            "read_aloud" => ReadAloud,
            "headings" => Headings,
            "hints" => ShowHints,
            "caret" => ToggleCaret,
            "dark_pages" => () => s["dark_pages"] = !s.On("dark_pages"),
            "lite" => ToggleLite,
            "small_video" => SmallVideo,
            "video_faster" => () => VideoSpeed(1),
            "video_slower" => () => VideoSpeed(-1),
            "translate" when CanTranslate => Translate,
            "copy_clean" when t is { Web: true } => () => CopyClean(t.Url),
            "qr" when t is { Web: true } => ShowQr,
            "save" => SavePage,
            "save_pdf" => SavePdf,
            "save_picture" => SavePicture,
            "print" => PrintPage,
            "open_file" => OpenFile,
            "source" when t is { Web: true } => () => NewTab("view-source:" + t.Url, after: t),
            "tools" => DevTools,
            "clear" => () => OpenInternal("settings/clear"),
            "settings" => () => OpenInternal("settings"),
            "find_command" => FindCommand,
            "menu" => MainMenu,
            "next_part" => () => CycleFocus(false),
            "previous_part" => () => CycleFocus(true),
            "quit" => AskQuit,
            _ => null,
        };
    }

    /// <summary>Keys that BeBrow wants from the page only sometimes.</summary>
    public bool PageKey(int vk)
    {
        if (vk != 0x1B || Win.Shift || Win.Ctrl || Win.Alt) return false;
        if (_full && !_fullPage || _unsent is not null || Current is { Loading: true }) { Later.Run(Escape); return _full; }
        return false;
    }

    public override bool Key(int vk)
    {
        if (vk == 0x1B && !Win.Shift)
        {
            if (FocusElement is not null && FocusElement is not TextBox) { FocusPage(); return true; }
            Escape();
            return true;
        }
        return base.Key(vk);
    }

    /// <summary>F6 goes around: address, tabs, message, page. A question of a connected app comes first.</summary>
    void CycleFocus(bool back)
    {
        if (_full) { FocusAddress(); return; }
        if (Guests is { Card: not null, First: { } first } && !(FocusElement is { } here && Guests.All.Contains(here))) { Focus(first); return; }
        var places = new List<Element?> { Address.Box, Strip.For(Current!) };
        var mark = Marks.Visible ? Marks.Kids.FirstOrDefault(k => k is { Visible: true, Focusable: true }) : null;
        if (mark is not null) places.Insert(1, mark);
        if (Guests.First is { } guest) places.Add(guest);
        if (Info.Visible) places.Add(Info.Kids.FirstOrDefault(k => k is TextButton));
        if (Current is { Blank: false, Problem: null }) places.Add(null); // the page
        var side = Sidebar.Stop;
        if (side is not null) places.Add(side);
        var on = FocusElement;
        var now = Address.Box.HasFocus ? 0 : side is not null && (Sidebar.HasKeys || on is not null && Sidebar.Has(on)) ? places.Count - 1 : on is null ? places.IndexOf(null) : on is TabElement ? places.FindIndex(p => p is TabElement)
            : mark is not null && Marks.All.Contains(on) ? 1 : Guests.All.Contains(on) ? places.IndexOf(Guests.First) : Info.All.Contains(on) ? places.FindIndex(p => p is TextButton && p != mark && p != Guests.First) : 0;
        var to = places[(now + (back ? -1 : 1) + places.Count) % places.Count];
        if (to is TextBox) FocusAddress(); else if (to is null) FocusPage(); else if (to == side) Sidebar.TakeFocus(); else Focus(to);
    }

    void OpenUrlHome()
    {
        if (Current is { Blank: false }) NewTab();
    }

    // -- blocking and choices per site ---------------------------------------------------------------------------------------------

    void SyncShield()
    {
        if (Current is not { } t) return;
        var b = Address.Shield;
        var on = t.Web && Browser.Settings.BlockingOn(t.Host);
        (b.On, b.Count) = (on, on ? t.Blocked : 0);
        b.Name = !on ? $"Blocking is off on {Settings.SiteKey(t.Host)}" : t.Blocked == 0 ? "Ad and tracker blocking: nothing blocked here" : $"{t.Blocked} ads and trackers blocked on this page";
    }

    readonly HashSet<Tab> _blockedTabs = [];
    public void BlockedChanged(Tab t)
    {
        if (t != Current || !_blockedTabs.Add(t)) return;
        Later.After(200, () =>
        {
            _blockedTabs.Clear();
            if (Hwnd == 0 || _closing) return;
            SyncShield();
            Address.Place(Canvas, ((Element)Address).Box);
            Redraw(((Element)Address).Box);
        });
    }

    public void ShieldMenu()
    {
        if (Current is not { Web: true } t) return;
        var on = Browser.Settings.BlockingOn(t.Host);
        var items = new List<Item> { new(Address.Shield.Name) { Enabled = false } };
        items.AddRange(t.BlockedHosts.OrderByDescending(h => h.Value).Take(8).Select(h => new Item(h.Key, null, h.Value.ToString()) { Enabled = false }));
        items.Add(Item.Separator);
        items.Add(new(on ? $"Turn off on {Settings.SiteKey(t.Host)}" : $"Turn on for {Settings.SiteKey(t.Host)}", ToggleBlocking));
        items.Add(new("Blocking settings", () => OpenInternal("settings/privacy")));
        Menu.Under(Address.Shield, items, true);
    }

    public void ToggleBlocking()
    {
        var s = Browser.Settings;
        if (Current is not { Host.Length: > 0 } t) return;
        if (!s.On("blocking"))
        {
            s["blocking"] = true;
            s.SetSite(t.Host, "blocking", null);
        }
        else s.SetSite(t.Host, "blocking", s.BlockingOn(t.Host) ? false : null);
        var on = s.BlockingOn(t.Host);
        t.Reload(true); // past the cache, or scripts already in memory would run again unchecked
        Sync();
        Toast.Say($"Blocking is {(on ? "on" : "off")} for {Settings.SiteKey(t.Host)}", "Undo", ToggleBlocking);
    }

    static readonly Dictionary<P, string> Words = new()
    {
        [P.COREWEBVIEW2_PERMISSION_KIND_MICROPHONE] = "use your microphone", [P.COREWEBVIEW2_PERMISSION_KIND_CAMERA] = "use your camera", [P.COREWEBVIEW2_PERMISSION_KIND_GEOLOCATION] = "know your location",
        [P.COREWEBVIEW2_PERMISSION_KIND_NOTIFICATIONS] = "show notifications", [P.COREWEBVIEW2_PERMISSION_KIND_OTHER_SENSORS] = "read motion and light sensors", [P.COREWEBVIEW2_PERMISSION_KIND_CLIPBOARD_READ] = "read what you have copied",
        [P.COREWEBVIEW2_PERMISSION_KIND_MULTIPLE_AUTOMATIC_DOWNLOADS] = "download several files", [P.COREWEBVIEW2_PERMISSION_KIND_FILE_READ_WRITE] = "change files you choose", [P.COREWEBVIEW2_PERMISSION_KIND_LOCAL_FONTS] = "list the fonts on this computer",
        [P.COREWEBVIEW2_PERMISSION_KIND_MIDI_SYSTEM_EXCLUSIVE_MESSAGES] = "control your MIDI devices", [P.COREWEBVIEW2_PERMISSION_KIND_WINDOW_MANAGEMENT] = "place windows on all your screens", [P.COREWEBVIEW2_PERMISSION_KIND_PERSISTENT_STORAGE] = "keep data on this computer",
        [P.COREWEBVIEW2_PERMISSION_KIND_LOCAL_NETWORK] = "reach devices on your network", [P.COREWEBVIEW2_PERMISSION_KIND_LOOPBACK_NETWORK] = "reach other programs on this computer",
    };

    static string Word(P k) => Words.GetValueOrDefault(k, "use something this version of BeBrow does not know");

    public void SiteMenu()
    {
        if (Current is not { Web: true } t) return;
        var s = Browser.Settings;
        var host = Settings.SiteKey(t.Host);
        var items = new List<Item>
        {
            new(host) { Enabled = false },
            new(A.IsThisComputer(t.Host) ? "This page comes from this computer" : t.Url.StartsWith("https", StringComparison.Ordinal) ? "Connection is encrypted" : "Connection is not encrypted. Others could read or change it") { Enabled = false },
            Item.Separator,
        };
        void Switch(string text, bool on, string key, bool normal) => items.Add(new(text, () =>
        {
            s.SetSite(t.Host, key, !on == normal ? null : !on);
            if (key != "never_sleep") t.Reload(true);
            Sync();
        }) { Checked = on });
        Switch("Block ads and trackers", s.BlockingOn(t.Host), "blocking", s.On("blocking"));
        Switch("Allow JavaScript", s.JavaScriptOn(t.Host), "javascript", s.On("javascript"));
        Switch("Lite mode", s.LiteOn(t.Host), "lite", s.On("lite_mode"));
        Switch("Never put to sleep", s.Site(t.Host, "never_sleep") is true, "never_sleep", false);
        if (s.On("dark_pages")) Switch("Dark page", s.Site(t.Host, "dark") is not false, "dark", true);
        items.Add(Item.Separator);
        var given = Browser.GrantedTo(t.Origin, t.Private).ToList();
        foreach (var (kind, yes, always) in given)
            items.Add(new($"{(yes ? "May" : "May not")} {Word(kind)}{(always ? "" : " until you close BeBrow")}") { Sub = () => Answers(t, kind, yes, always) });
        items.Add(new(given.Count > 0 ? "Other permissions" : "Permissions") { Sub = () => [.. Common.Where(k => given.All(g => g.Kind != k)).Select(k => new Item(char.ToUpperInvariant(Word(k)[0]) + Word(k)[1..]) { Sub = () => Answers(t, k, null, false) })] });
        Menu.Under(Address.Site, items);
    }

    static readonly P[] Common = [P.COREWEBVIEW2_PERMISSION_KIND_CAMERA, P.COREWEBVIEW2_PERMISSION_KIND_MICROPHONE, P.COREWEBVIEW2_PERMISSION_KIND_GEOLOCATION, P.COREWEBVIEW2_PERMISSION_KIND_NOTIFICATIONS, P.COREWEBVIEW2_PERMISSION_KIND_CLIPBOARD_READ, P.COREWEBVIEW2_PERMISSION_KIND_MULTIPLE_AUTOMATIC_DOWNLOADS];

    /// <summary>The answers a site can have to one of its questions.</summary>
    List<Item> Answers(Tab t, P kind, bool? yes, bool always)
    {
        var o = t.Origin;
        var keep = !t.Private && Settings.MayKeep(o);
        void Set(bool? to, bool good)
        {
            if (to is { } sure) Browser.Grant(o, kind, sure, good); else Browser.Forget(o, kind);
            Toast.Say(to is null ? "This site will ask again" : "This counts from the next time the site asks. Reload the page if it already did.");
        }
        return
        [
            new("Ask", () => Set(null, false)) { Checked = yes is null }, new("Allow until BeBrow closes", () => Set(true, false)) { Checked = yes == true && !always }, new("Always allow", () => Set(true, true)) { Checked = yes == true && always, Enabled = keep },
            new("Block until BeBrow closes", () => Set(false, false)) { Checked = yes == false && !always }, new("Always block", () => Set(false, true)) { Checked = yes == false && always, Enabled = keep },
        ];
    }

    // -- questions from pages ---------------------------------------------------------------------------------------------------------

    /// <summary>What is asked in which bar.</summary>
    readonly Dictionary<InfoBar, Question> _asked = [];
    /// <summary>The question a page is asking right now. For the tests too.</summary>
    public Question? Pending => _asked.GetValueOrDefault(Info);

    public void Asked(Tab t) { if (t == Current) ShowQuestion(); else if (t.InSide) Sidebar.Question(); }

    void ShowQuestion()
    {
        if (_unsent is null) AskIn(Info, Current);
    }

    /// <summary>The first question of a tab, in the bar over its page.</summary>
    public void AskIn(InfoBar bar, Tab? tab)
    {
        if (tab is not { Questions: [var q, ..] } t)
        {
            if (_asked.Remove(bar)) bar.Hide();
            return;
        }
        if (_asked.GetValueOrDefault(bar) == q && bar.Visible) return;
        _asked[bar] = q;
        // Not kept in a private window, nor for a connection on which anybody could pose as the site.
        var keep = !t.Private && Settings.MayKeep(q.Origin) && Browser.RightName(q.Kind) is not null;
        void Answer(bool? yes, bool always = false)
        {
            if (t.Questions.Remove(q))
            {
                if (yes is { } sure) Browser.Grant(q.Origin, q.Kind, sure, always);
                q.Answer(yes ?? false);
            }
            if (bar == Info) ShowQuestion(); else Sidebar.Question();
        }
        void Block()
        {
            Answer(false);
            if (keep) Toast.Say("Blocked until you close BeBrow", "Always block", () => Browser.Grant(q.Origin, q.Kind, false, true), 8);
        }
        var what = $"{A.ShownHost(A.Host(q.Origin))} wants to {Word(q.Kind)}.";
        if (keep) bar.Ask(what, [("Block", Block), ("Allow this time", () => Answer(true)), ("Always allow", () => Answer(true, true))], () => Answer(null));
        else bar.Ask($"{what} Your answer lasts until you close BeBrow.", [("Block", Block), ("Allow", () => Answer(true))], () => Answer(null));
    }

    Action? _forgetOther;
    Tab? _otherFrom;

    /// <summary>Another page came into the tab. Questions of the one before go.</summary>
    public void PageLeft(Tab t)
    {
        if (t == _otherFrom) _forgetOther?.Invoke();
        if (t == Current) ShowQuestion(); else if (t == Sidebar.Shown) Sidebar.Question();
    }

    /// <summary>A link for another program, such as mailto:. Ask, because such links have been used for attacks.</summary>
    public void OtherProgram(Tab t, string url, Action<bool> answer)
    {
        if (t != Current && t != Sidebar.Shown) { answer(false); return; }
        var bar = t.InSide ? Sidebar.Panel.Ask : Info;
        var scheme = A.Split(url).Scheme;
        var what = Shell.OtherProgramFor(scheme) is { Length: > 0 } name ? name : $"another program for “{scheme}:” links";
        var host = A.ShownHost(t.Host);
        void Done(bool yes) { (_forgetOther, _otherFrom) = (null, null); bar.Hide(); answer(yes); if (t.InSide) Sidebar.Question(); else ShowQuestion(); }
        _forgetOther?.Invoke();
        (_forgetOther, _otherFrom) = (() => Done(false), t);
        bar.Ask($"{(host.Length > 0 ? host : "This page")} wants to open {what}: {(url.Length > 90 ? url[..90] + "…" : url)}", [("Cancel", () => Done(false)), ("Open", () => Done(true))], () => Done(false));
    }

    public void NoProgramFor(string scheme) => Toast.Say($"No program on this computer opens “{scheme}:” links");

    public Dialog? Asking { get; private set; }

    public void PageDialog(Tab t, DialogKind kind, string origin, string text, string preset, bool again, Action<bool, string, bool> answer)
    {
        // Not inside the engine's call, which waits for the window to answer.
        Later.Run(() =>
        {
            if (t.Gone || t.Page is null) { answer(kind == DialogKind.Leave, "", false); return; }
            GoToTab(t);
            var host = A.ShownHost(A.Host(origin));
            if (host.Length == 0) host = "This page";
            var leaving = kind == DialogKind.Leave;
            var d = new Dialog(this, leaving ? "Leave this page?" : $"Message from {host}");
            Asking = d;
            d.Text(leaving ? "This page may lose what you have not saved." : $"{host} says", leaving ? Font.LargeStrong : null, 0, !leaving);
            if (!leaving) d.Text(text.Length > 1500 ? text[..1500] + "…" : text);
            var box = kind == DialogKind.Prompt ? d.Put(new TextBox("Answer") { Text = preset }, 12) : null;
            var silence = again && !leaving ? d.Put(new CheckBox("No more messages from this page", false), 14) : null;
            var done = false;
            void Done(bool ok)
            {
                if (done) return;
                done = true;
                var said = box?.Text ?? "";
                Asking = null;
                d.Close();
                answer(ok, said, silence?.Checked == true);
            }
            d.Dismissed = () => Done(kind == DialogKind.Alert);
            if (kind != DialogKind.Alert) d.Button(leaving ? "Stay" : "Cancel", () => Done(false));
            d.Button(leaving ? "Leave" : "OK", () => Done(true), true);
            if (box is not null) box.Entered = () => Done(true);
            d.Show();
        });
    }

    /// <summary>For servers that ask for a name and password themselves, such as routers and test sites. What is typed
    /// goes to the engine for this request and is kept nowhere.</summary>
    public void SignIn(Tab t, string url, string challenge, Action<string?, string> answer) => Later.Run(() =>
    {
        if (t.Gone) { answer(null, ""); return; }
        GoToTab(t);
        var d = new Dialog(this, "Log in") { WidthAt100 = 400 };
        Asking = d;
        var host = A.ShownHost(A.Host(url));
        d.Text($"{host} asks for a name and password.", Font.LargeStrong, 0);
        var realm = challenge.IndexOf("realm=\"", StringComparison.OrdinalIgnoreCase) is >= 0 and var i ? challenge[(i + 7)..].Split('"')[0] : "";
        if (realm.Length > 0) d.Text($"It calls this area “{(realm.Length > 80 ? realm[..80] : realm)}”.", soft: true);
        if (!url.StartsWith("https", StringComparison.Ordinal) && !A.IsThisComputer(A.Host(url))) d.Text("This connection is not encrypted. Others on the network could read what you type.").Color = p => p.Danger;
        d.Text("Name", null, 14);
        var name = d.Put(new TextBox("Name"), 4);
        d.Text("Password", null, 10);
        var word = d.Put(new TextBox("Password") { Password = true }, 4);
        var done = false;
        void Done(bool ok)
        {
            if (done) return;
            done = true;
            var (n, w) = (name.Text, word.Text);
            Asking = null;
            d.Close();
            answer(ok ? n : null, w);
        }
        d.Dismissed = () => Done(false);
        d.Button("Cancel", () => Done(false));
        d.Button("Log in", () => Done(true), true);
        name.Entered = word.Entered = () => Done(true);
        d.Show();
    });

    /// <summary>The engine can keep passwords. It does nothing until the person has said yes once.</summary>
    void OfferPasswords(Tab t)
    {
        var s = Browser.Settings;
        if (s.On("asked_passwords") || s.On("save_passwords") || t != Current || Info.Visible) return;
        t.CheckUnsaved(_ =>
        {
            if (!t.PasswordSeen || t != Current || Info.Visible || s.On("asked_passwords")) return;
            void Set(bool on) { s["asked_passwords"] = true; s["save_passwords"] = on; Info.Hide(); }
            Info.Ask("BeBrow can offer to save passwords. They are kept on this computer, encrypted for your Windows account, by the WebView2 Runtime.", [("Not now", () => Set(false)), ("Offer to save", () => Set(true))], () => Set(false));
        });
    }

    public void Unresponsive(Tab t)
    {
        var bar = t.InSide ? Sidebar.Panel.Ask : Info;
        if (t != Current && t != Sidebar.Shown || bar.Visible) return;
        bar.Ask("This page is not responding.", [("Wait", bar.Hide), (t.InSide ? "Close it" : "Close tab", () => { bar.Hide(); CloseTab(t); })], bar.Hide);
    }

    public void LinkHovered(Tab t, string text) { if (t == Current || t == Sidebar.Shown) Status.Show(text); }

    // -- find, zoom, reader, print --------------------------------------------------------------------------------------------------------

    /// <summary>The tab that the find bar is about.</summary>
    public Tab? Sought { get; private set; }

    public void OpenFind(Tab? inSide = null)
    {
        var t = inSide ?? Current;
        if (t is not { Page: { Gone: false }, Problem: null }) return;
        if (Finder is not null && Sought != t) CloseFind(false);
        Sought = t;
        if (Finder is not null) { Finder.Focus(Finder.Box); Finder.Box.SelectAll(); return; }
        Finder = new(this, _lastFind);
    }

    string _lastFind = "";

    public void FindText(string text, bool back, bool fresh)
    {
        _lastFind = text;
        if (fresh) Sought?.Page?.StopFind();
        Sought?.Page?.Find(text, back);
    }

    public void Found(Tab t, int which, int of) { if (t == Sought) Finder?.Result(which, of); }

    public void CloseFind(bool focus = true)
    {
        if (Finder is null) return;
        Sought?.Page?.StopFind();
        var f = Finder;
        Finder = null;
        f.Close();
        if (focus) { if (Sought is { InSide: true }) Sidebar.TakeFocus(); else FocusPage(); }
        Sought = null;
    }

    static readonly double[] Zooms = [0.25, 0.33, 0.5, 0.67, 0.75, 0.8, 0.9, 1, 1.1, 1.25, 1.5, 1.75, 2, 2.5, 3, 4, 5];

    public void Zoom(int step) => Zoom(Current, step);

    public void Zoom(Tab? of, int step)
    {
        if (of is not { Page: { } p } t) return;
        var now = p.Zoom;
        t.Zoom(step == 0 ? t.UsualZoom : step > 0 ? Zooms.FirstOrDefault(z => z > now + .01, now) : Zooms.LastOrDefault(z => z < now - .01, now));
    }

    public void Zoomed(Tab t, double z) { if (t == Current || t == Sidebar.Shown) Toast.Say($"Zoom {z * 100:0}%", Math.Abs(z - t.UsualZoom) < 0.005 ? "" : "Reset", () => Zoom(t, 0), 2); }

    void ToggleReader() => Current?.ToggleReader(() => Toast.Say("No article was found on this page"));
    void ToggleMute() => Current?.Mute(!Current.Muted);

    public void ToggleBookmark()
    {
        if (Current is not { Web: true } t) return;
        var lib = Browser.Library;
        if (lib.IsBookmarked(t.Url))
        {
            RemoveBookmark(t.Url);
            return;
        }
        if (!lib.AddBookmark(t.Url, t.Label)) return;
        var url = t.Url;
        Toast.Say("Bookmark added", "Edit…", () => EditBookmark.Ask(this, url), 6);
        Browser.MarksChanged();
    }

    /// <summary>With a way back: name, folder and place are kept until the message has gone.</summary>
    public void RemoveBookmark(string url)
    {
        var lib = Browser.Library;
        if (lib.Bookmark(url) is not { } was) return;
        var order = lib.BookmarksInOrder().Select(e => e.Url).ToList();
        if (!lib.RemoveBookmark(url)) return;
        Toast.Say("Bookmark removed", "Undo", () =>
        {
            if (lib.AddBookmark(url, was.Title, was.Folder)) lib.OrderBookmarks(order);
            Browser.MarksChanged();
        });
        Browser.MarksChanged();
    }

    public void MarksChanged()
    {
        if (Marks.Wanted) Marks.Refresh();
        Sidebar.MarksChanged();
        _starFor = "";
        RefreshStar();
        Redraw(_bar.Box);
    }

    string _starFor = "";
    void RefreshStar()
    {
        var url = Current is { Web: true } t && IsSettled ? t.Url : "";
        _starFor = url;
        var on = url.Length > 0 && Browser.Library.IsBookmarked(url);
        var s = Address.Star;
        (s.Icon, s.Name) = on ? ("star-on", "Remove bookmark") : ("star", "Bookmark this page");
        s.Color = on ? p => p.Accent : p => p.Soft;
    }

    void PrintPage() => Current?.Page?.Print();

    void SavePdf()
    {
        if (Current is not { Page: { } p } t) return;
        var to = Shell.AskSave(Hwnd, "Save as PDF", Browser.Downloads.Folder, Downloads.SafeName(t.Label) + ".pdf", ("PDF", "*.pdf"));
        if (to is not null) p.SavePdf(to, ok => Toast.Say(ok ? $"Saved {Path.GetFileName(to)}" : "The PDF could not be saved", ok ? "Show in folder" : "", () => Shell.ShowInFolder(to)));
    }

    void SavePage() => Current?.Page?.SaveAs(ok => { });

    void OpenFile()
    {
        if (Shell.AskOpen(Hwnd, "Open file") is { } path) OpenUrl(new Uri(path).AbsoluteUri, Current is not { Blank: true });
    }

    void DevTools() => DevTools(Current);

    public void DevTools(Tab? of)
    {
        if (of is not { Page: { } p } t) return;
        t.Tools = true;
        p.DevTools();
    }

    // -- full screen ----------------------------------------------------------------------------------------------------------------------------

    public bool IsFull => _full;

    void SetFull(bool on)
    {
        if (on == _full) return;
        if (on)
        {
            var p = new Win.Placement { Length = (uint)sizeof(Win.Placement) };
            Win.GetWindowPlacement(Hwnd, &p);
            _before = p;
            _full = true;
            CloseFlyout();
            if (Address.Box.HasFocus || FocusElement is not null) FocusPage();
            var r = Outside;
            var info = new Win.MonitorInfo { Size = (uint)sizeof(Win.MonitorInfo) };
            Win.GetMonitorInfoW(Win.MonitorFromRect(&r, 2), &info);
            Win.SetWindowLongPtrW(Hwnd, -16, unchecked((nint)(Win.WsPopup | Win.WsVisible | Win.WsClipChildren)));
            Win.SetWindowPos(Hwnd, 0, info.Screen.Left, info.Screen.Top, info.Screen.Width, info.Screen.Height, 0x24);
        }
        else
        {
            _full = false;
            Win.SetWindowLongPtrW(Hwnd, -16, unchecked((nint)(Win.WsOverlapped | Win.WsVisible | Win.WsClipChildren)));
            var p = _before;
            Win.SetWindowPlacement(Hwnd, &p);
            Win.SetWindowPos(Hwnd, 0, 0, 0, 0, 0, 0x27);
        }
        Arrange();
    }

    public void PageFullScreen(Tab t, bool on)
    {
        if (t.InSide)
        {
            if (on && t != Sidebar.Shown || on == Sidebar.Full) return;
            Sidebar.SetFull(on);
            SetFull(on);
            foreach (var x in Everything) x.ShowPage();
            if (on) Toast.Say("Press Esc to leave full screen", seconds: 3); else Toast.Hide();
            return;
        }
        if (t != Current && on) { if (t != Beside) return; OtherHalf(t); }
        var beside = Beside ?? (_fullPage ? Current?.Partner : null);
        _fullPage = on;
        if (beside?.Page is { Gone: false } other) { if (on) other.Visible = false; else beside.ShowPage(); }
        SetFull(on);
        if (on) Toast.Say("Press Esc to leave full screen", seconds: 3); else Toast.Hide();
    }

    public void LeaveFull()
    {
        Toast.Hide(); // it says how to leave
        if (Sidebar.Full && Sidebar.Shown is { } side)
        {
            side.Page?.Run("document.exitFullscreen&&document.fullscreenElement&&document.exitFullscreen()");
            PageFullScreen(side, false);
            return;
        }
        if (_fullPage)
        {
            _fullPage = false;
            Current?.Page?.Run("document.exitFullscreen&&document.fullscreenElement&&document.exitFullscreen()");
        }
        SetFull(false);
    }

    void ToggleFull()
    {
        if (_full) LeaveFull();
        else
        {
            SetFull(true);
            Toast.Say("Press F11 to leave full screen", seconds: 3);
        }
    }

    // -- panels and figures ------------------------------------------------------------------------------------------------------------------------

    void Open(Func<Flyout> make, Type kind)
    {
        var again = Panel?.GetType() == kind;
        CloseFlyout();
        if (!again) Panel = make();
    }

    public void ToggleCosts() { if (!_full) Open(() => new CostFlyout(this, _meter), typeof(CostFlyout)); }
    public void ToggleDownloads() { if (!_full) Open(() => new DownloadsFlyout(this, _down), typeof(DownloadsFlyout)); }
    public void SearchTabs() { if (!_full) Open(() => new TabSearch(this, Strip.AllButton.Visible ? Strip.AllButton : _menu), typeof(TabSearch)); }

    public void CloseFlyout()
    {
        var p = Panel;
        Panel = null;
        p?.Close();
    }

    public void FlyoutClosed(Flyout f) { if (Panel == f) Panel = null; Later.Run(() => { if (Hwnd == 0) return; Win.DefWindowProcW(Hwnd, 0x0086, Lit ? 1u : 0, -1); Redraw(); }); }

    void Figures()
    {
        var total = Browser.Manager.Snapshot.Total;
        if (total > 0)
        {
            var was = _meter.Figure.Length;
            _meter.Show(A.Bytes(total));
            if (was != _meter.Figure.Length) Arrange();
        }
        (Panel as CostFlyout)?.Refresh();
        if (NewPage.Visible) NewPage.Refresh(false);
        Strip.Update();
        Sidebar.Refresh();
    }

    void OnSlept(Tab t)
    {
        (Panel as CostFlyout)?.Refresh();
        Strip.Update();
        if (t.InSide) Sidebar.Refresh();
    }

    void Quieted(Tab t)
    {
        if (!Everything.Contains(t) || t.Host.Length == 0) return;
        var name = t.Label.Length > 40 ? t.Label[..40] + "…" : t.Label;
        Toast.Say($"Paused {name}: it kept the processor busy", $"Always let {Settings.SiteKey(t.Host)} run", () =>
        {
            Browser.Settings.SetSite(t.Host, "never_sleep", true);
            if (t.Level == Level.Frozen) t.Wake();
        }, 9);
    }

    void DownloadStarted(Download d)
    {
        if (Active || Browser.Windows[0] == this) Toast.Say($"Downloading {d.Name}", "Show", () => { if (Panel is not DownloadsFlyout) ToggleDownloads(); });
    }

    void DownloadFinished(Download d)
    {
        if (Active || Browser.Windows[0] == this) Toast.Say($"{d.Name} has finished", "Show in folder", () => Shell.ShowInFolder(d.Path));
    }

    void DownloadsChanged()
    {
        var busy = Browser.Downloads.Active.Any();
        _down.Color = busy ? p => p.Accent : null;
        _down.Name = busy ? "Downloads, in progress" : "Downloads";
        Redraw(_down.Box);
        (Panel as DownloadsFlyout)?.Refresh();
        Browser.Pages.Push("downloads");
    }

    /// <summary>Opens a finished download. One that can run something is asked about first.</summary>
    public void OpenDownload(Download d)
    {
        if (!d.Exists) return;
        if (d.Path.EndsWith(".crx", StringComparison.OrdinalIgnoreCase)) { Browser.Extensions.AddFile(this, d.Path); return; }
        if (!d.RunsCode) { Win.Open(d.Path); return; }
        Dialog.Ask(this, "Open this file?", $"{d.Name} can run a program.", $"It came from {A.ShownHost(A.Host(d.Url))}. Open it only if you know who made it and expected to get it.", [("Cancel", null), ("Open", () => Win.Open(d.Path))]);
    }

    public void DownloadMenu(Download d, Point at)
    {
        var l = Browser.Downloads;
        Menu.Show(this, [
            new("Open", () => OpenDownload(d)) { Enabled = d.Exists }, new("Show in folder", () => Shell.ShowInFolder(d.Path)) { Enabled = d.Exists }, new("Copy address", () => Win.Copy(Hwnd, d.Url)), new("Download again", () => NewTab(d.Url)) { Enabled = !d.Active },
            Item.Separator, new("Remove from list", () => l.Forget(d)) { Enabled = !d.Active },
        ], at);
    }

    // -- menus ------------------------------------------------------------------------------------------------------------------------------------------

    void TrailMenu(bool back)
    {
        if (Current is not { } t) return;
        var (all, at) = t.Trail();
        var list = back ? Enumerable.Range(0, at).Reverse() : Enumerable.Range(at + 1, all.Count - at - 1);
        var items = list.Take(15).Select(i => new Item(Short(all[i].Title.Length > 0 ? all[i].Title : A.Display(all[i].Url), 60), () => t.JumpTo(i))).ToList();
        if (items.Count == 0) return;
        items.Add(Item.Separator);
        items.Add(new("Show all history", () => OpenInternal("history")));
        Menu.Under(back ? _back : _forward, items);
    }

    static string Short(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";

    public void TabMenu(Tab t, Point at)
    {
        var s = Browser.Settings;
        var i = Tabs.IndexOf(t);
        var w = t.Window;
        var after = w.Tabs.Skip(w.Tabs.IndexOf(t) + 1).ToList();
        var items = new List<Item>
        {
            new("Reload", () => t.Reload(), "Ctrl+R") { Enabled = !t.Blank },
            new("Duplicate", () => w.ShowTab(w.RestoreTab(t.ToJson(), w.Tabs.IndexOf(t) + 1))) { Enabled = !t.Blank },
            new(t.Pinned ? "Unpin" : "Pin", () => w.Pin(t)),
        };
        if (!t.Pinned) items.Add(new("Group") { Sub = () => w.GroupItems(t) });
        if (t.Partner is not null) items.Add(new("One page again", () => { w.ShowTab(t); w.EndSplit(); }));
        else if (w.Current is { Blank: false } front && front != t && !t.Blank) items.Add(new("Show beside the tab in front", () => w.ShowBeside(t)));
        if (t.Page is not null && t.Awake) items.Add(new(t.Muted ? "Unmute" : "Mute", () => t.Mute(!t.Muted), "Ctrl+M"));
        items.Add(Item.Separator);
        if (t.Awake && !t.Visible && !t.Blank) items.Add(new("Put to sleep now", () => w.SleepOne(t)));
        if (t.Host.Length > 0)
        {
            var never = s.Site(t.Host, "never_sleep") is true;
            if (t.Web && w.Sidebar.Can) items.Add(new("Add to the sidebar", () => w.Sidebar.Add(t.Url)));
            items.Add(new($"Never put {Settings.SiteKey(t.Host)} to sleep", () => s.SetSite(t.Host, "never_sleep", never ? null : true)) { Checked = never });
            items.Add(Item.Separator);
        }
        items.Add(new("Move to new window", () => w.MoveOut(t)) { Enabled = w.Tabs.Count > 1 });
        items.Add(new("Close tabs after this one", () => w.CloseThese(after)) { Enabled = after.Any(x => !x.Pinned) });
        items.Add(new("Close other tabs", () => w.CloseThese(w.Tabs.Where(x => x != t))) { Enabled = w.Tabs.Count > 1 });
        items.Add(new("Close", () => w.AskClose(t), "Ctrl+W"));
        Menu.Show(this, items, at);
    }

    /// <summary>The last menu request, for the tests.</summary>
    public MenuRequest? LastMenu { get; private set; }

    public void PageMenu(Tab t, MenuRequest r)
    {
        LastMenu = r;
        if (t.Page is not { } page) { r.Nothing(); return; }
        var items = new List<Item>();
        var did = false;
        void Do(int id) { did = true; r.Do(id); }
        Item? Own(string name, string text, string keys = "") => r.Commands.TryGetValue(name, out var c) ? new(text, () => Do(c.Id), keys) { Enabled = c.Enabled } : null;
        void Add(Item? i) { if (i is not null) items.Add(i); }
        void Rule() { if (items.Count > 0 && !items[^1].Line) items.Add(Item.Separator); }

        // The engine marks the misspelled word and leaves room for suggestions, but does not say which. Windows knows them too.
        if (r.Misspelled)
        {
            var word = r.Selection.Trim();
            foreach (var better in Spelling.For(word)) items.Add(new(better, () => t.Page?.Command("Input.insertText", $"{{\"text\":{Json.Quote(better)}}}")));
            if (word.Length > 0) items.Add(new("Add to dictionary", () => Spelling.Learn(word)));
            Rule();
        }
        if (r.Link.Length > 0 && !r.Link.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase))
        {
            items.Add(new("Open link in new tab", () => NewTab(r.Link, true, t)));
            items.Add(new("Open link in new window", () => Browser.NewWindow(Private, [r.Link])));
            if (!Private) items.Add(new("Open link in private window", () => Browser.NewWindow(true, [r.Link])));
            if (r.Link.StartsWith("http", StringComparison.Ordinal))
            {
                items.Add(new("Open link beside this page", () => { if (t == Current) OpenBeside(r.Link); }) { Enabled = Beside is null });
                items.Add(new("Keep link for later", () => ReadLater(r.Link, r.LinkText)));
            }
            items.Add(new("Copy link", () => Win.Copy(Hwnd, r.Link)));
            if (CleanLink.Of(r.Link) != r.Link) items.Add(new("Copy link without tracking", () => CopyClean(r.Link)));
            Add(Own("saveLinkAs", "Save link as…"));
            Rule();
        }
        if (r.IsPicture)
        {
            if (r.Picture.StartsWith("http", StringComparison.Ordinal)) items.Add(new("Open picture in new tab", () => NewTab(r.Picture, true, t)));
            Add(Own("saveImageAs", "Save picture as…"));
            Add(Own("copyImage", "Copy picture"));
            if (r.Picture.StartsWith("http", StringComparison.Ordinal)) items.Add(new("Copy picture address", () => Win.Copy(Hwnd, r.Picture)));
            Rule();
        }
        if (r.IsMedia)
        {
            Add(Own("saveMediaAs", "Save as…"));
            Add(Own("pictureInPicture", "Video in a small window"));
            Rule();
        }
        if (r.Editable)
        {
            foreach (var (name, text, keys) in ((string, string, string)[])[("undo", "Undo", "Ctrl+Z"), ("redo", "Redo", "Ctrl+Y"), ("cut", "Cut", "Ctrl+X"), ("copy", "Copy", "Ctrl+C"), ("paste", "Paste", "Ctrl+V"), ("pasteAndMatchStyle", "Paste as plain text", "Ctrl+Shift+V"), ("selectAll", "Select all", "Ctrl+A")]) Add(Own(name, text, keys));
            Rule();
        }
        else if (r.Selection.Trim().Length > 0)
        {
            var text = r.Selection.Trim();
            Add(Own("copy", "Copy", "Ctrl+C"));
            items.Add(new($"Search for “{Short(text.ReplaceLineEndings(" "), 28)}”", () => NewTab(Browser.Settings.SearchUrl.Replace("%s", Uri.EscapeDataString(text.Length > 500 ? text[..500] : text)), after: t)));
            Rule();
        }
        if (r.Link.Length == 0 && !r.IsPicture && !r.IsMedia && !r.Editable && r.Selection.Trim().Length == 0)
        {
            items.Add(new("Back", t.Back, "Alt+Left") { Enabled = t.CanBack });
            items.Add(new("Forward", t.Forward, "Alt+Right") { Enabled = t.CanForward });
            items.Add(new("Reload", () => t.Reload(), "Ctrl+R"));
            Rule();
            if (t.InSide && Sidebar.For(t) is { } its) { items.Add(new("Go on in a tab", () => Sidebar.ToTab(its))); Rule(); }
            else if (!t.Internal)
            {
                items.Add(new(t.Reader ? "Leave reader view" : "Reader view", ToggleReader, "F9"));
                items.Add(new(t.Aloud ? "Stop reading aloud" : "Read aloud", ReadAloud, "Ctrl+Shift+U"));
                items.Add(new("Translate with Google", Translate) { Enabled = CanTranslate });
                items.Add(new("Hide something on this page…", HideSomething));
                items.Add(new("Save page as…", SavePage, "Ctrl+S"));
                items.Add(new("Save as PDF…", SavePdf));
                items.Add(new("Save as picture…", SavePicture));
                items.Add(new("Print…", PrintPage, "Ctrl+P"));
                items.Add(new("View source", () => NewTab("view-source:" + t.Url, after: t), "Ctrl+U"));
                Rule();
            }
        }
        foreach (var (id, label) in r.Extensions) items.Add(new(label, () => Do(id)));
        if (r.Extensions.Count > 0) Rule();
        if (!t.Internal) items.Add(Own("inspectElement", "Inspect") ?? new("Inspect", () => DevTools(t), "F12"));
        while (items.Count > 0 && items[^1].Line) items.RemoveAt(items.Count - 1);
        if (items.Count == 0) { r.Nothing(); return; }
        // The place is given in the page's own pixels, which are the window's.
        var box = t.InSide ? Sidebar.PageBox : Half(t);
        var at = ToScreen(box.Left + r.X, box.Top + r.Y);
        Later.Run(() => Menu.Show(this, items, at, closed: () => Later.After(50, () => { if (!did) r.Nothing(); })));
    }

    public void MainMenu() { if (!_full) Menu.Under(_menu, MainItems(), true); }

    /// <summary>All commands in one list to search, those with a menu of their own written out.</summary>
    public void FindCommand()
    {
        if (_full) return;
        Open(() => new CommandSearch(this, _menu, Commands()), typeof(CommandSearch));
    }

    public List<Item> Commands()
    {
        var t = Current;
        List<Item> all =
        [
            new("Go to the address field", FocusAddress, "Ctrl+L"), new("Next tab", () => StepTab(1), "Ctrl+Tab"), new("Previous tab", () => StepTab(-1), "Ctrl+Shift+Tab"), new("Last tab", () => Nth(-1), "Ctrl+9"),
            new("Close tab", () => { if (t is not null) AskClose(t); }, "Ctrl+W"), new("Reopen closed tab", Reopen, "Ctrl+Shift+T") { Enabled = Closed.Count > 0 }, new("Close window", AskCloseWindow, "Ctrl+Shift+W"),
            new("Back", GoBack, "Alt+Left") { Enabled = t?.CanBack == true }, new("Forward", GoForward, "Alt+Right") { Enabled = t?.CanForward == true }, new("Reload", () => t?.Reload(), "Ctrl+R") { Enabled = t is { Blank: false } },
            new("Reload without the cache", () => t?.Reload(true), "Ctrl+Shift+R") { Enabled = t is { Blank: false } }, new("Bookmark this page", ToggleBookmark, "Ctrl+D") { Enabled = t is { Web: true } },
            new("Zoom in", () => Zoom(1), "Ctrl++") { Enabled = Live }, new("Zoom out", () => Zoom(-1), "Ctrl+-") { Enabled = Live }, new("Usual zoom", () => Zoom(0), "Ctrl+0") { Enabled = Live },
            new("What tabs cost", ToggleCosts, "Shift+Esc"), new("Mute or unmute this tab", ToggleMute, "Ctrl+M") { Enabled = Live }, new("Open file", OpenFile, "Ctrl+O"), new("Clear browsing data", () => OpenInternal("settings/clear"), "Ctrl+Shift+Delete"),
            new("Open or close the panel of the sidebar", Sidebar.Toggle, "Ctrl+Shift+K") { Enabled = Sidebar.Can },
            new("Move to the next part of the window", () => CycleFocus(false), "F6"),
        ];
        void Add(List<Item> items, string before)
        {
            foreach (var i in items)
            {
                if (i.Line || i.Changing || !i.Enabled || i.Row is not null) continue;
                if (i.Sub is { } sub) Add(sub(), i.Text);
                else if (before is "Profiles" && i.Icon is "person") all.Add(new("Profile: " + i.Text, i.Run!) { Checked = i.Checked });
                else if (i.Run is not null && all.All(x => x.Text != i.Text)) all.Add(before is "Show" ? new($"Show {char.ToLowerInvariant(i.Text[0])}{i.Text[1..]}", i.Run, i.Keys) { Checked = i.Checked } : i);
            }
        }
        Add(MainItems(), "");
        foreach (var (key, name) in ((string, string)[])[("general", "General"), ("tabs", "Tabs and memory"), ("reading", "Reading and seeing"), ("privacy", "Privacy and protection"), ("passwords", "Passwords and forms"), ("extensions", "Extensions"), ("connect", "Connected apps"), ("sites", "Sites"), ("computers", "Several computers"), ("keyboard", "Keyboard"), ("about", "About")])
            all.Add(new($"Settings: {name}", () => OpenInternal("settings/" + key)));
        return [.. all.Where(i => i.Enabled).OrderBy(i => i.Text, StringComparer.CurrentCultureIgnoreCase)];
    }

    List<Item> MainItems()
    {
        var s = Browser.Settings;
        var t = Current;
        var live = t is { Page: { Gone: false }, Problem: null };
        var doubles = Doubles.Count;
        var items = new List<Item>
        {
            new("New tab", () => NewTab(), "Ctrl+T"), new("New window", () => Browser.NewWindow(), "Ctrl+N"), new("New private window", () => Browser.NewWindow(true), "Ctrl+Shift+N"),
            new("Profiles") { Sub = () => Profiles.Items(this) },
            Item.Separator,
            new("Search open tabs", SearchTabs, "Ctrl+Shift+A"), new("Sleep all other tabs", SleepOthers, "Ctrl+Shift+S") { Enabled = Browser.Tabs.Any(x => x.Awake && !x.Visible && !x.Blank) },
            new("Tidy up tabs") { Sub = () => [
                new("Put the same sites together", SameSitesTogether) { Enabled = Mixed }, new("Make groups of the same sites", GroupSites),
                new(doubles > 1 ? $"Close {doubles} duplicates" : "Close duplicates", CloseDoubles) { Enabled = doubles > 0 },
                new("Bookmark all tabs", BookmarkAll, "Ctrl+Shift+D") { Enabled = Tabs.Any(x => x.Web) }] },
            new("Side by side") { Sub = SplitItems },
            Item.Separator,
            new("Bookmarks", () => OpenInternal("bookmarks"), "Ctrl+B"), new("History", () => OpenInternal("history"), "Ctrl+H"), new("Downloads", () => OpenInternal("downloads"), "Ctrl+J"),
            new("Read later") { Sub = LaterItems, Changing = true },
            new("Recently closed") { Sub = ClosedOnes, Changing = true },
            new("Other computers") { Sub = ComputerItems, Changing = true },
            Item.Separator,
            new("") { Row = () => new ZoomRow(this) },
            new("Find in page", () => OpenFind(), "Ctrl+F") { Enabled = live },
            new("Print…", PrintPage, "Ctrl+P") { Enabled = live },
            new("This page") { Enabled = live, Sub = () => [
                new(t!.Reader ? "Leave reader view" : "Reader view", ToggleReader, "F9"), new("Translate with Google", Translate) { Enabled = CanTranslate }, new("Video in a small window", SmallVideo), new("Speed of the video") { Sub = SpeedItems },
                new("Hide something on this page…", HideSomething) { Enabled = t.Web },
                Item.Separator,
                new("Copy address without tracking", () => CopyClean(t.Url)) { Enabled = t.Web }, new("QR code for a phone", ShowQr) { Enabled = t.Web }, new("Keep for later", () => ReadLater(t.Url, t.Label), "Ctrl+Shift+E") { Enabled = t.Web },
                new("Add to the sidebar", () => Sidebar.Add(t.Url)) { Enabled = t.Web && Sidebar.Can },
                new("Make it a window of its own…", () => SiteApp.Ask(this)) { Enabled = t.Web && !Private }, new("Open in another browser") { Enabled = t.Web, Changing = true, Sub = () => OtherBrowsersMenu(t.Url) },
                Item.Separator,
                new("Save page as…", SavePage, "Ctrl+S"), new("Save as PDF…", SavePdf), new("Save as picture…", SavePicture), new("View source", () => NewTab("view-source:" + t.Url, after: t), "Ctrl+U"), new("Developer tools", DevTools, "F12")] },
            Item.Separator,
            new("Read and move about") { Enabled = live, Sub = () => [
                new(t!.Aloud ? "Stop reading aloud" : "Read aloud", ReadAloud, "Ctrl+Shift+U"), new("Headings of this page…", Headings, "Ctrl+Shift+H"), new("Letters on links and buttons", ShowHints, "Ctrl+Shift+L"),
                new("Text cursor", ToggleCaret, "F7") { Checked = t.Caret }, Item.Separator, new("Reading and seeing settings", () => OpenInternal("settings/reading"))] },
            new("Show") { Sub = () => [
                new("Bookmarks bar", () => s["bookmarks_bar"] = !Marks.Wanted, "Ctrl+Shift+B") { Checked = Marks.Wanted },
                new("Sidebar", () => s["sidebar"] = Sidebar.Mode == "always" ? "never" : "always") { Checked = Sidebar.Mode == "always" },
                new("Tabs down the side", () => s["tab_layout"] = Strip.Side ? "top" : "side") { Checked = Strip.Side },
                new("What each tab costs", () => s["show_tab_cost"] = !Strip.ShowCost) { Checked = Strip.ShowCost },
                new("Full screen", ToggleFull, "F11")] },
            new("Lite mode", ToggleLite) { Checked = s.On("lite_mode") },
            new("Extensions", () => OpenInternal("settings/extensions")),
            new(s.On("connect_on") ? "Connected apps" : "Connect an AI app…", () => OpenInternal("settings/connect")),
            new("Settings", () => OpenInternal("settings"), "Ctrl+,"),
            new("Find a command…", FindCommand, "F1") { Changing = true },
            new("Quit BeBrow", AskQuit),
        };
        if (!Browser.Sharing.On || Private) items.RemoveAll(i => i.Text == "Other computers");
        if (Updates.Ready) items.InsertRange(0, [new("Update BeBrow", () => Updates.Install(this)), Item.Separator]);
        if (Playing() is { Count: > 0 }) items.Insert(items.FindIndex(i => i.Text == "Tidy up tabs"), new("Playing sound") { Sub = Playing, Changing = true });
        return items;
    }

    sealed class ZoomRow : Element
    {
        readonly MainWindow _w;
        readonly IconButton _out, _in;
        readonly TextButton _now;
        public ZoomRow(MainWindow w)
        {
            _w = w;
            _out = Add(new IconButton("minus", "Zoom out", "Ctrl+-", () => Do(-1)) { Size = 14 });
            _now = Add(new TextButton("100%", () => Do(0)) { Plain = true });
            _in = Add(new IconButton("add", "Zoom in", "Ctrl++", () => Do(1)) { Size = 14 });
            _out.Enabled = _in.Enabled = _now.Enabled = w.Current?.Page is not null;
            Show();
        }
        void Do(int by) { _w.Zoom(by); _w.Toast.Hide(); Later.After(30, Show); }
        void Show() { _now.Name = $"{(_w.Current?.Page?.Zoom ?? 1) * 100:0}%"; Redraw(); }
        public override void Moved(int x, int y)
        {
            if (Surface is not { } s) return;
            int h = s.S(28), top = Box.Top + (Box.Height - h) / 2, r = Box.Right - s.S(6);
            _in.Box = Rect.At(r - s.S(30), top, s.S(30), h);
            _now.Box = Rect.At(r - s.S(84), top, s.S(52), h);
            _out.Box = Rect.At(r - s.S(116), top, s.S(30), h);
        }
        public override void Paint(Canvas c, Palette p) => c.Text("Zoom", new(Box.Left + c.S(38), Box.Top, _out.Box.Left, Box.Bottom), Font.Normal, p.Ink);
    }

    List<Item> Sessions()
    {
        var items = new List<Item>();
        foreach (var path in Browser.Session.Backups())
        {
            var data = Files.ReadJson(path);
            var n = SessionStore.TabCount(data);
            if (n == 0 || SessionStore.When(path) is not { } when) continue;
            items.Add(new($"{when:ddd d MMM, HH:mm}, {n} {(n > 1 ? "tabs" : "tab")}", () => Browser.Restore((JsonMap)data!)));
        }
        if (items.Count == 0) items.Add(new("None yet") { Enabled = false });
        return items;
    }

    void ToggleLite()
    {
        var s = Browser.Settings;
        s["lite_mode"] = !s.On("lite_mode");
        if (Current is { Web: true, Page: not null } t) t.Reload();
        Toast.Say(s.On("lite_mode") ? "Lite mode is on: no autoplay, web fonts or large pictures" : "Lite mode is off");
    }

    // -- news from elsewhere --------------------------------------------------------------------------------------------------------------------------------

    public void SettingChanged(string name)
    {
        if (name == "theme") NewLook();
        else if (name == "bookmarks_bar") { Marks.Refresh(); Arrange(); }
        else if (name == "tab_layout")
        {
            Strip.Side = Browser.Settings.Text(name) == "side";
            Strip.Sync();
            Arrange();
        }
        else if (name == "show_tab_cost") { Strip.ShowCost = Browser.Settings.On(name); Strip.Redraw(); Sidebar.Strip.Redraw(); }
        else if (name.StartsWith("sidebar", StringComparison.Ordinal)) Sidebar.SettingChanged(name);
        else if (name is "blocking" or "javascript") Sync();
        else if (name == "interface_size") { TakeTextSize(); CloseFlyout(); }
        else if (name == "less_motion") Strip.Update();
    }

    const string NoRoom = "BeBrow cannot save your tabs, history and settings. The disk may be full, or another program holds BeBrow's files.";

    public void CannotSave()
    {
        if (Info.Visible) Toast.Say(NoRoom, seconds: 12);
        else Info.Ask(NoRoom, [("Try again", () => { if (!Browser.SaveAgain()) Toast.Say("It still does not work"); })]);
    }

    public void CanSaveAgain()
    {
        if (!Info.Visible || Info.Name != NoRoom) return;
        Info.Hide();
        Toast.Say("Saved");
    }

    public void EngineUpdated() => Info.Ask("A newer WebView2 Runtime is installed. Restart BeBrow to use it. Your tabs come back.", [("Later", Info.Hide), ("Restart now", () => { Info.Hide(); BeforeClosing(() => Browser.Quit(true)); })], Info.Hide);

    public void EngineFailed(int hr)
    {
        var missing = Engine.Installed().Length == 0;
        if (Current is not { } t) return;
        t.Show(new("engine", missing ? "BeBrow needs the WebView2 Runtime" : "The page engine did not start",
            missing ? "Windows 11 has it built in. On this computer it is missing. The BeBrow installer can add it: run BeBrowSetup.exe again, or get the Evergreen Runtime from Microsoft." : "Close every BeBrow window and start it again. If that does not help, restart the computer.",
            hr == 0 ? "" : $"0x{hr:X8}", t.Url));
    }

    void Dropped(nint drop)
    {
        foreach (var path in Win.DroppedFiles(drop).Take(20))
            if (path.EndsWith(".crx", StringComparison.OrdinalIgnoreCase)) Browser.Extensions.AddFile(this, path); else NewTab(new Uri(path).AbsoluteUri);
    }
}
