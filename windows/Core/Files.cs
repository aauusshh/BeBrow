using System.Text;

namespace Bebrow;

/// <summary>Where Bebrow keeps its files, and safe ways to write them.</summary>
public static class Files
{
    public static string LocalAppData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    /// <summary>Everything of version 0.1 lies directly in here. Version 0.2 keeps to the folder below it.</summary>
    public static string OldData => Path.Combine(LocalAppData, "Bebrow");
    public static string Data => Path.Combine(OldData, "Data");
    public static string Program => Path.Combine(LocalAppData, "Programs", "Bebrow");

    /// <summary>Write so that a crash or power cut leaves the old file or the new one, never half.</summary>
    public static void WriteSafely(string path, ReadOnlySpan<byte> data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = $"{path}.{Environment.ProcessId}-{Interlocked.Increment(ref _count)}.tmp";
        try
        {
            using (var f = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16))
            {
                f.Write(data);
                f.Flush(true);
            }
            foreach (var wait in (ReadOnlySpan<int>)[20, 50, 100, 200, 0])
            {
                try
                {
                    File.Move(temp, path, true);
                    return;
                }
                catch (Exception e) when (wait > 0 && e is IOException or UnauthorizedAccessException)
                {
                    Thread.Sleep(wait); // a virus scanner may hold the old file for a moment
                }
            }
        }
        catch
        {
            try { File.Delete(temp); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    static int _count;

    public static void WriteJson(string path, object? value) => WriteSafely(path, Encoding.UTF8.GetBytes(Json.Write(value)));

    /// <summary>The parsed file, or null when it is missing or damaged.</summary>
    public static object? ReadJson(string path)
    {
        foreach (var wait in (ReadOnlySpan<int>)[30, 80, 200, 0])
        {
            try { return Json.TryParse(File.ReadAllText(path)); }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException) { return null; }
            catch (IOException) when (wait > 0) { Thread.Sleep(wait); } // a backup program may hold it for a moment
            catch (IOException) { return null; }
        }
        return null;
    }
}
