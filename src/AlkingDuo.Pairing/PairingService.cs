using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace AlkingDuo.Pairing;

/// <summary>
/// Pairing between an iPad and the Windows Agent.
/// A 6-digit code is shown on the Windows machine. The iPad sends it once and receives a device token.
/// The code is single-use and short-lived. Failed attempts are rate-limited per client address and globally.
/// The code is kept only as an HMAC under a per-process random key; device tokens are stored only as SHA-256 hashes.
/// Paired devices are kept in an <see cref="IDeviceStore"/> (SQLite in production, in memory by default).
/// </summary>
public sealed class PairingService
{
    private const int CodeDigits = 6;
    private const int TokenBytes = 32;
    public const int MaxDeviceNameLength = 64;

    private readonly PairingOptions _options;
    private readonly TimeProvider _time;
    private readonly IDeviceStore _store;
    private readonly object _gate = new();
    private readonly byte[] _codeKey = RandomNumberGenerator.GetBytes(32);

    private byte[]? _activeCodeMac;
    private DateTimeOffset _activeCodeExpiresAt;

    private readonly Dictionary<string, Bucket> _clientBuckets = new(StringComparer.Ordinal);
    private readonly Bucket _globalBucket = new();

    public PairingService(PairingOptions? options = null, TimeProvider? time = null, IDeviceStore? store = null)
    {
        _options = options ?? new PairingOptions();
        _time = time ?? TimeProvider.System;
        _store = store ?? new InMemoryDeviceStore();
    }

    /// <summary>
    /// Creates a new pairing code. Any previously active code is invalidated. The global lockout is cleared,
    /// because the owner asking for a fresh code at the machine is the recovery path from a lockout caused by others.
    /// </summary>
    public string CreatePairingCode()
    {
        string code = RandomNumberGenerator.GetInt32(0, 1_000_000)
            .ToString($"D{CodeDigits}", CultureInfo.InvariantCulture);
        lock (_gate)
        {
            _activeCodeMac = Mac(code);
            _activeCodeExpiresAt = _time.GetUtcNow() + _options.CodeLifetime;
            _globalBucket.Reset();
        }
        return code;
    }

    /// <summary>
    /// Tries to pair a device. <paramref name="client"/> must be the remote address of the connection as seen by the
    /// socket, never a value taken from a request header or body.
    /// </summary>
    public PairingResult TryPair(IPAddress client, string code, string deviceName)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(code);
        ArgumentNullException.ThrowIfNull(deviceName);

        string? name = NormalizeDeviceName(deviceName);
        if (name is null || !IsWellFormedCode(code))
            return PairingResult.Fail(PairingFailure.InvalidRequest);

        string clientKey = ClientKey(client);
        lock (_gate)
        {
            DateTimeOffset now = _time.GetUtcNow();

            // Blocked attempts are refused before they are checked and are not counted again.
            if (IsLocked(clientKey, now) || _globalBucket.LockedUntil > now)
                return PairingResult.Fail(PairingFailure.RateLimited);

            if (_activeCodeMac is null || now >= _activeCodeExpiresAt)
                return Failure(clientKey, now, PairingFailure.ExpiredOrUsed);

            if (!CryptographicOperations.FixedTimeEquals(Mac(code), _activeCodeMac))
                return Failure(clientKey, now, PairingFailure.InvalidCode);

            string token = ToBase64Url(RandomNumberGenerator.GetBytes(TokenBytes));
            var device = new DeviceRecord(
                Guid.NewGuid().ToString("N"), name, now, now + _options.DeviceTokenLifetime, HashToken(token), false);
            try
            {
                _store.Add(device);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // The code stays valid: nothing was authorised, so the user can retry once storage works again.
                return PairingResult.Fail(PairingFailure.StoreUnavailable);
            }

            // Consumed only after the device is persisted. The lock makes check, persist and consume one step,
            // so two concurrent requests with the same code cannot both succeed.
            _activeCodeMac = null;
            _clientBuckets.Remove(clientKey);
            return PairingResult.Ok(device.Id, token);
        }
    }

    /// <summary>Returns the paired device for a token, or null if the token is unknown, expired or revoked.</summary>
    public DeviceInfo? Authenticate(string token)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 128) return null;
        DeviceRecord? device = _store.FindByTokenHash(HashToken(token));
        if (device is null || device.Revoked || _time.GetUtcNow() >= device.ExpiresAt) return null;
        return ToInfo(device);
    }

    /// <summary>Revokes a device. Its token stops working at once. Returns false if the device is unknown or already revoked.</summary>
    public bool Revoke(string deviceId) => _store.MarkRevoked(deviceId);

    public IReadOnlyList<DeviceInfo> ListDevices() => _store.List().Select(ToInfo).ToList();

    /// <summary>Number of per-client rate-limit entries held in memory (bounded by <see cref="PairingOptions.MaxTrackedClients"/>).</summary>
    internal int TrackedClientCount
    {
        get { lock (_gate) return _clientBuckets.Count; }
    }

    /// <summary>Trims the name and rejects empty, over-long or control-character names. Returns null when invalid.</summary>
    public static string? NormalizeDeviceName(string name)
    {
        string trimmed = name.Trim();
        if (trimmed.Length is 0 or > MaxDeviceNameLength) return null;
        foreach (char c in trimmed)
            if (char.IsControl(c) || char.GetUnicodeCategory(c) is UnicodeCategory.Format) return null;
        return trimmed;
    }

    /// <summary>
    /// Rate-limit key for an address. IPv4-mapped IPv6 is folded to IPv4. IPv6 is grouped by /64, because one host
    /// normally controls a whole /64 and could otherwise rotate addresses to escape the per-client limit.
    /// </summary>
    internal static string ClientKey(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (address.AddressFamily != AddressFamily.InterNetworkV6) return address.ToString();
        byte[] bytes = address.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return new IPAddress(bytes).ToString() + "/64";
    }

    private static bool IsWellFormedCode(string code) =>
        code.Length == CodeDigits && code.All(char.IsAsciiDigit);

    private static DeviceInfo ToInfo(DeviceRecord d) => new(d.Id, d.Name, d.PairedAt, d.ExpiresAt, d.Revoked);

    private PairingResult Failure(string clientKey, DateTimeOffset now, PairingFailure failure)
    {
        _globalBucket.Count(now, _options.MaxFailedAttemptsGlobal, _options);
        Bucket? bucket = GetOrAddClientBucket(clientKey, now);
        bucket?.Count(now, _options.MaxFailedAttemptsPerClient, _options);
        bool locked = (bucket is not null && bucket.LockedUntil > now) || _globalBucket.LockedUntil > now;
        return PairingResult.Fail(locked ? PairingFailure.RateLimited : failure);
    }

    // Returns null when the table is full of live entries: that client is then limited by the global bucket only.
    private Bucket? GetOrAddClientBucket(string key, DateTimeOffset now)
    {
        if (_clientBuckets.TryGetValue(key, out Bucket? bucket)) return bucket;
        if (_clientBuckets.Count >= _options.MaxTrackedClients)
        {
            foreach (var (k, b) in _clientBuckets.ToList())
                if (b.IsIdle(now, _options)) _clientBuckets.Remove(k);
            if (_clientBuckets.Count >= _options.MaxTrackedClients) return null;
        }
        bucket = new Bucket();
        _clientBuckets[key] = bucket;
        return bucket;
    }

    private bool IsLocked(string key, DateTimeOffset now) =>
        _clientBuckets.TryGetValue(key, out Bucket? bucket) && bucket.LockedUntil > now;

    private byte[] Mac(string code) => HMACSHA256.HashData(_codeKey, Encoding.UTF8.GetBytes(code));

    // Tokens carry 256 random bits, so an unsalted SHA-256 cannot be reversed by guessing and still allows lookup by hash.
    private static string HashToken(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string ToBase64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private sealed class Bucket
    {
        private int _failures;
        private DateTimeOffset _windowStart;
        public DateTimeOffset LockedUntil { get; private set; }

        public void Count(DateTimeOffset now, int maxFailures, PairingOptions options)
        {
            if (_failures == 0 || now - _windowStart > options.FailureWindow)
            {
                _failures = 0;
                _windowStart = now;
            }
            if (++_failures >= maxFailures)
            {
                LockedUntil = now + options.LockoutDuration;
                _failures = 0;
            }
        }

        public bool IsIdle(DateTimeOffset now, PairingOptions options) =>
            LockedUntil <= now && (_failures == 0 || now - _windowStart > options.FailureWindow);

        public void Reset()
        {
            _failures = 0;
            LockedUntil = default;
        }
    }
}

public sealed class PairingOptions
{
    public TimeSpan CodeLifetime { get; init; } = TimeSpan.FromMinutes(2);
    public TimeSpan DeviceTokenLifetime { get; init; } = TimeSpan.FromDays(30);
    public int MaxFailedAttemptsPerClient { get; init; } = 5;
    public int MaxFailedAttemptsGlobal { get; init; } = 20;
    public TimeSpan FailureWindow { get; init; } = TimeSpan.FromMinutes(10);
    public TimeSpan LockoutDuration { get; init; } = TimeSpan.FromMinutes(15);
    public int MaxTrackedClients { get; init; } = 1024;
}

public enum PairingFailure
{
    None,
    InvalidCode,
    ExpiredOrUsed,
    RateLimited,
    /// <summary>The code or device name is malformed. Not counted as a guess.</summary>
    InvalidRequest,
    /// <summary>The device could not be saved. The code is not consumed.</summary>
    StoreUnavailable,
}

public sealed record PairingResult(bool Success, PairingFailure Failure, string? DeviceId, string? DeviceToken)
{
    public static PairingResult Ok(string deviceId, string deviceToken) =>
        new(true, PairingFailure.None, deviceId, deviceToken);

    public static PairingResult Fail(PairingFailure failure) =>
        new(false, failure, null, null);
}

public sealed record DeviceInfo(string Id, string Name, DateTimeOffset PairedAt, DateTimeOffset ExpiresAt, bool IsRevoked);
