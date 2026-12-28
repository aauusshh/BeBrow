using System.Text;

namespace Bebrow;

/// <summary>Draws a text as a QR code (ISO/IEC 18004), for taking a page along to a phone. Made here, so no address goes to
/// a service for it.</summary>
public static class Qr
{
    // For error correction level M and the versions 1 to 25: check bytes in each block, and number of blocks.
    static readonly int[] Check = [10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26, 26, 28, 28, 28, 28];
    static readonly int[] Blocks = [1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16, 17, 17, 18, 20, 21];

    static int Raw(int v) // modules for data and checks
    {
        var n = (16 * v + 128) * v + 64;
        if (v >= 2) { var a = v / 7 + 2; n -= (25 * a - 10) * a - 55; if (v >= 7) n -= 36; }
        return n;
    }

    /// <returns>The squares, true for dark, or null when the text is too long.</returns>
    public static bool[,]? Of(string text)
    {
        var data = Encoding.UTF8.GetBytes(text);
        for (var v = 1; v <= Check.Length; v++)
        {
            var room = Raw(v) / 8 - Check[v - 1] * Blocks[v - 1];
            var head = v < 10 ? 12 : 20;
            if (head + data.Length * 8 <= room * 8) return Draw(v, Words(v, data, room));
        }
        return null;
    }

    static byte[] Words(int v, byte[] data, int room)
    {
        var bits = new List<bool>();
        void Put(int value, int n) { for (var i = n - 1; i >= 0; i--) bits.Add((value >> i & 1) != 0); }
        Put(4, 4); // bytes
        Put(data.Length, v < 10 ? 8 : 16);
        foreach (var b in data) Put(b, 8);
        Put(0, Math.Min(4, room * 8 - bits.Count));
        while (bits.Count % 8 != 0) bits.Add(false);
        var words = new byte[room];
        for (var i = 0; i < bits.Count; i++) if (bits[i]) words[i / 8] |= (byte)(128 >> i % 8);
        for (int i = bits.Count / 8, k = 0; i < room; i++, k++) words[i] = (byte)(k % 2 == 0 ? 0xEC : 0x11);

        // Spread over the blocks, each with its own check bytes.
        int blocks = Blocks[v - 1], check = Check[v - 1], all = Raw(v) / 8, small = blocks - all % blocks, len = all / blocks - check;
        var divisor = Divisor(check);
        var parts = new List<(byte[] Data, byte[] Check)>();
        for (int b = 0, at = 0; b < blocks; b++)
        {
            var part = words[at..(at += len + (b < small ? 0 : 1))];
            parts.Add((part, Remainder(part, divisor)));
        }
        var made = new List<byte>(all);
        for (var i = 0; i <= len; i++) foreach (var p in parts) if (i < p.Data.Length) made.Add(p.Data[i]);
        for (var i = 0; i < check; i++) foreach (var p in parts) made.Add(p.Check[i]);
        return [.. made];
    }

    static int Times(int a, int b)
    {
        var z = 0;
        for (var i = 7; i >= 0; i--) { z = z << 1 ^ (z >> 7) * 0x11D; z ^= (b >> i & 1) * a; }
        return z;
    }

    static byte[] Divisor(int n)
    {
        var d = new byte[n];
        d[^1] = 1;
        var root = 1;
        for (var i = 0; i < n; i++, root = Times(root, 2))
            for (var j = 0; j < n; j++) d[j] = (byte)(Times(d[j], root) ^ (j + 1 < n ? d[j + 1] : 0));
        return d;
    }

    static byte[] Remainder(byte[] data, byte[] divisor)
    {
        var r = new byte[divisor.Length];
        foreach (var b in data)
        {
            var f = b ^ r[0];
            Array.Copy(r, 1, r, 0, r.Length - 1);
            r[^1] = 0;
            for (var i = 0; i < r.Length; i++) r[i] ^= (byte)Times(divisor[i], f);
        }
        return r;
    }

    static bool[,] Draw(int v, byte[] words)
    {
        var n = v * 4 + 17;
        bool[,] dark = new bool[n, n], taken = new bool[n, n]; // [row, column]
        void Set(int x, int y, bool on) { dark[y, x] = on; taken[y, x] = true; }

        for (var i = 0; i < n; i++) { Set(6, i, i % 2 == 0); Set(i, 6, i % 2 == 0); }
        foreach (var (cx, cy) in ((int, int)[])[(3, 3), (n - 4, 3), (3, n - 4)])
            for (var dy = -4; dy <= 4; dy++)
                for (var dx = -4; dx <= 4; dx++)
                    if (cx + dx >= 0 && cx + dx < n && cy + dy >= 0 && cy + dy < n) Set(cx + dx, cy + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) is not (2 or 4));
        if (v >= 2)
        {
            int many = v / 7 + 2, step = (v * 8 + many * 3 + 5) / (many * 4 - 4) * 2;
            int[] at = [6, .. Enumerable.Range(0, many - 1).Select(i => n - 7 - i * step).Reverse()];
            for (var i = 0; i < many; i++)
                for (var j = 0; j < many; j++)
                    if (!(i == 0 && j == 0 || i == 0 && j == many - 1 || i == many - 1 && j == 0))
                        for (var dy = -2; dy <= 2; dy++) for (var dx = -2; dx <= 2; dx++) Set(at[i] + dx, at[j] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
        }
        Format(0);
        if (v >= 7)
        {
            var rest = v;
            for (var i = 0; i < 12; i++) rest = rest << 1 ^ (rest >> 11) * 0x1F25;
            var bits = v << 12 | rest;
            for (var i = 0; i < 18; i++) { var on = (bits >> i & 1) != 0; Set(n - 11 + i % 3, i / 3, on); Set(i / 3, n - 11 + i % 3, on); }
        }

        for (int right = n - 1, k = 0; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            for (var y0 = 0; y0 < n; y0++)
                for (var j = 0; j < 2; j++)
                {
                    int x = right - j, y = (right + 1 & 2) == 0 ? n - 1 - y0 : y0;
                    if (taken[y, x] || k >= words.Length * 8) continue;
                    dark[y, x] = (words[k >> 3] >> 7 - (k & 7) & 1) != 0;
                    k++;
                }
        }

        // The pattern that makes it easiest to read.
        var best = Enumerable.Range(0, 8).MinBy(m => { Mask(m); Format(m); var p = Penalty(dark, n); Mask(m); return p; });
        Mask(best);
        Format(best);
        return dark;

        void Mask(int m)
        {
            for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++)
                    if (!taken[y, x] && m switch
                    {
                        0 => (x + y) % 2 == 0, 1 => y % 2 == 0, 2 => x % 3 == 0, 3 => (x + y) % 3 == 0, 4 => (x / 3 + y / 2) % 2 == 0,
                        5 => x * y % 2 + x * y % 3 == 0, 6 => (x * y % 2 + x * y % 3) % 2 == 0, _ => ((x + y) % 2 + x * y % 3) % 2 == 0,
                    }) dark[y, x] ^= true;
        }

        void Format(int m)
        {
            var data = m; // level M is 00
            var rest = data;
            for (var i = 0; i < 10; i++) rest = rest << 1 ^ (rest >> 9) * 0x537;
            var bits = (data << 10 | rest) ^ 0x5412;
            bool B(int i) => (bits >> i & 1) != 0;
            for (var i = 0; i <= 5; i++) Set(8, i, B(i));
            Set(8, 7, B(6));
            Set(8, 8, B(7));
            Set(7, 8, B(8));
            for (var i = 9; i < 15; i++) Set(14 - i, 8, B(i));
            for (var i = 0; i < 8; i++) Set(n - 1 - i, 8, B(i));
            for (var i = 8; i < 15; i++) Set(8, n - 15 + i, B(i));
            Set(8, n - 8, true);
        }
    }

    static int Penalty(bool[,] m, int n)
    {
        var p = 0;
        foreach (var turned in (bool[])[false, true])
            for (var a = 0; a < n; a++)
            {
                bool At(int b) => b >= 0 && b < n && (turned ? m[b, a] : m[a, b]);
                for (int b = 0, run = 0; b < n; b++)
                {
                    run = b > 0 && At(b) == At(b - 1) ? run + 1 : 1;
                    if (run == 5) p += 3; else if (run > 5) p++;
                    // Looks like one of the three large corners.
                    if (b + 6 < n && At(b) && !At(b + 1) && At(b + 2) && At(b + 3) && At(b + 4) && !At(b + 5) && At(b + 6)
                        && (!At(b - 1) && !At(b - 2) && !At(b - 3) && !At(b - 4) || !At(b + 7) && !At(b + 8) && !At(b + 9) && !At(b + 10))) p += 40;
                }
            }
        var count = 0;
        for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                if (m[y, x]) count++;
                if (x > 0 && y > 0 && m[y, x] == m[y - 1, x] && m[y, x] == m[y, x - 1] && m[y, x] == m[y - 1, x - 1]) p += 3;
            }
        return p + Math.Max(0, (Math.Abs(count * 20 - n * n * 10) + n * n - 1) / (n * n) - 1) * 10;
    }
}
