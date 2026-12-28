namespace Bebrow;

// Deciding which tabs sleep. This file only decides. It knows nothing about windows or pages, so every rule can
// be tested without opening a browser. The Qt version follows the same rules, and shared/rules/sleep.json holds
// the cases both must answer alike.

/// <summary>Live: the page may run. Frozen: loaded, but its scripts stand still. Asleep: its memory is freed.</summary>
public enum Level { Live, Frozen, Asleep }

/// <summary>Reasons a tab must be left alone.</summary>
[Flags]
public enum Why
{
    None = 0, Visible = 1, Audio = 2, Call = 4, Download = 8, Pinned = 16, Form = 32, Files = 64, Notify = 128,
    Opener = 256, Posted = 512, Loading = 1024, Site = 2048, DevTools = 4096, Small = 8192, Guest = 32768,
}

public static class WhyWords
{
    static readonly (Why, string)[] All =
    [
        (Why.Visible, "you are looking at it"), (Why.Audio, "playing audio"), (Why.Call, "in a call"),
        (Why.Download, "downloading"), (Why.Pinned, "pinned"), (Why.Form, "unsaved text in a form"),
        (Why.Files, "you gave it files, perhaps for an upload"), (Why.Notify, "you let it show notifications"),
        (Why.Opener, "a small window it opened is still there"), (Why.Posted, "result of a sent form"),
        (Why.Loading, "still loading"), (Why.Site, "you chose to keep this site awake"),
        (Why.DevTools, "developer tools are open"), (Why.Small, "its video is in a small window"), (Why.Guest, "a connected app is using it"),
    ];

    public static string Say(this Why why) => string.Join(", ", All.Where(x => why.HasFlag(x.Item1)).Select(x => x.Item2));
}

public readonly record struct TabInfo(int Id, Level Level, double LastActive, Why Keep = Why.None, long Memory = 0, double? BusySince = null);

public sealed record SleepConfig
{
    public bool Enabled { get; init; } = true;
    public double FreezeAfter { get; init; } = 120;
    public double DiscardAfter { get; init; } = 900;
    public int LiveLimit { get; init; } = 5;
    /// <summary>Over the limit: leave a tab this long, so a quick glance back is free.</summary>
    public double LimitGrace { get; init; } = 15;
    /// <summary>Stop a background tab that is busy for this long. Null for never.</summary>
    public double? BusyAfter { get; init; } = 20;
    /// <summary>Bytes for all tabs, 0 for no budget.</summary>
    public long MemoryBudget { get; init; }

    /// <summary>Tighter rules while running on battery.</summary>
    public SleepConfig OnBattery() => this with
    {
        FreezeAfter = Math.Min(FreezeAfter, 30),
        DiscardAfter = Math.Min(DiscardAfter, 300),
        LiveLimit = Math.Min(LiveLimit, 3),
        BusyAfter = BusyAfter is { } b ? Math.Min(b, 10) : null,
    };
}

public readonly record struct SleepAction(int Tab, Level To, string Reason);

public static class Sleep
{
    public const string Busy = "kept the processor busy in the background";
    public const string Unused = "not used for a while";
    public const string OverLimit = "over the live tab limit";
    public const string OverBudget = "over the memory budget";

    /// <summary>What to do now. At most one action per tab, least recently used first.</summary>
    public static List<SleepAction> Plan(IReadOnlyList<TabInfo> tabs, double now, SleepConfig cfg)
    {
        if (!cfg.Enabled) return [];
        var target = new Dictionary<int, SleepAction>();
        var free = tabs.Where(t => t.Level != Level.Asleep && t.Keep == Why.None).OrderBy(t => t.LastActive).ToList();
        void Set(TabInfo t, Level to, string why) => target[t.Id] = new(t.Id, to, why);
        bool GoesToSleep(int id) => target.TryGetValue(id, out var a) && a.To == Level.Asleep;

        foreach (var t in free)
        {
            var idle = now - t.LastActive;
            if (idle >= cfg.DiscardAfter) Set(t, Level.Asleep, Unused);
            else if (t.Level != Level.Live) continue;
            else if (idle >= cfg.FreezeAfter) Set(t, Level.Frozen, Unused);
            else if (cfg.BusyAfter is { } limit && t.BusySince is { } since && now - since >= limit) Set(t, Level.Frozen, Busy);
        }

        IEnumerable<TabInfo> Staying() => tabs.Where(t => t.Level != Level.Asleep && !GoesToSleep(t.Id));

        // Tabs that must stay awake count towards the limit but cannot be used to meet it.
        var over = Staying().Count() - cfg.LiveLimit;
        foreach (var t in free)
        {
            if (over <= 0) break;
            if (GoesToSleep(t.Id)) continue;
            over--;
            if (now - t.LastActive >= cfg.LimitGrace) Set(t, Level.Asleep, OverLimit);
            else if (t.Level == Level.Live) Set(t, Level.Frozen, OverLimit);
        }

        if (cfg.MemoryBudget > 0)
        {
            var used = Staying().Sum(t => t.Memory);
            foreach (var t in free)
            {
                if (used <= cfg.MemoryBudget) break;
                if (t.Memory == 0 || GoesToSleep(t.Id) || now - t.LastActive < cfg.LimitGrace) continue;
                Set(t, Level.Asleep, OverBudget);
                used -= t.Memory;
            }
        }
        return [.. free.Where(t => target.ContainsKey(t.Id)).Select(t => target[t.Id])];
    }
}
