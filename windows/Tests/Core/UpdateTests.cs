using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace Bebrow.Tests;

/// <summary>An update counts only when the right key signed exactly this description, and the file fits it.</summary>
public class UpdateTests
{
    static readonly ECDsa Key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    static readonly string Open = Convert.ToBase64String(Key.ExportSubjectPublicKeyInfo());
    static readonly string Hash = new('a', 64);

    static JsonMap About(string version = "0.3.0", string url = "https://example.com/BebrowSetup.exe", double size = 10, string? hash = null) =>
        new() { ["version"] = version, ["url"] = url, ["size"] = size, ["sha256"] = hash ?? Hash, ["notes"] = "" };

    static string Said(string text, string? key = null) => Assert.Throws<UpdateFile.NotTrusted>(() => UpdateFile.Read(text, key ?? Open)).Message;

    [Fact]
    public void A_signed_description_is_read()
    {
        var u = UpdateFile.Read(UpdateFile.Write(About(), Key), Open);
        Assert.Equal((new Version(0, 3, 0), 10L, Hash), (u.Version, u.Size, u.Sha256));
    }

    [Fact]
    public void Another_key_is_refused()
    {
        using var other = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Assert.Contains("signature", Said(UpdateFile.Write(About(), other)));
        Assert.Contains("signature", Said(UpdateFile.Write(About(), Key), Convert.ToBase64String(other.ExportSubjectPublicKeyInfo())));
    }

    [Fact]
    public void A_changed_description_is_refused()
    {
        var m = (JsonMap)Json.Parse(UpdateFile.Write(About(), Key))!;
        m["payload"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(Json.Write(About(version: "9.0.0"))));
        Assert.Contains("signature", Said(Json.Write(m)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html>")]
    [InlineData("{}")]
    [InlineData("{\"payload\":\"%\",\"signature\":\"%\"}")]
    [InlineData("{\"payload\":\"\",\"signature\":\"\"}")]
    public void Nonsense_is_refused(string text) => Said(text);

    [Fact]
    public void Even_a_signed_description_has_to_make_sense()
    {
        foreach (var m in (JsonMap[])[About(version: "x"), About(size: 0), About(size: -1), About(size: 1e12), About(hash: "abc"), About(hash: new string('g', 64)), About(url: "http://example.com/x.exe"), About(url: "file:///c:/x.exe"), About(url: "https:evil")])
            Said(UpdateFile.Write(m, Key));
    }

    [Fact]
    public void The_file_has_to_fit()
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "0123456789");
            var right = UpdateFile.Read(UpdateFile.Write(About(hash: Convert.ToHexStringLower(SHA256.HashData("0123456789"u8))), Key), Open);
            Assert.True(right.Fits(path));
            File.WriteAllText(path, "0123456780");
            Assert.False(right.Fits(path));
            File.WriteAllText(path, "01234567890");
            Assert.False(right.Fits(path));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void What_is_new_is_one_line_of_plain_text()
    {
        string Read(string notes) { var m = About(); m["notes"] = notes; return UpdateFile.Read(UpdateFile.Write(m, Key), Open).Notes; }
        Assert.Equal("Tab groups. And more.", Read(" Tab groups.\r\n\r\n\tAnd\u0000 more. "));
        Assert.Equal(300, Read(new string('x', 5000)).Length);
        Assert.Equal("", Read(""));
    }
}
