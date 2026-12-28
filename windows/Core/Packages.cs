using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace Bebrow;

/// <summary>The files extensions come in: a .zip, or a .crx, which is a .zip with a signature in front.</summary>
public static class Package
{
    public sealed class Bad(string why) : Exception(why);

    const int MostFiles = 20_000;
    const long MostBytes = 600L << 20;

    /// <summary>Unpacks an extension into a folder that does not exist yet.</summary>
    /// <returns>The key of a signed package. With it in the manifest the extension keeps its id. Empty for a .zip.</returns>
    public static string Unpack(string file, string to)
    {
        using var s = File.OpenRead(file);
        var key = Signature(s);
        using var zip = Open(new Part(s, s.Position));
        // The one nearest to the top. Some makers put everything into a folder first.
        var manifest = zip.Entries.Where(e => e.Name == "manifest.json" && !e.FullName.StartsWith("__MACOSX", StringComparison.Ordinal)).MinBy(e => e.FullName.Count(c => c is '/' or '\\'))
            ?? throw new Bad("there is no manifest.json in it, so it is not an extension");
        var top = manifest.FullName[..^"manifest.json".Length];
        if (zip.Entries.Count > MostFiles) throw new Bad("it holds too many files");
        long total = 0;
        var root = Path.GetFullPath(to) + Path.DirectorySeparatorChar;
        foreach (var e in zip.Entries)
        {
            var name = e.FullName.Replace('\\', '/');
            if (!name.StartsWith(top.Replace('\\', '/'), StringComparison.Ordinal) || name.EndsWith('/')) continue;
            name = name[top.Length..];
            if (Skipped(name)) continue;
            // A name must not lead out of the folder, nor mean a device or a hidden part of another file.
            if (name.Split('/').Any(p => p is "" or "." or ".." || p.Contains(':') || p.EndsWith('.') || p.EndsWith(' '))) throw new Bad("a file in it has a name that is not allowed");
            var path = Path.GetFullPath(Path.Combine(to, name));
            if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new Bad("a file in it has a name that is not allowed");
            if ((total += e.Length) > MostBytes) throw new Bad("it is too large");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var from = e.Open();
            using var into = File.Create(path);
            CopyAtMost(from, into, e.Length);
        }
        if (key.Length > 0) Give(to, key);
        return key;
    }

    static ZipArchive Open(Stream s)
    {
        try { return new(s, ZipArchiveMode.Read); }
        catch (InvalidDataException) { throw new Bad("it is damaged, or not a .zip or .crx file"); }
    }

    static void CopyAtMost(Stream from, Stream to, long most)
    {
        var buffer = new byte[1 << 16];
        long n = 0;
        try
        {
            for (int got; (got = from.Read(buffer)) > 0;)
            {
                if ((n += got) > most) throw new Bad("it is damaged"); // more than it said: a trap for the disk
                to.Write(buffer, 0, got);
            }
        }
        catch (InvalidDataException) { throw new Bad("it is damaged"); }
    }

    /// <summary>What the store adds for itself. The engine refuses a folder with it.</summary>
    static bool Skipped(string name) => name.StartsWith("_metadata/", StringComparison.OrdinalIgnoreCase) || name is ".DS_Store" or "Thumbs.db" or "desktop.ini";

    /// <summary>Copies the folder of an extension, without what the engine would refuse.</summary>
    public static void Copy(string from, string to)
    {
        foreach (var f in Directory.EnumerateFiles(from, "*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint }))
        {
            var name = Path.GetRelativePath(from, f).Replace('\\', '/');
            if (Skipped(name) || name.StartsWith(".git/", StringComparison.Ordinal)) continue;
            var t = Path.Combine(to, name);
            Directory.CreateDirectory(Path.GetDirectoryName(t)!);
            File.Copy(f, t);
        }
    }

    /// <summary>Puts the key into the manifest.</summary>
    static void Give(string folder, string key)
    {
        var path = Path.Combine(folder, "manifest.json");
        if (Manifest.Load(folder) is not { } m) throw new Bad("its manifest.json cannot be read");
        m["key"] = key;
        File.WriteAllText(path, Json.Write(m));
    }

    // -- .crx ----------------------------------------------------------------------------------------------------------------

    /// <summary>Reads what stands before the .zip and checks it. Leaves the stream where the .zip begins.</summary>
    static string Signature(Stream s)
    {
        Span<byte> head = stackalloc byte[12];
        if (s.ReadAtLeast(head, 12, false) < 12 || !head.StartsWith("Cr24"u8)) { s.Position = 0; return ""; }
        if (BitConverter.ToUInt32(head[4..]) != 3) throw new Bad("it is a .crx of a kind that is no longer used");
        var size = BitConverter.ToUInt32(head[8..]);
        if (size is 0 or > 1 << 20 || size > s.Length) throw new Bad("it is damaged");
        var header = new byte[size];
        s.ReadExactly(header);
        var body = s.Position;

        byte[] about = [];
        var proofs = new List<(bool Rsa, byte[] Key, byte[] Sign)>();
        foreach (var (field, value) in Fields(header))
        {
            if (field == 10000) about = value;
            else if (field is 2 or 3)
            {
                byte[] key = [], sign = [];
                foreach (var (f, v) in Fields(value)) { if (f == 1) key = v; else if (f == 2) sign = v; }
                proofs.Add((field == 2, key, sign));
            }
        }
        var id = Fields(about).FirstOrDefault(f => f.Field == 1).Value ?? [];
        if (proofs.Find(p => id.Length == 16 && SHA256.HashData(p.Key).AsSpan(0, 16).SequenceEqual(id)) is not { Key: { } own } maker) throw new Bad("it is not signed by its maker");

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData("CRX3 SignedData\0"u8);
        hash.AppendData(BitConverter.GetBytes((uint)about.Length));
        hash.AppendData(about);
        var buffer = new byte[1 << 16];
        for (int got; (got = s.Read(buffer)) > 0;) hash.AppendData(buffer, 0, got);
        s.Position = body;
        if (!Fits(maker.Rsa, own, hash.GetHashAndReset(), maker.Sign)) throw new Bad("it was changed after its maker signed it");
        return Convert.ToBase64String(own);
    }

    static bool Fits(bool rsa, byte[] key, byte[] hash, byte[] sign)
    {
        try
        {
            if (rsa)
            {
                using var r = RSA.Create();
                r.ImportSubjectPublicKeyInfo(key, out _);
                return r.VerifyHash(hash, sign, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            }
            using var e = ECDsa.Create();
            e.ImportSubjectPublicKeyInfo(key, out _);
            return e.VerifyHash(hash, sign, DSASignatureFormat.Rfc3279DerSequence);
        }
        catch (CryptographicException) { return false; }
    }

    /// <summary>The parts of a protocol buffer message that hold bytes.</summary>
    static List<(int Field, byte[] Value)> Fields(byte[] m)
    {
        var all = new List<(int, byte[])>();
        var i = 0;
        while (i < m.Length)
        {
            var tag = Number();
            if ((tag & 7) == 0) { Number(); continue; }
            if ((tag & 7) != 2) throw new Bad("it is damaged");
            var n = Number();
            if (n > (ulong)(m.Length - i)) throw new Bad("it is damaged");
            all.Add(((int)(tag >> 3), m[i..(i + (int)n)]));
            i += (int)n;
        }
        return all;

        ulong Number()
        {
            ulong v = 0;
            for (var shift = 0; shift < 64; shift += 7)
            {
                if (i >= m.Length) throw new Bad("it is damaged");
                var b = m[i++];
                v |= (ulong)(b & 127) << shift;
                if (b < 128) return v;
            }
            throw new Bad("it is damaged");
        }
    }

    /// <summary>The id the engine gives an extension with this key: the start of a hash, written with the letters a to p.</summary>
    public static string IdOf(string key)
    {
        try { return string.Concat(SHA256.HashData(Convert.FromBase64String(key)).Take(16).Select(b => $"{(char)('a' + (b >> 4))}{(char)('a' + (b & 15))}")); }
        catch (FormatException) { return ""; }
    }

    /// <summary>The rest of a file, as if it were a file of its own.</summary>
    sealed class Part(Stream s, long from) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => s.Length - from;
        public override long Position { get => s.Position - from; set => s.Position = value + from; }
        public override void Flush() { }
        public override int Read(byte[] b, int at, int n) => s.Read(b, at, n);
        public override int Read(Span<byte> b) => s.Read(b);
        public override long Seek(long to, SeekOrigin o) => o switch { SeekOrigin.Begin => Position = to, SeekOrigin.Current => Position += to, _ => Position = Length + to };
        public override void SetLength(long n) => throw new NotSupportedException();
        public override void Write(byte[] b, int at, int n) => throw new NotSupportedException();
    }
}

/// <summary>What an extension says about itself.</summary>
public sealed class Manifest
{
    readonly JsonMap _m;
    readonly string _folder;
    JsonMap? _words;

    Manifest(JsonMap m, string folder) => (_m, _folder) = (m, folder);

    public static Manifest? Of(string folder) => Load(folder) is { } m ? new(m, folder) : null;

    internal static JsonMap? Load(string folder)
    {
        try { return Json.TryParse(Plain(File.ReadAllText(Path.Combine(folder, "manifest.json")))) as JsonMap; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Without the notes after // that the engine allows in this file.</summary>
    static string Plain(string text)
    {
        if (!text.Contains("//", StringComparison.Ordinal)) return text;
        var sb = new StringBuilder(text.Length);
        var inside = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inside && c == '\\' && i + 1 < text.Length) { sb.Append(c).Append(text[++i]); continue; }
            if (c == '"') inside = !inside;
            if (!inside && c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                while (i < text.Length && text[i] != '\n') i++;
                i--;
                continue;
            }
            sb.Append(c);
        }
        return sb.ToString();
    }

    public string Name => Said(_m.Text("name")) is { Length: > 0 } n ? n : Path.GetFileName(_folder);
    public string About => Said(_m.Text("description"));
    public string Version => _m.Text("version_name") is { Length: > 0 } v ? v : _m.Text("version");
    public int Kind => (int)_m.Number("manifest_version");
    public string Key => _m.Text("key");
    JsonMap? Button => _m.Map("action") ?? _m.Map("browser_action") ?? _m.Map("page_action");
    /// <summary>It has something behind a toolbar button.</summary>
    public bool HasButton => Button is not null;
    public string Popup => Button?.Text("default_popup").TrimStart('/') ?? "";
    public string Options => (_m.Map("options_ui")?.Text("page") is { Length: > 0 } p ? p : _m.Text("options_page")).TrimStart('/');
    public string SidePanel => (_m.Map("side_panel")?.Text("default_path") ?? "").TrimStart('/');

    /// <summary>The picture nearest to a size, as a path in the folder. Empty without one.</summary>
    public string Icon(int size)
    {
        var all = Button?.Map("default_icon") ?? _m.Map("icons");
        var one = all?.Where(x => int.TryParse(x.Key, out _) && x.Value is string).OrderBy(x => int.Parse(x.Key) is var n && n >= size ? n : 10_000 - n).Select(x => (string)x.Value!).FirstOrDefault() ?? Button?.Text("default_icon") ?? "";
        if (one.Length == 0 && _m.Map("icons") is { Count: > 0 } i) one = i.Values.OfType<string>().Last();
        if (one.Length == 0) return "";
        var path = Path.GetFullPath(Path.Combine(_folder, one.TrimStart('/')));
        return path.StartsWith(Path.GetFullPath(_folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && File.Exists(path) ? path : "";
    }

    /// <summary>A text, or the one it stands for in the extension's list of words: __MSG_name__.</summary>
    string Said(string text)
    {
        if (!text.StartsWith("__MSG_", StringComparison.Ordinal) || !text.EndsWith("__", StringComparison.Ordinal)) return text;
        _words ??= Json.TryParse(Read(Path.Combine(_folder, "_locales", Safe(_m.Text("default_locale", "en")), "messages.json"))) as JsonMap ?? Json.TryParse(Read(Path.Combine(_folder, "_locales", "en", "messages.json"))) as JsonMap ?? [];
        var name = text["__MSG_".Length..^2];
        return _words.FirstOrDefault(w => w.Key.Equals(name, StringComparison.OrdinalIgnoreCase)).Value is JsonMap m ? m.Text("message") : "";

        static string Safe(string s) => s.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-') ? s : "en";
        static string Read(string path) { try { return Plain(File.ReadAllText(path)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; } }
    }

    // -- what it may do ----------------------------------------------------------------------------------------------------------

    static readonly (string Name, string Words)[] Known =
    [
        ("debugger", "control pages the way developer tools do"), ("history", "read your history"), ("bookmarks", "read and change bookmarks kept by the engine"), ("cookies", "read and change cookies"),
        ("webRequest", "see what pages load"), ("declarativeNetRequest", "block what pages load"), ("proxy", "send your traffic through another server"), ("nativeMessaging", "talk to its own program on this computer"),
        ("downloads", "start and see downloads"), ("clipboardRead", "read what you have copied"), ("geolocation", "know your location"), ("management", "see and switch other extensions"),
        ("privacy", "change privacy settings of the engine"), ("tabs", "see the addresses of your open tabs"), ("webNavigation", "see which pages you go to"), ("userScripts", "run scripts that you add to it"),
        ("desktopCapture", "record your screen"), ("tabCapture", "record a tab"), ("identity", "log you in at other services"),
    ];

    /// <summary>What it is allowed to do, in plain words, the most important first.</summary>
    public List<string> Rights()
    {
        var asked = _m.List("permissions").OfType<string>().Concat(_m.List("host_permissions").OfType<string>()).ToList();
        var sites = asked.Where(IsSite).Concat(_m.List("content_scripts").OfType<JsonMap>().SelectMany(c => c.List("matches").OfType<string>())).Select(SiteOf).Distinct().ToList();
        var all = new List<string>();
        if (sites.Contains("")) all.Add("read and change everything on every page you visit");
        else if (sites.Count > 0) all.Add($"read and change pages on {string.Join(", ", sites.Take(3))}{(sites.Count > 3 ? $" and {sites.Count - 3} more" : "")}");
        all.AddRange(Known.Where(k => asked.Any(a => a == k.Name || (k.Name == "declarativeNetRequest" && a.StartsWith(k.Name, StringComparison.Ordinal)))).Select(k => k.Words));
        return all;
    }

    static bool IsSite(string s) => s == "<all_urls>" || s.Contains("://", StringComparison.Ordinal);

    /// <summary>The site a pattern stands for. Empty: every site.</summary>
    static string SiteOf(string pattern)
    {
        if (pattern == "<all_urls>") return "";
        var host = pattern[(pattern.IndexOf("://", StringComparison.Ordinal) + 3)..].Split('/')[0];
        if (host is "*" or "" or "*.*") return "";
        return host.StartsWith("*.", StringComparison.Ordinal) ? host[2..] : host;
    }
}

/// <summary>Extensions that many people look for, free software all of them, and where their makers put the finished files.
/// Bebrow gets them there, straight from the maker, when somebody presses Add. No store takes part in it.</summary>
public sealed record KnownExtension(string Key, string Name, string About, string Repository, string Tag, string File)
{
    public static readonly KnownExtension[] All =
    [
        new("ubol", "uBlock Origin Lite", "Blocks ads and trackers, with its own lists. Bebrow blocks many already.", "uBlockOrigin/uBOL-home", "", ".chromium.zip"),
        new("bitwarden", "Bitwarden", "Password manager. Needs a Bitwarden account.", "bitwarden/clients", "browser-v", "oss-dist-chrome-*.zip"),
        new("keepassxc", "KeePassXC-Browser", "Passwords from the KeePassXC program on this computer.", "keepassxreboot/keepassxc-browser", "", "_chromium.zip"),
        new("darkreader", "Dark Reader", "Dark pages, with settings for each site.", "darkreader/darkreader", "v", "darkreader-chrome-mv3.zip"),
        new("sponsorblock", "SponsorBlock", "Skips advertising inside YouTube videos.", "ajayyy/SponsorBlock", "", "ChromeExtension.zip"),
        new("violentmonkey", "Violentmonkey", "Runs small scripts that change pages.", "violentmonkey/violentmonkey", "v", "Violentmonkey-mv3-*.zip"),
    ];

    public string Page => $"https://github.com/{Repository}";
    public string Releases => $"https://api.github.com/repos/{Repository}/releases?per_page=40";

    /// <summary>Finds the newest finished file in GitHub's list of releases.</summary>
    /// <returns>Its version and address, or null when there is none.</returns>
    public (string Version, string Url, long Size)? Newest(string json)
    {
        if (Json.TryParse(json) is not JsonList all) return null;
        foreach (var r in all.OfType<JsonMap>())
        {
            var tag = r.Text("tag_name");
            if (r.Flag("draft") || r.Flag("prerelease") || !tag.StartsWith(Tag, StringComparison.Ordinal)) continue;
            foreach (var a in r.List("assets").OfType<JsonMap>())
            {
                var url = a.Text("browser_download_url");
                if (Fits(a.Text("name")) && url.StartsWith($"https://github.com/{Repository}/releases/download/", StringComparison.OrdinalIgnoreCase)) return (tag, url, (long)a.Number("size"));
            }
        }
        return null;
    }

    bool Fits(string name)
    {
        var parts = File.Split('*');
        return parts.Length == 2 ? name.StartsWith(parts[0], StringComparison.Ordinal) && name.EndsWith(parts[1], StringComparison.Ordinal)
            : File[0] is '.' or '_' ? name.EndsWith(File, StringComparison.Ordinal) : name == File;
    }
}
