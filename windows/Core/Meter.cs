namespace Bebrow;

// Measuring what tabs cost. Memory is private memory: what the system would get back if the process ended. Tabs of
// one site can share a process. The system cannot split a process between tabs, so those tabs show the number for
// the whole process together with how many share it. Nothing is divided up and presented as a measurement.

public readonly record struct Cost(long Memory = 0, double Cpu = 0, int SharedBy = 1, int Pid = 0);

public sealed record Snapshot
{
    public IReadOnlyDictionary<int, Cost> Tabs { get; init; } = new Dictionary<int, Cost>();
    /// <summary>Embedded frames of a tab that run in a process of their own.</summary>
    public IReadOnlyDictionary<int, Cost> Frames { get; init; } = new Dictionary<int, Cost>();
    public Cost Helpers { get; init; }
    /// <summary>Page processes that show nothing now: background workers of sites, and pages just left.</summary>
    public Cost Idle { get; init; }
    public int HelperCount { get; init; }
    public Cost Core { get; init; }
    public long Total { get; init; }
    /// <summary>The part of it that is in memory at this moment, which is what the Task Manager shows. 0 when not known.</summary>
    public long Present { get; init; }
    public double Cpu { get; init; }
}

public interface IProcessReader
{
    /// <summary>Private memory in bytes, total processor time in seconds, and how much of the memory is present and not
    /// moved to the disk. Null when the process is gone.</summary>
    (long Memory, double Seconds, long Present)? Read(int pid);
}

/// <summary>One page process: which tabs draw their page in it, and which only have a frame there.</summary>
public readonly record struct PageProcess(int Pid, IReadOnlyList<int> Tabs, IReadOnlyList<int> FrameTabs);

public sealed class Meter(IProcessReader reader, Func<double> clock)
{
    readonly Dictionary<int, (double Seconds, double At)> _before = [];

    /// <param name="own">BeBrow's own process.</param>
    /// <param name="others">Every other process of the browser.</param>
    /// <param name="pages">Which of them belong to tabs.</param>
    public Snapshot Sample(int own, IEnumerable<int> others, IReadOnlyList<PageProcess> pages)
    {
        var now = clock();
        var byPid = new Dictionary<int, PageProcess>();
        foreach (var p in pages) byPid[p.Pid] = p;
        var tabs = new Dictionary<int, Cost>();
        var frames = new Dictionary<int, Cost>();
        Cost core = default, helpers = default, idle = default;
        long total = 0, present = 0;
        double cpuTotal = 0;
        var helperCount = 0;
        var seen = new HashSet<int>();

        foreach (var pid in others.Prepend(own))
        {
            if (!seen.Add(pid)) continue;
            if (reader.Read(pid) is not { } got) continue;
            var cpu = 0.0;
            if (_before.TryGetValue(pid, out var was) && now > was.At)
                cpu = Math.Max(0, (got.Seconds - was.Seconds) / (now - was.At) * 100);
            _before[pid] = (got.Seconds, now);
            total += got.Memory;
            present += got.Present;
            cpuTotal += cpu;
            if (pid == own) core = new(got.Memory, cpu, 1, pid);
            else if (byPid.TryGetValue(pid, out var page) && page.Tabs.Count > 0)
            {
                foreach (var t in page.Tabs)
                {
                    var had = tabs.GetValueOrDefault(t);
                    if (had.Memory < got.Memory) tabs[t] = new(got.Memory, cpu, page.Tabs.Count, pid);
                }
            }
            else if (page.FrameTabs is { Count: 1 } only)
            {
                var had = frames.GetValueOrDefault(only[0]);
                frames[only[0]] = new(had.Memory + got.Memory, had.Cpu + cpu, 1, 0);
            }
            else if (byPid.ContainsKey(pid) && page.Tabs.Count == 0 && page.FrameTabs.Count == 0) idle = new(idle.Memory + got.Memory, idle.Cpu + cpu);
            else
            {
                helpers = new(helpers.Memory + got.Memory, helpers.Cpu + cpu);
                helperCount++;
            }
        }
        foreach (var gone in _before.Keys.Where(p => !seen.Contains(p)).ToList()) _before.Remove(gone);
        return new() { Tabs = tabs, Frames = frames, Helpers = helpers, Idle = idle, HelperCount = helperCount, Core = core, Total = total, Present = present, Cpu = cpuTotal };
    }
}
