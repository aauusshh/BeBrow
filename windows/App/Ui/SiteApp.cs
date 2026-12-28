using Bebrow.Install;
using Bebrow.Kit;

namespace Bebrow;

/// <summary>A site as a window of its own, with an entry in the Start menu, like a program. It is the same Bebrow with the
/// same cookies; only the tabs and the address field are not there.</summary>
static class SiteApp
{
    public static void Ask(MainWindow w)
    {
        if (w.Current is not { Web: true } t) return;
        var url = t.Url;
        var d = new Dialog(w, "A window of its own") { WidthAt100 = 440 };
        d.Text($"{Address.ShownHost(t.Host)} gets an entry in the Start menu and opens in a window without tabs.", above: 0);
        d.Text("Name", above: 14);
        var name = d.Put(new TextBox("Name") { Text = t.Label.Length > 60 ? t.Label[..60] : t.Label }, 4);
        var desk = d.Put(new CheckBox("Also on the desktop", false), 14);
        void Go()
        {
            var (n, onDesk) = (Downloads.SafeName(name.Text.Trim()), desk.Checked == true);
            d.Close();
            if (Places.Here is not { } at) return;
            var args = (Profiles.Mine.Length > 0 ? $"\"--profile={Profiles.Mine}\" " : "") + $"--app={new Uri(url).AbsoluteUri}";
            try
            {
                foreach (var folder in onDesk ? (string[])[at.StartMenu, at.Desktop] : [at.StartMenu]) Links.Make(Path.Combine(folder, n + ".lnk"), Registration.Program, url, args);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { w.Toast.Say("The entry could not be written"); return; }
            w.Browser.OpenApp(url);
        }
        name.Entered = Go;
        d.Button("Cancel", d.Close);
        d.Button("Make it", Go, true);
        d.Show();
    }
}
