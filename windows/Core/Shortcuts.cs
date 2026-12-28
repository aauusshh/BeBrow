namespace Bebrow;

/// <summary>Which keys do what: those that Bebrow comes with, from shared/keys.json, and those a person chose instead.</summary>
public sealed class Shortcuts
{
    public sealed record Command(string Id, string Name, string[] Usual);

    /// <summary>Editing text needs these everywhere, and Windows or the engine keeps the others to itself.</summary>
    static readonly HashSet<string> Taken = new(StringComparer.Ordinal) { "Ctrl+C", "Ctrl+V", "Ctrl+X", "Ctrl+A", "Ctrl+Z", "Ctrl+Y", "Ctrl+Shift+V", "Ctrl+Shift+Z", "Alt+F4", "Alt+Tab", "Alt+Esc", "Alt+Space", "F10", "Shift+F10", "Ctrl+Left", "Ctrl+Right", "Ctrl+Backspace", "Ctrl+Delete", "Ctrl+Home", "Ctrl+End", "Ctrl+Enter", "Ctrl+Esc" };

    public IReadOnlyList<Command> All { get; }
    readonly Dictionary<string, string> _own = new(StringComparer.Ordinal), _byKeys = new(StringComparer.Ordinal), _byUsual = new(StringComparer.Ordinal);

    public Shortcuts(string table, string own = "")
    {
        All = [.. ((JsonList)Json.Parse(table)!).OfType<JsonList>().Select(l => new Command((string)l[0]!, (string)l[1]!, [.. l.Skip(2).OfType<string>()]))];
        foreach (var c in All) if (c.Usual.Length > 0) _byUsual[c.Usual[0]] = c.Id;
        Use(own);
    }

    /// <summary>What is kept in the settings: {"new_tab": "Ctrl+Alt+T", "print": ""}. Empty means no keys at all.</summary>
    public void Use(string own)
    {
        _own.Clear();
        _byKeys.Clear();
        var taken = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (id, v) in Json.TryParse(own) as JsonMap ?? [])
            if (v is string keys && All.Any(c => c.Id == id) && (keys.Length == 0 || (Problem(keys) is null && taken.Add(keys)))) _own[id] = keys;
        foreach (var (id, keys) in _own) if (keys.Length > 0) _byKeys[keys] = id;
        foreach (var c in All)
            if (!_own.ContainsKey(c.Id)) foreach (var k in c.Usual) _byKeys.TryAdd(k, c.Id);
    }

    /// <summary>The text for the settings once a command has got other keys. Null brings back the usual ones.</summary>
    public string With(string id, string? keys)
    {
        var own = new JsonMap();
        foreach (var c in All) if (_own.TryGetValue(c.Id, out var k) && c.Id != id && (k.Length == 0 || k != keys)) own[c.Id] = k;
        if (keys is not null && !(All.FirstOrDefault(c => c.Id == id)?.Usual is { } usual && (usual.Length > 0 ? usual[0] : "") == keys)) own[id] = keys;
        return own.Count == 0 ? "" : Json.Write(own);
    }

    /// <summary>The command behind these keys, or null.</summary>
    public string? Of(string keys) => _byKeys.GetValueOrDefault(keys);

    /// <summary>The keys to show for a command. Empty when it has none.</summary>
    public string For(string id) => _own.TryGetValue(id, out var k) ? k : All.FirstOrDefault(c => c.Id == id)?.Usual.FirstOrDefault(u => _byKeys.GetValueOrDefault(u) == id) ?? "";

    public bool Changed(string id) => _own.ContainsKey(id);

    /// <summary>Menus and tips name the usual keys. This says which ones it is really.</summary>
    public string Shown(string usual) => _byUsual.TryGetValue(usual, out var id) ? For(id) : usual;

    /// <summary>Why these keys cannot be used, or null when they can.</summary>
    public static string? Problem(string keys)
    {
        var parts = keys.EndsWith("++", StringComparison.Ordinal) ? [.. keys[..^2].Split('+'), "+"] : keys.Split('+');
        var key = parts[^1];
        bool ctrl = parts[..^1].Contains("Ctrl"), alt = parts[..^1].Contains("Alt");
        if (key.Length == 0 || parts[..^1].Any(p => p is not ("Ctrl" or "Alt" or "Shift"))) return "These keys cannot be used.";
        if (ctrl && alt) return "Ctrl and Alt together type characters on many keyboards. Take one of them.";
        if (Taken.Contains(keys)) return $"{keys} is needed for text or by the system.";
        if (keys.Length == 6 && ctrl && key[0] is >= '1' and <= '9') return $"{keys} goes to a tab.";
        if (!ctrl && !alt && !(key.Length > 1 && key[0] == 'F' && char.IsAsciiDigit(key[1])) && keys != "Shift+Esc") return "Take Ctrl or Alt with it, or one of the keys F1 to F12.";
        return null;
    }
}
