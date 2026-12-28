using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace Bebrow;

/// <summary>What a look at a page found: the names it uses, whether a button plainly refuses a cookie notice, whether a name speaks of one.</summary>
public readonly record struct Look(IReadOnlyCollection<string> Names, bool Refuses, bool Hint, int Many);

/// <summary>Says no to cookie notices: whether a page needs that, and what goes into it. The work in the page is done by
/// DuckDuckGo's autoconsent. All of its rules at once would cost each page 20 MB, so a small look at the page comes first, and only
/// the rules that can be about it follow. The files come from shared/tools/make_answers.py and are read when the first page needs
/// them. shared/rules/answers.json holds cases the Qt version must answer alike.</summary>
public sealed class Answers(Func<string, byte[]> file)
{
    /// <summary>When a page is looked at, in milliseconds after it started. Many notices come late.</summary>
    public static readonly int[] Looks = [700, 1800, 3500, 6500, 12000];
    static readonly string[] Sourcepoint = ["/index.html", "/privacy-manager/index.html", "/ccpa_pm/index.html", "/us_pm/index.html"];

    readonly Dictionary<string, string> _sites = [];
    readonly List<(string[] Names, string Rule)> _general = [];
    readonly List<Regex> _frames = [];
    string _engine = "", _inFrames = "", _probe = "";
    string[] _known = [];

    string Text(string name)
    {
        using var raw = new MemoryStream(file(name));
        if (!name.EndsWith(".gz", StringComparison.Ordinal)) return Encoding.UTF8.GetString(raw.ToArray());
        using var r = new StreamReader(new GZipStream(raw, CompressionMode.Decompress), Encoding.UTF8);
        return r.ReadToEnd();
    }

    void Load()
    {
        if (_engine.Length > 0) return;
        foreach (var line in Text("rules.txt.gz").Split('\n'))
        {
            if (line.IndexOf('\t') is var tab && tab < 1) continue;
            var (key, rest) = (line[..tab], line[(tab + 1)..]);
            if (key == "engine") _known = rest.Split(' ');
            else if (key == "frame") _inFrames = rest;
            else if ("*#.<[".Contains(key[0])) _general.Add((key.Split(' '), rest));
            else _sites[key] = rest;
        }
        foreach (var r in (Json.TryParse($"[{_inFrames}]") as JsonList ?? []).OfType<JsonMap>())
            _frames.Add(new(r.Map("runContext")!.Text("urlPattern"), RegexOptions.ECMAScript, TimeSpan.FromSeconds(1)));
        _engine = Text("gate.js") + Text("engine.js.gz");
    }

    /// <summary>The small look at a page. It answers with nothing when there are as many elements as last time.</summary>
    public string Probe(int last) => (_probe.Length > 0 ? _probe : _probe = Text("probe.js")).Replace("LAST", last.ToString());

    public static Look? Read(string answer) => Json.TryParse(answer) is JsonMap m
        ? new Look([.. m.List("names").OfType<string>()], m.Flag("refuses"), m.Flag("hint"), (int)m.Number("many")) : null;

    /// <summary>The rules that can be about a page of this site, as JSON.</summary>
    public List<string> Rules(string host, Look look)
    {
        Load();
        var there = look.Names.ToHashSet();
        var found = new List<string>();
        for (var rest = host.ToLowerInvariant() is var h && h.StartsWith("www.", StringComparison.Ordinal) ? h[4..] : h; rest.Length > 0;)
        {
            if (_sites.TryGetValue(rest, out var own)) found.Add(own);
            rest = rest.IndexOf('.') is var dot and >= 0 ? rest[(dot + 1)..] : "";
        }
        found.AddRange(_general.Where(g => g.Names.Any(there.Contains)).Select(g => g.Rule));
        if (found.Count > 0 || look.Hint) found.AddRange(_general.Where(g => g.Names is ["*"]).Select(g => g.Rule));
        return found;
    }

    /// <summary>What runs in the page, or nothing when there is no sign of a notice. It gives back whether it went to work.</summary>
    public string InPage(string host, Look look)
    {
        var rules = Rules(host, look);
        var known = string.Join(',', _known.Where(look.Names.Contains).Select(k => k.TrimStart('<')));
        return rules.Count > 0 || known.Length > 0 || look.Refuses ? Script(rules, look.Refuses, known) : "";
    }

    /// <summary>What runs in a frame with this address, or nothing: only few frames can hold a notice.</summary>
    public string InFrame(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https")) return "";
        Load();
        var asked = u.Query.TrimStart('?').Split('&').Select(x => x.Split('=')[0]).ToHashSet();
        var source = Sourcepoint.Contains(u.AbsolutePath) && (asked.Contains("message_id") || asked.Contains("requestUUID") || asked.Contains("consentUUID"));
        return source || u.Host is "ccpa-notice.sp-prod.net" or "ccpa-pm.sp-prod.net" || _frames.Any(p => p.IsMatch(url)) ? Script([_inFrames], true, "") : "";
    }

    string Script(List<string> rules, bool sure, string known) =>
        $"(()=>{{\"use strict\";const RULES=[{string.Join(',', rules)}],SURE={(sure ? "true" : "false")},ENGINE={Json.Quote(known)};{_engine};return true}})()";
}
