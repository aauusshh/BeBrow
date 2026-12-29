using System.Text;

namespace Bebrow.Connecting;

/// <summary>One thing on a page that can be used, as the page script describes it.</summary>
public sealed record Control(int Ref, string Kind, string Name)
{
    /// <summary>A second name that only the page's code has, not its text.</summary>
    public string Also { get; init; } = "";
    public string Href { get; init; } = "";
    public string Type { get; init; } = "";
    /// <summary>What stands in a field, whether a box is ticked, what is chosen in a list.</summary>
    public string State { get; init; } = "";
    public string[] Options { get; init; } = [];
    public int MoreOptions { get; init; }
    /// <summary>How its form is sent: "get", "post", or "" outside a form.</summary>
    public string Form { get; init; } = "";
    public bool Submits { get; init; }
    public bool Alone { get; init; }
    /// <summary>Its form asks for a password, a card or a code too.</summary>
    public bool Personal { get; init; }
    public bool Disabled { get; init; }
    public bool ReadOnly { get; init; }
    public bool NewTab { get; init; }
    public bool Saves { get; init; }
    public bool? Open { get; init; }
    /// <summary>Chosen among several, like the tab of a page or the page of a list.</summary>
    public bool Now { get; init; }
    public bool Must { get; init; }
    /// <summary>The page does not take what stands in it.</summary>
    public bool Wrong { get; init; }
    /// <summary>A list is open below the field, and Enter picks from it.</summary>
    public bool Picks { get; init; }
    /// <summary>The words just before it, which name a field that has no name of its own.</summary>
    public string Before { get; init; } = "";
    /// <summary>What an empty field shows in grey.</summary>
    public string Hint { get; init; } = "";
    /// <summary>The name stands for a picture. There are no words of it on the page.</summary>
    public bool Picture { get; init; }
    /// <summary>A whole card or row that can be pressed. What is written on it follows as text of the page.</summary>
    public bool Large { get; init; }

    /// <summary>Another control on the page has the same name but does something else, or the name is long: then it goes by its number.</summary>
    public bool Numbered { get; init; } = true;

    /// <summary>The brackets belong to BeBrow. A page's own words cannot close them.</summary>
    static string Quoted(string s) => Guard.Plain(s).Replace('[', '(').Replace(']', ')');

    public static Control From(JsonMap m) => new((int)m.Number("r"), m.Text("k"), Quoted(m.Text("n")))
    {
        Also = Quoted(m.Text("a")), Href = m.Text("h"), Type = m.Text("t"), State = Quoted(m.Text("v")),
        Options = [.. m.List("o").OfType<string>().Select(Quoted)], MoreOptions = (int)m.Number("more"), Form = m.Text("f"), Submits = m.Flag("s"), Alone = m.Flag("alone"),
        Personal = m.Flag("own"), Disabled = m.Flag("d"), ReadOnly = m.Flag("ro"), NewTab = m.Flag("new"), Saves = m.Flag("save"),
        Open = m.TryGetValue("open", out var o) ? o as bool? : null, Now = m.Flag("now"), Must = m.Flag("must"), Wrong = m.Flag("bad"), Hint = Quoted(m.Text("hint")), Picks = m.Flag("list"), Picture = m.Flag("pic"), Large = m.Flag("large"),
    };

    /// <summary>The same control as a moment ago, as far as anybody can tell from outside.</summary>
    public bool Same(Control c) => c.Name == Name && c.Also == Also && c.Href == Href && c.Kind == Kind && c.Submits == Submits && c.Type == Type;

    /// <summary>What stands beside a name that eyes.js took from the page's code, because the button shows only an icon.</summary>
    public const string FromIcon = "a guess from its icon";

    /// <summary>A link without a text, such as an arrow, is known by where it leads.</summary>
    public string Named()
    {
        if (Name.Length > 0) return Name;
        if (Kind != "link") return Kind is "button" or "thing" ? "(no name)" : "";
        var way = Guard.Bare(Address.Split(Href).Rest).Trim('/');
        return $"({(way.Length > 0 ? Guard.Shorten(way[(way.LastIndexOf('/') + 1)..], 24) : "no name")})";
    }

    /// <summary>As the app reads it: [Reviews] or [12 Reviews] is a link, [13 button Show more], [14 field City: Pokhara]. Every
    /// character here is paid for again and again, so there are few.</summary>
    /// <summary>What a list has to choose from.</summary>
    public string Offers(int n) => string.Join("/", Options.Take(n)) + (Options.Length + MoreOptions - n is > 0 and var more ? $" and {more} more" : "");

    public string Say(string site, bool number = true)
    {
        var s = new StringBuilder("[");
        if (number && Numbered) s.Append(Ref).Append(' ');
        s.Append(Kind switch { "link" or "jump" => Large ? "link " : "", "thing" => "button ", "field" => Type == "search" ? "search " : "field ", "check" => Type == "radio" ? "radio " : "check ", _ => Kind + " " });
        if (Large) s.Length--; else s.Append(Named()).Append(Also == FromIcon ? $" ({FromIcon})" : "");
        if (Kind == "file" && Name.Length == 0) s.Length--;
        if (Kind == "link" && Address.Host(Href) is { Length: > 0 } there && Blocker.Site(there) != site) s.Append(" > ").Append(there.StartsWith("www.", StringComparison.Ordinal) ? there[4..] : there);
        if (Kind == "field") s.Append(Type is "text" or "long" or "search" ? "" : $" ({Type})").Append(':').Append(State.Length > 0 ? " " + State : "");
        if (Hint.Length > 0) s.Append(" (hint: ").Append(Hint).Append(')');
        if (Kind is "check" or "button" or "thing" or "file" && State.Length > 0) s.Append(": ").Append(State);
        if (Kind == "choice") s.Append($": {State} of {Offers(Options.Length)}");
        if (Disabled) s.Append(", disabled");
        if (Open is { } o) s.Append(o ? ", open" : ", closed");
        if (Now) s.Append(", selected");
        if (Must) s.Append(", required");
        if (Wrong) s.Append(", not accepted");
        return s.Append(']').ToString();
    }
}

/// <summary>One line of a page. Key is its text without numbers, to compare it with a line of another page.</summary>
public readonly record struct PageLine(string Text, string Key, string Zone);

/// <summary>What a page says and offers, as text: headings, paragraphs and numbered controls. No pictures, no code, nothing
/// that a person could not see.</summary>
public sealed class Outline
{
    public string Url { get; private init; } = "";
    /// <summary>Which loading of the page this is. Numbers of controls hold for one of them only.</summary>
    public string Doc { get; private init; } = "";
    public string Title { get; private init; } = "";
    public string Language { get; private init; } = "";
    public string Picked { get; private init; } = "";
    /// <summary>What went wrong in the reader itself, for the tests.</summary>
    public string Torn { get; private init; } = "";
    public bool Password { get; private init; }
    public bool Card { get; private init; }
    public bool Secret { get; private init; }
    /// <summary>A field for a password, a card or a code stands outside any form, so nobody can tell which button belongs to it.</summary>
    public bool Loose { get; private init; }
    /// <summary>There is more on the page than was read.</summary>
    public bool Full { get; private init; }
    /// <summary>The rest of the page is still on its way.</summary>
    public bool Half { get; private init; }
    /// <summary>How many screens of the page lie below what is shown.</summary>
    public double Below { get; private init; }
    /// <summary>When it was read, in milliseconds.</summary>
    long At { get; } = Environment.TickCount64;
    public List<PageLine> Lines { get; } = [];
    public Dictionary<int, Control> Controls { get; } = [];
    public List<string> Frames { get; } = [];
    /// <summary>Words on the page that are meant for an AI, "" when none were noticed.</summary>
    public string Trick { get; private set; } = "";
    public bool TrickHidden { get; private set; }

    /// <param name="url">The address as the browser itself knows it, never what the page says.</param>
    public static Outline? Read(string json, string url, Rules rules)
    {
        if (Json.TryParse(json) is not JsonMap m) return null;
        var o = new Outline
        {
            Url = url, Doc = m.Text("doc"), Title = Guard.Clean(Guard.Plain(m.Text("title")), rules), Language = m.Text("lang"), Torn = m.Text("torn"), Picked = Guard.Clean(Guard.Plain(m.Text("picked")), rules),
            Password = m.Flag("password"), Card = m.Flag("card"), Secret = m.Flag("secret"), Loose = m.Flag("loose"), Full = m.Flag("full"), Half = m.Flag("half"), Below = m.Number("below"),
        };
        foreach (var f in m.List("frames").OfType<string>()) o.Frames.Add(f.ToLowerInvariant());
        var site = Blocker.Site(Address.Host(url));
        var all = new StringBuilder();
        var told = new HashSet<(string, string)>();
        var row = false; // the line before is an entry of a list that holds nothing but links, so the next one can join it
        var lines = m.List("lines").OfType<JsonList>().ToList();
        var spare = o.Sort(lines);
        foreach (var l in lines)
        {
            StringBuilder s = new(), k = new();
            string lead = "", zone = "", near = "", before = "";
            var words = false;
            var bareEnd = false; // what came last was a link said in plain words, and its sentence goes on right behind it
            // Names alone, as in a menu, need no brackets. In a sentence they show what can be pressed.
            var names = !l.OfType<string>().Any(t => t.Any(char.IsLetterOrDigit));
            foreach (var part in l)
            {
                if (part is string text) { all.Append(text); if (zone.Length > 0 && names) continue; text = Guard.Plain(text); if (bareEnd && text.Length > 0 && text[0] != ' ') { Glue(s); Glue(k); } bareEnd = false; if (text.Trim(' ', '|', ':', '*', '.').Length > 0) near = text; words |= text.Any(char.IsLetterOrDigit); if (s.Length > 0 && s[^1] == ' ') text = text.TrimStart(); if (text.Length > 0 && text[0] is ',' or '.' or ';' or ':' or '!' or '?' or ')') { Close(s); Close(k); } s.Append(text); k.Append(text); }
                else if (part is JsonMap c && c.ContainsKey("is")) (lead, zone, before) = (c.Text("is") switch { "li" => "- ", ['h', var n] => new string('#', n - '0') + " ", _ => "" }, c.Text("z"), new(' ', Math.Clamp((int)c.Number("pad"), 0, 60)));
                else if (part is JsonMap f && f.ContainsKey("frame")) { words = true; var said = f.Text("frame") is { Length: > 0 } host ? $"(a part from {host} that was not read)" : "(a part that was not read)"; s.Append(said); k.Append(said); }
                else if (part is JsonMap map)
                {
                    var control = o.Controls[(int)map.Number("r")];
                    if (control.Kind == "choice" && control.Options.Length + control.MoreOptions > 20) o._long.Add((control.Offers(control.Options.Length), control.Offers(10)));
                    all.Append(' ').Append(control.Name).Append(' ').Append(control.Also).Append(' ').AppendJoin(" . ", control.Options).Append(' ');
                    if (spare.Contains(control.Ref)) continue;
                    // A long name that was a link a moment ago already is said again in plain words, without number and brackets.
                    var again = control is { Kind: "link", Numbered: true, Large: false } && !told.Add((control.Href, control.Name));
                    if (control.Kind is "field" or "choice" && (near.Length > 0 ? near : o.Lines.Count > 0 ? o.Lines[^1].Text : "") is { Length: > 0 and < 80 } label && !label.Contains(']')) o.Controls[control.Ref] = control with { Before = label.Trim(' ', '|', ':', '*') };
                    near = "";
                    bareEnd = again;
                    var bare = again || (zone.Length > 0 && names && control is { Kind: "link" or "jump", Numbered: false });
                    foreach (var (to, number) in ((StringBuilder, bool)[])[(s, true), (k, false)])
                    {
                        if (to.Length > 0 && to[^1] is not (' ' or '(')) to.Append(' ');
                        to.Append(bare ? control.Named() : control.Say(site, number)).Append(zone.Length > 0 && names ? " · " : " ");
                    }
                }
            }
            all.Append(" . ");
            var line = Guard.Clean(s.ToString().Trim(' ', '·'), rules);
            if (line.Length == 0) continue;
            var key = k.ToString().Trim();
            if (zone.Length > 0)
            {
                // A menu and the foot of a page are all said, but close together.
                if (o.Lines.Count > 0 && o.Lines[^1] is var above && above.Zone == zone && above.Text.Length + line.Length < 400) o.Lines[^1] = new(above.Text + " · " + line, above.Key + " " + key, zone);
                else o.Lines.Add(new($"{zone}: {line}", key, zone));
                row = false;
                continue;
            }
            var plain = !words && lead == "- " && line.Length < 90;
            if (plain && row && o.Lines[^1] is var last && last.Zone == zone && last.Text.Length + line.Length < 260) o.Lines[^1] = new(last.Text + " " + line, last.Key + " " + key, zone);
            else o.Lines.Add(new(before + (plain ? "" : lead) + line, key, zone));
            row = plain;
        }
        // The picture beside a heading often has the same name. That is no text of the page, so once is enough.
        for (var i = o.Lines.Count - 1; i >= 0; i--)
            if (Pictured(o.Lines[i].Text) is { Length: > 0 } picture && new[] { i - 1, i + 1, i + 2 }.Any(j => j >= 0 && j < o.Lines.Count && string.Join(' ', Rules.Words(o.Lines[j].Text)).Contains(picture, StringComparison.Ordinal))) o.Lines.RemoveAt(i);
        static string Pictured(string line) => line.StartsWith("(picture: ", StringComparison.Ordinal) && line.EndsWith(')') && line.IndexOf(')') == line.Length - 1 ? string.Join(' ', Rules.Words(line[10..^1])) : "";
        static void Glue(StringBuilder b) { if (b.Length > 0 && b[^1] == ' ') b.Length--; }
        static void Close(StringBuilder b) { if (b.Length > 1 && b[^1] == ' ' && b[^2] == ']') b.Length--; }
        o.Trick = rules.Trick(all.ToString());
        if (o.Trick.Length == 0 && rules.Trick(m.Text("hidden")) is { Length: > 0 } dark) (o.Trick, o.TrickHidden) = (dark, true);
        return o;
    }

    /// <summary>Takes in all controls. Decides which need a number, and which links are only the picture of the one beside them,
    /// such as the photo above the name of a thing in a shop. Words that stand on the page are never left out.</summary>
    /// <returns>The links that need not be said.</returns>
    HashSet<int> Sort(List<JsonList> lines)
    {
        var spare = new HashSet<int>();
        var near = new Dictionary<string, (Control C, int Line)>(StringComparer.Ordinal);
        for (var i = 0; i < lines.Count; i++)
            foreach (var part in lines[i])
            {
                if (part is not JsonMap m || !m.ContainsKey("r")) continue;
                var c = Control.From(m);
                if (c.Kind == "link" && c.Href.Length > 0)
                {
                    if (near.TryGetValue(c.Href, out var other) && i - other.Line <= 4 && (c.Picture || other.C.Picture))
                    {
                        // A name cut short on the page, like “A Light in the …”, is completed with that of the picture.
                        static string Whole(Control words, Control picture) => words.Name.TrimEnd('.', '…', ' ') is { Length: > 3 } cut && cut.Length < words.Name.Length && picture.Name.StartsWith(cut, StringComparison.Ordinal) ? picture.Name : words.Name;
                        if (c.Picture) { spare.Add(c.Ref); if (Whole(other.C, c) is var w && w != other.C.Name) Controls[other.C.Ref] = other.C with { Name = w }; }
                        else { spare.Add(other.C.Ref); c = c with { Name = Whole(c, other.C) }; }
                    }
                    if (!spare.Contains(c.Ref)) near[c.Href] = (c, i);
                }
                Controls[c.Ref] = c;
            }
        foreach (var same in Controls.Values.Where(c => c.Name.Length is > 1 and <= 32).GroupBy(c => c.Name[0] == '^' ? c.Name : string.Join(' ', Rules.Words(c.Name))).ToList())
            if (same.Key.Length > 1 && !same.Key.All(char.IsAsciiDigit) && same.All(c => c.Kind is "link" or "jump" && !c.Large && c.Href == same.First().Href))
                foreach (var c in same) Controls[c.Ref] = c with { Numbered = false };
        return spare;
    }

    string More => Math.Ceiling(Below) is var n && n > 1 ? $"{n:0} more screens" : "1 more screen";
    string Head(int tab) => $"tab {tab}: {Guard.Shorten(Title, 200)} | {Guard.Shorten(Url, 300)}\n";

    /// <summary>The page as text. All of it, in parts if it is long: nothing is left out without a word.</summary>
    /// <param name="from">The line to begin with, for the next part of a long page.</param>
    public string Say(int tab, int limit, int from = 0)
    {
        var s = new StringBuilder(Head(tab));
        int first = Math.Clamp(from, 0, Lines.Count), i = first;
        if (first > 0) s.Append($"(from line {first})\n");
        for (; i < Lines.Count; i++)
        {
            var text = Short(Lines[i].Text);
            if (s.Length + text.Length > limit && i > first) break;
            s.Append(text).Append('\n');
        }
        if (i < Lines.Count) s.Append($"(line {i} of {Lines.Count}; read with from={i} for more)\n");
        else if (Half) s.Append("(the page is still loading, so its end is missing here; read again for the rest)\n");
        else if (Full) s.Append("(the page is longer than what can be read)\n");
        else if (Below >= .5) s.Append($"({More} below; some pages load more when scrolled)\n");
        return s.ToString();
    }

    /// <summary>Only what is new since the page was last read. A step usually changes little.</summary>
    public string Since(Outline? old, int tab, int limit)
    {
        if (old is null || old.Doc != Doc || Lines.Count == 0) return Say(tab, limit);
        var before = new Dictionary<string, int>();
        foreach (var l in old.Lines) before[l.Text] = before.GetValueOrDefault(l.Text) + 1;
        var fresh = new List<string>();
        var size = 0;
        // A line in which only a number was added or dropped says nothing new, as long as its numbers are still good.
        var same = old.Lines.GroupBy(l => l.Key).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.First().Text);
        foreach (var l in Lines)
        {
            if (before.TryGetValue(l.Text, out var n) && n > 0) { before[l.Text] = n - 1; continue; }
            if (same.TryGetValue(l.Key, out var was) && before.GetValueOrDefault(was) > 0 && Numbers(l.Text).All(r => old.Controls.ContainsKey(r))) { before[was]--; continue; }
            fresh.Add(l.Text);
            size += l.Text.Length;
        }
        var gone = before.Values.Sum();
        if (size > limit || (size > 1500 && size * 2 > Lines.Sum(l => l.Text.Length))) return Say(tab, limit);
        var head = old.Url != Url || old.Title != Title ? Head(tab) : "";
        if (fresh.Count == 0) return head + (gone == 0 ? "Nothing on the page changed.\n" : $"{gone} lines are gone, nothing is new.\n");
        return $"{head}New or changed:\n{string.Join('\n', fresh)}\n{(gone > fresh.Count ? $"({gone - fresh.Count} other lines are gone)\n" : "")}";
    }

    static IEnumerable<int> Numbers(string line)
    {
        for (var i = line.IndexOf('['); i >= 0; i = line.IndexOf('[', i + 1))
        {
            var j = i + 1;
            while (j < line.Length && char.IsAsciiDigit(line[j])) j++;
            if (j > i + 1 && j - i < 8 && j < line.Length && line[j] is ' ' or ']') yield return int.Parse(line[(i + 1)..j], System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    /// <summary>A list with sixty countries in it, closed, is no text of the page. Its first choices say what it is about, and find shows them all.</summary>
    string Short(string line)
    {
        foreach (var (whole, few) in _long) if (line.Contains(whole, StringComparison.Ordinal)) line = line.Replace(whole, few);
        return line;
    }
    readonly List<(string Whole, string Few)> _long = [];

    /// <summary>How many lines are new against the page as it was.</summary>
    public int Fresh(Outline old) { var had = old.Lines.Select(l => l.Text).ToHashSet(StringComparer.Ordinal); return Lines.Count(l => !had.Contains(l.Text)); }

    List<string>? _plain;
    /// <summary>The lines as words alone, to look for some.</summary>
    List<string> Bare => _plain ??= [.. Lines.Select(l => string.Join(' ', Rules.Words(l.Text)))];

    /// <summary>Whether these words are on the page, in its title or its text.</summary>
    /// <param name="words">In lower case, with single blanks.</param>
    public bool Holds(string words) => string.Join(' ', Rules.Words(Title)).Contains(words, StringComparison.Ordinal) || Bare.Any(l => l.Contains(words, StringComparison.Ordinal)) || Broken(words).Count > 0;

    /// <summary>Words with a line break in the middle.</summary>
    List<int> Broken(string words) => [.. Enumerable.Range(0, Math.Max(0, Bare.Count - 1)).Where(i => (Bare[i] + ' ' + Bare[i + 1]).Contains(words, StringComparison.Ordinal))];

    /// <summary>The lines with these words, each with the heading above it and its neighbours.</summary>
    public string Find(string words, int tab, int limit)
    {
        var want = Rules.Words(words);
        var phrase = string.Join(' ', want);
        var plain = Bare;
        if (want.Count == 0) // a sign alone, such as £
        {
            if ((phrase = words.Trim()).Length == 0) return Say(tab, limit);
            (want, plain) = ([phrase], [.. Lines.Select(l => l.Text)]);
        }
        List<int> Hits(Func<string, bool> f) => [.. Enumerable.Range(0, plain.Count).Where(i => f(plain[i]))];
        // From the beginning of a word, so that “sort” is not found in “Resorts”.
        static bool Has(string line, string what) { for (var i = line.IndexOf(what, StringComparison.Ordinal); i >= 0; i = line.IndexOf(what, i + 1, StringComparison.Ordinal)) if (i == 0 || line[i - 1] == ' ') return true; return false; }
        var hits = Hits(l => Has(l, phrase));
        if (hits.Count == 0) hits = Hits(l => want.All(w => Has(l, w)));
        if (hits.Count == 0) hits = Hits(l => l.Contains(phrase, StringComparison.Ordinal));
        if (hits.Count == 0) hits = Hits(l => want.All(w => l.Contains(w, StringComparison.Ordinal)));
        if (hits.Count == 0) hits = Broken(phrase);
        if (hits.Count == 0) return Head(tab) + (string.Join(' ', Rules.Words(Title)).Contains(phrase, StringComparison.Ordinal) ? "Only the title of the page has these words\n" : "Not found on this page\n");
        var show = new SortedSet<int>();
        foreach (var h in hits)
        {
            for (var i = Math.Max(0, h - 1); i <= Math.Min(Lines.Count - 1, h + 2); i++) show.Add(i);
            for (var i = h; i >= 0; i--) if (Lines[i].Text.StartsWith('#')) { show.Add(i); break; }
        }
        var s = new StringBuilder(Head(tab)).Append($"({hits.Count} of {Lines.Count} lines match{(hits.Count > 1 || Lines.Count > 60 ? "; … 12 stands for the lines up to 12, read with from=12 goes on there" : "")})\n");
        var last = -1;
        var found = hits.ToHashSet();
        foreach (var i in show)
        {
            var text = found.Contains(i) ? Lines[i].Text : Guard.Shorten(Short(Lines[i].Text), 120); // the neighbours only say where it is
            if (s.Length + text.Length > limit) { s.Append($"(more matches from line {i})\n"); break; }
            if (i > last + 1 && i > 0) s.Append($"… {i}\n");
            s.Append(text).Append('\n');
            last = i;
        }
        return s.ToString();
    }
}
