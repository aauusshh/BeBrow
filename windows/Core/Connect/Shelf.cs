namespace Bebrow.Connecting;

/// <summary>The one folder whose files connected apps may give to a site. The person chooses it. An app names a file, never a
/// place: a name is looked up in the list of what lies directly in the folder, so no path leads out of it.</summary>
public sealed class Shelf(string folder)
{
    public string Folder => folder;
    public bool There => folder.Length > 0 && Directory.Exists(folder);

    IEnumerable<FileInfo> Files()
    {
        if (!There) return [];
        // A link in the folder could stand for any file of the computer. What is hidden, the person has not seen there.
        try { return [.. new DirectoryInfo(folder).EnumerateFiles().Where(f => f.LinkTarget is null && (f.Attributes & (FileAttributes.Hidden | FileAttributes.System)) == 0)]; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>The names of the files, the newest first.</summary>
    public List<string> Names() => [.. Files().OrderByDescending(f => f.LastWriteTimeUtc).Select(f => f.Name)];

    /// <summary>Where the file with this name lies, or "" when there is none.</summary>
    public string Find(string name) => Files().FirstOrDefault(f => f.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase))?.FullName ?? "";
}
