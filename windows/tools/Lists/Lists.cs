// Compiles the filter lists that are shipped with BeBrow into the form it looks things up in.
//     dotnet run -- <folder with name.txt.gz> <folder for the results>
using System.IO.Compression;
using Bebrow;

var (from, to) = (args[0], args[1]);
Directory.CreateDirectory(to);
foreach (var gz in Directory.GetFiles(from, "*.txt.gz").Order())
{
    using var reader = new StreamReader(new GZipStream(File.OpenRead(gz), CompressionMode.Decompress));
    var (key, text) = (Path.GetFileName(gz)[..^".txt.gz".Length], reader.ReadToEnd());
    if (!Blocker.LooksLikeList(text)) throw new InvalidDataException($"{gz} is not a filter list");
    var path = Path.Combine(to, key + ".list");
    File.WriteAllBytes(path, FilterList.Compile(text));
    Files.WriteJson(Path.Combine(to, key + ".json"), new JsonMap { ["version"] = Blocker.Version(text), ["when"] = 0.0 });
    using var list = FilterList.Open(path)!;
    Console.WriteLine($"{key}: {list.Rules} rules, version {Blocker.Version(text)}, {new FileInfo(path).Length >> 10} KB");
}
