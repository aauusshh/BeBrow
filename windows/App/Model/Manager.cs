using Bebrow.Kit;

namespace Bebrow;

/// <summary>Carries out the sleep plan and keeps the cost figures fresh.</summary>
sealed class Manager
{
    const double BusyPercent = 15; // of one core, in the background
    readonly Browser _b;
    readonly Meter _meter = new(new WindowsProcesses(), () => Clock.Now);
    readonly HashSet<int> _asking = [];
    readonly Later.Calm _soon;
    double _batteryChecked = double.NegativeInfinity;
    double _asked = double.MinValue; // when the engine was asked for its processes; it has not answered yet

    /// <summary>The last figures were taken before the engine ran.</summary>
    public bool Blind { get; private set; } = true;

    public Snapshot Snapshot { get; private set; } = new();
    public bool OnBattery { get; private set; }
    public Action? Measured;
    public Action<Tab>? Slept, Quieted;

    public Manager(Browser b)
    {
        _b = b;
        _soon = new(250, ApplyPlan);
    }

    public void Start()
    {
        Later.Every(5000, Tick);
        // The first figures should not take a whole tick to appear.
        foreach (var ms in (int[])[400, 1800]) Later.After(ms, () => Measure());
    }

    /// <summary>Something changed that may put a tab over the limit. Look again shortly.</summary>
    public void Nudge() => _soon.Ask(true);

    /// <summary>May a background tab load now? Yes below the limit, or when an older tab can sleep in its place.
    /// Otherwise it waits, so opening thirty links does not load thirty pages at once.</summary>
    public bool RoomForOne()
    {
        var c = Rules;
        if (!c.Enabled) return true;
        var live = _b.Tabs.Where(t => (t.Page is not null || t.Making) && (t.Awake || t.Making)).ToList();
        var idle = live.Count(t => Clock.Now - t.LastActive >= c.LimitGrace && t.Keep == Why.None);
        return live.Count - idle < c.LiveLimit;
    }

    /// <summary>What a live tab takes at the moment, on average. 0 while there is too little to tell.</summary>
    public long LiveCost
    {
        get
        {
            var live = _b.Tabs.Where(t => t.Awake && !t.Blank && t.Cost.Memory > 0).ToList();
            return live.Count < 3 ? 0 : (long)live.Average(t => (double)t.Cost.Memory / Math.Max(1, t.Cost.SharedBy));
        }
    }

    public SleepConfig Rules => _b.Settings.SleepRules(OnBattery);

    unsafe void CheckBattery()
    {
        if (Clock.Now - _batteryChecked < 30) return;
        _batteryChecked = Clock.Now;
        Win.PowerStatus s;
        OnBattery = Win.GetSystemPowerStatus(&s) != 0 && s.Ac == 0;
    }

    void Tick()
    {
        CheckBattery();
        // Measuring costs a little, so only while someone could see the result or a rule needs it.
        if (_b.Settings.On("quiet_busy_tabs") || _b.Settings.Number("memory_budget_mb") > 0 || _b.Windows.Any(w => w.Active)) Measure();
        foreach (var t in _b.Tabs) { t.SpareWhenHidden(); t.SpareWhenAway(); t.Settle(); }
        ApplyPlan();
    }

    public void Measure(Action? then = null)
    {
        // An engine that is just ending may never answer.
        if (Clock.Now - _asked < 8) return;
        Blind = !_b.Engine.Ready;
        if (Blind) { Use(_meter.Sample(Environment.ProcessId, [], [])); then?.Invoke(); return; }
        var turn = _asked = Clock.Now;
        _b.Engine.Processes(all =>
        {
            if (turn == _asked) _asked = double.MinValue;
            var byPage = _b.Tabs.Where(t => t.Page is { Gone: false, Id: not 0 }).ToDictionary(t => t.Page!.Id, t => t.Id);
            List<PageProcess> pages = [.. all.Where(p => p.Renders).Select(p => new PageProcess(p.Pid, Named(p.Pages), Named(p.FramesOf)))];
            List<int> Named(List<uint> frames) => [.. frames.Where(byPage.ContainsKey).Select(f => byPage[f])];
            Use(_meter.Sample(Environment.ProcessId, all.Select(p => p.Pid), pages));
            then?.Invoke();
        });
    }

    void Use(Snapshot s)
    {
        Snapshot = s;
        var seen = _b.Tabs.Where(t => t.Visible).Select(t => s.Tabs.GetValueOrDefault(t.Id).Pid).Where(p => p != 0).ToHashSet();
        foreach (var t in _b.Tabs)
        {
            var now = s.Tabs.GetValueOrDefault(t.Id, new Cost());
            if (now.Memory > 0 && s.Frames.TryGetValue(t.Id, out var frames)) now = now with { Memory = now.Memory + frames.Memory, Cpu = now.Cpu + frames.Cpu };
            var busy = now.Cpu >= BusyPercent && !t.Visible && !seen.Contains(now.Pid);
            t.BusySince = busy ? t.BusySince ?? Clock.Now : null;
            t.Cost = now;
        }
        Measured?.Invoke();
    }

    void ApplyPlan()
    {
        var tabs = _b.Tabs.Where(t => t.Page is not null).ToDictionary(t => t.Id);
        // Tabs kept awake by unsaved text, files or a call: ask again, the reason may be gone.
        foreach (var t in tabs.Values)
            if ((t.Form || t.FilesGiven || t.Call || t.Small) && !t.Visible) Ask(t, null);
        List<TabInfo> infos = [.. tabs.Values.Select(t => new TabInfo(t.Id, t.Level, t.LastActive, t.Keep, t.Cost.Memory, t.BusySince))];
        foreach (var a in Sleep.Plan(infos, Clock.Now, Rules))
        {
            var t = tabs[a.Tab];
            if (t.Level == Level.Live) Ask(t, a); else Do(t, a);
        }
    }

    void Ask(Tab t, SleepAction? action)
    {
        if (!_asking.Add(t.Id)) return;
        var was = t.LastActive;
        t.CheckUnsaved(may =>
        {
            _asking.Remove(t.Id);
            // The person may have come back to the tab while it was being asked.
            if (action is { } a && may && t.LastActive == was && t.Keep == Why.None) Do(t, a);
            else if (action is not null && !may) Nudge(); // the next one in line has to go instead
            if (t.Page is not null) t.Window.TabChanged(t);
        });
    }

    void Do(Tab t, SleepAction a)
    {
        if (a.To == Level.Asleep) { if (t.Discard(a.Reason)) Slept?.Invoke(t); }
        else t.Freeze(a.Reason, ok =>
        {
            if (!ok) return;
            Slept?.Invoke(t);
            if (a.Reason == Sleep.Busy) Quieted?.Invoke(t);
        });
    }

    /// <summary>The person asked for it, so timers and limits do not matter. Unsaved text still does.</summary>
    public void SleepNow(Tab t)
    {
        if (t.Level == Level.Frozen) Do(t, new(t.Id, Level.Asleep, "you put it to sleep"));
        else Ask(t, new(t.Id, Level.Asleep, "you put it to sleep"));
    }

    public int AwakeCount => _b.Tabs.Count(t => t.Page is not null && t.Awake);
    public long GivenBack => _b.Tabs.Where(t => !t.Awake).Sum(t => t.Freed);
    public static string WhyAwake(Tab t) => (t.Keep & ~(Why.Visible | Why.Loading)).Say();
}
