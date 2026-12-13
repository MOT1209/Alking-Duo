namespace AlkingDuo.Pairing;

/// <summary>
/// A paired device. Only the SHA-256 hash of its token is stored, never the token itself. Times are UTC.
/// </summary>
public sealed record DeviceRecord(
    string Id, string Name, DateTimeOffset PairedAt, DateTimeOffset ExpiresAt, string TokenHash, bool Revoked);

/// <summary>Storage for paired devices. Implementations must be safe to call from multiple threads.</summary>
public interface IDeviceStore
{
    /// <summary>Persists a device. Throws if it could not be saved; nothing is saved in that case.</summary>
    void Add(DeviceRecord device);
    DeviceRecord? FindById(string id);
    DeviceRecord? FindByTokenHash(string tokenHash);

    /// <summary>Marks a device revoked. Returns false if the device is unknown or already revoked.</summary>
    bool MarkRevoked(string id);

    IReadOnlyList<DeviceRecord> List();
}

/// <summary>Non-persistent store, used by tests and when no database path is given.</summary>
public sealed class InMemoryDeviceStore : IDeviceStore
{
    private readonly object _gate = new();
    private readonly Dictionary<string, DeviceRecord> _byId = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _idByTokenHash = new(StringComparer.Ordinal);

    public void Add(DeviceRecord device)
    {
        lock (_gate)
        {
            // Same uniqueness rules as the SQLite schema (primary key on id, unique token hash).
            if (_byId.ContainsKey(device.Id) || _idByTokenHash.ContainsKey(device.TokenHash))
                throw new InvalidOperationException("Duplicate device id or token hash.");
            _byId[device.Id] = device;
            _idByTokenHash[device.TokenHash] = device.Id;
        }
    }

    public DeviceRecord? FindById(string id)
    {
        lock (_gate) return _byId.GetValueOrDefault(id);
    }

    public DeviceRecord? FindByTokenHash(string tokenHash)
    {
        lock (_gate)
        {
            return _idByTokenHash.TryGetValue(tokenHash, out string? id) ? _byId[id] : null;
        }
    }

    public bool MarkRevoked(string id)
    {
        lock (_gate)
        {
            if (!_byId.TryGetValue(id, out DeviceRecord? device) || device.Revoked) return false;
            _byId[id] = device with { Revoked = true };
            return true;
        }
    }

    public IReadOnlyList<DeviceRecord> List()
    {
        lock (_gate) return _byId.Values.OrderBy(d => d.PairedAt).ToList();
    }
}
