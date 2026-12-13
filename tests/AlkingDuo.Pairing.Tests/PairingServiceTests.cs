using System.Net;
using AlkingDuo.Pairing;
using Xunit;

namespace AlkingDuo.Pairing.Tests;

public class PairingServiceTests
{
    private static readonly IPAddress Client = IPAddress.Parse("192.0.2.10");

    // Manually advanced clock so expiry and lockout can be tested without waiting.
    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
        public void Advance(TimeSpan by) => Now += by;
    }

    private static (PairingService service, ManualClock clock) Create(PairingOptions? options = null)
    {
        var clock = new ManualClock();
        return (new PairingService(options, clock), clock);
    }

    [Fact]
    public void Code_is_six_digits()
    {
        var (service, _) = Create();
        string code = service.CreatePairingCode();
        Assert.Matches("^[0-9]{6}$", code);
    }

    [Fact]
    public void Correct_code_pairs_and_returns_a_token_that_authenticates()
    {
        var (service, _) = Create();
        string code = service.CreatePairingCode();

        PairingResult result = service.TryPair(Client, code, "iPad Pro");

        Assert.True(result.Success);
        Assert.NotNull(result.DeviceToken);
        Assert.NotNull(result.DeviceId);
        DeviceInfo? device = service.Authenticate(result.DeviceToken!);
        Assert.NotNull(device);
        Assert.Equal(result.DeviceId, device!.Id);
        Assert.Equal("iPad Pro", device.Name);
        Assert.False(device.IsRevoked);
    }

    [Fact]
    public void Wrong_code_is_refused_as_invalid()
    {
        var (service, _) = Create();
        string code = service.CreatePairingCode();
        string wrong = code == "000000" ? "000001" : "000000";

        PairingResult result = service.TryPair(Client, wrong, "iPad");

        Assert.False(result.Success);
        Assert.Equal(PairingFailure.InvalidCode, result.Failure);
        Assert.Null(result.DeviceToken);
    }

    [Fact]
    public void Code_is_single_use()
    {
        var (service, _) = Create();
        string code = service.CreatePairingCode();
        Assert.True(service.TryPair(Client, code, "first").Success);

        PairingResult second = service.TryPair(Client, code, "second");

        Assert.False(second.Success);
        Assert.Equal(PairingFailure.ExpiredOrUsed, second.Failure);
    }

    [Fact]
    public void Code_expires_after_its_lifetime()
    {
        var options = new PairingOptions { CodeLifetime = TimeSpan.FromMinutes(2) };
        var (service, clock) = Create(options);
        string code = service.CreatePairingCode();

        clock.Advance(TimeSpan.FromMinutes(3));
        PairingResult result = service.TryPair(Client, code, "iPad");

        Assert.False(result.Success);
        Assert.Equal(PairingFailure.ExpiredOrUsed, result.Failure);
    }

    [Fact]
    public void Creating_a_new_code_invalidates_the_previous_one()
    {
        var (service, _) = Create();
        string first = service.CreatePairingCode();
        string second = service.CreatePairingCode();
        if (first == second) return; // same digits by chance: nothing to check

        PairingResult result = service.TryPair(Client, first, "iPad");

        Assert.False(result.Success);
    }

    [Fact]
    public void Five_failures_from_one_client_lock_that_client_even_with_the_right_code()
    {
        var (service, _) = Create();
        string code = service.CreatePairingCode();
        for (int i = 0; i < 5; i++)
            service.TryPair(Client, "999999" == code ? "000000" : "999999", "attacker");

        PairingResult result = service.TryPair(Client, code, "legitimate");

        Assert.False(result.Success);
        Assert.Equal(PairingFailure.RateLimited, result.Failure);
    }

    [Fact]
    public void Lockout_ends_after_its_duration()
    {
        var options = new PairingOptions { LockoutDuration = TimeSpan.FromMinutes(15), CodeLifetime = TimeSpan.FromMinutes(30) };
        var (service, clock) = Create(options);
        string code = service.CreatePairingCode();
        for (int i = 0; i < 5; i++)
            service.TryPair(Client, "999999" == code ? "000000" : "999999", "attacker");

        clock.Advance(TimeSpan.FromMinutes(16));
        PairingResult result = service.TryPair(Client, code, "iPad");

        Assert.True(result.Success);
    }

    [Fact]
    public void A_lockout_of_one_client_does_not_block_another_client()
    {
        var (service, _) = Create();
        string code = service.CreatePairingCode();
        for (int i = 0; i < 5; i++)
            service.TryPair(Client, "999999" == code ? "000000" : "999999", "attacker");

        PairingResult other = service.TryPair(IPAddress.Parse("192.0.2.99"), code, "iPad");

        Assert.True(other.Success);
    }

    [Fact]
    public void Twenty_failures_across_clients_lock_everyone()
    {
        var (service, _) = Create();
        string code = service.CreatePairingCode();
        // Four clients, four failures each: no single client reaches 5, but the global limit of 20 is hit.
        for (int c = 0; c < 5; c++)
            for (int i = 0; i < 4; i++)
                service.TryPair(IPAddress.Parse($"198.51.100.{c}"), "999999" == code ? "000000" : "999999", "attacker");

        PairingResult result = service.TryPair(IPAddress.Parse("203.0.113.7"), code, "iPad");

        Assert.False(result.Success);
        Assert.Equal(PairingFailure.RateLimited, result.Failure);
    }

    [Fact]
    public void Successful_pairing_clears_that_clients_failure_count()
    {
        var (service, _) = Create();
        string code = service.CreatePairingCode();
        for (int i = 0; i < 4; i++)
            service.TryPair(Client, "999999" == code ? "000000" : "999999", "attacker");
        Assert.True(service.TryPair(Client, code, "iPad").Success);

        string next = service.CreatePairingCode();
        for (int i = 0; i < 4; i++)
            service.TryPair(Client, "999999" == next ? "000000" : "999999", "attacker");

        PairingResult result = service.TryPair(Client, next, "iPad 2");

        Assert.True(result.Success);
    }

    [Fact]
    public void Unknown_token_does_not_authenticate()
    {
        var (service, _) = Create();
        Assert.Null(service.Authenticate("not-a-real-token"));
        Assert.Null(service.Authenticate(""));
    }

    [Fact]
    public void Revoked_device_loses_access_immediately()
    {
        var (service, _) = Create();
        PairingResult paired = service.TryPair(Client, service.CreatePairingCode(), "iPad");
        Assert.NotNull(service.Authenticate(paired.DeviceToken!));

        bool revoked = service.Revoke(paired.DeviceId!);

        Assert.True(revoked);
        Assert.Null(service.Authenticate(paired.DeviceToken!));
        Assert.True(service.ListDevices().Single().IsRevoked);
    }

    [Fact]
    public void Revoke_returns_false_for_unknown_or_already_revoked_devices()
    {
        var (service, _) = Create();
        PairingResult paired = service.TryPair(Client, service.CreatePairingCode(), "iPad");

        Assert.False(service.Revoke("does-not-exist"));
        Assert.True(service.Revoke(paired.DeviceId!));
        Assert.False(service.Revoke(paired.DeviceId!));
    }

    [Fact]
    public void Each_pairing_gets_a_different_token()
    {
        var (service, _) = Create();
        PairingResult a = service.TryPair(Client, service.CreatePairingCode(), "iPad A");
        PairingResult b = service.TryPair(IPAddress.Parse("192.0.2.11"), service.CreatePairingCode(), "iPad B");

        Assert.NotEqual(a.DeviceToken, b.DeviceToken);
        Assert.NotEqual(a.DeviceId, b.DeviceId);
        Assert.Equal(2, service.ListDevices().Count);
    }
}
