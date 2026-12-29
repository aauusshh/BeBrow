using System.Security.Cryptography;
using System.Text;

namespace Bebrow;

/// <summary>What a newer version is and how its file must look. The text comes from a server, so it counts only when it
/// carries a signature made with the key whose public half is in the program folder.</summary>
public sealed record UpdateFile(Version Version, string Url, long Size, string Sha256, string Notes)
{
    public sealed class NotTrusted(string why) : Exception(why);

    /// <param name="text">{"payload": base64 of the description, "signature": base64 of ECDSA P-256 with SHA-256 over it}</param>
    /// <param name="key">The public key, base64 of its SubjectPublicKeyInfo.</param>
    public static UpdateFile Read(string text, string key)
    {
        if (Json.TryParse(text) is not JsonMap outer) throw new NotTrusted("the answer is not an update file");
        byte[] payload, signature, spki;
        try { (payload, signature, spki) = (Convert.FromBase64String(outer.Text("payload")), Convert.FromBase64String(outer.Text("signature")), Convert.FromBase64String(key)); }
        catch (FormatException) { throw new NotTrusted("the update file is damaged"); }
        using var e = ECDsa.Create();
        try
        {
            e.ImportSubjectPublicKeyInfo(spki, out _);
            if (payload.Length == 0 || !e.VerifyData(payload, signature, HashAlgorithmName.SHA256)) throw new NotTrusted("the signature does not fit");
        }
        catch (CryptographicException) { throw new NotTrusted("the signature does not fit"); }
        if (Json.TryParse(Encoding.UTF8.GetString(payload)) is not JsonMap m || !Version.TryParse(m.Text("version"), out var v)) throw new NotTrusted("the update file is damaged");
        var hash = m.Text("sha256").ToLowerInvariant();
        var size = (long)m.Number("size");
        if (hash.Length != 64 || !hash.All(char.IsAsciiHexDigitLower) || size is <= 0 or > 1L << 30) throw new NotTrusted("the update file is damaged");
        if (!Allowed(m.Text("url"))) throw new NotTrusted("the update is not on a secure server");
        return new(v, m.Text("url"), size, hash, Short(m.Text("notes")));
    }

    /// <summary>One line for people, whatever was sent.</summary>
    static string Short(string notes)
    {
        var line = string.Join(' ', new string([.. notes.Select(c => char.IsControl(c) ? ' ' : c)]).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return line.Length <= 300 ? line : line[..299].TrimEnd() + "…";
    }

    /// <summary>https only. This computer itself is allowed for the tests.</summary>
    public static bool Allowed(string url) => url.StartsWith("https://", StringComparison.Ordinal) || url.StartsWith("http://127.0.0.1:", StringComparison.Ordinal);

    /// <summary>Is this the file that was described?</summary>
    public bool Fits(string path)
    {
        using var f = File.OpenRead(path);
        return f.Length == Size && Convert.ToHexStringLower(SHA256.HashData(f)) == Sha256;
    }

    /// <summary>For the release tool and the tests.</summary>
    public static string Write(JsonMap description, ECDsa key)
    {
        var payload = Encoding.UTF8.GetBytes(Json.Write(description));
        return Json.Write(new JsonMap { ["payload"] = Convert.ToBase64String(payload), ["signature"] = Convert.ToBase64String(key.SignData(payload, HashAlgorithmName.SHA256)) });
    }
}
