using System.Runtime.InteropServices;
using System.Text;

namespace Jarvis.Core;

/// <summary>Thin wrapper over the SQLite library that ships inside Windows 10/11 (winsqlite3.dll).</summary>
public sealed unsafe class Sqlite : IDisposable
{
    const string Lib = "jarvis-sqlite";
    static Sqlite()
    {
        NativeLibrary.SetDllImportResolver(typeof(Sqlite).Assembly, (name, asm, path) =>
        {
            if (name != Lib) return 0;
            foreach (var candidate in new[] { "winsqlite3.dll", "sqlite3.dll", "libsqlite3.so.0", "libsqlite3.dylib" })
                if (NativeLibrary.TryLoad(candidate, asm, null, out var h)) return h;
            return 0;
        });
    }

    [DllImport(Lib)] static extern int sqlite3_open_v2(byte[] file, out nint db, int flags, nint vfs);
    [DllImport(Lib)] static extern int sqlite3_close_v2(nint db);
    [DllImport(Lib)] static extern int sqlite3_busy_timeout(nint db, int ms);
    [DllImport(Lib)] static extern int sqlite3_prepare_v2(nint db, byte[] sql, int n, out nint stmt, nint tail);
    [DllImport(Lib)] static extern int sqlite3_step(nint stmt);
    [DllImport(Lib)] static extern int sqlite3_finalize(nint stmt);
    [DllImport(Lib)] static extern int sqlite3_bind_text(nint stmt, int i, byte[] v, int n, nint free);
    [DllImport(Lib)] static extern int sqlite3_bind_int64(nint stmt, int i, long v);
    [DllImport(Lib)] static extern int sqlite3_bind_null(nint stmt, int i);
    [DllImport(Lib)] static extern int sqlite3_column_count(nint stmt);
    [DllImport(Lib)] static extern int sqlite3_column_type(nint stmt, int i);
    [DllImport(Lib)] static extern long sqlite3_column_int64(nint stmt, int i);
    [DllImport(Lib)] static extern byte* sqlite3_column_text(nint stmt, int i);
    [DllImport(Lib)] static extern int sqlite3_column_bytes(nint stmt, int i);
    [DllImport(Lib)] static extern byte* sqlite3_errmsg(nint db);
    [DllImport(Lib)] static extern long sqlite3_last_insert_rowid(nint db);

    readonly object _gate = new();
    nint _db;

    public Sqlite(string path)
    {
        if (sqlite3_open_v2(Z(path), out _db, 0x2 | 0x4 | 0x10000, 0) != 0) throw new IOException("Could not open the database: " + Error());
        sqlite3_busy_timeout(_db, 3000);
        Query("PRAGMA journal_mode=WAL");
        Query("PRAGMA secure_delete=ON");
    }

    static byte[] Z(string s) => Encoding.UTF8.GetBytes(s + "\0");
    string Error() => _db == 0 ? "no handle" : Marshal.PtrToStringUTF8((nint)sqlite3_errmsg(_db)) ?? "unknown";

    public long Exec(string sql, params object?[] args) { lock (_gate) { Query(sql, args); return sqlite3_last_insert_rowid(_db); } }

    public List<object?[]> Query(string sql, params object?[] args)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_db == 0, this);
            if (sqlite3_prepare_v2(_db, Z(sql), -1, out var st, 0) != 0) throw new IOException("Database: " + Error());
            try
            {
                for (int i = 0; i < args.Length; i++)
                    switch (args[i])
                    {
                        case null: sqlite3_bind_null(st, i + 1); break;
                        case string s: { var b = Encoding.UTF8.GetBytes(s); sqlite3_bind_text(st, i + 1, b.Length == 0 ? new byte[1] : b, b.Length, -1); break; }
                        case var v: sqlite3_bind_int64(st, i + 1, Convert.ToInt64(v)); break;
                    }
                var rows = new List<object?[]>();
                int rc;
                while ((rc = sqlite3_step(st)) == 100)
                {
                    var row = new object?[sqlite3_column_count(st)];
                    for (int c = 0; c < row.Length; c++)
                        row[c] = sqlite3_column_type(st, c) switch
                        {
                            1 => sqlite3_column_int64(st, c),
                            5 => null,
                            _ => Encoding.UTF8.GetString(new ReadOnlySpan<byte>(sqlite3_column_text(st, c), sqlite3_column_bytes(st, c)))
                        };
                    rows.Add(row);
                }
                if (rc != 101) throw new IOException("Database: " + Error());
                return rows;
            }
            finally { sqlite3_finalize(st); }
        }
    }

    public void Dispose() { lock (_gate) { if (_db != 0) { sqlite3_close_v2(_db); _db = 0; } } }
}
