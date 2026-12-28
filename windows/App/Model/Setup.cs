using Bebrow.Connecting;
using Bebrow.Kit;

namespace Bebrow;

/// <summary>Makes Bebrow known to an AI app. Bebrow never writes into the settings of another program: the app is opened with what
/// it needs, and it asks the person itself.</summary>
static class Setup
{
    public static string Program => Environment.ProcessPath ?? "Bebrow.exe";
    static JsonMap Server => new() { ["command"] = Program, ["args"] = new JsonList { "--mcp" } };

    /// <summary>What goes into the list of servers that most of these apps keep in a file.</summary>
    public static string Entry => $"{{\n  \"mcpServers\": {{\n    \"bebrow\": {{\n      \"command\": {Json.Quote(Program)},\n      \"args\": [\"--mcp\"]\n    }}\n  }}\n}}\n";

    static string Link(string app) => app == "cursor"
        ? $"cursor://anysphere.cursor-deeplink/mcp/install?name=bebrow&config={Uri.EscapeDataString(Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(Json.Write(Server))))}"
        : $"vscode:mcp/install?{Uri.EscapeDataString(Json.Write(new JsonMap { ["name"] = "bebrow", ["command"] = Program, ["args"] = new JsonList { "--mcp" } }))}";

    /// <returns>What went wrong, or "".</returns>
    public static string Add(string app, bool folder)
    {
        if (app is "cursor" or "vscode")
        {
            if (Shell.OtherProgramFor(app) is not { Length: > 0 }) return $"{(app == "cursor" ? "Cursor" : "Visual Studio Code")} is not installed on this computer.";
            Win.Open(Link(app));
            return "";
        }
        var path = Path.Combine(Files.Data, Package.Name);
        try
        {
            Directory.CreateDirectory(Files.Data);
            File.WriteAllBytes(path, Package.Make(n => Built.Bytes("connect/" + n), Browser.Version));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Bebrow.Program.Log(e); return "The file could not be written."; }
        if (!folder && Shell.ProgramFor(".mcpb") is { Length: > 0 }) { Win.Open(path); return ""; }
        Shell.ShowInFolder(path);
        return folder ? "" : "No program on this computer opens such files yet. Install the Claude app and press this again, or drag the file from the window that just opened into the app's settings, under Extensions.";
    }
}
