using Bebrow.Kit;

namespace Bebrow;

/// <summary>The small pictures of sites. Kept with the history, so that a sleeping tab, a bookmark and an often visited site
/// have theirs before the site is open again.</summary>
sealed class Icons(Browser b)
{
    const int Biggest = 40_000; // letters of base64. A few sites use a photograph.
    readonly Dictionary<string, Picture?> _known = [];

    /// <summary>Null when there is none, and until the window is up: nothing here is worth waiting for.</summary>
    public Picture? Of(string url)
    {
        if (!b.LibraryReady) return null;
        var host = Address.Host(url);
        if (host.Length == 0) return null;
        if (_known.TryGetValue(host, out var known)) return known;
        var data = b.Library.Icon(host);
        try { return _known[host] = data.Length > 0 ? Picture.FromBytes(Convert.FromBase64String(data)) : null; }
        catch (FormatException) { return _known[host] = null; }
    }

    /// <summary>Remembers the picture of a page that is in the history or a bookmark.</summary>
    public void Keep(Tab t, byte[] png)
    {
        if (t.Private || !t.Web || t.Problem is not null || png.Length is 0 or > Biggest * 3 / 4) return;
        var host = Address.Host(t.Url);
        var data = Convert.ToBase64String(png);
        if (b.Library.Icon(host) == data || !b.Library.KeepIcon(host, data)) return;
        _known.Remove(host);
        foreach (var w in b.EachWindow) w.Marks.Redraw();
    }

    /// <summary>For Bebrow's own pages.</summary>
    public JsonMap Data(IEnumerable<string> hosts)
    {
        var all = new JsonMap();
        foreach (var h in hosts.Distinct().Take(500))
            if (b.Library.Icon(h) is { Length: > 0 } data) all[h] = data;
        return all;
    }

    public void Forget() => _known.Clear();
}
