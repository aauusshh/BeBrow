using System.Globalization;
using System.Text;

namespace Bebrow.Connecting;

/// <summary>Reads shared/rules/connect.json: the words and sites that decide what an app outside Bebrow may do in a page. They
/// are data, so anybody can read them and correct them without reading code.</summary>
public sealed class Rules
{
    /// <summary>What a button does, as far as its name tells.</summary>
    public enum Does { Nothing, Send, Buy, Delete, Agree, Account, File }
    public enum Shut { None, Bank, Money, Vault, SignIn }

    readonly Dictionary<string, Does> _kinds = new(StringComparer.Ordinal);
    readonly List<(string Text, Does Kind)> _phrases = [], _joined = [];
    readonly HashSet<string> _harmless, _each, _links, _languages, _bankWords, _notBanks, _official, _cardFrames, _searches, _code, _notCode, _still, _answers, _terms, _fetches, _payPages, _refuses, _totals;
    readonly string[] _pays;
    readonly Dictionary<string, Shut> _closed = new(StringComparer.Ordinal);
    readonly List<string[][]> _tricks = [];
    readonly string[] _tricksJoined, _away, _checks;

    public Rules(string json)
    {
        var d = (JsonMap)Json.Parse(json)!;
        foreach (var (kind, words) in d.Map("kinds")!)
            foreach (var w in Split((string)words!)) if (w != "|") Add(w, Kind(kind));
        foreach (var (kind, list) in d.Map("phrases")!)
            foreach (var p in ((JsonList)list!).OfType<string>()) _phrases.Add((p, Kind(kind)));
        _harmless = new(d.List("harmless").OfType<string>(), StringComparer.Ordinal);
        foreach (var (kind, hosts) in d.Map("closed")!)
            foreach (var h in Split((string)hosts!)) _closed[h] = Enum.Parse<Shut>(kind, true);
        HashSet<string> Set(string key) => new(Split(d.Text(key)), StringComparer.Ordinal);
        (_each, _links, _languages, _bankWords, _notBanks) = (Set("each_time"), Set("link_words"), Set("languages"), Set("bank_words"), Set("not_banks"));
        (_official, _cardFrames, _searches, _code, _notCode) = (Set("official"), Set("card_frames"), Set("searches"), Set("code_words"), Set("not_code_words"));
        (_still, _answers, _terms, _fetches, _payPages) = (Set("still_asked"), Set("answers"), Set("terms"), Set("fetching_links"), Set("pay_pages"));
        (_refuses, _totals) = (Set("refuses"), Set("totals"));
        _pays = [.. d.List("pays").OfType<string>()];
        foreach (var t in d.List("tricks").OfType<string>()) _tricks.Add([.. t.Split(" ... ").Select(g => g.Split('|'))]);
        _checks = [.. d.List("checks").OfType<string>()];
        _away = [.. d.List("away").OfType<string>().Select(p => p + " ")];
        _tricksJoined = [.. d.List("tricks_joined").OfType<string>()];
    }

    static Does Kind(string name) => Enum.Parse<Does>(name, true);
    static string[] Split(string words) => words.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Chinese, Japanese and Korean put no spaces between words, so there a word counts wherever it stands.</summary>
    static bool Unspaced(char c) => c is >= '\u3040' and <= '\u30ff' or >= '\u3400' and <= '\u9fff' or >= '\uac00' and <= '\ud7af';

    void Add(string word, Does kind)
    {
        if (word.Any(Unspaced)) _joined.Add((word, kind));
        else _kinds.TryAdd(word, kind);
    }

    /// <summary>What sites call the page that they show while they look at the browser.</summary>
    public bool Checking(string title) => string.Join(' ', Words(title)) is var said && _checks.Any(c => said.StartsWith(c, StringComparison.Ordinal));

    /// <summary>The words of a text in lower case, with everything that is not a letter, a digit or part of a word taken out.</summary>
    public static List<string> Words(string text, int limit = int.MaxValue)
    {
        var words = new List<string>();
        var w = new StringBuilder();
        foreach (var raw in text)
        {
            if (Hidden(raw)) continue;
            var c = raw is '’' ? '\'' : char.ToLowerInvariant(raw);
            // Marks are the vowels of Nepali, Hindi and Arabic: part of the word.
            if (char.IsLetterOrDigit(c) || char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark || (c is '\'' or '-' && w.Length > 0)) { w.Append(c); continue; }
            Flush();
            if (words.Count >= limit) return words;
        }
        Flush();
        return words;

        void Flush()
        {
            while (w.Length > 0 && w[^1] is '\'' or '-') w.Length--;
            if (w.Length > 0) words.Add(w.ToString());
            w.Clear();
        }
    }

    /// <summary>Characters that take no room. People cannot see them, so they are used to break words that a check looks for.</summary>
    public static bool Hidden(char c) => c is '\u00ad' or '\u034f' or '\u061c' or '\u115f' or '\u1160' or '\u17b4' or '\u17b5' or '\u180e' or >= '\u200b' and <= '\u200f'
        or >= '\u202a' and <= '\u202e' or >= '\u2060' and <= '\u2064' or >= '\u2066' and <= '\u206f' or >= '\ufe00' and <= '\ufe0f' or '\ufeff' or >= '\ufff0' and <= '\ufffb';

    /// <summary>What a button does, by its name.</summary>
    /// <param name="link">A link that only opens a page. Its text may be a headline, so there only a short one counts.</param>
    public Does Of(string label, bool link)
    {
        var words = Words(label, 40);
        var text = string.Join(' ', words);
        if (_harmless.Contains(text) || (link && words.Count > 4)) return Does.Nothing;
        // “Dismiss sign-in info” puts something away. It signs nobody in.
        var away = _away.Any(p => $"{text} ".StartsWith(p, StringComparison.Ordinal));
        text = $" {text} ";
        if (away)
        {
            foreach (var (p, k) in _phrases) if (k == Does.Account) text = text.Replace($" {p} ", " ", StringComparison.Ordinal);
            words = [.. Split(text).Where(w => _kinds.GetValueOrDefault(w) != Does.Account)];
        }
        foreach (var (p, k) in _phrases) if (text.Contains($" {p} ", StringComparison.Ordinal)) return k;
        foreach (var w in words) if (_kinds.TryGetValue(w, out var k)) return k;
        foreach (var (w, k) in _joined) if (label.Contains(w, StringComparison.Ordinal)) return k;
        return Does.Nothing;
    }

    /// <summary>Whether an address names a step that is done by opening it, like …/logout or ?action=delete.</summary>
    public bool Acts(string url)
    {
        foreach (var part in Address.Split(url).Rest.ToLowerInvariant().Split(['/', '?', '&', '=', '.', '_', '#', ';', ':', '+'], StringSplitOptions.RemoveEmptyEntries))
            if (_links.Contains(part)) return true;
        return false;
    }

    /// <summary>Steps that other people notice or that change something for good. They are asked about one by one.</summary>
    public bool EachTime(string label) => !_harmless.Contains(string.Join(' ', Words(label, 12))) && Words(label, 12).Any(_each.Contains);

    // -- what “Do everything without asking” leaves out ----------------------------------------------------------------------------

    static bool Among(HashSet<string> some, List<string> words, string text) => words.Any(some.Contains) || some.Any(s => Unspaced(s[0]) && text.Contains(s, StringComparison.Ordinal));

    /// <summary>Whether a name has a word of this kind anywhere, like the second one of “Submit order”.</summary>
    public bool Has(string label, Does kind)
    {
        var words = Words(label, 40);
        var text = $" {string.Join(' ', words)} ";
        return words.Any(w => _kinds.GetValueOrDefault(w) == kind) || _phrases.Any(p => p.Kind == kind && text.Contains($" {p.Text} ", StringComparison.Ordinal)) || _joined.Any(j => j.Kind == kind && label.Contains(j.Text, StringComparison.Ordinal));
    }

    /// <summary>Steps that are asked about whatever the person chose: they hand something over, book it, ring somebody up, or install something.</summary>
    public bool Still(string label) => Among(_still, Words(label, 12), label);

    /// <summary>A button that only answers what stands above it: OK, Yes, Confirm.</summary>
    public bool Answers(string label) => Words(label, 6) is { Count: > 0 } words && (words.All(w => _answers.Contains(w) || !_kinds.ContainsKey(w)) && Among(_answers, words, label) || string.Join(' ', words) is "got it" or "i understand");

    /// <summary>Words about paying, such as “payment method” or “order total”. A single “order” or “price” is no sign of it.</summary>
    public bool Pays(string text)
    {
        var said = $" {string.Join(' ', Words(text))} ";
        return _pays.Any(p => Unspaced(p[0]) ? text.Contains(p, StringComparison.Ordinal) : said.Contains($" {p} ", StringComparison.Ordinal));
    }

    /// <summary>A short notice about cookies. A long text with the word in it is something else.</summary>
    public bool Cookies(string text) => text.Length < 1500 && Words(text).Any(w => w is "cookie" or "cookies" or "çerez" or "çerezler" or "çerezleri" or "कुकी" or "कुकीज" or "куки") || text.Length < 700 && (text.Contains("クッキー", StringComparison.Ordinal) || text.Contains("쿠키", StringComparison.Ordinal));
    /// <summary>A button for saying no to them, or for choosing.</summary>
    public bool Refuses(string label) => Among(_refuses, Words(label, 8), label);

    /// <summary>A sum at the end of an order. Counts together with an amount of money.</summary>
    public bool Totals(string text) => Among(_totals, Words(text), text);

    static IEnumerable<string> Parts(string url) => Address.Split(url).Rest.ToLowerInvariant().Split(['/', '?', '&', '=', '.', '_', '-', '#', ';', ':', '+'], StringSplitOptions.RemoveEmptyEntries);
    /// <summary>An address like …/checkout or …/payment.</summary>
    public bool PaysAt(string url) => Address.Split(url).Host.Split('.').Concat(Parts(url)).Any(_payPages.Contains);

    /// <summary>Whether what a bare “Yes” answers is about deleting, an account or terms.</summary>
    public bool Weighs(string text)
    {
        var words = Words(text);
        return words.Any(w => _terms.Contains(w) || _kinds.GetValueOrDefault(w) is Does.Delete or Does.Account or Does.Buy || (_kinds.GetValueOrDefault(w) == Does.Agree && !_answers.Contains(w))) || _terms.Any(t => Unspaced(t[0]) && text.Contains(t, StringComparison.Ordinal))
            || _joined.Any(j => j.Kind is Does.Delete or Does.Account or Does.Buy && text.Contains(j.Text, StringComparison.Ordinal))
            || _phrases.Any(p => p.Kind is Does.Delete or Does.Account or Does.Buy && $" {string.Join(' ', words)} ".Contains($" {p.Text} ", StringComparison.Ordinal));
    }

    /// <summary>An address that acts, but only by handing over a file.</summary>
    public bool OnlyFetches(string url) => Address.Split(url).Rest.ToLowerInvariant().Split(['/', '?', '&', '=', '.', '_', '#', ';', ':', '+'], StringSplitOptions.RemoveEmptyEntries).All(p => !_links.Contains(p) || _fetches.Contains(p));

    /// <summary>Whether the word lists know the language of a page.</summary>
    public bool Knows(string language) => language.Length == 0 || _languages.Contains(language.Split('-', '_')[0].ToLowerInvariant());

    static bool Among(HashSet<string> hosts, string host)
    {
        for (var h = host; h.Length > 0;)
        {
            if (hosts.Contains(h)) return true;
            var dot = h.IndexOf('.');
            if (dot < 0) return false;
            h = h[(dot + 1)..];
        }
        return false;
    }

    /// <summary>Sites that no connected app ever reads or touches.</summary>
    public Shut Closed(string host)
    {
        for (var h = host; h.Length > 0;)
        {
            if (_closed.TryGetValue(h, out var s)) return s;
            var dot = h.IndexOf('.');
            if (dot < 0) break;
            h = h[(dot + 1)..];
        }
        foreach (var label in host.Split('.', '-'))
            if (_bankWords.Any(label.Contains) && !_notBanks.Any(label.Contains)) return Shut.Bank;
        return Shut.None;
    }

    public bool Official(string host) => host.Split('.') is { Length: >= 2 } l && (_official.Contains(l[^1]) || (l[^1].Length == 2 && _official.Contains(l[^2])));
    public bool CardFrame(string host) => Among(_cardFrames, host);
    /// <summary>Search pages: words in their addresses go to a search company and to no stranger.</summary>
    public bool Search(string host) => Among(_searches, host);
    public bool CodeWord(string w) => _code.Contains(w);
    public bool NotCodeWord(string w) => _notCode.Contains(w);

    /// <summary>Words that are meant for an AI and not for a reader, or "" when there are none. This finds the common ones, not
    /// all of them. The rules in <see cref="Guard"/> hold with or without it.</summary>
    public string Trick(string text)
    {
        foreach (var j in _tricksJoined)
            if (text.IndexOf(j, StringComparison.Ordinal) is >= 0 and var at) return text[Math.Max(0, at - 10)..Math.Min(text.Length, at + 60)].Trim();
        var words = Words(text);
        for (var i = 0; i < words.Count; i++)
            foreach (var t in _tricks)
                if (Array.IndexOf(t[0], words[i]) >= 0 && Follows(words, i, t) is > 0 and var end)
                    return string.Join(' ', words[Math.Max(0, i - 3)..Math.Min(words.Count, Math.Max(end + 1, i + 16))]);
        return "";
    }

    static int Follows(List<string> words, int at, string[][] groups)
    {
        for (var g = 1; g < groups.Length; g++)
        {
            var next = -1;
            for (var i = at + 1; i < words.Count && i <= at + 5; i++) if (Array.IndexOf(groups[g], words[i]) >= 0) { next = i; break; }
            if (next < 0) return -1;
            at = next;
        }
        return at;
    }
}
