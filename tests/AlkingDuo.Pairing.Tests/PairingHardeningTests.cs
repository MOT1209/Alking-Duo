using System.Net;
using AlkingDuo.Pairing;
using Xunit;

namespace AlkingDuo.Pairing.Tests;

// Gate C: expiry boundaries, concurrency, storage failure, bounded rate-limit state and input validation.
public class PairingHardeningTests
{
    private static readonly IPAddress Client = IPAddress.Parse("192.0.2.10");

    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FailingStore : IDeviceStore
    {
        private readonly InMemoryDeviceStore _inner = new();
        public bool Fail { get; set; } = true;
        public void Add(DeviceRecord device)
        {
            if (Fail) throw new IOException("disk full");
            _inner.Add(device);
        }
        public DeviceRecord? FindById(string id) => _inner.FindById(id);
        public DeviceRecord? FindByTokenHash(string tokenHash) => _inner.FindByTokenHash(tokenHash);
        public bool MarkRevoked(string id) => _inner.MarkRevoked(id);
        public IReadOnlyList<DeviceRecord> List() => _inner.List();
    }

    private static string Wrong(string code) => code == "999999" ? "000000" : "999999";

    [Fact]
    public void Code_is_valid_just_before_expiry_and_invalid_at_the_exact_expiry_instant()
    {
        var clock = new ManualClock();
        var options = new PairingOptions { CodeLifetime = TimeSpan.FromMinutes(2) };

        var early = new PairingService(options, clock);
        string code = early.CreatePairingCode();
        clock.Now += TimeSpan.FromMinutes(2) - TimeSpan.FromTicks(1);
        Assert.True(early.TryPair(Client, code, "iPad").Success);

        var late = new PairingService(options, clock);
        code = late.CreatePairingCode();
        clock.Now += TimeSpan.FromMinutes(2);
        Assert.Equal(PairingFailure.ExpiredOrUsed, late.TryPair(Client, code, "iPad").Failure);
    }

    [Fact]
    public void Device_token_expires_at_its_lifetime()
    {
        var clock = new ManualClock();
        var service = new PairingService(new PairingOptions { DeviceTokenLifetime = TimeSpan.FromDays(30) }, clock);
        string token = service.TryPair(Client, service.CreatePairingCode(), "iPad").DeviceToken!;

        clock.Now += TimeSpan.FromDays(30) - TimeSpan.FromTicks(1);
        Assert.NotNull(service.Authenticate(token));

        clock.Now += TimeSpan.FromTicks(1);
        Assert.Null(service.Authenticate(token));
    }

    [Fact]
    public async Task Concurrent_redemption_of_one_code_authorizes_exactly_one_device()
    {
        // Global limit raised so the 31 losers all report "used" instead of tripping the global lockout.
        var service = new PairingService(new PairingOptions { MaxFailedAttemptsGlobal = 1000 });
        string code = service.CreatePairingCode();
        using var start = new Barrier(32);

        // LongRunning gives each request its own thread, so all 32 really wait on the barrier together.
        PairingResult[] results = await Task.WhenAll(Enumerable.Range(0, 32).Select(i => Task.Factory.StartNew(() =>
        {
            start.SignalAndWait();
            return service.TryPair(IPAddress.Parse($"10.0.0.{i + 1}"), code, $"iPad {i}");
        }, TaskCreationOptions.LongRunning)));

        Assert.Equal(1, results.Count(r => r.Success));
        Assert.All(results.Where(r => !r.Success), r => Assert.Equal(PairingFailure.ExpiredOrUsed, r.Failure));
        Assert.Single(service.ListDevices());
    }

    [Fact]
    public void Storage_failure_does_not_consume_the_code_and_a_retry_succeeds()
    {
        var store = new FailingStore();
        var service = new PairingService(store: store);
        string code = service.CreatePairingCode();

        PairingResult failed = service.TryPair(Client, code, "iPad");
        Assert.False(failed.Success);
        Assert.Equal(PairingFailure.StoreUnavailable, failed.Failure);
        Assert.Null(failed.DeviceToken);
        Assert.Empty(service.ListDevices());

        store.Fail = false;
        PairingResult retried = service.TryPair(Client, code, "iPad");
        Assert.True(retried.Success);
        Assert.NotNull(service.Authenticate(retried.DeviceToken!));
    }

    [Fact]
    public void Storage_failure_is_not_counted_as_a_failed_guess()
    {
        var store = new FailingStore();
        var service = new PairingService(store: store);
        string code = service.CreatePairingCode();
        for (int i = 0; i < 10; i++)
            Assert.Equal(PairingFailure.StoreUnavailable, service.TryPair(Client, code, "iPad").Failure);

        store.Fail = false;
        Assert.True(service.TryPair(Client, code, "iPad").Success);
    }

    [Fact]
    public void Rate_limit_state_is_bounded_and_idle_entries_are_cleaned_up()
    {
        var clock = new ManualClock();
        var options = new PairingOptions
        {
            MaxTrackedClients = 8,
            MaxFailedAttemptsGlobal = 1_000_000,
            FailureWindow = TimeSpan.FromMinutes(10),
            CodeLifetime = TimeSpan.FromHours(1),
        };
        var service = new PairingService(options, clock);
        string code = service.CreatePairingCode();

        for (int i = 0; i < 100; i++)
            service.TryPair(IPAddress.Parse($"10.1.0.{i + 1}"), Wrong(code), "x");
        Assert.Equal(8, service.TrackedClientCount);

        // After the failure window the old entries are idle and make room for new clients.
        clock.Now += TimeSpan.FromMinutes(11);
        service.TryPair(IPAddress.Parse("10.2.0.1"), Wrong(code), "x");
        Assert.Equal(1, service.TrackedClientCount);
    }

    [Fact]
    public void Ipv6_clients_in_one_slash64_share_a_rate_limit_bucket()
    {
        var service = new PairingService();
        string code = service.CreatePairingCode();
        for (int i = 0; i < 5; i++)
            service.TryPair(IPAddress.Parse($"2001:db8:1:2::{i + 1:x}"), Wrong(code), "x");

        PairingResult sameNetwork = service.TryPair(IPAddress.Parse("2001:db8:1:2:ffff::1"), code, "iPad");
        Assert.Equal(PairingFailure.RateLimited, sameNetwork.Failure);

        Assert.True(service.TryPair(IPAddress.Parse("2001:db8:1:3::1"), code, "iPad").Success);
    }

    [Fact]
    public void Ipv4_mapped_ipv6_counts_as_the_same_ipv4_client()
    {
        Assert.Equal(
            PairingService.ClientKey(IPAddress.Parse("192.0.2.10")),
            PairingService.ClientKey(IPAddress.Parse("::ffff:192.0.2.10")));
    }

    [Fact]
    public void A_new_code_from_the_owner_clears_a_global_lockout()
    {
        var service = new PairingService(new PairingOptions { MaxFailedAttemptsGlobal = 3 });
        string code = service.CreatePairingCode();
        for (int i = 0; i < 3; i++)
            service.TryPair(IPAddress.Parse($"10.3.0.{i + 1}"), Wrong(code), "x");
        Assert.Equal(PairingFailure.RateLimited, service.TryPair(Client, code, "iPad").Failure);

        string fresh = service.CreatePairingCode();
        Assert.True(service.TryPair(Client, fresh, "iPad").Success);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("bad\nname")]
    [InlineData("zero​width")]
    public void Invalid_device_names_are_refused_without_counting_a_guess(string name)
    {
        var service = new PairingService(new PairingOptions { MaxFailedAttemptsPerClient = 1 });
        string code = service.CreatePairingCode();

        Assert.Equal(PairingFailure.InvalidRequest, service.TryPair(Client, code, name).Failure);
        Assert.True(service.TryPair(Client, code, "iPad").Success);
    }

    [Fact]
    public void Device_name_is_trimmed_and_limited_in_length()
    {
        var service = new PairingService();
        Assert.Equal(PairingFailure.InvalidRequest,
            service.TryPair(Client, service.CreatePairingCode(), new string('a', PairingService.MaxDeviceNameLength + 1)).Failure);

        PairingResult ok = service.TryPair(Client, service.CreatePairingCode(), "  iPad Air  ");
        Assert.Equal("iPad Air", service.Authenticate(ok.DeviceToken!)!.Name);
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12a456")]
    [InlineData("１２３４５６")] // full-width digits are not ASCII
    public void Malformed_codes_are_refused_as_invalid_requests(string code)
    {
        var service = new PairingService();
        service.CreatePairingCode();
        Assert.Equal(PairingFailure.InvalidRequest, service.TryPair(Client, code, "iPad").Failure);
    }
}
