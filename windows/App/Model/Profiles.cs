using System.Diagnostics;
using Bebrow.Kit;

namespace Bebrow;

/// <summary>Several people, or work and home, each with tabs, cookies, history, bookmarks and settings of their own. A profile is
/// a data folder of its own, used by a BeBrow of its own, so nothing can get from one to the other.</summary>
static class Profiles
{
    static string Folder => Path.Combine(Files.OldData, "Profiles");
    public static string DataOf(string name) => Path.Combine(Folder, name);

    /// <summary>The profile that runs here. Empty for the first one, which has no name.</summary>
    public static string Mine { get; set; } = "";

    public static string Shown(string name) => name.Length > 0 ? name : "First profile";

    /// <summary>A name as it can stand for a folder. Empty when nothing is left of it.</summary>
    public static string Clean(string name)
    {
        name = name.Trim();
        if (name.Length == 0 || name is "." or "..") return "";
        var s = Downloads.SafeName(name.Length > 40 ? name[..40] : name);
        // Names that Windows keeps for devices.
        var stem = s.Split('.')[0].ToLowerInvariant();
        return stem is "con" or "prn" or "aux" or "nul" || stem is ['c', 'o', 'm', >= '0' and <= '9'] or ['l', 'p', 't', >= '0' and <= '9'] ? "_" + s : s;
    }

    public static List<string> All() => Directory.Exists(Folder) ? [.. Directory.EnumerateDirectories(Folder).Select(d => Path.GetFileName(d)!).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)] : [];

    public static List<Item> Items(MainWindow w)
    {
        List<Item> items = [.. All().Prepend("").Select(n => new Item(Shown(n), () => { if (n != Mine) Open(n); }) { Checked = n == Mine, Icon = "person" })];
        items.Add(Item.Separator);
        items.Add(new("New profile…", () => Make(w)));
        var others = All().Where(n => n != Mine).ToList();
        if (others.Count > 0) items.Add(new("Delete a profile") { Changing = true, Sub = () => [.. others.Select(n => new Item(n + "…", () => Delete(w, n)))] });
        return items;
    }

    static void Open(string name)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        if (name.Length > 0) start.ArgumentList.Add($"--profile={name}");
        try { Process.Start(start)?.Dispose(); }
        catch (System.ComponentModel.Win32Exception) { }
    }

    static void Make(MainWindow w)
    {
        var d = new Dialog(w, "New profile") { WidthAt100 = 420 };
        d.Text("A profile has its own tabs, bookmarks, history, cookies, extensions and settings, and a window of its own.", above: 0);
        d.Text("Name", above: 14);
        var name = d.Put(new TextBox("Name") { Hint = "Work" }, 4);
        var said = d.Text("", soft: true);
        said.Visible = false;
        void Go()
        {
            var n = Clean(name.Text);
            if (n.Length == 0 || All().Contains(n, StringComparer.OrdinalIgnoreCase))
            {
                (said.Name, said.Visible) = (n.Length == 0 ? "Give it a name." : "There is a profile with this name.", true);
                d.Fit();
                d.Announce(said.Name);
                return;
            }
            d.Close();
            try { Directory.CreateDirectory(DataOf(n)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { w.Toast.Say("Its folder could not be made"); return; }
            Open(n);
        }
        name.Entered = Go;
        d.Button("Cancel", d.Close);
        d.Button("Make it", Go, true);
        d.Show();
    }

    static void Delete(MainWindow w, string name) => Dialog.Ask(w, "Delete this profile?", $"The tabs, bookmarks, history, cookies, saved passwords and settings of “{name}” will be deleted from this computer.", "This cannot be undone. Files that were downloaded stay.", [("Cancel", null), ("Delete", () =>
    {
        if (Program.IsRunning(DataOf(name))) { w.Toast.Say($"Close the windows of “{name}” first"); return; }
        try { Directory.Delete(DataOf(name), true); w.Toast.Say($"“{name}” was deleted"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { w.Toast.Say("Some of its files are in use. Close its windows and try again."); }
    })]);
}
