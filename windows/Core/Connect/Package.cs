using System.IO.Compression;
using System.Text;

namespace Bebrow.Connecting;

/// <summary>Makes “Bebrow.mcpb”, the extension that the Claude app installs from a file: a zip archive with a description of
/// itself and the small program of connect/server.</summary>
public static class Package
{
    public const string Name = "Bebrow.mcpb";
    /// <summary>What goes in, as it lies in the folder connect.</summary>
    public static readonly string[] Files = ["manifest.json", "icon.png", "server/index.js", "server/tools.json"];

    /// <param name="read">Gives one of the files.</param>
    public static byte[] Make(Func<string, byte[]> read, string version)
    {
        var manifest = (JsonMap)Json.Parse(Encoding.UTF8.GetString(read("manifest.json")))!;
        manifest["version"] = version;
        // The app shows the person what the extension can do before they install it.
        var tools = new JsonList();
        foreach (var t in ((JsonMap)Json.Parse(Encoding.UTF8.GetString(read("server/tools.json")))!).List("tools").OfType<JsonMap>())
            tools.Add(new JsonMap { ["name"] = t.Text("name"), ["description"] = t.Text("description") });
        manifest["tools"] = tools;
        using var made = new MemoryStream();
        using (var zip = new ZipArchive(made, ZipArchiveMode.Create, true))
            foreach (var name in Files)
            {
                var e = zip.CreateEntry(name, CompressionLevel.SmallestSize);
                e.LastWriteTime = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero); // the same files make the same package
                using var to = e.Open();
                to.Write(name == "manifest.json" ? Encoding.UTF8.GetBytes(Json.Write(manifest)) : read(name));
            }
        return made.ToArray();
    }
}
