using Bebrow.Connecting;

// Writes the extension for the Claude app, the same file that BeBrow makes itself when somebody presses “Add to Claude”.
//
//   dotnet run --project windows/tools/Bundle -- connect 1.0.0 BeBrow.mcpb
if (args is not [var from, var version, var to]) { Console.Error.WriteLine("Bundle connect version BeBrow.mcpb"); return 1; }
File.WriteAllBytes(to, Bundle.Make(name => File.ReadAllBytes(Path.Combine(from, name)), version));
Console.WriteLine($"{to}: {new FileInfo(to).Length} bytes");
return 0;
