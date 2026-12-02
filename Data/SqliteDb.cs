using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace HospitalManagementSystem.Data;

/// <summary>
/// Lightweight, cross-platform parameterized SQLite wrapper over native libsqlite3.
/// Supports Linux (libsqlite3.so.0), macOS (libsqlite3.dylib), and Windows (sqlite3.dll).
/// </summary>
public sealed class SqliteDb
{
    public string DatabasePath { get; }

    static SqliteDb()
    {
        NativeLibrary.SetDllImportResolver(typeof(SqliteDb).Assembly, ResolveSqliteLibrary);
    }

    public SqliteDb(string databasePath)
    {
        DatabasePath = Path.GetFullPath(databasePath);
        string? dir = Path.GetDirectoryName(DatabasePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }
    }

    public void ExecuteScript(string sql)
    {
        using var conn = OpenConnection();
        conn.ExecuteScript(sql);
    }

    public int ExecuteNonQuery(string sql, params object?[] parameters)
    {
        using var conn = OpenConnection();
        return conn.ExecuteNonQuery(sql, parameters);
    }

    public long ExecuteInsert(string sql, params object?[] parameters)
    {
        using var conn = OpenConnection();
        conn.ExecuteNonQuery(sql, parameters);
        return conn.LastInsertRowId();
    }

    public T? ExecuteScalar<T>(string sql, params object?[] parameters)
    {
        using var conn = OpenConnection();
        return conn.ExecuteScalar<T>(sql, parameters);
    }

    public List<T> Query<T>(string sql, Func<SqliteRow, T> map, params object?[] parameters)
    {
        using var conn = OpenConnection();
        return conn.Query(sql, map, parameters);
    }

    public T? QuerySingle<T>(string sql, Func<SqliteRow, T> map, params object?[] parameters)
    {
        using var conn = OpenConnection();
        return conn.QuerySingle(sql, map, parameters);
    }

    public T RunInTransaction<T>(Func<SqliteConnection, T> action)
    {
        using var conn = OpenConnection();
        conn.ExecuteNonQuery("BEGIN IMMEDIATE;");
        try
        {
            T result = action(conn);
            conn.ExecuteNonQuery("COMMIT;");
            return result;
        }
        catch
        {
            try
            {
                conn.ExecuteNonQuery("ROLLBACK;");
            }
            catch
            {
                // Ignore rollback failure on aborted connection.
            }
            throw;
        }
    }

    public void RunInTransaction(Action<SqliteConnection> action)
    {
        RunInTransaction(conn =>
        {
            action(conn);
            return 0;
        });
    }

    public SqliteConnection OpenConnection() => new(DatabasePath);

    private static IntPtr ResolveSqliteLibrary(string libraryName, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (libraryName != "sqlite3")
        {
            return IntPtr.Zero;
        }

        string[] candidates = OperatingSystem.IsLinux()
            ? ["libsqlite3.so.0", "libsqlite3.so", "sqlite3"]
            : OperatingSystem.IsMacOS()
                ? ["libsqlite3.dylib", "sqlite3"]
                : ["sqlite3.dll", "sqlite3"];

        foreach (string candidate in candidates)
        {
            if (NativeLibrary.TryLoad(candidate, assembly, searchPath, out IntPtr handle))
            {
                return handle;
            }
        }

        return IntPtr.Zero;
    }
}

public sealed class SqliteConnection : IDisposable
{
    private IntPtr _db;

    internal SqliteConnection(string databasePath)
    {
        byte[] pathBytes = SqliteNative.ToNullTerminatedUtf8(databasePath);
        int rc = SqliteNative.sqlite3_open(pathBytes, out _db);
        if (rc != SqliteNative.SQLITE_OK)
        {
            string msg = _db != IntPtr.Zero ? SqliteNative.GetLastError(_db) : $"SQLite error code {rc}";
            if (_db != IntPtr.Zero)
            {
                SqliteNative.sqlite3_close_v2(_db);
                _db = IntPtr.Zero;
            }
            throw new InvalidOperationException($"Unable to open database '{databasePath}': {msg}");
        }

        ExecuteScript("PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 5000;");
    }

    public void ExecuteScript(string sql)
    {
        byte[] sqlBytes = SqliteNative.ToNullTerminatedUtf8(sql);
        int rc = SqliteNative.sqlite3_exec(_db, sqlBytes, IntPtr.Zero, IntPtr.Zero, out IntPtr errPtr);
        if (rc != SqliteNative.SQLITE_OK)
        {
            string msg = errPtr != IntPtr.Zero
                ? Marshal.PtrToStringUTF8(errPtr) ?? "Unknown SQLite error"
                : SqliteNative.GetLastError(_db);
            if (errPtr != IntPtr.Zero)
            {
                SqliteNative.sqlite3_free(errPtr);
            }
            throw new InvalidOperationException($"SQLite script execution failed: {msg}");
        }
    }

    public int ExecuteNonQuery(string sql, params object?[] parameters)
    {
        IntPtr stmt = PrepareAndBind(sql, parameters);
        try
        {
            int rc = SqliteNative.sqlite3_step(stmt);
            if (rc != SqliteNative.SQLITE_DONE && rc != SqliteNative.SQLITE_ROW)
            {
                throw new InvalidOperationException($"SQLite execution failed: {SqliteNative.GetLastError(_db)}");
            }
            return SqliteNative.sqlite3_changes(_db);
        }
        finally
        {
            SqliteNative.sqlite3_finalize(stmt);
        }
    }

    public long LastInsertRowId() => SqliteNative.sqlite3_last_insert_rowid(_db);

    public T? ExecuteScalar<T>(string sql, params object?[] parameters)
    {
        IntPtr stmt = PrepareAndBind(sql, parameters);
        try
        {
            int rc = SqliteNative.sqlite3_step(stmt);
            if (rc == SqliteNative.SQLITE_DONE)
            {
                return default;
            }

            if (rc != SqliteNative.SQLITE_ROW)
            {
                throw new InvalidOperationException($"SQLite query failed: {SqliteNative.GetLastError(_db)}");
            }

            var row = new SqliteRow(stmt);
            object? val = ConvertScalar(row, 0, typeof(T));
            return val is null ? default : (T)val;
        }
        finally
        {
            SqliteNative.sqlite3_finalize(stmt);
        }
    }

    public List<T> Query<T>(string sql, Func<SqliteRow, T> map, params object?[] parameters)
    {
        var results = new List<T>();
        IntPtr stmt = PrepareAndBind(sql, parameters);
        try
        {
            var row = new SqliteRow(stmt);
            while (true)
            {
                int rc = SqliteNative.sqlite3_step(stmt);
                if (rc == SqliteNative.SQLITE_ROW)
                {
                    results.Add(map(row));
                }
                else if (rc == SqliteNative.SQLITE_DONE)
                {
                    break;
                }
                else
                {
                    throw new InvalidOperationException($"SQLite query failed: {SqliteNative.GetLastError(_db)}");
                }
            }
            return results;
        }
        finally
        {
            SqliteNative.sqlite3_finalize(stmt);
        }
    }

    public T? QuerySingle<T>(string sql, Func<SqliteRow, T> map, params object?[] parameters)
    {
        IntPtr stmt = PrepareAndBind(sql, parameters);
        try
        {
            int rc = SqliteNative.sqlite3_step(stmt);
            if (rc == SqliteNative.SQLITE_ROW)
            {
                return map(new SqliteRow(stmt));
            }
            if (rc == SqliteNative.SQLITE_DONE)
            {
                return default;
            }
            throw new InvalidOperationException($"SQLite query failed: {SqliteNative.GetLastError(_db)}");
        }
        finally
        {
            SqliteNative.sqlite3_finalize(stmt);
        }
    }

    private IntPtr PrepareAndBind(string sql, object?[] parameters)
    {
        byte[] sqlBytes = Encoding.UTF8.GetBytes(sql);
        int rc = SqliteNative.sqlite3_prepare_v2(_db, sqlBytes, sqlBytes.Length, out IntPtr stmt, out _);
        if (rc != SqliteNative.SQLITE_OK)
        {
            throw new InvalidOperationException($"Failed to prepare SQL statement: {SqliteNative.GetLastError(_db)}");
        }

        try
        {
            for (int i = 0; i < parameters.Length; i++)
            {
                BindParameter(_db, stmt, i + 1, parameters[i]);
            }
            return stmt;
        }
        catch
        {
            SqliteNative.sqlite3_finalize(stmt);
            throw;
        }
    }

    private static void BindParameter(IntPtr db, IntPtr stmt, int index, object? value)
    {
        int rc = value switch
        {
            null or DBNull => SqliteNative.sqlite3_bind_null(stmt, index),
            int i => SqliteNative.sqlite3_bind_int(stmt, index, i),
            long l => SqliteNative.sqlite3_bind_int64(stmt, index, l),
            bool b => SqliteNative.sqlite3_bind_int(stmt, index, b ? 1 : 0),
            double d => SqliteNative.sqlite3_bind_double(stmt, index, d),
            float f => SqliteNative.sqlite3_bind_double(stmt, index, f),
            decimal dec => SqliteNative.sqlite3_bind_double(stmt, index, (double)dec),
            string s => BindText(stmt, index, s),
            _ => BindText(stmt, index, Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty)
        };

        if (rc != SqliteNative.SQLITE_OK)
        {
            throw new InvalidOperationException($"Failed to bind SQL parameter {index}: {SqliteNative.GetLastError(db)}");
        }
    }

    private static int BindText(IntPtr stmt, int index, string value)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(value);
        byte[] safeBuffer = utf8.Length == 0 ? [0] : utf8;
        return SqliteNative.sqlite3_bind_text(stmt, index, safeBuffer, utf8.Length, SqliteNative.SQLITE_TRANSIENT);
    }

    private static object? ConvertScalar(SqliteRow row, int col, Type targetType)
    {
        if (row.IsNull(col))
        {
            return null;
        }

        Type underlying = Nullable.GetUnderlyingType(targetType) ?? targetType;
        if (underlying == typeof(int)) return row.GetInt32(col);
        if (underlying == typeof(long)) return row.GetInt64(col);
        if (underlying == typeof(double)) return row.GetDouble(col);
        if (underlying == typeof(decimal)) return row.GetDecimal(col);
        if (underlying == typeof(bool)) return row.GetInt32(col) != 0;
        if (underlying == typeof(string)) return row.GetString(col);
        return row.GetString(col);
    }

    public void Dispose()
    {
        if (_db != IntPtr.Zero)
        {
            SqliteNative.sqlite3_close_v2(_db);
            _db = IntPtr.Zero;
        }
    }
}

public readonly struct SqliteRow
{
    private readonly IntPtr _stmt;

    internal SqliteRow(IntPtr stmt)
    {
        _stmt = stmt;
    }

    public bool IsNull(int col) => SqliteNative.sqlite3_column_type(_stmt, col) == SqliteNative.SQLITE_NULL;

    public int GetInt32(int col) => SqliteNative.sqlite3_column_int(_stmt, col);

    public long GetInt64(int col) => SqliteNative.sqlite3_column_int64(_stmt, col);

    public double GetDouble(int col) => SqliteNative.sqlite3_column_double(_stmt, col);

    public decimal GetDecimal(int col) => Math.Round((decimal)SqliteNative.sqlite3_column_double(_stmt, col), 2, MidpointRounding.AwayFromZero);

    public int? GetNullableInt32(int col) => IsNull(col) ? null : GetInt32(col);

    public string GetString(int col)
    {
        if (IsNull(col)) return string.Empty;
        IntPtr ptr = SqliteNative.sqlite3_column_text(_stmt, col);
        return ptr == IntPtr.Zero ? string.Empty : Marshal.PtrToStringUTF8(ptr) ?? string.Empty;
    }

    public string? GetNullableString(int col)
    {
        if (IsNull(col)) return null;
        IntPtr ptr = SqliteNative.sqlite3_column_text(_stmt, col);
        return ptr == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(ptr);
    }
}

internal static class SqliteNative
{
    public const int SQLITE_OK = 0;
    public const int SQLITE_ROW = 100;
    public const int SQLITE_DONE = 101;
    public const int SQLITE_NULL = 5;
    public static readonly IntPtr SQLITE_TRANSIENT = new(-1);

    public static byte[] ToNullTerminatedUtf8(string text)
    {
        int byteCount = Encoding.UTF8.GetByteCount(text);
        byte[] buffer = new byte[byteCount + 1];
        Encoding.UTF8.GetBytes(text, buffer);
        buffer[byteCount] = 0;
        return buffer;
    }

    public static string GetLastError(IntPtr db)
    {
        IntPtr ptr = sqlite3_errmsg(db);
        return ptr == IntPtr.Zero ? "Unknown SQLite error" : Marshal.PtrToStringUTF8(ptr) ?? "Unknown SQLite error";
    }

    [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_open(byte[] filename, out IntPtr ppDb);

    [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_close_v2(IntPtr db);

    [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_exec(IntPtr db, byte[] sql, IntPtr callback, IntPtr arg, out IntPtr errmsg);

    [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
    public static extern void sqlite3_free(IntPtr ptr);

    [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_prepare_v2(IntPtr db, byte[] zSql, int nByte, out IntPtr ppStmt, out IntPtr pzTail);

    [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_null(IntPtr stmt, int index);

    [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_int(IntPtr stmt, int index, int value);

    [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_int64(IntPtr stmt, int index, long value);

    [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_double(IntPtr stmt, int index, double value);

    [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_bind_text(IntPtr stmt, int index, byte[] value, int nBytes, IntPtr destructor);

    [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_step(IntPtr stmt);

    [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_changes(IntPtr db);

    [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
    public static extern long sqlite3_last_insert_rowid(IntPtr db);

    [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_column_type(IntPtr stmt, int iCol);

    [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_column_int(IntPtr stmt, int iCol);

    [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
    public static extern long sqlite3_column_int64(IntPtr stmt, int iCol);

    [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
    public static extern double sqlite3_column_double(IntPtr stmt, int iCol);

    [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_column_text(IntPtr stmt, int iCol);

    [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
    public static extern int sqlite3_finalize(IntPtr stmt);

    [DllImport("sqlite3", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr sqlite3_errmsg(IntPtr db);
}
