using System.Globalization;
using Microsoft.Data.Sqlite;

namespace AlkingDuo.Pairing;

/// <summary>
/// Persistent device store in a SQLite file. Only token hashes are written, so the file holds no usable tokens.
/// Protecting the file with DPAPI is not needed for that reason; access is still limited by the file's NTFS permissions.
/// The schema is versioned with <c>PRAGMA user_version</c>; each migration runs in its own transaction.
/// </summary>
public sealed class SqliteDeviceStore : IDeviceStore, IDisposable
{
    private const string TimeFormat = "O";
    private readonly object _gate = new();
    private readonly SqliteConnection _connection;

    // Index i upgrades the schema from version i to version i + 1. Append only; never edit a shipped step.
    private static readonly string[] Migrations =
    [
        """
        CREATE TABLE IF NOT EXISTS devices (
            id TEXT PRIMARY KEY,
            name TEXT NOT NULL,
            paired_at TEXT NOT NULL,
            token_hash TEXT NOT NULL UNIQUE,
            revoked INTEGER NOT NULL DEFAULT 0
        );
        """,
        // v2: device tokens expire. Rows from v1 get the minimum time, so they are expired and must pair again:
        // v1 never recorded a lifetime, and granting one silently would extend credentials nobody agreed to.
        """
        ALTER TABLE devices ADD COLUMN expires_at TEXT NOT NULL DEFAULT '0001-01-01T00:00:00.0000000+00:00';
        """,
    ];

    public static int SchemaVersion => Migrations.Length;

    public SqliteDeviceStore(string connectionString)
    {
        _connection = new SqliteConnection(connectionString);
        _connection.Open();
        try
        {
            Execute("PRAGMA busy_timeout = 5000;");
            Migrate();
        }
        catch
        {
            _connection.Dispose();
            throw;
        }
    }

    private void Migrate()
    {
        int version = Convert.ToInt32(Scalar("PRAGMA user_version;"), CultureInfo.InvariantCulture);
        if (version > Migrations.Length)
            throw new InvalidOperationException(
                $"Database schema version {version} is newer than this build supports ({Migrations.Length}).");

        for (; version < Migrations.Length; version++)
        {
            using SqliteTransaction tx = _connection.BeginTransaction();
            Execute(Migrations[version], tx);
            Execute($"PRAGMA user_version = {version + 1};", tx);
            tx.Commit();
        }
    }

    public void Add(DeviceRecord device)
    {
        lock (_gate)
        {
            using SqliteCommand cmd = _connection.CreateCommand();
            cmd.CommandText = """
                INSERT INTO devices (id, name, paired_at, expires_at, token_hash, revoked)
                VALUES ($id, $name, $at, $exp, $hash, $revoked)
                """;
            cmd.Parameters.AddWithValue("$id", device.Id);
            cmd.Parameters.AddWithValue("$name", device.Name);
            cmd.Parameters.AddWithValue("$at", Format(device.PairedAt));
            cmd.Parameters.AddWithValue("$exp", Format(device.ExpiresAt));
            cmd.Parameters.AddWithValue("$hash", device.TokenHash);
            cmd.Parameters.AddWithValue("$revoked", device.Revoked ? 1 : 0);
            cmd.ExecuteNonQuery();
        }
    }

    public DeviceRecord? FindById(string id) => Query("WHERE id = $key", "$key", id).FirstOrDefault();

    public DeviceRecord? FindByTokenHash(string tokenHash) =>
        Query("WHERE token_hash = $key", "$key", tokenHash).FirstOrDefault();

    public bool MarkRevoked(string id)
    {
        lock (_gate)
        {
            using SqliteCommand cmd = _connection.CreateCommand();
            cmd.CommandText = "UPDATE devices SET revoked = 1 WHERE id = $id AND revoked = 0";
            cmd.Parameters.AddWithValue("$id", id);
            return cmd.ExecuteNonQuery() == 1;
        }
    }

    public IReadOnlyList<DeviceRecord> List() => Query("ORDER BY paired_at", null, null);

    private List<DeviceRecord> Query(string clause, string? paramName, string? paramValue)
    {
        lock (_gate)
        {
            using SqliteCommand cmd = _connection.CreateCommand();
            cmd.CommandText = "SELECT id, name, paired_at, expires_at, token_hash, revoked FROM devices " + clause;
            if (paramName is not null) cmd.Parameters.AddWithValue(paramName, paramValue!);
            var result = new List<DeviceRecord>();
            using SqliteDataReader reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                result.Add(new DeviceRecord(
                    reader.GetString(0),
                    reader.GetString(1),
                    Parse(reader.GetString(2)),
                    Parse(reader.GetString(3)),
                    reader.GetString(4),
                    reader.GetInt64(5) != 0));
            }
            return result;
        }
    }

    // Always written as UTC so string order equals time order.
    private static string Format(DateTimeOffset t) => t.ToUniversalTime().ToString(TimeFormat, CultureInfo.InvariantCulture);

    private static DateTimeOffset Parse(string s) =>
        DateTimeOffset.ParseExact(s, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal).ToUniversalTime();

    private void Execute(string sql, SqliteTransaction? tx = null)
    {
        using SqliteCommand cmd = _connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private object? Scalar(string sql)
    {
        using SqliteCommand cmd = _connection.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteScalar();
    }

    public void Dispose() => _connection.Dispose();
}
