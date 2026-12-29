using Bebrow.Install;
using Bebrow.Kit;

namespace Bebrow.Remove;

/// <summary>“Remove BeBrow completely.exe”. Works on its own: it needs neither BeBrow nor WebView2.
///     (no arguments)              everything, after showing the list and asking
///     /uninstall                  as Windows calls it: first asks whether to keep the browsing data
///     /uninstall /quiet           no questions, and the browsing data stays. There is no quiet way to delete that.</summary>
static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        bool Has(string a) => args.Contains(a, StringComparer.OrdinalIgnoreCase);
        Win.SetDefaultDllDirectories(0x1000);
        Win.OleInitialize(0);
        using var only = new Mutex(true, @"Local\BebrowRemover", out var first);
        if (Has("/uninstall") && Has("/quiet"))
        {
            if (!first) return 1;
            var r = new Removal(Places.Here, true);
            r.Look();
            var running = r.StillRunning();
            Running.AskToClose(running);
            for (var i = 0; i < 100 && r.StillRunning().Count > 0; i++) Thread.Sleep(100);
            if (r.StillRunning().Count > 0) return 2;
            r.Run();
            r.RemoveSelfAfterwards();
            return r.Eraser.Left.Count > 0 ? 3 : 0;
        }
        if (!first)
        {
            if (Win.FindWindowExW(0, 0, RemoveWindow.Class, null) is not 0 and var h) Win.SetForegroundWindow(h);
            return 0;
        }
        Surface.Crash = e => { _ = Win.MessageBoxW(0, e.Message, "Remove BeBrow", 0x10); Environment.Exit(1); };
        Later.Start();
        var w = new RemoveWindow(Has("/uninstall"), Places.Here) { Ended = () => Win.PostQuitMessage(0) };
        w.Show();
        Win.Loop();
        Later.Stop();
        return 0;
    }
}
