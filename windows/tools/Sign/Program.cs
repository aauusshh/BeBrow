using System.Security.Cryptography;
using Bebrow;

// Signs the description of a new version, so that every BeBrow can tell it from a forgery. docs/RELEASING.md says how the key is made.
//
//   UPDATE_KEY=… dotnet run --project windows/tools/Sign -- sign BeBrowSetup.exe 0.4.0 https://…/BeBrowSetup.exe notes.md windows/update-key.txt update.json
//   dotnet run --project windows/tools/Sign -- check update.json windows/update-key.txt BeBrowSetup.exe 0.4.0
//
// The secret half of the key comes from the environment only. It is never written to a file and never printed.
// Whoever has it can send an update to everyone who has BeBrow.
try
{
    switch (args)
    {
        case ["sign", var setup, var version, var url, var notes, var open, var to]:
        {
            using var k = Secret();
            var known = File.ReadAllText(open).Trim();
            if (Convert.ToBase64String(k.ExportSubjectPublicKeyInfo()) != known) return No($"UPDATE_KEY and {open} do not belong together. Every BeBrow would refuse this update.");
            using var f = File.OpenRead(setup);
            var about = new JsonMap { ["version"] = version, ["url"] = url, ["size"] = (double)f.Length, ["sha256"] = Convert.ToHexStringLower(SHA256.HashData(f)), ["notes"] = Headline(notes) };
            File.WriteAllText(to, UpdateFile.Write(about, k));
            return Check(to, known, setup, version);
        }
        case ["check", var file, var open, var setup, var version]:
            return Check(file, File.ReadAllText(open).Trim(), setup, version);
        default:
            return No("Sign sign setup.exe version url notes.md update-key.txt update.json | Sign check update.json update-key.txt setup.exe version");
    }
}
catch (UpdateFile.NotTrusted e) { return No($"BeBrow would refuse this: {e.Message}"); }

static int No(string why) { Console.Error.WriteLine(why); return 1; }

// Reads it the way BeBrow does.
static int Check(string file, string open, string setup, string version)
{
    var u = UpdateFile.Read(File.ReadAllText(file), open);
    if (u.Version != Version.Parse(version)) return No($"it is about version {u.Version}, not {version}");
    if (!u.Fits(setup)) return No("the description does not fit the file");
    Console.WriteLine($"Version {u.Version}, {u.Size} bytes, SHA-256 {u.Sha256}");
    Console.WriteLine($"New: {u.Notes}");
    return 0;
}

static ECDsa Secret()
{
    var text = (Environment.GetEnvironmentVariable("UPDATE_KEY") ?? "").Trim();
    if (text.Length == 0) throw new UpdateFile.NotTrusted("there is no UPDATE_KEY");
    var k = ECDsa.Create();
    // What went wrong is not repeated, because it could show a part of the key.
    try { k.ImportPkcs8PrivateKey(Convert.FromBase64String(text[(text.LastIndexOf(':') + 1)..]), out _); }
    catch (Exception e) when (e is FormatException or CryptographicException) { throw new UpdateFile.NotTrusted("UPDATE_KEY is not a key. Was it pasted whole?"); }
    if (k.KeySize != 256) throw new UpdateFile.NotTrusted("UPDATE_KEY is a key of another kind");
    return k;
}

// The first paragraph of the notes, without the marks of its bold print.
static string Headline(string notes) => File.Exists(notes) ? File.ReadAllText(notes).ReplaceLineEndings("\n").Split("\n\n")[0].Replace("**", "").Replace("`", "").Trim() : "";
