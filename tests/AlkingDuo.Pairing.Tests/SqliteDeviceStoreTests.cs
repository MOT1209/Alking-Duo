using System.Net;
using AlkingDuo.Pairing;
using Xunit;

namespace AlkingDuo.Pairing.Tests;

// Uses a real SQLite file, so the "restart" tests reopen the same database after the first connection is closed.
public sealed class SqliteDeviceStoreTests : IDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"alkingduo-test-{Guid.NewGuid():N}.db");

    public void Dispose()
    {
        try { File.Delete(_dbPath); } catch (IOException) { /* best effort: temp file */ }
    }

    // Pooling=False: with pooling, SQLite keeps the file open after Dispose, and the tests read the file directly.
    private SqliteDeviceStore OpenStore() => new($"Data Source={_dbPath};Pooling=False");

    [Fact]
    public void Paired_device_still_authenticates_after_restart()
    {
        string token;
        string deviceId;
        using (var store = OpenStore())
        {
            var service = new PairingService(store: store);
            PairingResult paired = service.TryPair(IPAddress.Loopback, service.CreatePairingCode(), "iPad Pro");
            token = paired.DeviceToken!;
            deviceId = paired.DeviceId!;
        }

        using var reopened = OpenStore();
        var restarted = new PairingService(store: reopened);
        DeviceInfo? device = restarted.Authenticate(token);

        Assert.NotNull(device);
        Assert.Equal(deviceId, device!.Id);
        Assert.Equal("iPad Pro", device.Name);
    }

    [Fact]
    public void Revocation_persists_across_restart()
    {
        string token;
        string deviceId;
        using (var store = OpenStore())
        {
            var service = new PairingService(store: store);
            PairingResult paired = service.TryPair(IPAddress.Loopback, service.CreatePairingCode(), "iPad");
            token = paired.DeviceToken!;
            deviceId = paired.DeviceId!;
            Assert.True(service.Revoke(deviceId));
        }

        using var reopened = OpenStore();
        var restarted = new PairingService(store: reopened);

        Assert.Null(restarted.Authenticate(token));
        Assert.True(restarted.ListDevices().Single().IsRevoked);
        Assert.False(restarted.Revoke(deviceId));
    }

    [Fact]
    public void Database_file_does_not_contain_the_plain_token()
    {
        string token;
        using (var store = OpenStore())
        {
            var service = new PairingService(store: store);
            token = service.TryPair(IPAddress.Loopback, service.CreatePairingCode(), "iPad").DeviceToken!;
        }

        byte[] raw = File.ReadAllBytes(_dbPath);
        string asText = System.Text.Encoding.Latin1.GetString(raw);

        Assert.DoesNotContain(token, asText);
    }

    private void ExecuteRaw(string sql)
    {
        using var c = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_dbPath};Pooling=False");
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private long UserVersion()
    {
        using var c = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={_dbPath};Pooling=False");
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "PRAGMA user_version;";
        return (long)cmd.ExecuteScalar()!;
    }

    [Fact]
    public void New_database_is_created_at_the_current_schema_version()
    {
        using (OpenStore()) { }
        Assert.Equal(SqliteDeviceStore.SchemaVersion, UserVersion());
    }

    [Fact]
    public void Legacy_v1_database_is_migrated_and_its_unexpiring_tokens_are_retired()
    {
        // The exact schema shipped before versioning, with user_version 0.
        ExecuteRaw("""
            CREATE TABLE devices (id TEXT PRIMARY KEY, name TEXT NOT NULL, paired_at TEXT NOT NULL,
                                  token_hash TEXT NOT NULL UNIQUE, revoked INTEGER NOT NULL DEFAULT 0);
            INSERT INTO devices VALUES ('old', 'Old iPad', '2026-01-01T00:00:00.0000000+00:00', 'ABC', 0);
            """);

        using var store = OpenStore();
        DeviceRecord old = store.FindById("old")!;

        Assert.Equal(SqliteDeviceStore.SchemaVersion, UserVersion());
        Assert.Equal("Old iPad", old.Name);
        Assert.True(old.ExpiresAt < DateTimeOffset.UtcNow);
    }

    [Fact]
    public void Database_from_a_newer_build_is_refused()
    {
        ExecuteRaw($"PRAGMA user_version = {SqliteDeviceStore.SchemaVersion + 1};");
        Assert.Throws<InvalidOperationException>(() => OpenStore());
    }

    [Fact]
    public void Times_are_stored_and_read_back_as_utc()
    {
        var local = new DateTimeOffset(2026, 6, 1, 14, 0, 0, TimeSpan.FromHours(2));
        using (var store = OpenStore())
            store.Add(new DeviceRecord("d1", "iPad", local, local.AddDays(30), "HASH", false));

        using var reopened = OpenStore();
        DeviceRecord d = reopened.FindById("d1")!;
        Assert.Equal(TimeSpan.Zero, d.PairedAt.Offset);
        Assert.Equal(local, d.PairedAt);
        Assert.Equal(local.AddDays(30), d.ExpiresAt);
    }

    [Fact]
    public void Duplicate_insert_fails_and_leaves_the_first_row_intact()
    {
        using var store = OpenStore();
        var now = DateTimeOffset.UtcNow;
        store.Add(new DeviceRecord("d1", "first", now, now.AddDays(1), "HASH", false));

        Assert.ThrowsAny<Exception>(() => store.Add(new DeviceRecord("d2", "second", now, now.AddDays(1), "HASH", false)));

        Assert.Equal("first", Assert.Single(store.List()).Name);
    }

    [Fact]
    public void Store_creates_the_table_on_first_open_and_can_be_reopened()
    {
        using (var first = OpenStore()) { Assert.Empty(first.List()); }
        using var second = OpenStore();

        Assert.Empty(second.List());
    }
}
