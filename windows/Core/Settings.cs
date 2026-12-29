namespace Bebrow;

/// <summary>User settings: one JSON file, checked on the way in, saved safely on the way out.</summary>
public sealed class Settings
{
    public static readonly (string Key, string Name, string Url)[] SearchEngines =
    [
        ("duckduckgo", "DuckDuckGo", "https://duckduckgo.com/?q=%s"),
        ("startpage", "Startpage", "https://www.startpage.com/do/search?q=%s"),
        ("ecosia", "Ecosia", "https://www.ecosia.org/search?q=%s"),
        ("brave", "Brave Search", "https://search.brave.com/search?q=%s"),
        ("google", "Google", "https://www.google.com/search?q=%s"),
        ("bing", "Bing", "https://www.bing.com/search?q=%s"),
        ("custom", "Custom address", ""),
    ];

    /// <summary>Where a search engine answers what others looked for. All of them answer in the same form. Empty: it is not asked.</summary>
    static readonly Dictionary<string, string> Suggesters = new()
    {
        ["duckduckgo"] = "https://duckduckgo.com/ac/?type=list&q=%s", ["ecosia"] = "https://ac.ecosia.org/autocomplete?type=list&q=%s", ["brave"] = "https://search.brave.com/api/suggest?q=%s",
        ["google"] = "https://suggestqueries.google.com/complete/search?client=firefox&q=%s", ["bing"] = "https://api.bing.com/osjson.aspx?query=%s",
    };

    /// <summary>The address that answers with suggestions for a text. Empty when the person has not asked for them, or the engine has none.</summary>
    public string SuggestUrl(string text) => On("search_suggestions") && Suggesters.TryGetValue(Text("search_engine"), out var u) ? u.Replace("%s", Uri.EscapeDataString(text)) : "";

    /// <summary>Reads such an answer: ["what was typed", ["first", "second", …], …].</summary>
    public static List<string> Suggested(string answer) => Json.TryParse(answer) is JsonList { Count: > 1 } all && all[1] is JsonList found ? [.. found.OfType<string>().Select(s => s.Trim()).Where(s => s.Length is > 0 and < 200 && !s.Any(char.IsControl)).Take(5)] : [];

    sealed record Rule(object Default, string[]? Allowed = null, double Low = 0, double High = 0, bool Whole = false);

    static readonly Dictionary<string, Rule> Schema = new()
    {
        ["theme"] = new("system", ["system", "light", "dark"]),
        ["tab_layout"] = new("top", ["top", "side"]),
        ["show_tab_cost"] = new(true),
        ["startup"] = new("restore", ["restore", "new_tab"]),
        ["search_engine"] = new("duckduckgo", [.. SearchEngines.Select(e => e.Key)]),
        ["custom_search_url"] = new(""),
        ["search_words"] = new("yt https://www.youtube.com/results?search_query=%s\nwiki https://en.wikipedia.org/w/index.php?search=%s\ngh https://github.com/search?q=%s\nmaps https://www.google.com/maps/search/%s"),
        ["bookmarks_bar"] = new(false),
        // the sidebar, new in 1.1: when it shows, on which side, how wide its panel is, and what it holds (see SideItems)
        ["sidebar"] = new("always", ["always", "never"]),
        ["sidebar_side"] = new("right", ["right", "left"]),
        ["sidebar_width"] = new(400.0, null, 340, 1200, true),
        ["sidebar_items"] = new(""),
        // sleeping
        ["sleep_enabled"] = new(true),
        ["live_tab_limit"] = new(5.0, null, 1, 500, true),
        ["live_tabs"] = new("auto", ["auto", "number", "all"]), // after the number, which switches it to "number"
        ["freeze_minutes"] = new(2.0, null, 0.1, 1440),
        ["discard_minutes"] = new(15.0, null, 0.1, 1440),
        ["quiet_busy_tabs"] = new(true),
        ["memory_budget_mb"] = new(0.0, null, 0, 262144, true),
        ["battery_mode"] = new("auto", ["auto", "on", "off"]),
        // reading and seeing, new in 0.3
        ["page_zoom"] = new(100.0, null, 50, 300, true),
        ["minimum_text"] = new(0.0, null, 0, 32, true),
        ["page_font"] = new("", ["", "Segoe UI", "Verdana", "Arial", "Georgia", "Times New Roman", "Comic Sans MS", "Consolas"]),
        ["text_spacing"] = new(false),
        ["dark_pages"] = new(false),
        ["less_motion"] = new(false),
        ["focus_highlight"] = new(false),
        ["underline_links"] = new(false),
        ["captions"] = new(false),
        ["interface_size"] = new(100.0, null, 75, 250, true),
        ["message_time"] = new("normal", ["normal", "long", "stay"]),
        ["reading_voice"] = new(""),
        ["reading_speed"] = new(1.0, null, 0.5, 3),
        // blocking and privacy
        ["blocking"] = new(true),
        ["cookie_notices"] = new("", ["", "hide", "no"]), // until 0.3 there was only hiding
        ["own_rules"] = new(""),
        ["https_only"] = new(false),
        ["search_suggestions"] = new(false),
        ["auto_update_lists"] = new(true),
        ["block_third_party_cookies"] = new(true),
        ["javascript"] = new(true),
        ["sound_needs_click"] = new(true),
        ["lite_mode"] = new(false),
        ["lite_image_kb"] = new(150.0, null, 10, 10000, true),
        // protection and forms, new in 0.2
        ["smartscreen"] = new(true),
        ["save_passwords"] = new(false),
        ["save_addresses"] = new(false),
        ["asked_passwords"] = new(false),
        ["spellcheck"] = new(true),
        // downloads
        ["download_dir"] = new(""),
        ["ask_download_location"] = new(false),
        ["hardware_acceleration"] = new("auto", ["auto", "on", "off"]),
        ["check_updates"] = new(true),
        ["own_keys"] = new(""),
        // several computers, new in 0.4
        ["share_folder"] = new(""),
        ["share_name"] = new(""),
        ["share_tabs"] = new(true),
        ["welcomed"] = new(false),
        // AI apps on this computer that may use BeBrow, and which ones the person said yes to
        ["connect_on"] = new(false),
        ["connect_apps"] = new(""),
        ["connect_folder"] = new(""),
    };

    static readonly Dictionary<string, Type> SiteKeys = new()
    {
        ["javascript"] = typeof(bool), ["blocking"] = typeof(bool), ["lite"] = typeof(bool), ["never_sleep"] = typeof(bool), ["zoom"] = typeof(double), ["dark"] = typeof(bool),
    };

    /// <summary>What a site can ask for, by the names used in the file.</summary>
    public static readonly string[] Rights =
        ["microphone", "camera", "location", "notifications", "sensors", "clipboard", "downloads", "files", "fonts", "midi", "windows", "storage", "network", "programs"];

    // Answers that people wanted kept: origin, right, yes or no. By origin and not by host, so that an answer given to
    // https://a.example never counts for http://a.example or for b.a.example.
    readonly Dictionary<string, Dictionary<string, bool>> _rights = [];

    readonly string? _path;
    readonly Dictionary<string, object> _values = Schema.ToDictionary(x => x.Key, x => x.Value.Default);
    readonly Dictionary<string, Dictionary<string, object>> _sites = [];

    /// <summary>Raised with the setting's name.</summary>
    public event Action<string>? Changed;
    public event Action<string, string>? SiteChanged;
    /// <summary>True while something is not on disk yet.</summary>
    public bool Dirty { get; private set; }

    public Settings(string? path = null)
    {
        _path = path;
        if (path is null || !File.Exists(path)) return;
        if (Files.ReadJson(path) is JsonMap raw) Load(raw);
        else // damaged: keep it for the user, start fresh
        {
            try { File.Move(path, Path.ChangeExtension(path, ".damaged"), true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    void Load(JsonMap raw)
    {
        foreach (var (name, value) in raw)
            if (Schema.ContainsKey(name)) _values[name] = Clean(name, value);
        // Until 0.2.1 there was only a number, 5 for everybody. A different one was somebody's choice and stays.
        if (!raw.ContainsKey("live_tabs") && Number("live_tab_limit") != 5) _values["live_tabs"] = "number";
        if (raw.Flag("block_cookie_notices") && !raw.ContainsKey("cookie_notices")) _values["cookie_notices"] = "hide";
        foreach (var (origin, answers) in raw.Map("permissions") ?? [])
        {
            if (answers is not JsonMap a || !MayKeep(origin)) continue;
            var kept = a.Where(x => x.Value is bool && Rights.Contains(x.Key)).ToDictionary(x => x.Key, x => (bool)x.Value!);
            if (kept.Count > 0) _rights[origin] = kept;
        }
        if (raw.Map("sites") is not { } sites) return;
        foreach (var (host, choices) in sites)
        {
            if (choices is not JsonMap c) continue;
            var kept = c.Where(x => x.Value is not null && SiteKeys.TryGetValue(x.Key, out var t) && x.Value.GetType() == t).ToDictionary(x => x.Key, x => x.Value!);
            if (kept.Count > 0) _sites[SiteKey(host)] = kept;
        }
    }

    /// <summary>The value if the setting allows it, otherwise the nearest allowed value or the default.</summary>
    static object Clean(string name, object? value)
    {
        var rule = Schema[name];
        switch (rule.Default)
        {
            case bool: return value is bool ? value : rule.Default;
            case double:
                if (value is int i) value = (double)i;
                if (value is not double d || !double.IsFinite(d)) return rule.Default;
                d = Math.Clamp(d, rule.Low, rule.High);
                return rule.Whole ? Math.Round(d) : d;
            default: return value is string s && (rule.Allowed is null || rule.Allowed.Contains(s)) ? s : rule.Default;
        }
    }

    public static IEnumerable<string> Names => Schema.Keys;
    public static bool Known(string name) => Schema.ContainsKey(name);

    public object this[string name]
    {
        get => _values[name];
        set
        {
            var v = Clean(name, value);
            if (name == "live_tab_limit") this["live_tabs"] = "number";
            if (v.Equals(_values[name])) return;
            _values[name] = v;
            Dirty = true;
            Changed?.Invoke(name);
        }
    }

    public bool On(string name) => (bool)_values[name];
    public string Text(string name) => (string)_values[name];
    public double Number(string name) => (double)_values[name];

    public void Reset()
    {
        foreach (var (name, rule) in Schema)
            if (!_values[name].Equals(rule.Default)) this[name] = rule.Default;
    }

    public void Save()
    {
        if (_path is not null) Files.WriteJson(_path, ToJson());
        Dirty = false;
    }

    JsonMap ToJson()
    {
        var map = new JsonMap();
        foreach (var (k, v) in _values) map[k] = v;
        map["sites"] = SitesJson();
        map["permissions"] = RightsJson();
        return map;
    }

    // -- what sites may do ------------------------------------------------------------------------

    /// <summary>An answer is only worth keeping for an encrypted site: on any other, everybody on the way could pose as it.</summary>
    public static bool MayKeep(string origin) => Address.Split(origin) is var p && p.Host.Length > 0 && (p.Scheme == "https" || (p.Scheme == "http" && Address.IsThisComputer(p.Host)));

    /// <summary>The kept answer, or null when there is none.</summary>
    public bool? Right(string origin, string right) => _rights.TryGetValue(origin, out var a) && a.TryGetValue(right, out var yes) ? yes : null;

    public IEnumerable<(string Right, bool Yes)> RightsOf(string origin) => _rights.TryGetValue(origin, out var a) ? a.Select(x => (x.Key, x.Value)) : [];

    /// <param name="yes">Null forgets the answer.</param>
    public void SetRight(string origin, string right, bool? yes)
    {
        if (!Rights.Contains(right)) return;
        if (yes is { } sure)
        {
            if (!MayKeep(origin)) return;
            if (!_rights.TryGetValue(origin, out var a)) _rights[origin] = a = [];
            a[right] = sure;
        }
        else if (_rights.TryGetValue(origin, out var a))
        {
            a.Remove(right);
            if (a.Count == 0) _rights.Remove(origin);
        }
        else return;
        Dirty = true;
        SiteChanged?.Invoke(Address.Host(origin), right);
    }

    public JsonMap RightsJson()
    {
        var all = new JsonMap();
        foreach (var (origin, answers) in _rights.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            var m = new JsonMap();
            foreach (var (k, v) in answers.OrderBy(x => x.Key, StringComparer.Ordinal)) m[k] = v;
            all[origin] = m;
        }
        return all;
    }

    public JsonMap SitesJson()
    {
        var sites = new JsonMap();
        foreach (var (host, choices) in _sites.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            var c = new JsonMap();
            foreach (var (k, v) in choices) c[k] = v;
            sites[host] = c;
        }
        return sites;
    }

    // -- choices for one site ---------------------------------------------------------------------

    /// <summary>The name site choices are stored under: the host without a leading www.</summary>
    public static string SiteKey(string host)
    {
        host = host.ToLowerInvariant().Trim('.');
        return host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host;
    }

    /// <summary>The choice for a host, looking at parent domains too. Null means no choice made.</summary>
    public object? Site(string host, string key)
    {
        if (_sites.Count == 0) return null;
        host = SiteKey(host);
        while (host.Length > 0)
        {
            if (_sites.TryGetValue(host, out var c) && c.TryGetValue(key, out var v)) return v;
            var dot = host.IndexOf('.');
            if (dot < 0) return null;
            host = host[(dot + 1)..];
            if (!host.Contains('.')) return null;
        }
        return null;
    }

    public void SetSite(string host, string key, object? value)
    {
        host = SiteKey(host);
        if (host.Length == 0 || !SiteKeys.TryGetValue(key, out var type) || (value is not null && value.GetType() != type)) return;
        if (value is null)
        {
            if (_sites.TryGetValue(host, out var c))
            {
                c.Remove(key);
                if (c.Count == 0) _sites.Remove(host);
            }
        }
        else
        {
            if (!_sites.TryGetValue(host, out var c)) _sites[host] = c = [];
            c[key] = value;
        }
        Dirty = true;
        SiteChanged?.Invoke(host, key);
    }

    public void ForgetSite(string host)
    {
        if (_sites.TryGetValue(SiteKey(host), out var c))
            foreach (var key in c.Keys.ToList()) SetSite(host, key, null);
    }

    public bool JavaScriptOn(string host) => Site(host, "javascript") as bool? ?? On("javascript");
    public bool LiteOn(string host) => Site(host, "lite") as bool? ?? On("lite_mode");
    /// <summary>The main switch wins: a site can opt out of blocking, not opt in.</summary>
    public bool BlockingOn(string host) => On("blocking") && Site(host, "blocking") is not false;

    public string SearchUrl
    {
        get
        {
            var key = Text("search_engine");
            if (key != "custom") return SearchEngines.First(e => e.Key == key).Url;
            var custom = Text("custom_search_url");
            var usable = (custom.StartsWith("https://") || custom.StartsWith("http://")) && custom.Contains("%s");
            return usable ? custom : SearchEngines[0].Url;
        }
    }

    public string SearchName => Text("search_engine") is "custom" ? "your search address" : SearchEngines.First(e => e.Key == Text("search_engine")).Name;

    /// <summary>The number of tabs whose memory fits a computer: one for each GB, at least 5 and at most 50.</summary>
    public static int Fitting(double bytes) => Math.Clamp(Gigabytes(bytes), 5, 50);

    /// <summary>What was built in. A part of it may be set aside for the graphics, so a computer with 16 GB says 15.4.</summary>
    static int Gigabytes(double bytes) => (int)Math.Ceiling(bytes / (1L << 30) - 0.05);

    static readonly Lazy<double> Installed = new(() => GC.GetGCMemoryInfo().TotalAvailableMemoryBytes);
    public static int InstalledGigabytes => Gigabytes(Installed.Value);
    public static int FitsHere => Fitting(Installed.Value);

    /// <summary>How many tabs may be live at once, as chosen. int.MaxValue for no limit.</summary>
    public int LiveLimit => Text("live_tabs") switch { "all" => int.MaxValue, "number" => (int)Number("live_tab_limit"), _ => FitsHere };

    public SleepConfig SleepRules(bool onBattery)
    {
        var freeze = Number("freeze_minutes");
        var cfg = new SleepConfig
        {
            Enabled = On("sleep_enabled"),
            FreezeAfter = freeze * 60,
            DiscardAfter = Math.Max(Number("discard_minutes"), freeze) * 60,
            LiveLimit = LiveLimit,
            BusyAfter = On("quiet_busy_tabs") ? 20 : null,
            MemoryBudget = (long)Number("memory_budget_mb") * 1024 * 1024,
        };
        return SavingBattery(onBattery) ? cfg.OnBattery() : cfg;
    }

    public bool SavingBattery(bool onBattery) => Text("battery_mode") is "on" || (Text("battery_mode") is "auto" && onBattery);
}
