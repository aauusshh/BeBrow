using System.Diagnostics;

namespace Bebrow;

/// <summary>When each step of the start was done, for the measurements. Costs nothing unless asked for with --trace.</summary>
static class Trace
{
    static readonly List<(string, double)>? Marks = Environment.CommandLine.Contains("--trace") ? [] : null;
    static readonly DateTime Began = Process.GetCurrentProcess().StartTime;
    public static string? File { get; set; }

    public static void Mark(string what)
    {
        if (Marks is null || Marks.Any(m => m.Item1 == what)) return;
        Marks.Add((what, (DateTime.Now - Began).TotalMilliseconds));
        if (File is not null && what == "first page loaded") System.IO.File.WriteAllLines(File, Marks.Select(m => $"{m.Item1}\t{m.Item2:F1}"));
    }
}
