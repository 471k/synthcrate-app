using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using FluentAssertions;
using StackExchange.Redis;
using SynthCrate.Application.AiDetection;
using SynthCrate.Infrastructure.Services.AiDetection;

namespace SynthCrate.IntegrationTests.Infrastructure;

/// <summary>
/// A throwaway Redis for the quota tests (small-fixes SF2): <c>redis:7-alpine</c>, the image docker-compose uses,
/// started with Testcontainers' generic builder. The core <c>Testcontainers</c> package comes transitively through
/// <c>Testcontainers.MySql</c>; no package was added for it.
/// </summary>
public sealed class RedisContainerFixture : IAsyncLifetime
{
    private const int RedisPort = 6379;

    private readonly IContainer _container = new ContainerBuilder("redis:7-alpine")
        .WithPortBinding(RedisPort, true)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(RedisPort))
        .Build();

    public ConnectionMultiplexer Redis { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        string endpoint = $"{_container.Hostname}:{_container.GetMappedPublicPort(RedisPort)}";
        // allowAdmin lets each test flush the database, so every test starts from an empty store.
        Redis = await ConnectionMultiplexer.ConnectAsync($"{endpoint},allowAdmin=true");
    }

    public async Task DisposeAsync()
    {
        await Redis.DisposeAsync();
        await _container.DisposeAsync();
    }
}

/// <summary>
/// <see cref="RedisAiDetectionQuota"/> against a real Redis. The unit tests use a dictionary-backed fake
/// <see cref="IDatabase"/>; these prove the INCR/EXPIRE/rollback behaviour and the TTLs on the real server
/// (run-report-ai-detection-2026-11-28 known gap). Time is passed in as <c>now</c>; nothing sleeps.
/// </summary>
public sealed class RedisAiDetectionQuotaIntegrationTests(RedisContainerFixture fixture)
    : IClassFixture<RedisContainerFixture>, IAsyncLifetime
{
    private static readonly DateTime Now = new(2026, 11, 29, 12, 30, 15, DateTimeKind.Utc);

    private readonly IAiDetectionQuota _quota = new RedisAiDetectionQuota(fixture.Redis);

    public async Task InitializeAsync() => await Server().FlushDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task TryReserveAsync_PerMinuteLimitReached_RefusesUntilTheNextMinute()
    {
        // Arrange
        AiDetectionLimits limits = new() { PerMinute = 3, PerDay = 100, PerMonth = 1000 };

        // Act
        bool[] sameMinute = new bool[4];
        for (int i = 0; i < sameMinute.Length; i++)
            sameMinute[i] = await _quota.TryReserveAsync(limits, Now.AddSeconds(i), CancellationToken.None);
        bool nextMinute = await _quota.TryReserveAsync(limits, Now.AddMinutes(1), CancellationToken.None);

        // Assert
        sameMinute.Should().Equal(true, true, true, false);
        nextMinute.Should().BeTrue();
    }

    [Fact]
    public async Task TryReserveAsync_PerDayLimitReached_RefusesUntilTheNextDay()
    {
        // Arrange
        AiDetectionLimits limits = new() { PerMinute = 100, PerDay = 2, PerMonth = 1000 };

        // Act
        bool first = await _quota.TryReserveAsync(limits, Now, CancellationToken.None);
        bool second = await _quota.TryReserveAsync(limits, Now.AddMinutes(5), CancellationToken.None);
        bool third = await _quota.TryReserveAsync(limits, Now.AddMinutes(10), CancellationToken.None);
        bool nextDay = await _quota.TryReserveAsync(limits, Now.AddDays(1), CancellationToken.None);

        // Assert
        (first, second, third, nextDay).Should().Be((true, true, false, true));
    }

    [Fact]
    public async Task TryReserveAsync_PerMonthLimitReached_RefusesUntilTheNextMonth()
    {
        // Arrange
        AiDetectionLimits limits = new() { PerMinute = 100, PerDay = 100, PerMonth = 2 };

        // Act
        bool first = await _quota.TryReserveAsync(limits, Now, CancellationToken.None);
        bool second = await _quota.TryReserveAsync(limits, Now.AddHours(1), CancellationToken.None);
        bool third = await _quota.TryReserveAsync(limits, Now.AddHours(2), CancellationToken.None);
        bool nextMonth = await _quota.TryReserveAsync(limits, Now.AddMonths(1), CancellationToken.None);

        // Assert
        (first, second, third, nextMonth).Should().Be((true, true, false, true));
    }

    [Fact]
    public async Task TryReserveAsync_Refused_DoesNotConsumeAnyCounter()
    {
        // Arrange: the day limit refuses the third request after the minute counter was already incremented.
        AiDetectionLimits limits = new() { PerMinute = 100, PerDay = 2, PerMonth = 1000 };
        await _quota.TryReserveAsync(limits, Now, CancellationToken.None);
        await _quota.TryReserveAsync(limits, Now, CancellationToken.None);

        // Act
        bool refused = await _quota.TryReserveAsync(limits, Now, CancellationToken.None);
        AiDetectionQuotaSnapshot snapshot = await _quota.GetSnapshotAsync(Now, CancellationToken.None);

        // Assert
        refused.Should().BeFalse();
        snapshot.UsedThisMinute.Should().Be(2);
        snapshot.UsedToday.Should().Be(2);
        snapshot.UsedThisMonth.Should().Be(2);
    }

    [Fact]
    public async Task PauseUntilAsync_ActivePause_RefusesReservationsUntilItEnds()
    {
        // Arrange
        AiDetectionLimits limits = new() { PerMinute = 100, PerDay = 100, PerMonth = 1000 };
        DateTime until = Now.AddMinutes(10);

        // Act
        await _quota.PauseUntilAsync(until, Now, CancellationToken.None);
        bool duringPause = await _quota.TryReserveAsync(limits, Now.AddMinutes(5), CancellationToken.None);
        AiDetectionQuotaSnapshot duringSnapshot = await _quota.GetSnapshotAsync(Now.AddMinutes(5), CancellationToken.None);
        bool afterPause = await _quota.TryReserveAsync(limits, until.AddSeconds(1), CancellationToken.None);
        AiDetectionQuotaSnapshot afterSnapshot = await _quota.GetSnapshotAsync(until.AddSeconds(1), CancellationToken.None);

        // Assert
        duringPause.Should().BeFalse();
        duringSnapshot.PausedUntil.Should().Be(until);
        duringSnapshot.UsedToday.Should().Be(0, "a refused reservation during a pause touches no counter");
        afterPause.Should().BeTrue();
        afterSnapshot.PausedUntil.Should().BeNull();
    }

    [Fact]
    public async Task TryReserveAsync_AndPauseUntilAsync_SetATimeToLiveOnEveryKeyTheyWrite()
    {
        // Arrange
        AiDetectionLimits limits = new() { PerMinute = 100, PerDay = 100, PerMonth = 1000 };

        // Act
        await _quota.TryReserveAsync(limits, Now, CancellationToken.None);
        await _quota.TryReserveAsync(limits, Now, CancellationToken.None);
        await _quota.PauseUntilAsync(Now.AddMinutes(10), Now, CancellationToken.None);
        RedisKey[] keys = Server().Keys(pattern: "aidetect:*").ToArray();

        // Assert: three counters (minute, day, month) and the pause; none may live forever.
        keys.Should().HaveCount(4);
        IDatabase db = fixture.Redis.GetDatabase();
        foreach (RedisKey key in keys)
        {
            TimeSpan? ttl = await db.KeyTimeToLiveAsync(key);
            ttl.Should().NotBeNull($"{key} must expire");
            ttl!.Value.Should().BePositive();
        }
    }

    [Fact]
    public async Task RecordVendorUsageAsync_Values_AppearInTheSnapshot()
    {
        // Act
        await _quota.RecordVendorUsageAsync(480, 9800, CancellationToken.None);
        AiDetectionQuotaSnapshot both = await _quota.GetSnapshotAsync(Now, CancellationToken.None);
        await _quota.RecordVendorUsageAsync(null, 9700, CancellationToken.None);
        AiDetectionQuotaSnapshot monthlyOnly = await _quota.GetSnapshotAsync(Now, CancellationToken.None);

        // Assert
        (both.VendorRemainingDaily, both.VendorRemainingMonthly).Should().Be((480, 9800));
        (monthlyOnly.VendorRemainingDaily, monthlyOnly.VendorRemainingMonthly).Should().Be(((int?)null, 9700));
    }

    private IServer Server() => fixture.Redis.GetServer(fixture.Redis.GetEndPoints()[0]);
}
