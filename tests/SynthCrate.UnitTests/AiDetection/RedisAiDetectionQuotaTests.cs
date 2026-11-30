using FluentAssertions;
using NSubstitute;
using StackExchange.Redis;
using SynthCrate.Application.AiDetection;
using SynthCrate.Infrastructure.Services.AiDetection;

namespace SynthCrate.UnitTests.AiDetection;

/// <summary>
/// AI detection P1.9: the Redis quota store's minute, day and month limits and the 429 pause. Neither this suite nor
/// CI has a Redis server, so the store runs against a dictionary-backed <see cref="IDatabase"/> that implements the
/// four string commands it uses (INCR, DECR, GET, SET with expiry) the way Redis does.
/// </summary>
public class RedisAiDetectionQuotaTests
{
    private static readonly DateTime Now = new(2026, 11, 28, 12, 30, 15, DateTimeKind.Utc);

    private static (RedisAiDetectionQuota Quota, Dictionary<string, string> Store) Build()
    {
        Dictionary<string, string> store = [];
        IDatabase db = Substitute.For<IDatabase>();
        db.StringIncrementAsync(Arg.Any<RedisKey>(), Arg.Any<long>(), Arg.Any<CommandFlags>()).Returns(ci =>
        {
            string key = ci.ArgAt<RedisKey>(0)!;
            long value = (store.TryGetValue(key, out string? v) ? long.Parse(v) : 0) + ci.ArgAt<long>(1);
            store[key] = value.ToString();
            return Task.FromResult(value);
        });
        db.StringDecrementAsync(Arg.Any<RedisKey>(), Arg.Any<long>(), Arg.Any<CommandFlags>()).Returns(ci =>
        {
            string key = ci.ArgAt<RedisKey>(0)!;
            long value = (store.TryGetValue(key, out string? v) ? long.Parse(v) : 0) - ci.ArgAt<long>(1);
            store[key] = value.ToString();
            return Task.FromResult(value);
        });
        db.StringGetAsync(Arg.Any<RedisKey>(), Arg.Any<CommandFlags>()).Returns(ci =>
            Task.FromResult(store.TryGetValue(ci.ArgAt<RedisKey>(0)!, out string? v) ? (RedisValue)v : RedisValue.Null));
        db.StringSetAsync(Arg.Any<RedisKey>(), Arg.Any<RedisValue>(), Arg.Any<TimeSpan?>(), Arg.Any<bool>(), Arg.Any<When>(), Arg.Any<CommandFlags>())
            .Returns(ci => { store[ci.ArgAt<RedisKey>(0)!] = ci.ArgAt<RedisValue>(1)!; return Task.FromResult(true); });
        db.StringSetAsync(Arg.Any<RedisKey>(), Arg.Any<RedisValue>(), Arg.Any<Expiration>(), Arg.Any<ValueCondition>(), Arg.Any<CommandFlags>())
            .Returns(ci => { store[ci.ArgAt<RedisKey>(0)!] = ci.ArgAt<RedisValue>(1)!; return Task.FromResult(true); });
        db.KeyExpireAsync(Arg.Any<RedisKey>(), Arg.Any<TimeSpan?>(), Arg.Any<ExpireWhen>(), Arg.Any<CommandFlags>()).Returns(Task.FromResult(true));
        db.KeyExpireAsync(Arg.Any<RedisKey>(), Arg.Any<TimeSpan?>(), Arg.Any<CommandFlags>()).Returns(Task.FromResult(true));

        IConnectionMultiplexer redis = Substitute.For<IConnectionMultiplexer>();
        redis.GetDatabase(Arg.Any<int>(), Arg.Any<object?>()).Returns(db);
        return (new RedisAiDetectionQuota(redis), store);
    }

    [Fact]
    public async Task TheMinuteLimit_StopsReservations_AndANewMinuteStartsAgain()
    {
        (RedisAiDetectionQuota quota, _) = Build();
        AiDetectionLimits limits = new() { PerMinute = 2, PerDay = 100, PerMonth = 1000 };

        (await quota.TryReserveAsync(limits, Now, default)).Should().BeTrue();
        (await quota.TryReserveAsync(limits, Now, default)).Should().BeTrue();
        (await quota.TryReserveAsync(limits, Now, default)).Should().BeFalse();
        (await quota.TryReserveAsync(limits, Now.AddMinutes(1), default)).Should().BeTrue();

        AiDetectionQuotaSnapshot snapshot = await quota.GetSnapshotAsync(Now, default);
        snapshot.UsedThisMinute.Should().Be(2, "the refused reservation was rolled back");
        snapshot.UsedToday.Should().Be(3);
        snapshot.UsedThisMonth.Should().Be(3);
    }

    [Fact]
    public async Task TheDayAndMonthLimits_StopReservations_AndARefusalRollsBackEveryCounter()
    {
        (RedisAiDetectionQuota quota, Dictionary<string, string> store) = Build();
        AiDetectionLimits day = new() { PerMinute = 100, PerDay = 1, PerMonth = 1000 };
        (await quota.TryReserveAsync(day, Now, default)).Should().BeTrue();
        (await quota.TryReserveAsync(day, Now.AddMinutes(5), default)).Should().BeFalse();
        store[RedisAiDetectionQuota.MinuteKey(Now.AddMinutes(5))].Should().Be("0");
        (await quota.TryReserveAsync(day, Now.AddDays(1), default)).Should().BeTrue();

        AiDetectionLimits month = new() { PerMinute = 100, PerDay = 100, PerMonth = 2 };
        (await quota.TryReserveAsync(month, Now.AddDays(2), default)).Should().BeFalse("two requests this month already");
    }

    [Fact]
    public async Task APause_RefusesEverything_UntilItEnds()
    {
        (RedisAiDetectionQuota quota, _) = Build();
        AiDetectionLimits limits = new();
        await quota.PauseUntilAsync(Now.AddMinutes(1), Now, default);

        (await quota.TryReserveAsync(limits, Now.AddSeconds(30), default)).Should().BeFalse();
        (await quota.GetSnapshotAsync(Now, default)).PausedUntil.Should().Be(Now.AddMinutes(1));
        (await quota.TryReserveAsync(limits, Now.AddMinutes(2), default)).Should().BeTrue();
    }

    [Fact]
    public async Task TheVendorsOwnUsage_IsStoredForTheAdminPage()
    {
        (RedisAiDetectionQuota quota, _) = Build();
        await quota.RecordVendorUsageAsync(488, 9876, default);
        AiDetectionQuotaSnapshot snapshot = await quota.GetSnapshotAsync(Now, default);
        snapshot.VendorRemainingDaily.Should().Be(488);
        snapshot.VendorRemainingMonthly.Should().Be(9876);
    }
}
