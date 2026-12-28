namespace Bebrow;

/// <summary>Order among many tabs.</summary>
public static class Tidy
{
    /// <summary>Brings the same sites together. The order is that of each site's first tab, and inside a site nothing changes.</summary>
    /// <returns>The old places in their new order.</returns>
    public static List<int> BySite(IReadOnlyList<string> sites)
    {
        var first = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < sites.Count; i++) first.TryAdd(sites[i], i);
        return [.. Enumerable.Range(0, sites.Count).OrderBy(i => first[sites[i]]).ThenBy(i => i)];
    }

    /// <summary>The tabs that show an address another tab shows as well. Of each, the one in front stays, or else the first.</summary>
    public static List<int> Twice(IReadOnlyList<string> addresses, int front)
    {
        var stays = new Dictionary<string, int>(StringComparer.Ordinal);
        if (front >= 0 && front < addresses.Count) stays[Bare(addresses[front])] = front;
        for (var i = 0; i < addresses.Count; i++) stays.TryAdd(Bare(addresses[i]), i);
        return [.. Enumerable.Range(0, addresses.Count).Where(i => addresses[i].Length > 0 && stays[Bare(addresses[i])] != i)];
    }

    /// <summary>A mark after # is a place on the same page, except where a site uses it like an address of its own.</summary>
    static string Bare(string url) => url.IndexOf('#') is > 0 and var i && !url.AsSpan(i).StartsWith("#!") && !url.AsSpan(i).StartsWith("#/") ? url[..i] : url;
}
