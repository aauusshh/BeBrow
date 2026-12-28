using System.Globalization;

namespace Bebrow;

/// <summary>Keeping open tabs safe. They are written a moment after anything changes, always as a complete new file
/// that replaces the old one. Older copies are kept, because the complaint people have is not that restore is missing
/// but that it failed once and the only copy was already overwritten.</summary>
public sealed class SessionStore
{
    public const int Copies = 6;
    const double Version = 1;
    readonly string _folder, _current, _marker;
    string? _last;

    public SessionStore(string folder)
    {
        _folder = folder;
        _current = Path.Combine(folder, "session.json");
        _marker = Path.Combine(folder, "running");
        Directory.CreateDirectory(folder);
    }

    public static bool Valid(object? data) =>
        data is JsonMap m && m.Number("version") == Version && m.TryGetValue("windows", out var w) && w is JsonList list
        && list.All(x => x is JsonMap one && one.TryGetValue("tabs", out var t) && t is JsonList);

    public static int TabCount(object? data) => Valid(data) ? ((JsonMap)data!).List("windows").Sum(w => ((JsonMap)w!).List("tabs").Count) : 0;

    /// <summary>Call once at start. True when the last run did not shut down properly.</summary>
    public bool Begin()
    {
        var crashed = File.Exists(_marker);
        try { File.WriteAllText(_marker, Environment.ProcessId.ToString(CultureInfo.InvariantCulture)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return crashed;
    }

    /// <summary>Call after the last save of a normal exit.</summary>
    public void End() => Remove(_marker);

    static void Remove(string path)
    {
        try { File.Delete(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Keep the previous session as a dated copy before this run writes over it.</summary>
    public void KeepCopy()
    {
        if (!File.Exists(_current)) return;
        var data = Files.ReadJson(_current);
        if (TabCount(data) == 0) return;
        var text = Json.Write(data);
        var old = Backups();
        if (old.Count > 0 && Json.Write(Files.ReadJson(old[0])) == text) return;
        var stamp = File.GetLastWriteTime(_current).ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        Files.WriteJson(Path.Combine(_folder, $"backup-{stamp}.json"), data);
        foreach (var path in Backups().Skip(Copies)) Remove(path);
    }

    /// <summary>Newest first.</summary>
    public List<string> Backups() =>
        Directory.Exists(_folder) ? [.. Directory.GetFiles(_folder, "backup-*.json").OrderByDescending(p => p, StringComparer.Ordinal)] : [];

    public static DateTime? When(string backup)
    {
        var name = Path.GetFileNameWithoutExtension(backup);
        return name.Length >= 22 && DateTime.TryParseExact(name[7..22], "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;
    }

    public void Save(JsonList windows)
    {
        var text = Json.Write(new JsonMap { ["version"] = Version, ["windows"] = windows });
        if (text == _last) return;
        Files.WriteSafely(_current, System.Text.Encoding.UTF8.GetBytes(text));
        _last = text;
    }

    /// <summary>The last session, or the newest copy that can still be read.</summary>
    public JsonMap? Load()
    {
        foreach (var path in Backups().Prepend(_current))
            if (Files.ReadJson(path) is JsonMap data && Valid(data)) return data;
        return null;
    }

    /// <summary>For "clear browsing data": the copies hold addresses too.</summary>
    public void Forget()
    {
        foreach (var path in Backups().Append(_current)) Remove(path);
        _last = null;
    }
}
