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
            PairingResult paired = service.TryPair("192.0.2.10", service.CreatePairingCode(), "iPad Pro");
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
            PairingResult paired = service.TryPair("192.0.2.10", service.CreatePairingCode(), "iPad");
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
            token = service.TryPair("192.0.2.10", service.CreatePairingCode(), "iPad").DeviceToken!;
        }

        byte[] raw = File.ReadAllBytes(_dbPath);
        string asText = System.Text.Encoding.Latin1.GetString(raw);

        Assert.DoesNotContain(token, asText);
    }

    [Fact]
    public void Store_creates_the_table_on_first_open_and_can_be_reopened()
    {
        using (var first = OpenStore()) { Assert.Empty(first.List()); }
        using var second = OpenStore();

        Assert.Empty(second.List());
    }
}
