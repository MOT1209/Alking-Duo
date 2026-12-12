using System.Globalization;
using Microsoft.Data.Sqlite;

namespace AlkingDuo.Pairing;

/// <summary>
/// Persistent device store in a SQLite file. Only token hashes are written, so the file holds no usable tokens.
/// Protecting the file with DPAPI is not needed for that reason; access is still limited by the file's NTFS permissions.
/// </summary>
public sealed class SqliteDeviceStore : IDeviceStore, IDisposable
{
    private const string TimeFormat = "O";
    private readonly object _gate = new();
    private readonly SqliteConnection _connection;

    public SqliteDeviceStore(string connectionString)
    {
        _connection = new SqliteConnection(connectionString);
        _connection.Open();
        using SqliteCommand create = _connection.CreateCommand();
        create.CommandText = """
            CREATE TABLE IF NOT EXISTS devices (
                id TEXT PRIMARY KEY,
                name TEXT NOT NULL,
                paired_at TEXT NOT NULL,
                token_hash TEXT NOT NULL UNIQUE,
                revoked INTEGER NOT NULL DEFAULT 0
            );
            """;
        create.ExecuteNonQuery();
    }

    public void Add(DeviceRecord device)
    {
        lock (_gate)
        {
            using SqliteCommand cmd = _connection.CreateCommand();
            cmd.CommandText = "INSERT INTO devices (id, name, paired_at, token_hash, revoked) VALUES ($id, $name, $at, $hash, $revoked)";
            cmd.Parameters.AddWithValue("$id", device.Id);
            cmd.Parameters.AddWithValue("$name", device.Name);
            cmd.Parameters.AddWithValue("$at", device.PairedAt.ToString(TimeFormat, CultureInfo.InvariantCulture));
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
            cmd.CommandText = "SELECT id, name, paired_at, token_hash, revoked FROM devices " + clause;
            if (paramName is not null) cmd.Parameters.AddWithValue(paramName, paramValue!);
            var result = new List<DeviceRecord>();
            using SqliteDataReader reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                result.Add(new DeviceRecord(
                    reader.GetString(0),
                    reader.GetString(1),
                    DateTimeOffset.ParseExact(reader.GetString(2), TimeFormat, CultureInfo.InvariantCulture),
                    reader.GetString(3),
                    reader.GetInt64(4) != 0));
            }
            return result;
        }
    }

    public void Dispose() => _connection.Dispose();
}
