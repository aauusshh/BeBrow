using System.Globalization;
using System.Net;
using System.Text;

namespace Bebrow;

public readonly record struct Entry(string Url, string Title, double When, int Visits = 1, string Folder = "");

/// <summary>Bookmarks in and out, in the HTML file every browser can export and import.</summary>
public static class BookmarksFile
{
    // The bar of a browser. What is on it there is on the bar here, so it needs no folder.
    static readonly HashSet<string> Bars = new(StringComparer.OrdinalIgnoreCase) { "bookmarks bar", "bookmarks toolbar", "favorites bar", "favourites bar" };
    const string Others = "Other bookmarks";

    public static List<Entry> Read(string html, double now)
    {
        var found = new List<Entry>();
        var folders = new List<string>();
        string next = "", href = "";
        var text = new StringBuilder();
        double when = 0;
        // Chrome and Firefox write everything that is not on their bar loose beside it.
        var hasBar = html.Contains("PERSONAL_TOOLBAR_FOLDER", StringComparison.OrdinalIgnoreCase);
        var i = 0;
        while (i < html.Length)
        {
            var open = html.IndexOf('<', i);
            if (open < 0) break;
            text.Append(html, i, open - i);
            var close = html.IndexOf('>', open);
            if (close < 0) break;
            var tag = html[(open + 1)..close];
            i = close + 1;
            var name = new string([.. tag.TakeWhile(c => c is '/' || char.IsAsciiLetterOrDigit(c))]).ToLowerInvariant();
            switch (name)
            {
                case "dl": folders.Add(next); next = ""; break;
                case "/dl": if (folders.Count > 0) folders.RemoveAt(folders.Count - 1); break;
                case "h3": text.Clear(); break;
                case "/h3": next = Tidy(text); break;
                case "a":
                    text.Clear();
                    href = Attribute(tag, "href").Trim();
                    when = double.TryParse(Attribute(tag, "add_date"), NumberStyles.Float, CultureInfo.InvariantCulture, out var w) && w is > 0 and < 1e10 ? w : now;
                    break;
                case "/a":
                    // Scripts saved as bookmarks and a browser's own pages stay behind.
                    if (href.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || href.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                        found.Add(new(href, Tidy(text), when, 1, Folder()));
                    href = "";
                    break;
            }
        }
        return found;

        string Folder()
        {
            var path = folders.Where(f => f.Length > 0).ToList();
            var onBar = path.RemoveAll(Bars.Contains) > 0;
            if (hasBar && !onBar && (path.Count == 0 || !path[0].Equals(Others, StringComparison.OrdinalIgnoreCase))) path.Insert(0, Others);
            return string.Join(" / ", path);
        }
    }

    static string Tidy(StringBuilder text) =>
        string.Join(' ', WebUtility.HtmlDecode(text.ToString()).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    static string Attribute(string tag, string name)
    {
        for (var at = 0; (at = tag.IndexOf(name, at, StringComparison.OrdinalIgnoreCase)) >= 0; at += name.Length)
        {
            var i = at + name.Length;
            if (at > 0 && !char.IsWhiteSpace(tag[at - 1])) continue;
            while (i < tag.Length && char.IsWhiteSpace(tag[i])) i++;
            if (i >= tag.Length || tag[i] != '=') continue;
            i++;
            while (i < tag.Length && char.IsWhiteSpace(tag[i])) i++;
            if (i >= tag.Length) return "";
            var quote = tag[i] is '"' or '\'' ? tag[i] : ' ';
            if (quote != ' ') i++;
            var end = tag.IndexOf(quote, i);
            return WebUtility.HtmlDecode(end < 0 ? tag[i..] : tag[i..end]);
        }
        return "";
    }

    public static string Write(IEnumerable<Entry> entries)
    {
        var sb = new StringBuilder("<!DOCTYPE NETSCAPE-Bookmark-file-1>\n<META HTTP-EQUIV=\"Content-Type\" CONTENT=\"text/html; charset=UTF-8\">\n"
            + "<TITLE>Bookmarks</TITLE>\n<H1>Bookmarks</H1>\n<DL><p>\n");
        foreach (var folder in entries.GroupBy(e => e.Folder))
        {
            if (folder.Key.Length > 0) sb.Append($"<DT><H3>{WebUtility.HtmlEncode(folder.Key)}</H3>\n<DL><p>\n");
            foreach (var e in folder)
                sb.Append($"<DT><A HREF=\"{WebUtility.HtmlEncode(e.Url)}\" ADD_DATE=\"{(long)e.When}\">{WebUtility.HtmlEncode(e.Title.Length > 0 ? e.Title : e.Url)}</A>\n");
            if (folder.Key.Length > 0) sb.Append("</DL><p>\n");
        }
        return sb.Append("</DL><p>\n").ToString();
    }
}
