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

    /// <summary>Another control on the page has the same name but does something else, or the name is long: then it goes by its number.</summary>
    public bool Numbered { get; init; } = true;

    /// <summary>The brackets belong to Bebrow. A page's own words cannot close them.</summary>
    static string Quoted(string s) => Guard.Plain(s).Replace('[', '(').Replace(']', ')');

    public static Control From(JsonMap m) => new((int)m.Number("r"), m.Text("k"), Quoted(m.Text("n")))
    {
        Also = Quoted(m.Text("a")), Href = m.Text("h"), Type = m.Text("t"), State = Quoted(m.Text("v")),
        Options = [.. m.List("o").OfType<string>().Select(Quoted)], MoreOptions = (int)m.Number("more"), Form = m.Text("f"), Submits = m.Flag("s"), Alone = m.Flag("alone"),
        Personal = m.Flag("own"), Disabled = m.Flag("d"), ReadOnly = m.Flag("ro"), NewTab = m.Flag("new"), Saves = m.Flag("save"),
        Open = m.TryGetValue("open", out var o) ? o as bool? : null,
    };

    /// <summary>The same control as a moment ago, as far as anybody can tell from outside.</summary>
    public bool Same(Control c) => c.Name == Name && c.Also == Also && c.Href == Href && c.Kind == Kind && c.Submits == Submits && c.Type == Type;

    /// <summary>A link without a text, such as an arrow, is known by where it leads.</summary>
    public string Named()
    {
        if (Name.Length > 0) return Guard.Shorten(Name, 160);
        if (Kind != "link") return Kind is "button" or "thing" ? "(no name)" : "";
        var way = Guard.Bare(Address.Split(Href).Rest).Trim('/');
        return $"({(way.Length > 0 ? Guard.Shorten(way[(way.LastIndexOf('/') + 1)..], 24) : "no name")})";
    }

    /// <summary>As the app reads it: [Reviews] or [12 Reviews] is a link, [13 button Show more], [14 field City: Pokhara]. Every
    /// character here is paid for again and again, so there are few.</summary>
    public string Say(string site, bool number = true)
    {
        var s = new StringBuilder("[");
        if (number && Numbered) s.Append(Ref).Append(' ');
        s.Append(Kind switch { "link" or "jump" => "", "thing" => "button ", "field" => Type == "search" ? "search " : "field ", _ => Kind + " " });
        s.Append(Named());
        if (Kind == "link" && Address.Host(Href) is { Length: > 0 } there && Blocker.Site(there) != site) s.Append(" > ").Append(there.StartsWith("www.", StringComparison.Ordinal) ? there[4..] : there);
        if (Kind == "field") s.Append(Type is "text" or "long" or "search" ? "" : $" ({Type})").Append(':').Append(State.Length > 0 ? " " + State : "");
        if (Kind == "check") s.Append(State == "on" ? ": on" : ": off");
        if (Kind == "choice") s.Append($": {State} of {string.Join("/", Options)}{(MoreOptions > 0 ? $" and {MoreOptions} more" : "")}");
        if (Disabled) s.Append(", disabled");
        if (Open is { } o) s.Append(o ? ", open" : ", closed");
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
    public bool Password { get; private init; }
    public bool Card { get; private init; }
    public bool Secret { get; private init; }
    /// <summary>A field for a password, a card or a code stands outside any form, so nobody can tell which button belongs to it.</summary>
    public bool Loose { get; private init; }
    /// <summary>There is more on the page than was read.</summary>
    public bool Full { get; private init; }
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
            Url = url, Doc = m.Text("doc"), Title = Guard.Clean(Guard.Plain(m.Text("title")), rules), Language = m.Text("lang"), Picked = Guard.Clean(Guard.Plain(m.Text("picked")), rules),
            Password = m.Flag("password"), Card = m.Flag("card"), Secret = m.Flag("secret"), Loose = m.Flag("loose"), Full = m.Flag("full"), Below = m.Number("below"),
        };
        foreach (var f in m.List("frames").OfType<string>()) o.Frames.Add(f.ToLowerInvariant());
        var site = Blocker.Site(Address.Host(url));
        var all = new StringBuilder();
        var row = false; // the line before is an entry of a list that holds nothing but links, so the next one can join it
        var lines = m.List("lines").OfType<JsonList>().ToList();
        var twins = o.Sort(lines);
        foreach (var l in lines)
        {
            StringBuilder s = new(), k = new();
            string lead = "", zone = "";
            var words = false;
            foreach (var part in l)
            {
                if (part is string text) { all.Append(text); text = Guard.Plain(text); words |= text.Any(char.IsLetterOrDigit); if (s.Length > 0 && s[^1] == ' ') text = text.TrimStart(); if (text.Length > 0 && text[0] is ',' or '.' or ';' or ':' or '!' or '?' or ')') { Close(s); Close(k); } s.Append(text); k.Append(text); }
                else if (part is JsonMap c && c.ContainsKey("is")) (lead, zone) = (c.Text("is") switch { "li" => "- ", ['h', var n] => new string('#', n - '0') + " ", _ => "" }, c.Text("z"));
                else if (part is JsonMap f && f.ContainsKey("frame")) { words = true; var said = f.Text("frame") is { Length: > 0 } host ? $"(a part from {host} that was not read)" : "(a part that was not read)"; s.Append(said); k.Append(said); }
                else if (part is JsonMap map)
                {
                    var control = o.Controls[(int)map.Number("r")];
                    all.Append(' ').Append(control.Name).Append(' ').Append(control.Also).Append(' ').AppendJoin(" . ", control.Options).Append(' ');
                    if (twins.Contains(control.Ref)) continue;
                    foreach (var (to, number) in ((StringBuilder, bool)[])[(s, true), (k, false)])
                    {
                        if (to.Length > 0 && to[^1] is not (' ' or '(')) to.Append(' ');
                        to.Append(control.Say(site, number)).Append(' ');
                    }
                }
            }
            all.Append(" . ");
            var line = Guard.Clean(s.ToString().Trim(), rules);
            if (line.Length == 0) continue;
            var key = k.ToString().Trim();
            var plain = !words && lead == "- " && line.Length < 90;
            if (plain && row && o.Lines[^1] is var last && last.Zone == zone && last.Text.Length + line.Length < 260) o.Lines[^1] = new(last.Text + " " + line, last.Key + " " + key, zone);
            else o.Lines.Add(new((plain ? "" : lead) + line, key, zone));
            row = plain;
        }
        static void Close(StringBuilder b) { if (b.Length > 1 && b[^1] == ' ' && b[^2] == ']') b.Length--; }
        o.Trick = rules.Trick(all.ToString());
        if (o.Trick.Length == 0 && rules.Trick(m.Text("hidden")) is { Length: > 0 } dark) (o.Trick, o.TrickHidden) = (dark, true);
        return o;
    }

    /// <summary>Takes in all controls. Decides which need a number, and which links say the same as the one beside them, like the
    /// picture and the title of one thing in a shop.</summary>
    /// <returns>The links that need not be said.</returns>
    HashSet<int> Sort(List<JsonList> lines)
    {
        var twins = new HashSet<int>();
        var near = new Dictionary<string, (Control C, int Line)>(StringComparer.Ordinal);
        for (var i = 0; i < lines.Count; i++)
            foreach (var part in lines[i])
            {
                if (part is not JsonMap m || !m.ContainsKey("r")) continue;
                var c = Control.From(m);
                if (c.Kind == "link" && c.Href.Length > 0)
                {
                    if (near.TryGetValue(c.Href, out var other) && i - other.Line <= 4)
                    {
                        // One of the two may be cut short, like “A Light in the …”. Two different texts are both said.
                        string mine = c.Name.TrimEnd('.', '…', ' '), before = other.C.Name.TrimEnd('.', '…', ' ');
                        if (mine.Length == 0) twins.Add(c.Ref);
                        else if (before.StartsWith(mine, StringComparison.Ordinal) || mine.StartsWith(before, StringComparison.Ordinal))
                        {
                            twins.Add(other.C.Ref);
                            if (other.C.Name.Length > c.Name.Length) c = c with { Name = other.C.Name };
                        }
                    }
                    if (!twins.Contains(c.Ref)) near[c.Href] = (c, i);
                }
                Controls[c.Ref] = c;
            }
        foreach (var same in Controls.Values.Where(c => c.Name.Length is > 1 and <= 32).GroupBy(c => string.Join(' ', Rules.Words(c.Name))).ToList())
            if (same.Key.Length > 1 && !same.Key.All(char.IsAsciiDigit) && same.All(c => c.Kind == "link" && c.Href == same.First().Href))
                foreach (var c in same) Controls[c.Ref] = c with { Numbered = false };
        return twins;
    }

    string More => Math.Ceiling(Below) is var n && n > 1 ? $"{n:0} more screens" : "1 more screen";
    string Head(int tab) => $"tab {tab}: {Guard.Shorten(Title, 100)} | {Guard.Shorten(Url, 160)}\n";

    /// <summary>The page as text.</summary>
    /// <param name="from">The line to begin with, for the next part of a long page.</param>
    /// <param name="before">The page that was read before this one. What both begin and end with, a site's own frame, is not said again.</param>
    /// <param name="whole">With all menus and the foot of the page.</param>
    public string Say(int tab, int limit, int from = 0, Outline? before = null, bool whole = false)
    {
        var s = new StringBuilder(Head(tab));
        int first = Math.Clamp(from, 0, Lines.Count), end = Lines.Count;
        // Several conversations of an app can share one connection, so what was read long ago may be new to this one.
        if (first == 0 && !whole && before is not null && before.Url != Url && At - before.At < 600_000 && Address.Host(before.Url) == Address.Host(Url))
        {
            while (first < Math.Min(Lines.Count, before.Lines.Count) && Lines[first].Key == before.Lines[first].Key) first++;
            var tail = 0;
            while (tail < Math.Min(Lines.Count, before.Lines.Count) - first && Lines[^(tail + 1)].Key == before.Lines[^(tail + 1)].Key) tail++;
            if (tail > 1) end -= tail;
            if (first + Lines.Count - end is > 0 and var same) s.Append($"({same} lines at the top and bottom are the same as on the page before)\n");
        }
        if (from > 0) s.Append($"(from line {first})\n");
        var i = first;
        while (i < end)
        {
            var zone = Lines[i].Zone;
            if (zone.Length > 0 && !whole)
            {
                var next = i;
                while (next < end && Lines[next].Zone == zone) next++;
                if (Folded(i, next, zone) is { } folded) { s.Append(folded); i = next; continue; }
            }
            if (s.Length + Lines[i].Text.Length > limit && i > first) break;
            s.Append(Lines[i].Text).Append('\n');
            i++;
        }
        if (i < end) s.Append($"(line {i} of {end}; read with from={i} for more)\n");
        else if (Full) s.Append("(the page is longer than what can be read)\n");
        else if (Below >= .5) s.Append($"({More} below; some pages load more when scrolled)\n");
        return s.ToString();
    }

    /// <summary>A long menu as its first names, the foot of a page as a count. Names are enough to click them.</summary>
    string? Folded(int from, int to, string zone)
    {
        var names = new List<string>();
        for (var i = from; i < to; i++)
            foreach (var part in Lines[i].Text.Split('[').Skip(1))
                if (part.IndexOf(']') is > 0 and var close) names.Add(Guard.Shorten(part[..close].TrimStart("0123456789".ToCharArray()).Trim(), 24));
        if (zone == "foot") return names.Count > 3 ? $"(foot of the page: {names.Count} links)\n" : null;
        return names.Count > 10 ? $"(menu: {string.Join(", ", names.Distinct().Take(14))}{(names.Count > 14 ? $" and {names.Count - 14} more" : "")})\n" : null;
    }

    /// <summary>Only what is new since the page was last read. A step usually changes little.</summary>
    public string Since(Outline? old, int tab, int limit)
    {
        if (old is null || old.Doc != Doc || Lines.Count == 0) return Say(tab, limit, 0, old);
        var before = new Dictionary<string, int>();
        foreach (var l in old.Lines) before[l.Text] = before.GetValueOrDefault(l.Text) + 1;
        var fresh = new List<string>();
        var size = 0;
        foreach (var l in Lines)
        {
            if (before.TryGetValue(l.Text, out var n) && n > 0) { before[l.Text] = n - 1; continue; }
            fresh.Add(l.Text);
            size += l.Text.Length;
        }
        var gone = before.Values.Sum();
        if (size > limit || (size > 1500 && size * 2 > Lines.Sum(l => l.Text.Length))) return Say(tab, limit, 0, old);
        var head = old.Url != Url || old.Title != Title ? Head(tab) : "";
        if (fresh.Count == 0) return head + (gone == 0 ? "Nothing on the page changed.\n" : $"{gone} lines are gone, nothing is new.\n");
        return $"{head}New or changed:\n{string.Join('\n', fresh)}\n{(gone > fresh.Count ? $"({gone - fresh.Count} other lines are gone)\n" : "")}";
    }

    /// <summary>The lines with these words, each with the heading above it and its neighbours.</summary>
    public string Find(string words, int tab, int limit)
    {
        var want = Rules.Words(words);
        if (want.Count == 0) return "Say what to look for.";
        var phrase = string.Join(' ', want);
        var plain = Lines.Select(l => string.Join(' ', Rules.Words(l.Text))).ToList();
        List<int> Hits(Func<string, bool> f) => [.. Enumerable.Range(0, plain.Count).Where(i => f(plain[i]))];
        var hits = Hits(l => l.Contains(phrase, StringComparison.Ordinal));
        if (hits.Count == 0) hits = Hits(l => want.All(w => l.Contains(w, StringComparison.Ordinal)));
        if (hits.Count == 0 && want.Where(w => w.Length > 3).ToList() is { Count: > 0 } some) hits = Hits(l => some.Any(w => l.Contains(w, StringComparison.Ordinal)));
        if (hits.Count == 0) return $"“{Guard.Shorten(words, 80)}” is not on this page ({Lines.Count} lines{(Below >= .5 ? $", {More} below" : "")}).\n";
        var show = new SortedSet<int>();
        foreach (var h in hits)
        {
            for (var i = Math.Max(0, h - 1); i <= Math.Min(Lines.Count - 1, h + 2); i++) show.Add(i);
            for (var i = h; i >= 0; i--) if (Lines[i].Text.StartsWith('#')) { show.Add(i); break; }
        }
        var s = new StringBuilder(Head(tab)).Append($"({hits.Count} of {Lines.Count} lines match)\n");
        var last = -1;
        var found = hits.ToHashSet();
        foreach (var i in show)
        {
            var text = found.Contains(i) ? Lines[i].Text : Guard.Shorten(Lines[i].Text, 120); // the neighbours only say where it is
            if (s.Length + text.Length > limit) { s.Append($"(more matches from line {i})\n"); break; }
            if (last >= 0 && i > last + 1) s.Append("…\n");
            s.Append(text).Append('\n');
            last = i;
        }
        return s.ToString();
    }
}
