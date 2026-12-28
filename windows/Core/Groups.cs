namespace Bebrow;

/// <summary>Which tabs belong together. A group is a number, and 0 is no group. The tabs of a group always lie side by side.</summary>
public static class Groups
{
    /// <summary>The group of a tab that was just put in this place: between two tabs of a group it joins them, away from its own
    /// it leaves them, and at the edge of its own it stays.</summary>
    public static int At(IReadOnlyList<int> groups, int place)
    {
        var own = groups[place];
        int left = place > 0 ? groups[place - 1] : 0, right = place + 1 < groups.Count ? groups[place + 1] : 0;
        if (left != 0 && left == right) return left;
        if (own == 0 || left == own || right == own) return own;
        return groups.Where((g, i) => i != place).Contains(own) ? 0 : own;
    }

    /// <summary>The next place for a tab that moves on by one: a closed group is stepped over as a whole.</summary>
    public static int Over(IReadOnlyList<int> groups, Func<int, bool> closed, int from, int to)
    {
        if (to < 0 || to >= groups.Count || to == from) return to;
        var g = groups[to];
        if (g == 0 || g == groups[from] || !closed(g)) return to;
        var step = to > from ? 1 : -1;
        while (to + step >= 0 && to + step < groups.Count && groups[to + step] == g) to += step;
        return to;
    }

    /// <summary>Brings the tabs of each group side by side, where the group's first tab is. Nothing else moves.</summary>
    /// <returns>The old places in their new order.</returns>
    public static List<int> Together(IReadOnlyList<int> groups)
    {
        var order = new List<int>(groups.Count);
        var done = new HashSet<int>();
        for (var i = 0; i < groups.Count; i++)
        {
            if (groups[i] == 0) order.Add(i);
            else if (done.Add(groups[i])) order.AddRange(Enumerable.Range(i, groups.Count - i).Where(k => groups[k] == groups[i]));
        }
        return order;
    }
}
