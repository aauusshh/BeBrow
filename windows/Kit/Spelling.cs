using System.Runtime.InteropServices;

namespace Bebrow.Kit;

/// <summary>Windows' own spelling checker: suggestions for a word, and the person's own dictionary. The words stay on this computer.</summary>
public static unsafe partial class Spelling
{
    [LibraryImport("kernel32")] private static partial int GetUserPreferredUILanguages(uint flags, uint* n, char* names, uint* size);

    static void** Table(void* o) => *(void***)o;

    static IEnumerable<string> Languages()
    {
        uint n, size = 0;
        GetUserPreferredUILanguages(8, &n, null, &size);
        var all = new List<string>();
        if (size > 0)
        {
            var text = new char[size];
            fixed (char* p = text) GetUserPreferredUILanguages(8, &n, p, &size);
            all.AddRange(new string(text).Split('\0', StringSplitOptions.RemoveEmptyEntries));
        }
        all.Add("en-US");
        return all.Distinct(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Runs something with the checker of each of the person's languages until it answers true.</summary>
    static void Each(Func<nint, bool> f)
    {
        var cls = new Guid("7ab36653-1796-484b-bdfa-e74f1db7c1dc");
        var iid = new Guid("8e018a9d-2415-4677-bf08-794ea61f94bb");
        void* factory;
        if (Win.CoCreateInstance(&cls, null, 1, &iid, &factory) < 0) return;
        try
        {
            foreach (var l in Languages())
            {
                void* c = null;
                int has = 0;
                fixed (char* p = l)
                {
                    if (((delegate* unmanaged[Stdcall]<void*, char*, int*, int>)Table(factory)[4])(factory, p, &has) < 0 || has == 0) continue;
                    if (((delegate* unmanaged[Stdcall]<void*, char*, void**, int>)Table(factory)[5])(factory, p, &c) < 0 || c is null) continue;
                }
                var done = f((nint)c);
                Marshal.Release((nint)c);
                if (done) return;
            }
        }
        finally { Marshal.Release((nint)factory); }
    }

    /// <summary>Better words for a misspelled one, best first. Empty when the word is right or nothing is known.</summary>
    public static List<string> For(string word, int most = 5)
    {
        var got = new List<string>();
        if (word.Length is 0 or > 60 || word.Any(char.IsWhiteSpace)) return got;
        Each(o =>
        {
            var c = (void*)o;
            void* errors = null, words = null;
            fixed (char* p = word)
            {
                if (((delegate* unmanaged[Stdcall]<void*, char*, void**, int>)Table(c)[4])(c, p, &errors) < 0 || errors is null) return false;
                void* error = null;
                var wrong = ((delegate* unmanaged[Stdcall]<void*, void**, int>)Table(errors)[3])(errors, &error) == 0 && error is not null;
                if (error is not null) Marshal.Release((nint)error);
                Marshal.Release((nint)errors);
                if (!wrong) return false;
                if (((delegate* unmanaged[Stdcall]<void*, char*, void**, int>)Table(c)[5])(c, p, &words) < 0 || words is null) return false;
            }
            while (got.Count < most)
            {
                char* s = null;
                uint n = 0;
                if (((delegate* unmanaged[Stdcall]<void*, uint, char**, uint*, int>)Table(words)[3])(words, 1, &s, &n) != 0 || s is null) break;
                got.Add(new(s));
                Win.CoTaskMemFree(s);
            }
            Marshal.Release((nint)words);
            return got.Count > 0;
        });
        return got;
    }

    /// <summary>Puts a word into the person's own dictionary, which other programs use too.</summary>
    public static void Learn(string word) => Each(o =>
    {
        fixed (char* p = word) return ((delegate* unmanaged[Stdcall]<void*, char*, int>)Table((void*)o)[6])((void*)o, p) >= 0;
    });
}
