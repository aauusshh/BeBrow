using Bebrow.Kit;

namespace Bebrow;

/// <summary>Bookmarks and history of another browser on this computer, brought over when somebody asks.</summary>
static class BringOver
{
    /// <summary>For the tests: folders to look into in place of the account's own.</summary>
    public static (string Local, string Roaming)? Elsewhere { get; set; }

    public static List<OtherBrowser> Found()
    {
        var (local, roaming) = Elsewhere ?? (Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
        return OtherBrowsers.Find(local, roaming);
    }

    public static Dialog Ask(MainWindow w, Action? done = null)
    {
        var all = Found();
        var d = new Dialog(w, "Bring over bookmarks") { WidthAt100 = 460 };
        if (all.Count == 0)
        {
            d.Text("No other browser found", Font.LargeStrong, 0);
            d.Text("Bebrow looks for Chrome, Edge, Firefox, Brave, Opera, Vivaldi and Chromium. Bookmarks also come from a file that any browser can export.");
        }
        else
        {
            var from = all[0];
            bool marks = true, history = true, bar = true;
            TextButton? go = null;
            CheckBox? show = null;
            void Can() { go!.Enabled = marks || history; show!.Enabled = marks; d.Redraw(); }
            d.Text("Bring over from", Font.LargeStrong, 0);
            foreach (var b in all.Take(8)) d.Put(new RadioButton(b.Name, b == from, () => from = b), b == from ? 12 : 6);
            d.Put(new CheckBox("Bookmarks", true, on => { marks = on; Can(); }), 18);
            show = d.Put(new CheckBox("Show them in a bar under the address", true, on => bar = on), 6);
            d.Put(new CheckBox("History of the last 90 days", true, on => { history = on; Can(); }), 6);
            d.Text("Nothing changes there. Passwords and cookies stay where they are, and Bebrow does not look at them.", soft: true, above: 14);
            d.Button("Cancel", d.Close);
            go = d.Button("Bring over", () => { d.Close(); Go(w, from, marks, history, bar, done); }, true);
        }
        d.Button("From a file…", () => { d.Close(); w.Browser.Pages.ImportFile(w); }, left: all.Count > 0, main: all.Count == 0);
        if (all.Count == 0) d.Button("Close", d.Close);
        d.Show();
        return d;
    }

    static void Go(MainWindow w, OtherBrowser from, bool marks, bool history, bool bar, Action? done)
    {
        var b = w.Browser;
        var (room, now) = (b.Folder, Library.Now);
        w.Toast.Say($"Reading from {from.Name}…", seconds: 60);
        Task.Run(() =>
        {
            var (bookmarks, pages) = OtherBrowsers.Read(from, room, now, marks, history);
            Later.Run(() =>
            {
                if (b.Quitting) return;
                w = b.Windows.Contains(w) ? w : b.Front ?? w;
                int m = 0, h = 0;
                try
                {
                    if (bookmarks is not null) m = b.Library.ImportBookmarks(bookmarks);
                    if (pages is not null) h = b.Library.ImportHistory(pages);
                }
                catch (SqliteException) { w.Toast.Say("They could not be saved. The disk may be full."); return; }
                w.Toast.Say(Said(from.Name, marks ? bookmarks is null ? -1 : m : null, history ? pages is null ? -1 : h : null), seconds: 8);
                if (bar && m > 0) b.Settings["bookmarks_bar"] = true;
                b.MarksChanged();
                b.Pages.Push("history");
                done?.Invoke();
            });
        });
    }

    /// <param name="marks">How many came, -1 when they could not be read, null when nobody asked for them.</param>
    public static string Said(string name, int? marks, int? pages)
    {
        var came = new List<string>();
        if (marks > 0) came.Add($"{marks:N0} {(marks == 1 ? "bookmark" : "bookmarks")}");
        if (pages > 0) came.Add($"{pages:N0} {(pages == 1 ? "page" : "pages")} of history");
        var not = (marks, pages) switch { (-1, -1) => "Its files could not be read", (-1, _) => "The bookmarks could not be read", (_, -1) => "The history could not be read", _ => "" };
        if (came.Count == 0) return not.Length > 0 ? $"{not}. Close {name} and try again." : $"Nothing new in {name}";
        return $"{string.Join(" and ", came)} came over from {name}{(not.Length > 0 ? $". {not}." : "")}";
    }
}
