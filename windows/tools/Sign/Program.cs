using System.Security.Cryptography;
using Bebrow;

// Makes the key for updates once, and signs the description of each new version with it.
//
//   dotnet run --project windows/tools/Sign -- key  private.pem public.txt
//   dotnet run --project windows/tools/Sign -- sign private.pem BebrowSetup.exe 0.2.1 https://…/BebrowSetup.exe update.json
//
// The private key stays out of the repository. Whoever has it can send an update to everyone who has Bebrow.
switch (args)
{
    case ["key", var secret, var open]:
        if (File.Exists(secret)) { Console.Error.WriteLine($"{secret} is there already. A new key would cut off everyone who has the old one."); return 1; }
        using (var k = ECDsa.Create(ECCurve.NamedCurves.nistP256))
        {
            File.WriteAllText(secret, k.ExportPkcs8PrivateKeyPem());
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(secret, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.WriteAllText(open, Convert.ToBase64String(k.ExportSubjectPublicKeyInfo()));
        }
        Console.WriteLine($"{open} goes into the installer (build.ps1 -UpdateKey). Keep {secret} safe and secret.");
        return 0;
    case ["sign", var secret, var setup, var version, var url, var to]:
        using (var k = ECDsa.Create())
        {
            k.ImportFromPem(File.ReadAllText(secret));
            using var f = File.OpenRead(setup);
            var about = new JsonMap { ["version"] = version, ["url"] = url, ["size"] = (double)f.Length, ["sha256"] = Convert.ToHexStringLower(SHA256.HashData(f)), ["notes"] = "" };
            var text = UpdateFile.Write(about, k);
            // Read it back the way Bebrow does.
            var read = UpdateFile.Read(text, Convert.ToBase64String(k.ExportSubjectPublicKeyInfo()));
            if (!read.Fits(setup)) { Console.Error.WriteLine("the description does not fit the file"); return 1; }
            File.WriteAllText(to, text);
            Console.WriteLine($"{to}: version {read.Version}, {read.Size} bytes, {read.Sha256}");
        }
        return 0;
    default:
        Console.Error.WriteLine("Sign key private.pem public.txt | Sign sign private.pem setup.exe version url update.json");
        return 2;
}
