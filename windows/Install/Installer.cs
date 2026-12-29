using System.IO.Compression;
using System.Runtime.InteropServices;
using Bebrow.Kit;
using Microsoft.Win32;

namespace Bebrow.Install;

/// <summary>What the person chose.</summary>
public sealed record Wishes(string Folder, bool Desktop, bool Start);

/// <summary>Puts Bebrow on a computer, for one Windows account and without administrator rights.</summary>
public sealed class Installer(Stream payload, string version, Places at)
{
    public sealed class Failed(string why) : Exception(why);

    /// <summary>Says how far it is: words, and a part from 0 to 1.</summary>
    public Action<string, double>? Now;

    /// <summary>The folder for this kind of processor in the package.</summary>
    public static string Kind => RuntimeInformation.OSArchitecture switch { Architecture.Arm64 => "arm64", Architecture.X86 => "x86", _ => "x64" };

    /// <summary>Empty, or why this folder cannot be used.</summary>
    public static string Check(string folder)
    {
        if (!Path.IsPathFullyQualified(folder) || folder.StartsWith(@"\\", StringComparison.Ordinal)) return "Choose a folder on this computer.";
        if (!Guard.May(folder, folder, out var why)) return $"Bebrow cannot be put there: {why}.";
        return "";
    }

    /// <summary>A folder people pick is where Bebrow's own folder goes, unless it already is that.</summary>
    public static string Own(string picked) => Path.GetFileName(Path.TrimEndingDirectorySeparator(picked)).Equals("Bebrow", StringComparison.OrdinalIgnoreCase) ? picked : Path.Combine(picked, "Bebrow");

    public void Install(Wishes w)
    {
        if (Check(w.Folder) is { Length: > 0 } no) throw new Failed(no);
        Now?.Invoke("Copying files…", 0.05);
        var bytes = Files_(w.Folder);
        Now?.Invoke("Adding Bebrow to Windows…", 0.6);
        var exe = Path.Combine(w.Folder, Footprint.Exe);
        const string about = "A web browser that shows what each tab costs";
        if (w.Start)
        {
            Links.Make(at.StartLink, exe, about, "", Footprint.AppId);
            Links.Make(at.RemoveLink, Path.Combine(w.Folder, Footprint.Remover), "Shows everything Bebrow has put on this computer and removes it");
        }
        if (w.Desktop) Links.Make(at.DesktopLink, exe, about, "", Footprint.AppId);
        foreach (var l in (string[])[at.StartLink, at.RemoveLink, at.DesktopLink]) Links.Spell(l);
        Entries.Add(w.Folder, version, bytes);
    }

    /// <summary>Copies the program. The new files are written beside the old ones first and then change places, so a full disk or
    /// a power cut leaves a Bebrow that works.</summary>
    long Files_(string folder)
    {
        using var zip = new ZipArchive(payload, ZipArchiveMode.Read, true);
        var parts = zip.Entries.Where(e => e.Name.Length > 0 && (e.FullName.StartsWith("all/", StringComparison.Ordinal) || e.FullName.StartsWith(Kind + "/", StringComparison.Ordinal))).ToList();
        if (!parts.Any(p => p.Name == Footprint.Exe)) throw new Failed("This installer holds no Bebrow for this kind of computer.");
        var done = new List<(string Real, string Old)>();
        var fresh = new List<string>();
        long total = 0;
        try
        {
            foreach (var e in parts)
            {
                var name = e.FullName[(e.FullName.IndexOf('/') + 1)..].Replace('/', '\\');
                if (!Footprint.ProgramFiles.Contains(name)) throw new Failed($"The installer is damaged: it holds a file it should not ({name}).");
                var real = Path.Combine(folder, name);
                Directory.CreateDirectory(Path.GetDirectoryName(real)!);
                var beside = real + ".bebrow-new";
                fresh.Add(real);
                using (var from = e.Open())
                using (var to = new FileStream(beside, FileMode.Create, FileAccess.Write)) from.CopyTo(to);
                if (new FileInfo(beside).Length != e.Length) throw new Failed("A file could not be written completely. Is the disk full?");
                total += e.Length;
                Now?.Invoke("Copying files…", 0.05 + 0.4 * fresh.Count / parts.Count);
            }
            foreach (var real in fresh)
            {
                var old = File.Exists(real) ? Aside(real) : "";
                if (old.Length > 0) Move(real, old);
                done.Add((real, old));
                Move(real + ".bebrow-new", real);
            }
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException or InvalidDataException or Failed)
        {
            // Back to how it was.
            foreach (var (real, old) in Enumerable.Reverse(done))
                try { File.Delete(real); if (old.Length > 0) File.Move(old, real); }
                catch (Exception y) when (y is IOException or UnauthorizedAccessException) { }
            foreach (var real in fresh) Drop(real + ".bebrow-new");
            throw x is Failed ? x : new Failed(x is UnauthorizedAccessException ? "Windows does not let Bebrow write to this folder." : x is InvalidDataException ? "The installer is damaged. Please download it again." : x.Message);
        }
        foreach (var (_, old) in done) if (old.Length > 0) Drop(old);
        return total;
    }

    /// <summary>Where the old file goes. One that is still running, for an AI app, can change its name but not be deleted, so the
    /// next version finds it there. The remover knows all these names.</summary>
    static string Aside(string real)
    {
        for (var i = 1; ; i++)
        {
            var old = i == 1 ? real + ".bebrow-old" : $"{real}.{i}.bebrow-old";
            Drop(old);
            if (!File.Exists(old) || i == 50) return old;
        }
    }

    static void Move(string from, string to)
    {
        for (var wait = 50; ; wait *= 2)
            try { File.Move(from, to, true); return; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && wait < 2000) { Thread.Sleep(wait); }
    }

    static void Drop(string path)
    {
        try { File.Delete(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // -- the WebView2 Runtime ------------------------------------------------------------------------------------------------

    /// <summary>The version of the installed runtime, or empty. This is how Microsoft says to look for it.</summary>
    public static string Runtime
    {
        get
        {
            const string id = "{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
            foreach (var (root, key) in ((RegistryKey, string)[])[(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\" + id), (Registry.LocalMachine, @"SOFTWARE\Microsoft\EdgeUpdate\Clients\" + id), (Registry.CurrentUser, @"Software\Microsoft\EdgeUpdate\Clients\" + id)])
            {
                using var k = root.OpenSubKey(key);
                if (k?.GetValue("pv") is string { Length: > 0 } v && v != "0.0.0.0") return v;
            }
            return "";
        }
    }

    /// <summary>Microsoft's small installer for the runtime, at the address Microsoft gives for programs like this one.</summary>
    public const string RuntimeAddress = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";

    /// <summary>For the tests: notes the steps in the file that BEBROW_TRACE names.</summary>
    static void Mark(string what)
    {
        if (Environment.GetEnvironmentVariable("BEBROW_TRACE") is { Length: > 3 } f) File.AppendAllText(f, $"{DateTime.Now:HH:mm:ss.fff} {what}\n");
    }

    public void AddRuntime()
    {
        if (Runtime.Length > 0) return;
        Mark("runtime missing");
        var folder = Path.Combine(at.Temp, "BebrowSetup");
        var file = Path.Combine(folder, "MicrosoftEdgeWebview2Setup.exe");
        try
        {
            Now?.Invoke("Getting the WebView2 Runtime from Microsoft…", 0.65);
            Directory.CreateDirectory(folder);
            using (var to = File.Create(file)) Net.Fetch(RuntimeAddress, to, $"BebrowSetup/{version}", 50 << 20);
            Mark($"fetched {new FileInfo(file).Length} bytes");
            if (!Signature.IsMicrosoft(file)) throw new Failed("The file for the WebView2 Runtime does not carry Microsoft's signature, so it was not started.");
            Mark("signature checked");
            Now?.Invoke("Installing the WebView2 Runtime. This can take a minute…", 0.7);
            using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file, "/silent /install") { UseShellExecute = false })!;
            p.WaitForExit();
            Mark($"Microsoft's installer ended with {p.ExitCode}");
            if (Runtime.Length == 0) throw new Failed($"The WebView2 Runtime could not be installed (Microsoft's installer said {p.ExitCode}). Install it from developer.microsoft.com/microsoft-edge/webview2, then start Bebrow.");
        }
        catch (Net.Failed e) { throw new Failed($"The WebView2 Runtime could not be fetched: {e.Message}. Bebrow needs it to show pages. Connect to the internet and run this installer again."); }
        finally
        {
            try { Directory.Delete(folder, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}

/// <summary>Who signed a file, checked by Windows.</summary>
public static unsafe partial class Signature
{
    [LibraryImport("wintrust")] private static partial int WinVerifyTrust(nint h, Guid* action, void* data);
    [LibraryImport("wintrust")] private static partial void* WTHelperProvDataFromStateData(nint state);
    [LibraryImport("wintrust")] private static partial void* WTHelperGetProvSignerFromChain(void* data, uint signer, int counter, uint n);
    [LibraryImport("crypt32")] private static partial uint CertGetNameStringW(void* cert, uint type, uint flags, void* p, char* name, uint n);

    [StructLayout(LayoutKind.Sequential)] struct FileInfo_ { public uint Size; public char* Path; public nint Handle; public Guid* Subject; }
    [StructLayout(LayoutKind.Sequential)]
    struct Data
    {
        public uint Size; public void* Policy, Sip; public uint Ui, Revocation, Union; public FileInfo_* File; public uint State; public nint StateData; public char* Url; public uint Flags, Context; public void* Settings;
    }
    [StructLayout(LayoutKind.Sequential)] struct Signer { public uint Size, VerifiedLow, VerifiedHigh, Count; public Cert* Chain; }
    [StructLayout(LayoutKind.Sequential)] struct Cert { public uint Size; public void* Context; }

    /// <summary>The name in a valid signature, or empty when there is none or it is not valid.</summary>
    public static string By(string path)
    {
        fixed (char* p = path)
        {
            var f = new FileInfo_ { Size = (uint)sizeof(FileInfo_), Path = p };
            var d = new Data { Size = (uint)sizeof(Data), Ui = 2, Revocation = 0, Union = 1, File = &f, State = 1 };
            var action = new Guid("00aac56b-cd44-11d0-8cc2-00c04fc295ee"); // the ordinary check of signed files
            var r = WinVerifyTrust(-1, &action, &d);
            var name = "";
            if (r == 0)
            {
                var prov = WTHelperProvDataFromStateData(d.StateData);
                var signer = prov is null ? null : (Signer*)WTHelperGetProvSignerFromChain(prov, 0, 0, 0);
                if (signer is not null && signer->Count > 0)
                {
                    char* s = stackalloc char[256];
                    CertGetNameStringW(signer->Chain[0].Context, 4, 0, null, s, 256); // the simple name
                    name = new(s);
                }
            }
            d.State = 2;
            WinVerifyTrust(-1, &action, &d);
            return name;
        }
    }

    public static bool IsMicrosoft(string path) => By(path) == "Microsoft Corporation";
}
