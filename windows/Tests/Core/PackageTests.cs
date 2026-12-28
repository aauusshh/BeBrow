using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Xunit;

namespace Bebrow.Tests;

public class PackageTests
{
    static byte[] Zip(params (string Name, string Text)[] files)
    {
        using var m = new MemoryStream();
        using (var z = new ZipArchive(m, ZipArchiveMode.Create, true))
            foreach (var (n, t) in files) { using var w = new StreamWriter(z.CreateEntry(n).Open()); w.Write(t); }
        return m.ToArray();
    }

    static byte[] Field(int n, byte[] v)
    {
        using var m = new MemoryStream();
        void Num(ulong x) { for (; x > 127; x >>= 7) m.WriteByte((byte)(x | 128)); m.WriteByte((byte)x); }
        Num((ulong)n << 3 | 2);
        Num((ulong)v.Length);
        m.Write(v);
        return m.ToArray();
    }

    static (byte[] File, string Id) Crx(byte[] zip, bool wrongId = false)
    {
        using var rsa = RSA.Create(2048);
        var key = rsa.ExportSubjectPublicKeyInfo();
        var id = SHA256.HashData(key)[..16];
        if (wrongId) id[0] ^= 1;
        var about = Field(1, id);
        byte[] signed = [.. "CRX3 SignedData\0"u8, .. BitConverter.GetBytes((uint)about.Length), .. about, .. zip];
        var sign = rsa.SignData(signed, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        byte[] header = [.. Field(2, [.. Field(1, key), .. Field(2, sign)]), .. Field(10000, about)];
        return ([.. "Cr24"u8, .. BitConverter.GetBytes(3u), .. BitConverter.GetBytes((uint)header.Length), .. header, .. zip], Package.IdOf(Convert.ToBase64String(key)));
    }

    const string Small = """{"manifest_version":3,"name":"Little","version":"1.2"} // a note""";

    [Fact]
    public void Zip_with_a_folder_around_it()
    {
        using var s = new Scratch();
        File.WriteAllBytes(s["a.zip"], Zip(("little-1.2/manifest.json", Small), ("little-1.2/js/a.js", "1"), ("little-1.2/_metadata/x.json", "{}"), ("readme.txt", "no")));
        Assert.Equal("", Package.Unpack(s["a.zip"], s["out"]));
        Assert.Equal("Little", Manifest.Of(s["out"])!.Name);
        Assert.True(File.Exists(Path.Combine(s["out"], "js", "a.js")));
        Assert.False(Directory.Exists(Path.Combine(s["out"], "_metadata")) || File.Exists(Path.Combine(s["out"], "readme.txt")));
    }

    [Fact]
    public void Signed_package_keeps_its_id()
    {
        using var s = new Scratch();
        var (file, id) = Crx(Zip(("manifest.json", Small)));
        File.WriteAllBytes(s["a.crx"], file);
        var key = Package.Unpack(s["a.crx"], s["out"]);
        Assert.Equal(id, Package.IdOf(key));
        Assert.Equal(key, Manifest.Of(s["out"])!.Key);
        Assert.Matches("^[a-p]{32}$", id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Changed_or_foreign_package_is_refused(bool wrongId)
    {
        using var s = new Scratch();
        var (file, _) = Crx(Zip(("manifest.json", Small)), wrongId);
        if (!wrongId) file[^30] ^= 1;
        File.WriteAllBytes(s["a.crx"], file);
        Assert.Throws<Package.Bad>(() => Package.Unpack(s["a.crx"], s["out"]));
        Assert.False(Directory.Exists(s["out"]));
    }

    [Theory]
    [InlineData("../evil.js")]
    [InlineData("a/../../evil.js")]
    [InlineData("C:/evil.js")]
    [InlineData("a.js:hidden")]
    [InlineData("//evil.js")]
    public void Names_cannot_lead_out_of_the_folder(string name)
    {
        using var s = new Scratch();
        File.WriteAllBytes(s["a.zip"], Zip(("manifest.json", Small), (name, "1")));
        Assert.Throws<Package.Bad>(() => Package.Unpack(s["a.zip"], s["out"]));
        Assert.Equal(s["a.zip"], Assert.Single(Directory.GetFiles(s.Folder)));
    }

    [Fact]
    public void Other_files_are_refused()
    {
        using var s = new Scratch();
        File.WriteAllText(s["a.zip"], "<html>not found</html>, and some more text so that it is long enough");
        Assert.Throws<Package.Bad>(() => Package.Unpack(s["a.zip"], s["out"]));
        File.WriteAllBytes(s["b.zip"], Zip(("a.txt", "1")));
        Assert.Throws<Package.Bad>(() => Package.Unpack(s["b.zip"], s["out"]));
        File.WriteAllBytes(s["c.crx"], [.. "Cr24"u8, 3, 0, 0, 0, 255, 255, 255, 127, 1, 2]);
        Assert.Throws<Package.Bad>(() => Package.Unpack(s["c.crx"], s["out"]));
    }

    [Fact]
    public void Manifest_in_plain_words()
    {
        using var s = new Scratch();
        Directory.CreateDirectory(Path.Combine(s.Folder, "_locales", "en"));
        File.WriteAllText(s["manifest.json"], """
            {"manifest_version":3,"name":"__MSG_appName__","description":"__MSG_none__","version":"3","default_locale":"en",
             "action":{"default_popup":"/popup.html","default_icon":{"16":"i16.png","32":"i32.png"}},"options_ui":{"page":"o.html"},
             "permissions":["tabs","storage","declarativeNetRequestWithHostAccess"],"host_permissions":["https://*.example.org/*","*://a.test/*"]}
            """);
        File.WriteAllText(Path.Combine(s.Folder, "_locales", "en", "messages.json"), """{"appname":{"message":"Good name"}}""");
        File.WriteAllText(s["i32.png"], "");
        var m = Manifest.Of(s.Folder)!;
        Assert.Equal(("Good name", "", "popup.html", "o.html"), (m.Name, m.About, m.Popup, m.Options));
        Assert.Equal(s["i32.png"], m.Icon(20));
        Assert.Equal(["read and change pages on example.org, a.test", "block what pages load", "see the addresses of your open tabs"], m.Rights());
        File.WriteAllText(s["manifest.json"], """{"content_scripts":[{"matches":["*://*/*"]}]}""");
        Assert.Equal(["read and change everything on every page you visit"], Manifest.Of(s.Folder)!.Rights());
    }

    [Theory]
    [InlineData("ubol", "uBOLite_2025.711.1256", "uBOLite_2025.711.1256.edge.mv3.zip", "uBOLite_2025.711.1256.chromium.mv3.zip")]
    [InlineData("bitwarden", "browser-v2026.9.2", "browser-source-2026.9.2.zip", "dist-chrome-2026.9.2.zip")]
    [InlineData("keepassxc", "1.10.5.1", "keepassxc-browser_1.10.5.1_firefox.zip", "keepassxc-browser_1.10.5.1_chromium.zip")]
    [InlineData("darkreader", "v4.9.138", "darkreader-chrome.zip", "darkreader-chrome-mv3.zip")]
    [InlineData("sponsorblock", "6.1.7", "ChromeExtensionBeta.zip", "ChromeExtension.zip")]
    [InlineData("violentmonkey", "v2.50.0", "Violentmonkey-webext-v2.50.0.zip", "Violentmonkey-mv3-v2.50.0.zip")]
    public void Newest_file_of_a_known_extension(string key, string tag, string other, string right)
    {
        var k = KnownExtension.All.Single(x => x.Key == key);
        string Asset(string n, string t) => $$"""{"name":"{{n}}","size":5,"browser_download_url":"https://github.com/{{k.Repository}}/releases/download/{{t}}/{{n}}"}""";
        var json = $$"""[{"tag_name":"desktop-v9","assets":[{"name":"x","browser_download_url":"y"}]},{"tag_name":"{{tag}}","prerelease":true,"assets":[{{Asset(right, "beta")}}]},{"tag_name":"{{tag}}","assets":[{{Asset(other, tag)}},{{Asset(right, tag)}}]}]""";
        Assert.Equal((tag, $"https://github.com/{k.Repository}/releases/download/{tag}/{right}", 5L), k.Newest(json));
        Assert.Null(k.Newest(json.Replace("https://github.com/", "https://evil.example/")));
        Assert.Null(k.Newest("""{"message":"API rate limit exceeded"}"""));
    }
}
