using System.Runtime.InteropServices;
using System.Text;

namespace Bebrow.Kit;

/// <summary>Fetching a file through Windows' own HTTP client, which uses the proxy and certificates of the computer.
/// Bebrow asks for three things by itself: filter lists, its own update file, and picture sizes in lite mode.</summary>
public static unsafe partial class Net
{
    const string W = "winhttp";
    struct Parts
    {
        public uint Size; public char* Scheme; public uint SchemeN; public int SchemeKind; public char* Host; public uint HostN; public ushort Port;
        public char* User; public uint UserN; public char* Password; public uint PasswordN; public char* Path; public uint PathN; public char* Extra; public uint ExtraN;
    }
    [LibraryImport(W, StringMarshalling = StringMarshalling.Utf16, SetLastError = true)] private static partial nint WinHttpOpen(string agent, uint access, string? proxy, string? bypass, uint flags);
    [LibraryImport(W, StringMarshalling = StringMarshalling.Utf16, SetLastError = true)] private static partial nint WinHttpConnect(nint s, string host, ushort port, uint zero);
    [LibraryImport(W, StringMarshalling = StringMarshalling.Utf16, SetLastError = true)] private static partial nint WinHttpOpenRequest(nint c, string verb, string path, string? version, string? referrer, nint accept, uint flags);
    [LibraryImport(W, StringMarshalling = StringMarshalling.Utf16, SetLastError = true)] private static partial int WinHttpSendRequest(nint r, string? headers, uint n, void* body, uint bodyN, uint total, nuint context);
    [LibraryImport(W, SetLastError = true)] private static partial int WinHttpReceiveResponse(nint r, nint zero);
    [LibraryImport(W, SetLastError = true)] private static partial int WinHttpReadData(nint r, void* to, uint n, uint* got);
    [LibraryImport(W, SetLastError = true)] private static partial int WinHttpQueryHeaders(nint r, uint what, nint name, void* to, uint* n, nint index);
    [LibraryImport(W, SetLastError = true)] private static partial int WinHttpSetTimeouts(nint h, int resolve, int connect, int send, int receive);
    [LibraryImport(W, SetLastError = true)] private static partial int WinHttpSetOption(nint h, uint what, void* v, uint n);
    [LibraryImport(W)] private static partial int WinHttpCloseHandle(nint h);
    [LibraryImport(W, StringMarshalling = StringMarshalling.Utf16, SetLastError = true)] private static partial int WinHttpCrackUrl(char* url, uint n, uint flags, Parts* p);

    public sealed class Failed(string why, bool away = false) : Exception(why)
    {
        /// <summary>No server was reached at all, which mostly means that this computer is not online.</summary>
        public bool Away => away;
    }

    /// <summary>Reads an address. Runs on the calling thread, so call it from <see cref="Task.Run(Action)"/>.</summary>
    /// <param name="into">Where the data goes. Null: only the length the server says, -1 when it does not.</param>
    public static long Fetch(string url, Stream? into, string agent, long limit, Action<long, long>? progress = null, string headers = "", CancellationToken stop = default)
    {
        var p = new Parts { Size = (uint)sizeof(Parts), SchemeN = uint.MaxValue, HostN = uint.MaxValue, PathN = uint.MaxValue, ExtraN = uint.MaxValue };
        string host, path;
        fixed (char* text = url) // the parts point into this text
        {
            if (WinHttpCrackUrl(text, (uint)url.Length, 0, &p) == 0) throw new Failed("not a web address");
            host = new(p.Host, 0, (int)p.HostN);
            path = new string(p.Path, 0, (int)p.PathN) + new string(p.Extra, 0, (int)p.ExtraN);
        }
        nint s = 0, c = 0, r = 0;
        try
        {
            s = WinHttpOpen(agent, 4, null, null, 0); // the computer's own proxy settings
            if (s == 0) s = WinHttpOpen(agent, 0, null, null, 0);
            Check(s);
            WinHttpSetTimeouts(s, 15000, 15000, 30000, 30000);
            uint tls = 0x800 | 0x2000; // TLS 1.2 and 1.3
            if (WinHttpSetOption(s, 84, &tls, 4) == 0) { tls = 0x800; WinHttpSetOption(s, 84, &tls, 4); }
            Check(c = WinHttpConnect(s, host, p.Port, 0));
            Check(r = WinHttpOpenRequest(c, into is null ? "HEAD" : "GET", path.Length > 0 ? path : "/", null, null, 0, p.SchemeKind == 2 ? 0x00800000u : 0));
            uint off = 1; // cookies
            WinHttpSetOption(r, 63, &off, 4);
            Check(WinHttpSendRequest(r, headers.Length > 0 ? headers : null, uint.MaxValue, null, 0, 0, 0));
            Check(WinHttpReceiveResponse(r, 0));
            uint status, n = 4;
            Check(WinHttpQueryHeaders(r, 19 | 0x20000000, 0, &status, &n, 0));
            if (status != 200) throw new Failed($"the server answered {status}");
            var size = -1L;
            char* text = stackalloc char[32];
            n = 64;
            if (WinHttpQueryHeaders(r, 5, 0, text, &n, 0) != 0 && long.TryParse(new string(text, 0, (int)n / 2), out var said)) size = said;
            if (into is null) return size;
            if (size > limit) throw new Failed("the file is larger than expected");
            var buffer = new byte[1 << 16];
            long total = 0;
            while (true)
            {
                stop.ThrowIfCancellationRequested();
                uint got;
                fixed (byte* b = buffer) Check(WinHttpReadData(r, b, (uint)buffer.Length, &got));
                if (got == 0) break;
                into.Write(buffer, 0, (int)got);
                total += got;
                if (total > limit) throw new Failed("the file is larger than expected");
                progress?.Invoke(total, size);
            }
            if (size >= 0 && total != size) throw new Failed("the connection broke off");
            return total;
        }
        finally
        {
            if (r != 0) WinHttpCloseHandle(r);
            if (c != 0) WinHttpCloseHandle(c);
            if (s != 0) WinHttpCloseHandle(s);
        }
    }

    static void Check(nint ok)
    {
        if (ok == 0) throw new Failed(Marshal.GetLastPInvokeError() switch
        {
            12007 => "the server was not found", 12002 => "the server did not answer in time", 12029 => "no connection to the server", 12030 => "the connection broke off",
            12175 or 12038 or 12037 or 12045 => "the server could not prove that it is the real one", var e => $"Windows error {e}",
        }, Marshal.GetLastPInvokeError() is 12007 or 12002 or 12029);
    }

    public static string Text(string url, string agent, long limit = 40 << 20)
    {
        using var m = new MemoryStream();
        Fetch(url, m, agent, limit);
        return Encoding.UTF8.GetString(m.GetBuffer(), 0, (int)m.Length);
    }
}
