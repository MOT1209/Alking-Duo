using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace AlkingDuo.Pairing;

/// <summary>
/// Pairing between an iPad and the Windows Agent.
/// A 6-digit code is shown on the Windows machine. The iPad sends it once and receives a device token.
/// The code is single-use and short-lived. Failed attempts are rate-limited per client and globally.
/// Only SHA-256 hashes of codes and tokens are stored; the plain values are returned once and never kept.
/// State is in memory. Persistence (SQLite, protected with DPAPI) is not implemented yet.
/// </summary>
public sealed class PairingService
{
    private const int CodeDigits = 6;
    private const int TokenBytes = 32;
    private const string GlobalBucket = "*global*";

    private readonly PairingOptions _options;
    private readonly TimeProvider _time;
    private readonly object _gate = new();

    private byte[]? _activeCodeHash;
    private DateTimeOffset _activeCodeExpiresAt;

    private readonly Dictionary<string, Bucket> _buckets = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Device> _devicesById = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Device> _devicesByTokenHash = new(StringComparer.Ordinal);

    public PairingService(PairingOptions? options = null, TimeProvider? time = null)
    {
        _options = options ?? new PairingOptions();
        _time = time ?? TimeProvider.System;
    }

    /// <summary>Creates a new pairing code. Any previously active code is invalidated.</summary>
    public string CreatePairingCode()
    {
        string code = RandomNumberGenerator.GetInt32(0, 1_000_000)
            .ToString($"D{CodeDigits}", CultureInfo.InvariantCulture);
        lock (_gate)
        {
            _activeCodeHash = Sha256(code);
            _activeCodeExpiresAt = _time.GetUtcNow() + _options.CodeLifetime;
        }
        return code;
    }

    /// <summary>
    /// Tries to pair a device. <paramref name="clientKey"/> identifies the caller for rate limiting (for example its IP address).
    /// </summary>
    public PairingResult TryPair(string clientKey, string code, string deviceName)
    {
        ArgumentException.ThrowIfNullOrEmpty(clientKey);
        ArgumentException.ThrowIfNullOrEmpty(code);
        ArgumentException.ThrowIfNullOrEmpty(deviceName);

        lock (_gate)
        {
            DateTimeOffset now = _time.GetUtcNow();

            // Blocked attempts are refused before they are checked and are not counted again.
            if (IsLocked(clientKey, now) || IsLocked(GlobalBucket, now))
                return PairingResult.Fail(PairingFailure.RateLimited);

            if (_activeCodeHash is null || now > _activeCodeExpiresAt)
            {
                RecordFailure(clientKey, now);
                return PairingResult.Fail(IsLocked(clientKey, now) || IsLocked(GlobalBucket, now)
                    ? PairingFailure.RateLimited
                    : PairingFailure.ExpiredOrUsed);
            }

            if (!CryptographicOperations.FixedTimeEquals(Sha256(code), _activeCodeHash))
            {
                RecordFailure(clientKey, now);
                return PairingResult.Fail(IsLocked(clientKey, now) || IsLocked(GlobalBucket, now)
                    ? PairingFailure.RateLimited
                    : PairingFailure.InvalidCode);
            }

            // Success: the code is consumed and the caller's failure count is cleared.
            _activeCodeHash = null;
            _buckets.Remove(clientKey);

            string token = ToBase64Url(RandomNumberGenerator.GetBytes(TokenBytes));
            string tokenHash = Convert.ToHexString(Sha256(token));
            var device = new Device(Guid.NewGuid().ToString("N"), deviceName, now);
            _devicesById[device.Id] = device;
            _devicesByTokenHash[tokenHash] = device;
            return PairingResult.Ok(device.Id, token);
        }
    }

    /// <summary>Returns the paired device for a token, or null if the token is unknown or its device is revoked.</summary>
    public DeviceInfo? Authenticate(string token)
    {
        if (string.IsNullOrEmpty(token)) return null;
        lock (_gate)
        {
            if (!_devicesByTokenHash.TryGetValue(Convert.ToHexString(Sha256(token)), out Device? device)
                || device.Revoked)
                return null;
            return device.ToInfo();
        }
    }

    /// <summary>Revokes a device. Its token stops working at once. Returns false if the device is unknown or already revoked.</summary>
    public bool Revoke(string deviceId)
    {
        lock (_gate)
        {
            if (!_devicesById.TryGetValue(deviceId, out Device? device) || device.Revoked) return false;
            device.Revoked = true;
            return true;
        }
    }

    public IReadOnlyList<DeviceInfo> ListDevices()
    {
        lock (_gate)
        {
            return _devicesById.Values.Select(d => d.ToInfo()).OrderBy(d => d.PairedAt).ToList();
        }
    }

    // Records a failure in the caller's bucket and in the global bucket.
    private void RecordFailure(string clientKey, DateTimeOffset now)
    {
        Count(clientKey, _options.MaxFailedAttemptsPerClient, now);
        Count(GlobalBucket, _options.MaxFailedAttemptsGlobal, now);
    }

    private void Count(string key, int maxFailures, DateTimeOffset now)
    {
        if (!_buckets.TryGetValue(key, out Bucket? bucket))
        {
            bucket = new Bucket { WindowStart = now };
            _buckets[key] = bucket;
        }
        if (now - bucket.WindowStart > _options.FailureWindow)
        {
            bucket.Failures = 0;
            bucket.WindowStart = now;
        }
        bucket.Failures++;
        if (bucket.Failures >= maxFailures)
        {
            bucket.LockedUntil = now + _options.LockoutDuration;
            bucket.Failures = 0;
            bucket.WindowStart = now;
        }
    }

    private bool IsLocked(string key, DateTimeOffset now) =>
        _buckets.TryGetValue(key, out Bucket? bucket) && bucket.LockedUntil > now;

    private static byte[] Sha256(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));

    private static string ToBase64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private sealed class Bucket
    {
        public int Failures;
        public DateTimeOffset WindowStart;
        public DateTimeOffset LockedUntil;
    }

    private sealed class Device(string id, string name, DateTimeOffset pairedAt)
    {
        public string Id { get; } = id;
        public string Name { get; } = name;
        public DateTimeOffset PairedAt { get; } = pairedAt;
        public bool Revoked { get; set; }

        public DeviceInfo ToInfo() => new(Id, Name, PairedAt, Revoked);
    }
}

public sealed class PairingOptions
{
    public TimeSpan CodeLifetime { get; init; } = TimeSpan.FromMinutes(2);
    public int MaxFailedAttemptsPerClient { get; init; } = 5;
    public int MaxFailedAttemptsGlobal { get; init; } = 20;
    public TimeSpan FailureWindow { get; init; } = TimeSpan.FromMinutes(10);
    public TimeSpan LockoutDuration { get; init; } = TimeSpan.FromMinutes(15);
}

public enum PairingFailure
{
    None,
    InvalidCode,
    ExpiredOrUsed,
    RateLimited,
}

public sealed record PairingResult(bool Success, PairingFailure Failure, string? DeviceId, string? DeviceToken)
{
    public static PairingResult Ok(string deviceId, string deviceToken) =>
        new(true, PairingFailure.None, deviceId, deviceToken);

    public static PairingResult Fail(PairingFailure failure) =>
        new(false, failure, null, null);
}

public sealed record DeviceInfo(string Id, string Name, DateTimeOffset PairedAt, bool IsRevoked);
