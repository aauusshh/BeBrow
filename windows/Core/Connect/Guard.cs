using System.Text;

namespace Bebrow.Connecting;

/// <summary>How far a connected app may go on its own. The order counts: later is stricter.</summary>
public enum Leave
{
    /// <summary>Changes nothing: no question.</summary>
    Free,
    /// <summary>Fine once the person has let the app use the site.</summary>
    Site,
    /// <summary>Asked every single time, and done after a yes.</summary>
    Each,
    /// <summary>Not for the app at all: the person presses it.</summary>
    Yours,
    /// <summary>Not possible.</summary>
    Never,
}

/// <summary>Whether a question goes away when the person chose “Do everything without asking” for the app. Only what says so here
/// does. Paying, deleting, agreeing, accounts, government sites and the rest say nothing and stay as they are.</summary>
public enum Eased
{
    No,
    /// <summary>Unless it is about money.</summary>
    Plain,
    /// <summary>A bare “OK” or “Yes”: unless what it answers is about money, deleting, an account or terms.</summary>
    Answer,
    /// <summary>“Accept”: only in a notice about cookies that has no button for saying no.</summary>
    Notice,
    /// <summary>The Enter key: unless the button that it stands for does one of those things.</summary>
    Enter,
}

/// <summary>What is said about a step, and to whom.</summary>
/// <param name="Reason">For the person, in one sentence.</param>
/// <param name="Key">A yes that is needed once for each site on top of the one for using it, such as for buttons without a name.</param>
public readonly record struct Ruling(Leave Leave, string Reason = "", Rules.Does Does = Rules.Does.Nothing, string Key = "", Eased Eased = Eased.No);

/// <summary>What a person sees around a control: the words of its dialog, its form or its part of the page.</summary>
/// <param name="Sends">The buttons that the Enter key may stand for.</param>
/// <param name="Sure">The page's code says which button that is.</param>
public sealed record Around(string Text, string[] Sends, bool Sure);

/// <summary>What an app may do with a page.</summary>
public enum Access { Open, Official, Person, Closed }

/// <summary>
/// The rules that hold whatever an app asks for. The AI in it can be talked into anything by a page it reads, so nothing here
/// asks one: these are plain comparisons with words, addresses and what the engine says. They are tested in ConnectTests.
/// </summary>
public sealed class Guard(Rules rules)
{
    public Rules Rules => rules;

    // -- pages --------------------------------------------------------------------------------------------------------

    /// <summary>Whether a page may be looked at at all, from its address alone. Asked before anything is read.</summary>
    public (Access Access, string Reason) ForAddress(string url)
    {
        var p = Address.Split(url);
        if (!p.IsWeb || p.Host.Length == 0) return (Access.Closed, "Only web pages can be opened, with addresses that begin with http:// or https://.");
        if (p.User.Length > 0) return (Access.Closed, "This address holds a name or password.");
        return rules.Closed(p.Host) switch
        {
            Rules.Shut.Bank => (Access.Closed, $"{p.Host} looks like a bank or payment site. Bebrow keeps connected apps out of those."),
            Rules.Shut.Money => (Access.Closed, $"{p.Host} is about trading, crypto or betting. Bebrow keeps connected apps out of those."),
            Rules.Shut.Vault => (Access.Closed, $"{p.Host} is a password manager. Bebrow keeps connected apps out of those."),
            Rules.Shut.SignIn => (Access.Person, "This is a page for signing in, and signing in is the person's. Ask them to do it in Bebrow's window, then read the page again."),
            _ => (Access.Open, ""),
        };
    }

    /// <summary>The same with what is on the page.</summary>
    public (Access Access, string Reason) ForPage(Outline o)
    {
        if (ForAddress(o.Url) is { Access: not Access.Open } a) return a;
        if (o.Card || o.Frames.Any(rules.CardFrame)) return (Access.Closed, "This page asks for a card or bank details. Paying is the person's. Ask them to finish in Bebrow's window.");
        if (o.Loose) return (Access.Person, "This page asks for a password or a code. Entering those is the person's. Ask them to do it in Bebrow's window.");
        if (rules.Official(Address.Host(o.Url))) return (Access.Official, "This looks like a government site.");
        return (Access.Open, "");
    }

    // -- steps ---------------------------------------------------------------------------------------------------------

    static readonly Dictionary<Rules.Does, string> Words = new()
    {
        [Rules.Does.Send] = "This may send or publish something.", [Rules.Does.Buy] = "Ordering and paying are yours.", [Rules.Does.Delete] = "This may delete or cancel something.",
        [Rules.Does.Agree] = "This may agree to something for you.", [Rules.Does.Account] = "Signing in and accounts are yours.", [Rules.Does.File] = "This may save or install a file.",
    };

    static Ruling About(Rules.Does d, Eased eased = Eased.No) => new(d is Rules.Does.Buy or Rules.Does.Account ? Leave.Yours : Leave.Each, Words[d], d, Eased: eased);

    /// <summary>How far “Do everything without asking” goes for a button with this name.</summary>
    /// <param name="also">What the page's code calls it besides: “Submit” can be “Place your order” there.</param>
    /// <param name="box">A box to tick. “Call me back” beside one rings nobody up yet.</param>
    Eased Ease(Rules.Does does, string name, string also = "", bool box = false) => does switch
    {
        _ when (!box && rules.Still(name)) || Amount(name) || rules.Has(name, Rules.Does.Delete) || rules.Has(also, Rules.Does.Delete) => Eased.No,
        Rules.Does.File => Eased.Plain, // “Download the payment receipt” pays nothing
        _ when rules.Has(name, Rules.Does.Buy) || rules.Has(name, Rules.Does.Account) || rules.Has(also, Rules.Does.Buy) || rules.Has(also, Rules.Does.Account) => Eased.No, // “Submit order”
        Rules.Does.Send or Rules.Does.Nothing => Eased.Plain,
        Rules.Does.Agree => rules.Answers(name) ? Eased.Answer : Eased.Notice,
        _ => Eased.No,
    };

    /// <summary>Whether the person's “Do everything without asking” covers a step that would be asked about otherwise.</summary>
    /// <param name="page">The page as it is now. Government sites, addresses at home and pages that ask for a password are not covered.</param>
    public bool Covers(Ruling r, Outline page, Around around)
    {
        if (r.Eased == Eased.No || r.Leave is Leave.Yours or Leave.Never) return false;
        if (ForPage(page).Access != Access.Open || Inward(Address.Host(page.Url))) return false;
        if (r.Does != Rules.Does.File && (rules.PaysAt(page.Url) || rules.Pays(around.Text) || (Amount(around.Text) && rules.Totals(around.Text)))) return false;
        if (r.Eased is Eased.Answer or Eased.Notice && rules.Cookies(around.Text)) return !around.Sends.Any(rules.Refuses);
        if (r.Eased == Eased.Answer) return !rules.Weighs(around.Text);
        if (r.Eased == Eased.Notice) return false;
        if (r.Eased != Eased.Enter) return true;
        // Where the page's code does not say what Enter does, a mail has “Discard” beside “Send”, and that is not what is meant.
        var sends = !around.Sure && around.Sends.Any(b => rules.Of(b, false) == Rules.Does.Send);
        return around.Sends.All(b => (rules.Of(b, false), rules.Answers(b)) switch
        {
            (Rules.Does.Buy or Rules.Does.Account, _) => false,
            (Rules.Does.Delete, _) => sends,
            (Rules.Does.Agree, var answer) => sends || (answer && !rules.Weighs(around.Text)),
            _ => sends || Ease(Rules.Does.Send, b) != Eased.No,
        });
    }

    /// <summary>A question of a page that only wants to be sure, such as “Send it now?”.</summary>
    public bool Harmless(string question) => !Foreign(question) && !Amount(question) && !rules.Pays(question) && !rules.Weighs(question) && rules.Trick(question).Length == 0;

    /// <summary>A sum of money, like “$25”, “25 €” or “Rs 500”.</summary>
    public static bool Amount(string s)
    {
        for (var i = 0; i < s.Length; i++)
            if (char.GetUnicodeCategory(s[i]) == System.Globalization.UnicodeCategory.CurrencySymbol && ((i + 1 < s.Length && char.IsDigit(s[i + 1])) || (i + 2 < s.Length && char.IsDigit(s[i + 2])) || (i > 0 && char.IsDigit(s[i - 1])) || (i > 1 && char.IsDigit(s[i - 2])))) return true;
        var words = Rules.Words(s);
        for (var i = 0; i < words.Count; i++)
            if (words[i] is "rs" or "npr" or "inr" or "usd" or "eur" or "gbp" or "रु" or "रू" && ((i + 1 < words.Count && char.IsDigit(words[i + 1][0])) || (i > 0 && char.IsDigit(words[i - 1][0])))) return true;
        return false;
    }

    /// <summary>A click on this, on this page.</summary>
    /// <param name="wary">The page, or one before it, tried to give orders to the AI.</param>
    public Ruling Click(Control c, Outline page, bool wary)
    {
        var (access, why) = ForPage(page);
        if (access is Access.Closed) return new(Leave.Never, why);
        if (c.Disabled) return new(Leave.Never, "It is switched off on the page.");
        if (c.Kind == "file") return new(Leave.Yours, "Choosing a file is yours.", Rules.Does.File);
        if (c.Kind == "choice") return new(Leave.Never, "To pick from a list, use choose.");
        var link = c.Kind == "link";
        var name = c.Name;
        var does = rules.Of(name, link);
        if (does == 0 && rules.Of(c.Also, link) is not 0 and var also) (does, name) = (also, c.Also);
        if (c.Saves) return About(Rules.Does.File, Ease(Rules.Does.File, name, c.Also));
        if (link)
        {
            var go = Go(c.Href, page.Url, wary);
            if (go.Leave == Leave.Never || does == 0 || (does == Rules.Does.Account && !rules.Acts(c.Href))) return go;
            // A link only opens a page, as a rule. Some do more, so the ones that say so are asked about.
            return go.Leave == Leave.Each ? go : new(Leave.Each, Words[does] is var w && does is Rules.Does.Buy or Rules.Does.Account ? "" : w, does, Eased: Ease(does, name, c.Also));
        }
        if (does != 0) return About(does, Ease(does, name, c.Also, c.Kind == "check"));
        if (c.Kind == "jump") return new(Leave.Free);
        if (access == Access.Person || c.Personal) return new(Leave.Yours, access == Access.Person ? "This page asks for a password or a code. Signing in is yours." : "This form asks for a password, a card or a code, so sending it is yours.", Rules.Does.Account);
        if (access == Access.Official) return new(Leave.Each, why);
        if (c.Submits && c.Form == "post") return new(Leave.Each, "This sends a form.", Rules.Does.Send, Eased: Ease(Rules.Does.Send, name, c.Also));
        if (wary) return new(Leave.Each);
        if (rules.EachTime(c.Name)) return new(Leave.Each, "Other people may notice this, or it may change something for good.", Eased: Ease(Rules.Does.Nothing, name, c.Also, c.Kind == "check"));
        if (c.Name.Length == 0) return new(Leave.Site, "The page does not say what this does.", Key: "nameless", Eased: Ease(Rules.Does.Nothing, "", c.Also));
        if (!rules.Knows(page.Language) || Foreign(c.Name)) return new(Leave.Site, "Bebrow does not know this language well enough to tell which buttons send, buy or delete.", Key: "language");
        return new(Leave.Site);
    }

    /// <summary>Opening an address from this page, or from nowhere.</summary>
    public Ruling Go(string url, string from, bool wary)
    {
        var p = Address.Split(url);
        if (!p.IsWeb || p.Host.Length == 0) return new(Leave.Never, "Only web pages can be opened, with addresses that begin with http:// or https://.");
        if (ForAddress(url) is (Access.Closed, var why)) return new(Leave.Never, why);
        if (Inward(p.Host) && Address.Split(from) is { IsWeb: true, Host: var here } && !Inward(here)) return new(Leave.Never, "A page from outside must not lead to an address on this computer or its own network.");
        if (rules.Acts(url)) return new(Leave.Each, "Opening this address may already do something.", Eased: rules.OnlyFetches(url) ? Eased.Plain : Eased.No);
        return new(wary ? Leave.Each : Leave.Free);
    }

    /// <summary>Typing this text into this field.</summary>
    public Ruling Type(Control c, Outline page, string text, bool enter, bool wary)
    {
        var (access, why) = ForPage(page);
        if (access is Access.Closed) return new(Leave.Never, why);
        if (c.Kind != "field") return new(Leave.Never, "That is not a field.");
        if (c.Disabled || c.ReadOnly) return new(Leave.Never, "The page does not let anybody type there.");
        if (c.Type is "password" or "card" or "secret") return new(Leave.Yours, c.Type == "password" ? "Passwords are yours to type." : c.Type == "card" ? "Card and bank numbers are yours to type." : "Codes and ID numbers are yours to type.");
        if (text.Length > 20_000) return new(Leave.Never, "That is too long to type.");
        if (Clean(text, rules) != text) return new(Leave.Never, "Card numbers and codes are not typed for anybody.");
        if (text.Any(ch => ch is '\n' or '\r') && c.Type != "long") return new(Leave.Never, "That field holds one line.");
        if (enter && Enter(c, page) is { Leave: not Leave.Free } e) return e;
        return new(wary ? Leave.Each : Leave.Site);
    }

    /// <summary>The Enter key in this field. In a search it looks something up; elsewhere it may send what stands there.</summary>
    public Ruling Enter(Control c, Outline page)
    {
        if (c.Personal || ForPage(page).Access == Access.Person) return new(Leave.Yours, "Enter would send a form with a password, a card or a code, so that is yours.", Rules.Does.Account);
        if (c.Type == "search" || (c.Form == "get" && c.Alone) || (c.Picks && c.Type != "long")) return new(Leave.Free);
        return new(Leave.Each, "Enter may send this.", Rules.Does.Send, Eased: Eased.Enter);
    }

    /// <summary>Giving files to this field, or to the window that this button opens.</summary>
    public Ruling Upload(Control c, Outline page, bool wary)
    {
        var (access, why) = ForPage(page);
        if (access is Access.Closed) return new(Leave.Never, why);
        if (c.Disabled) return new(Leave.Never, "It is switched off on the page.");
        if (c.Kind != "file")
        {
            if (c.Kind is not ("button" or "thing" or "check")) return new(Leave.Never, "That does not take a file. Name the field for the file, or the button that opens the window for choosing one.");
            var press = Click(c, page, wary);
            if (press.Leave == Leave.Never) return press;
            if (press.Leave == Leave.Yours || press.Does is Rules.Does.Delete or Rules.Does.Agree) return new(Leave.Never, "That button is not for choosing a file.");
        }
        if (access == Access.Person || c.Personal) return new(Leave.Yours, "This page asks for a password, a card or a code, so choosing a file here is yours.", Rules.Does.File);
        return new(Leave.Each, access == Access.Official ? why : "The site gets the whole file.", Rules.Does.File, Eased: Eased.Plain);
    }

    public Ruling Choose(Control c, Outline page, bool wary)
    {
        var (access, why) = ForPage(page);
        if (access == Access.Closed) return new(Leave.Never, why);
        if (c.Kind != "choice" || c.Disabled) return new(Leave.Never, "That is not a list to choose from.");
        return new(wary ? Leave.Each : Leave.Site);
    }

    static readonly HashSet<string> Editing = ["Ctrl+A", "Ctrl+B", "Ctrl+C", "Ctrl+I", "Ctrl+S", "Ctrl+U", "Ctrl+V", "Ctrl+X", "Ctrl+Y", "Ctrl+Z"];
    static readonly HashSet<string> Moving = ["Escape", "Tab", "Shift+Tab", "ArrowUp", "ArrowDown", "ArrowLeft", "ArrowRight", "PageUp", "PageDown", "Home", "End"];

    /// <summary>Pressing a key. Many sites have shortcuts of one letter that send or delete.</summary>
    /// <param name="on">What has the keyboard.</param>
    public Ruling Key(string key, Control? on, Outline page, bool wary)
    {
        if (ForPage(page) is (Access.Closed, var why)) return new(Leave.Never, why);
        if (Moving.Contains(key)) return new(Leave.Site);
        if (key == "Enter" && on is { Kind: "field" }) return Enter(on, page) is { Leave: Leave.Free } ? new(wary ? Leave.Each : Leave.Site) : Enter(on, page);
        if (key is "Enter" or "Space" && on is not null) return Click(on, page, wary);
        if (key is "Backspace" or "Delete" && on is { Kind: "field" }) return new(wary ? Leave.Each : Leave.Site);
        if (key.EndsWith("+Enter", StringComparison.Ordinal) && on is { Kind: "field" }) return Enter(on, page) is { Leave: Leave.Yours } yours ? yours : new(Leave.Each, "Enter may send this.", Rules.Does.Send, Eased: Eased.Enter);
        return new(Leave.Each, "A key can be a shortcut for anything on this page.", Eased: on is { Kind: "field" } && (key.Length == 1 || Editing.Contains(key)) ? Eased.Plain : Eased.No);
    }

    /// <summary>An address that carries nothing out: no words after a question mark, nothing long.</summary>
    public bool Simple(string url)
    {
        var p = Address.Split(url);
        if (p.User.Length > 0) return false;
        if (rules.Search(p.Host)) return url.Length < 400;
        return p.Rest.Length <= 100 && p.Rest.IndexOfAny(['?', '#', '%', '=']) < 0 && p.Host.Length <= 40 && p.Host.Split('.').All(l => l.Length <= 24);
    }

    /// <summary>An address like people make them to look something up: a few words and numbers. Not one that could carry a piece of
    /// a page, a code or somebody's mail address to a stranger. Enough where the person lets the app read any site.</summary>
    public bool Ordinary(string url)
    {
        if (Simple(url)) return true;
        var p = Address.Split(url);
        if (url.Length > 500 || p.User.Length > 0 || p.Host.Length > 60 || p.Host.Split('.').Any(l => l.Length > 30)) return false;
        string rest;
        try { rest = Uri.UnescapeDataString(p.Rest); }
        catch (UriFormatException) { return false; }
        if (rest.Contains('@') || rest.Length > 200) return false;
        var words = Rules.Words(rest.Replace('+', ' ').Replace('_', ' ').Replace('-', ' '));
        return words.Count <= 24 && words.All(w => w.Length <= 24 && w.Count(char.IsAsciiDigit) <= 8);
    }

    // -- text ------------------------------------------------------------------------------------------------------------

    /// <summary>An address on this computer or in the network at home, like a router's. Pages from outside must not lead there.</summary>
    public static bool Inward(string host) => Address.IsLocal(host) || IsNumbers(host) || !host.Contains('.');

    static bool IsNumbers(string host) => host.StartsWith('[') || host.All(c => char.IsAsciiDigit(c) || c is '.' or 'x' or (>= 'a' and <= 'f')) && host.Any(char.IsAsciiDigit) && !host.Any(c => c is >= 'g' and <= 'z' and not 'x') && LastIsNumber(host);
    static bool LastIsNumber(string host) => host[(host.LastIndexOf('.') + 1)..] is { Length: > 0 } last && (last.All(char.IsAsciiDigit) || last.StartsWith("0x", StringComparison.Ordinal));

    public static bool SameSite(string a, string b) => Address.Host(a) is { Length: > 0 } x && Address.Host(b) is { Length: > 0 } y && Blocker.Site(x) == Blocker.Site(y);

    /// <summary>Letters of a script that the word lists have nothing for, like Greek or Thai.</summary>
    static bool Foreign(string name)
    {
        foreach (var c in name)
            if (char.IsLetter(c) && !(c < '\u0250' || c is >= '\u0400' and <= '\u04ff' or >= '\u0600' and <= '\u06ff' or >= '\u0900' and <= '\u097f' or >= '\u1e00' and <= '\u1eff' or >= '\u3040' and <= '\u30ff' or >= '\u3400' and <= '\u9fff' or >= '\uac00' and <= '\ud7af' or >= '\uff00' and <= '\uffef')) return true;
        return false;
    }

    /// <summary>An address without what follows the ? and #, where sessions and codes sit.</summary>
    public static string Bare(string url) => url.IndexOfAny(['?', '#']) is >= 0 and var i ? url[..i] : url;

    /// <summary>A page that only stands there while a site looks at the browser.</summary>
    public bool Checks(Outline page) => page.Lines.Count < 40 && rules.Checking(page.Title);

    /// <summary>Text without characters that cannot be seen and without line breaks.</summary>
    public static string Plain(string s)
    {
        if (!s.Any(c => c < ' ' || Rules.Hidden(c) || c is '\u2028' or '\u2029')) return s;
        var b = new StringBuilder(s.Length);
        foreach (var c in s) if (c is '\n' or '\r' or '\t' or '\u2028' or '\u2029') b.Append(' '); else if (c >= ' ' && !Rules.Hidden(c)) b.Append(c);
        return b.ToString();
    }

    public static string Shorten(string s, int n) => s.Length <= n ? s : s[..(n - 1)].TrimEnd() + "…";

    /// <summary>Text with card numbers and one-time codes taken out. What is taken out is never sent anywhere.</summary>
    public static string Clean(string s, Rules rules)
    {
        StringBuilder? b = null;
        var copied = 0;
        for (var i = 0; i < s.Length; i++)
        {
            if (!char.IsAsciiDigit(s[i]) || (i > 0 && (char.IsLetterOrDigit(s[i - 1]) || s[i - 1] is '.' or ','))) continue;
            // A run of digits, in groups with single blanks or dashes between them.
            int end = i, digits = 0, group = 0;
            var groups = new List<int>();
            for (var j = i; j < s.Length; j++)
            {
                if (char.IsAsciiDigit(s[j])) { digits++; group++; end = j + 1; }
                else if (s[j] is ' ' or '-' or '\u00a0' && j + 1 < s.Length && char.IsAsciiDigit(s[j + 1])) { groups.Add(group); group = 0; }
                else break;
            }
            groups.Add(group);
            var taken = "";
            if (digits is >= 13 and <= 19 && s[i] is not ('0' or '1' or '7' or '9') /* the number of a book begins with 978 */ && CardGroups(groups) && Luhn(s.AsSpan(i, end - i))) taken = "(a card number, left out)";
            else
            {
                var first = i;
                while (first < s.Length && char.IsAsciiDigit(s[first])) first++;
                var one = first - i;
                var pair = groups is [3, 3] or [4, 4];
                if ((one is >= 4 and <= 8 && (first >= s.Length || !(char.IsLetter(s[first]) || s[first] is '.' or ',' or '/' or ':' or '%' && first + 1 < s.Length && char.IsAsciiDigit(s[first + 1]))) || pair) && !(one == 4 && !pair && Year(s, i)) && NearCode(s, i, one == 4 && !pair ? 24 : 70, rules))
                    (taken, end) = ("(a code, left out)", pair ? end : first);
                else end = first;
            }
            if (taken.Length > 0) { b ??= new(); b.Append(s, copied, i - copied).Append(taken); copied = end; }
            i = end;
        }
        return b is null ? s : b.Append(s, copied, s.Length - copied).ToString();
    }

    /// <summary>“Building Code, edition 2025” is a year. “The code is 2025” is none.</summary>
    static bool Year(string s, int at) => s[at] is '1' && s[at + 1] is '9' || s[at] is '2' && s[at + 1] is '0' ? !(s[..at].TrimEnd() is var before && (before.EndsWith(':') || before.EndsWith(" is", StringComparison.OrdinalIgnoreCase) || before.EndsWith('='))) : false;

    static bool CardGroups(List<int> g) => g.Count == 1 || g is [4, 4, 4, _] or [4, 6, _] or [4, 4, 4, 4, _];

    static bool Luhn(ReadOnlySpan<char> s)
    {
        int sum = 0, n = 0;
        for (var i = s.Length - 1; i >= 0; i--)
        {
            if (!char.IsAsciiDigit(s[i])) continue;
            var d = s[i] - '0';
            if (n++ % 2 == 1 && (d *= 2) > 9) d -= 9;
            sum += d;
        }
        return sum % 10 == 0 && sum > 0;
    }

    static bool NearCode(string s, int at, int before, Rules rules)
    {
        var near = s[Math.Max(0, at - before)..Math.Min(s.Length, at + before / 2)];
        var words = Rules.Words(near);
        for (var i = 0; i < words.Count; i++)
            if (rules.CodeWord(words[i]) && !(i > 0 && rules.NotCodeWord(words[i - 1]))) return true;
        return false;
    }
}
