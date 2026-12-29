using Bebrow.Kit;

namespace Bebrow;

/// <summary>Order among many tabs, and things to do with one page.</summary>
sealed unsafe partial class MainWindow
{
    // -- many tabs ------------------------------------------------------------------------------------------------------------

    List<int> Order() => Tidy.BySite([.. Loose.Select(t => t.Blank ? "" : t.Host.Length > 0 ? Blocker.Site(t.Host) : t.Url)]);
    List<Tab> Loose => [.. Tabs.Where(t => !t.Pinned)];
    List<Tab> Doubles
    {
        get
        {
            var loose = Loose;
            return [.. Tidy.Twice([.. loose.Select(t => t.Blank || t.Internal ? "" : t.Url)], Current is { } c ? loose.IndexOf(c) : -1).Select(i => loose[i])];
        }
    }

    bool Mixed { get { var o = Order(); return o.Where((x, i) => x != i).Any(); } }

    public void SameSitesTogether()
    {
        var before = Tabs.ToList();
        var loose = Loose;
        Put([.. Tabs.Where(t => t.Pinned), .. Order().Select(i => loose[i])]);
        Toast.Say("Tabs of the same site are together", "Undo", () => Put([.. before.Where(Tabs.Contains), .. Tabs.Where(t => !before.Contains(t))]));

        void Put(List<Tab> order)
        {
            Tabs.Clear();
            Tabs.AddRange(order);
            Gather();
            Strip.Sync();
            Browser.SaveSoon();
        }
    }

    public void CloseDoubles()
    {
        var had = Closed.Select(c => c.Data).ToHashSet();
        CloseThese(Doubles, () =>
        {
            var these = Closed.Where(c => !had.Contains(c.Data)).ToList();
            if (these.Count > 0) Toast.Say($"{these.Count} {(these.Count == 1 ? "tab" : "tabs")} closed", "Undo", () =>
            {
                foreach (var one in Enumerable.Reverse(these))
                    if (Closed.Remove(one)) RestoreTab(one.Data, one.At);
            });
        });
    }

    /// <summary>All pages of this window in a folder of their own, to be opened together again.</summary>
    public void BookmarkAll() => BookmarkThese(Tabs, $"Tabs of {DateTime.Now:d MMMM}");

    void BookmarkThese(IEnumerable<Tab> tabs, string day)
    {
        var pages = tabs.Where(t => t.Web).DistinctBy(t => t.Url).ToList();
        if (pages.Count == 0) return;
        var (lib, taken) = (Browser.Library, Browser.Library.Folders());
        day = EditBookmark.Tidy(day);
        var folder = day;
        for (var i = 2; taken.Contains(folder); i++) folder = $"{day} ({i})";
        // A page that is bookmarked already stays where the person put it.
        var added = lib.ImportBookmarks(pages.Select(t => new Entry(t.Url, t.Label, Library.Now, 1, folder)));
        if (added == 0) { Toast.Say("All of them are bookmarked already"); return; }
        Browser.MarksChanged();
        Toast.Say($"{added} {(added == 1 ? "page" : "pages")} in the folder “{folder}”", "Undo", () =>
        {
            foreach (var e in lib.BookmarksInOrder().Where(e => e.Folder == folder)) lib.RemoveBookmark(e.Url);
            Browser.MarksChanged();
        }, 8);
    }

    /// <summary>The tabs of the other computers, what they sent here, and sending this page to one of them.</summary>
    List<Item> ComputerItems()
    {
        var (all, items) = (Browser.Sharing, new List<Item>());
        Item Open(string url, string title) => new(title.Length > 0 ? title : Bebrow.Address.Display(url), () => NewTab(url)) { Icon = "globe", Picture = Browser.Icons.Of(url) };
        foreach (var o in all.Others)
            items.Add(new(o.Tabs.Count > 0 ? $"Tabs on {o.Name}" : $"No tabs on {o.Name}") { Enabled = o.Tabs.Count > 0, Changing = true, Sub = () => [.. o.Tabs.Take(40).Select(t => Open(t.Url, t.Title))] });
        if (all.Received is { Count: > 0 } sent) items.Add(new("Sent to this computer") { Changing = true, Sub = () => [.. sent.Take(20).Select(x => Open(x.Page.Url, x.Page.Title))] });
        if (Current is { Web: true } t && all.Others.Count > 0)
        {
            items.Add(Item.Separator);
            items.AddRange(all.Others.Select(o => new Item($"Send this page to {o.Name}", () => all.Send(o, t.Url, t.Label, this))));
        }
        if (all.Others.Count == 0) items.Add(new("None in the folder yet") { Enabled = false });
        items.Add(Item.Separator);
        items.Add(new("Settings for several computers", () => OpenInternal("settings/computers")));
        return items;
    }

    // -- one page ----------------------------------------------------------------------------------------------------------------

    static string Speaks
    {
        get
        {
            var name = stackalloc char[86];
            var n = Win.GetUserDefaultLocaleName(name, 86);
            var all = n > 1 ? new string(name, 0, n - 1) : "en";
            return all.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? all.Contains("Hant") || all.EndsWith("TW") || all.EndsWith("HK") ? "zh-TW" : "zh-CN" : all.Split('-')[0];
        }
    }

    public bool CanTranslate => Current is { Internal: false, Blank: false, Problem: null } t && t.Url.StartsWith("http", StringComparison.OrdinalIgnoreCase) && !Bebrow.Address.IsLocal(t.Host);

    /// <summary>Google fetches the page itself and shows it translated. BeBrow sends it the address and nothing else, and only when asked to, so the menu says whose service it is.</summary>
    public void Translate()
    {
        if (CanTranslate) NewTab($"https://translate.google.com/translate?sl=auto&tl={Speaks}&u={Uri.EscapeDataString(Current!.Url)}", after: Current);
    }

    /// <summary>For a site that does not work here.</summary>
    List<Item> OtherBrowsersMenu(string url)
    {
        var items = Registration.Others().Select(b => new Item(b.Name, () => { if (!Registration.OpenIn(b.Program, url)) Toast.Say($"{b.Name} did not start"); })).ToList();
        if (items.Count == 0) items.Add(new("No other browser found") { Enabled = false });
        return items;
    }

    public void SmallVideo()
    {
        if (Current is not { Page: not null } t) return;
        t.SmallVideo(said =>
        {
            if (said == "none") Toast.Say("No video was found on this page");
            else if (said == "frame") Toast.Say("The video here belongs to another site. Its own menu may have a small window.");
            else if (said == "no") Toast.Say("This site does not allow a small window for its video");
        });
    }

    // -- the speed of a video ------------------------------------------------------------------------------------------------------

    static readonly double[] Speeds = [0.25, 0.5, 0.75, 1, 1.25, 1.5, 1.75, 2, 2.5, 3, 4];

    static string SpeedList => "[" + string.Join(',', Speeds.Select(x => Json.Write(x))) + "]";

    // The video that plays, or else the largest one. A site that sets the speed again by itself wins.
    const string TheVideo = "const v=[...document.querySelectorAll('video,audio')].sort((a,b)=>a.paused-b.paused||b.offsetWidth*b.offsetHeight-a.offsetWidth*a.offsetHeight)[0];";

    List<Item> SpeedItems() => [.. Speeds.Select(x => new Item(x == 1 ? "Normal" : $"{x.ToString(System.Globalization.CultureInfo.InvariantCulture)} times", () => SetSpeed($"{Json.Write(x)}")))];

    /// <summary>One step faster or slower.</summary>
    void VideoSpeed(int by) => SetSpeed(by > 0 ? $"({SpeedList}.find(s=>s>v.playbackRate+.01)??4)" : $"({SpeedList}.findLast(s=>s<v.playbackRate-.01)??.25)");

    void SetSpeed(string to)
    {
        if (Current is not { Page: { Gone: false } p }) return;
        p.Run($"(()=>{{{TheVideo}if(!v)return document.querySelector('iframe')?-1:0;return v.defaultPlaybackRate=v.playbackRate={to}}})()", a =>
        {
            var now = Json.TryParse(a) is double d ? d : 0;
            Toast.Say(now > 0 ? $"The video plays at {now.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)} times its speed" : now < 0 ? "The video here belongs to another site. Open it there to change its speed." : "No video was found on this page");
        });
    }

    /// <summary>The tabs closed last, newest first. One of them comes back where it was.</summary>
    List<Item> ClosedOnes()
    {
        var items = new List<Item>();
        for (var i = Closed.Count - 1; i >= 0 && items.Count < 15; i--)
        {
            var one = Closed[i];
            var (url, title) = (one.Data.Text("url"), one.Data.Text("title"));
            items.Add(new(title.Length > 0 ? title : Bebrow.Address.Display(url), () =>
            {
                if (Closed.Remove(one)) ShowTab(RestoreTab(one.Data, one.At));
            }, items.Count == 0 ? "Ctrl+Shift+T" : "") { Icon = "globe", Picture = Private ? null : Browser.Icons.Of(url) });
        }
        if (items.Count == 0) items.Add(new("No closed tabs in this window") { Enabled = false });
        items.Add(Item.Separator);
        items.Add(new("Earlier sessions") { Sub = Sessions });
        return items;
    }

    void SavePicture()
    {
        if (Current is not { } t) return;
        if (Shell.AskSave(Hwnd, "Save as picture", Browser.Downloads.Folder, Downloads.SafeName(t.Label) + ".png", ("Picture", "*.png")) is { } to) SavePicture(t, to);
    }

    /// <summary>The whole page, also what is below the window.</summary>
    public void SavePicture(Tab t, string to)
    {
        if (t.Page is not { Gone: false } p) return;
        void No() => Toast.Say("The picture could not be saved");
        p.Command("Page.getLayoutMetrics", "{}", a =>
        {
            if (Json.TryParse(a) is not JsonMap m || m.Map("cssContentSize") is not { } size || p.Gone) { No(); return; }
            // The engine draws no picture that is higher than this. In a longer one, everything below would be missing or repeated.
            var most = Math.Floor(16000 / (Dpi / 96.0 * (t.Page?.Zoom ?? 1)));
            var (wide, high) = (size.Number("width"), size.Number("height"));
            var cut = high > most;
            p.Command("Page.captureScreenshot", $"{{\"format\":\"png\",\"captureBeyondViewport\":true,\"clip\":{{\"x\":0,\"y\":0,\"width\":{Json.Write(wide)},\"height\":{Json.Write(Math.Min(high, most))},\"scale\":1}}}}", b =>
            {
                if ((Json.TryParse(b) as JsonMap)?.Text("data") is not { Length: > 0 } data) { No(); return; }
                try { File.WriteAllBytes(to, Convert.FromBase64String(data)); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException) { No(); return; }
                Toast.Say(cut ? $"Saved {Path.GetFileName(to)}, without the end of this very long page" : $"Saved {Path.GetFileName(to)}", "Show in folder", () => Shell.ShowInFolder(to));
            });
        });
    }
}
