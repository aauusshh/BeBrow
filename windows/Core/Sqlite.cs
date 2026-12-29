using System.Runtime.InteropServices;
using System.Text;

namespace Bebrow;

public sealed class SqliteException(string message, int code) : Exception(message)
{
    public int Code => code;
}

/// <summary>The few SQLite calls BeBrow needs. Windows ships SQLite as winsqlite3.dll, so nothing is added to the download.</summary>
public sealed unsafe partial class Sqlite : IDisposable
{
    const string Lib = "winsqlite3";
    [LibraryImport(Lib)] private static partial int sqlite3_open_v2(byte* file, nint* db, int flags, byte* vfs);
    [LibraryImport(Lib)] private static partial int sqlite3_close_v2(nint db);
    [LibraryImport(Lib)] private static partial int sqlite3_prepare_v2(nint db, byte* sql, int n, nint* statement, byte** tail);
    [LibraryImport(Lib)] private static partial int sqlite3_step(nint statement);
    [LibraryImport(Lib)] private static partial int sqlite3_reset(nint statement);
    [LibraryImport(Lib)] private static partial int sqlite3_finalize(nint statement);
    [LibraryImport(Lib)] private static partial int sqlite3_bind_text(nint statement, int i, byte* text, int n, nint free);
    [LibraryImport(Lib)] private static partial int sqlite3_bind_double(nint statement, int i, double value);
    [LibraryImport(Lib)] private static partial int sqlite3_bind_int64(nint statement, int i, long value);
    [LibraryImport(Lib)] private static partial byte* sqlite3_column_text(nint statement, int i);
    [LibraryImport(Lib)] private static partial int sqlite3_column_bytes(nint statement, int i);
    [LibraryImport(Lib)] private static partial double sqlite3_column_double(nint statement, int i);
    [LibraryImport(Lib)] private static partial long sqlite3_column_int64(nint statement, int i);
    [LibraryImport(Lib)] private static partial byte* sqlite3_errmsg(nint db);
    [LibraryImport(Lib)] private static partial int sqlite3_changes(nint db);
    [LibraryImport(Lib)] private static partial long sqlite3_last_insert_rowid(nint db);
    [LibraryImport(Lib)] private static partial int sqlite3_busy_timeout(nint db, int ms);

    nint _db;

    static Sqlite() => NativeLibrary.SetDllImportResolver(typeof(Sqlite).Assembly, (name, _, _) =>
        name != Lib || OperatingSystem.IsWindows() ? 0 : NativeLibrary.Load("libsqlite3.so.0")); // Linux: tests only

    public Sqlite(string path, bool readOnly = false)
    {
        nint db;
        int rc;
        fixed (byte* p = Utf8(path)) rc = sqlite3_open_v2(p, &db, readOnly ? 1 : 6, null);
        _db = db;
        if (rc != 0) throw Fail(rc, true);
        sqlite3_busy_timeout(db, 2000);
    }

    static byte[] Utf8(string s)
    {
        var b = new byte[Encoding.UTF8.GetByteCount(s) + 1];
        Encoding.UTF8.GetBytes(s, b);
        return b;
    }

    SqliteException Fail(int rc, bool close = false)
    {
        var text = _db == 0 ? "out of memory" : Marshal.PtrToStringUTF8((nint)sqlite3_errmsg(_db)) ?? "";
        if (close) Dispose();
        return new(text, rc);
    }

    nint Prepare(string sql, object[] args)
    {
        nint st;
        fixed (byte* p = Utf8(sql))
        {
            var rc = sqlite3_prepare_v2(_db, p, -1, &st, null);
            if (rc != 0) throw Fail(rc);
        }
        for (var i = 0; i < args.Length; i++)
        {
            var rc = args[i] switch
            {
                string s => BindText(st, i + 1, s),
                double d => sqlite3_bind_double(st, i + 1, d),
                int n => sqlite3_bind_int64(st, i + 1, n),
                long n => sqlite3_bind_int64(st, i + 1, n),
                _ => throw new ArgumentException("unsupported value"),
            };
            if (rc != 0) throw Fail(rc);
        }
        return st;
    }

    static int BindText(nint st, int i, string s)
    {
        fixed (byte* p = Utf8(s)) return sqlite3_bind_text(st, i, p, Encoding.UTF8.GetByteCount(s), -1); // -1: SQLite takes a copy
    }

    /// <summary>Runs one statement and returns how many rows it changed.</summary>
    public int Run(string sql, params object[] args)
    {
        var st = Prepare(sql, args);
        try
        {
            int rc;
            while ((rc = sqlite3_step(st)) == 100) { }
            if (rc != 101) throw Fail(rc);
            return sqlite3_changes(_db);
        }
        finally { sqlite3_finalize(st); }
    }

    public long LastId => sqlite3_last_insert_rowid(_db);

    public readonly struct Row
    {
        readonly nint _st;
        internal Row(nint st) => _st = st;
        public string Text(int i)
        {
            var p = sqlite3_column_text(_st, i);
            return p == null ? "" : Encoding.UTF8.GetString(p, sqlite3_column_bytes(_st, i));
        }
        public double Number(int i) => sqlite3_column_double(_st, i);
        public long Int(int i) => sqlite3_column_int64(_st, i);
    }

    public List<T> Query<T>(string sql, Func<Row, T> make, params object[] args)
    {
        var st = Prepare(sql, args);
        try
        {
            var list = new List<T>();
            int rc;
            while ((rc = sqlite3_step(st)) == 100) list.Add(make(new Row(st)));
            if (rc != 101) throw Fail(rc);
            return list;
        }
        finally { sqlite3_finalize(st); }
    }

    /// <summary>All or nothing.</summary>
    public void Together(Action work)
    {
        Run("BEGIN IMMEDIATE");
        try { work(); }
        catch { Run("ROLLBACK"); throw; }
        Run("COMMIT");
    }

    public void Dispose()
    {
        if (_db != 0) sqlite3_close_v2(_db);
        _db = 0;
    }
}
