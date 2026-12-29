using Bebrow.Connecting;

namespace Bebrow.Tests;

/// <summary>What the scenes are played on: a browser, and the person in front of it. It is a plain Chromium in Tests/Connect and
/// BeBrow's own window in Tests/App.</summary>
abstract class Stage : IRoom
{
    public List<Card> Cards { get; } = [];
    public List<string> Said { get; } = [];
    public Func<Card, Task>? Before { get; set; }
    public Func<Card, string>? Answers { get; set; }
    /// <summary>Until this is done, no question is answered.</summary>
    public Task Away { get; set; } = Task.CompletedTask;
    public string Refusal { get; set; } = "";
    /// <summary>What the person chose in the settings for this app, and the sites it may always use.</summary>
    public Trust Trust { get; set; }
    public HashSet<string> Sites { get; } = [];
    public bool Lasting { get; set; } = true;
    public bool Always(string site) => Sites.Contains(site);
    public void Keep(string site) => Sites.Add(site);
    public Shelf Shelf { get; set; } = new("");
    /// <summary>What the person picks when they are asked for a folder. "" for none.</summary>
    public string Folder { get; set; } = "";
    public Task<bool> ChooseFolder() { if (Folder.Length > 0) Shelf = new(Folder); return Task.FromResult(Folder.Length > 0); }
    public abstract IReadOnlyList<Saved> Files { get; }
    public abstract void Told();
    public abstract string Waiting { get; }
    public abstract void Save(bool yes);
    /// <summary>The page itself asks something, with OK and Cancel, and the person presses Cancel. A plain Chromium does that by itself.</summary>
    public virtual Task Cancel() => Task.CompletedTask;
    /// <summary>A tab of the person's that is no business of the app.</summary>
    public ITab? Person { get; protected set; }

    public abstract IReadOnlyList<ITab> Tabs { get; }
    public abstract ITab? Current { get; }
    public abstract int Others { get; }
    public abstract ITab New();
    public abstract bool Show(ITab tab);
    public abstract void Close(ITab tab);
    public abstract ITab Take(ITab tab);
    public virtual ITab? Theirs => Person;
    /// <summary>The person opens a page in a tab of their own.</summary>
    public abstract Task<ITab> ForThePerson(string url);

    public Task<string> Admit(CancellationToken stop) => Task.FromResult(Refusal);
    public Action<string>? Hears { get; set; }
    public void Say(string text) { if (text.Length > 0) { Said.Add(text); Hears?.Invoke(text); } }

    public async Task<string> Ask(Card card, CancellationToken stop)
    {
        Cards.Add(card);
        if (Before is not null) await Before(card);
        await Away.WaitAsync(stop);
        stop.ThrowIfCancellationRequested();
        return Answers?.Invoke(card) ?? Card.Yes;
    }

    /// <summary>Opens a page and waits for it, as the person would.</summary>
    public static async Task Open(ITab tab, string url)
    {
        tab.Go(url);
        for (var i = 0; i < 100 && (tab.Loading || tab.Url is "" or "about:blank" || Guard.Bare(tab.Url) != Guard.Bare(url)); i++) await Task.Delay(50);
        await Task.Delay(100);
    }

    /// <summary>The value of a script in the page.</summary>
    public static async Task<object?> Run(ITab tab, string js)
    {
        var a = Json.TryParse(await tab.Command("Runtime.evaluate", new() { ["expression"] = js, ["returnByValue"] = true, ["awaitPromise"] = true })) as JsonMap;
        return a?.Map("result")?.GetValueOrDefault("value");
    }
}
