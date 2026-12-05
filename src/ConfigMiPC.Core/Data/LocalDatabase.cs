using System.IO;
using System.Text.Json;

using Microsoft.Data.Sqlite;
namespace ConfigMiPC.Core;

internal sealed class LocalDatabase
{
    internal static string DataFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ConfigMiPC");
    internal static LocalDatabase Default { get; } = new(Path.Combine(DataFolder, "configmipc.db"));
    private readonly string path;
    internal LocalDatabase(string path) => this.path = path;
    private SqliteConnection Open()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false, DefaultTimeout = 5 }.ToString());
        try
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "PRAGMA busy_timeout=5000; CREATE TABLE IF NOT EXISTS snapshots (name TEXT PRIMARY KEY, payload TEXT NOT NULL, changed TEXT NOT NULL); CREATE TABLE IF NOT EXISTS events (id INTEGER PRIMARY KEY, date TEXT NOT NULL, payload TEXT NOT NULL);";
            cmd.ExecuteNonQuery();
            return c;
        }
        catch { c.Dispose(); throw; }
    }
    private static string? ReadRaw(SqliteConnection c, string key)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT payload FROM snapshots WHERE name=$name";
        cmd.Parameters.AddWithValue("$name", key);
        return cmd.ExecuteScalar() as string;
    }
    internal T? Read<T>(string key, string? legacyPath = null)
    {
        using var c = Open();
        var raw = ReadRaw(c, key);
        if (raw is null && legacyPath is not null && File.Exists(legacyPath))
        {
            if (new FileInfo(legacyPath).Length > 32L * 1048576)
                throw new IOException("Registro anterior demasiado grande.");
            var old = File.ReadAllText(legacyPath);
            if (JsonSerializer.Deserialize<T>(old) is null)
                throw new IOException("Registro anterior inválido.");
            using var cmd = c.CreateCommand();
            cmd.CommandText = "INSERT OR IGNORE INTO snapshots(name,payload,changed) VALUES($name,$payload,$date)";
            cmd.Parameters.AddWithValue("$name", key);
            cmd.Parameters.AddWithValue("$payload", old);
            cmd.Parameters.AddWithValue("$date", DateTimeOffset.UtcNow.ToString("O"));
            cmd.ExecuteNonQuery();
            raw = ReadRaw(c, key);
        }
        if (raw is null || raw == "null")
            return default;
        var value = JsonSerializer.Deserialize<T>(raw);
        return value is null ? throw new IOException("Registro SQLite inválido: " + key) : value;
    }
    internal void Write<T>(string key, T value)
    {
        var raw = JsonSerializer.Serialize(value);
        if (raw.Length > 32 * 1048576)
            throw new IOException("Registro demasiado grande.");
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "INSERT INTO snapshots(name,payload,changed) VALUES($name,$payload,$date) ON CONFLICT(name) DO UPDATE SET payload=excluded.payload,changed=excluded.changed";
        cmd.Parameters.AddWithValue("$name", key);
        cmd.Parameters.AddWithValue("$payload", raw);
        cmd.Parameters.AddWithValue("$date", DateTimeOffset.UtcNow.ToString("O"));
        cmd.ExecuteNonQuery();
    }
    internal void WriteBatch(IReadOnlyDictionary<string, string> values)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();
        foreach (var pair in values)
        {
            if (pair.Value.Length > 32 * 1048576)
                throw new IOException("Registro demasiado grande.");
            using var cmd = c.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "INSERT INTO snapshots(name,payload,changed) VALUES($name,$payload,$date) ON CONFLICT(name) DO UPDATE SET payload=excluded.payload,changed=excluded.changed";
            cmd.Parameters.AddWithValue("$name", pair.Key);
            cmd.Parameters.AddWithValue("$payload", pair.Value);
            cmd.Parameters.AddWithValue("$date", DateTimeOffset.UtcNow.ToString("O"));
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }
    internal void Append<T>(DateTimeOffset date, T value)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();
        using var cmd = c.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "INSERT INTO events(date,payload) VALUES($date,$payload)";
        cmd.Parameters.AddWithValue("$date", date.UtcDateTime.ToString("O"));
        cmd.Parameters.AddWithValue("$payload", JsonSerializer.Serialize(value));
        cmd.ExecuteNonQuery();
        cmd.Parameters.Clear();
        cmd.CommandText = "DELETE FROM events WHERE id IN (SELECT id FROM events ORDER BY id DESC LIMIT -1 OFFSET 2000)";
        cmd.ExecuteNonQuery();
        tx.Commit();
    }
    internal T[] Events<T>()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT payload FROM events ORDER BY id DESC LIMIT 2000";
        using var r = cmd.ExecuteReader();
        var list = new List<T>();
        while (r.Read())
        {
            var value = JsonSerializer.Deserialize<T>(r.GetString(0));
            if (value is not null)
                list.Add(value);
        }
        return list.ToArray();
    }
}
