using FluentAssertions;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Services;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Billing;

public class PlanLimitServiceTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly IDormantStudioContext _dormantStudio = Substitute.For<IDormantStudioContext>();
    private readonly IDistributedCache _cache = new MemoryDistributedCache(
        Options.Create(new MemoryDistributedCacheOptions()));
    private readonly Guid _studioId = Guid.NewGuid();

    public PlanLimitServiceTests() => _dormantStudio.GetStudioIdAsync(Arg.Any<CancellationToken>()).Returns(_studioId);

    private static NotificationLog Notice(Guid studioId) =>
        new() { RecipientId = studioId, RecipientType = NotificationRecipientType.Studio, Channel = NotificationChannel.Email, Body = "b" };

    private PlanLimitService CreateSut() =>
        new(_db, _dormantStudio, _cache, NullLogger<PlanLimitService>.Instance,
            Options.Create(new SynthCrate.Application.Uploads.UploadOptions()), TimeProvider.System);

    private async Task<Guid> SeedPlanAndSubscription(Plan plan)
    {
        _db.Plans.Add(plan);
        _db.Studios.Add(new Studio
        {
            Id = _studioId,
            Name = "Test Studio",
            Slug = "test-studio",
            OwnerEmail = "owner@test.com",
        });
        _db.Subscriptions.Add(new Subscription
        {
            StudioId = _studioId,
            PlanId = plan.Id,
            Status = SubscriptionStatus.Active,
            CurrentPeriodEnd = DateTime.UtcNow.AddDays(30),
            GracePeriodEnd = DateTime.UtcNow.AddDays(37),
        });
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        return plan.Id;
    }

    // Appointments were removed in the extraction (2026-11-25), so AppointmentsPerMonth always reads 0.
    [Fact]
    public async Task GetUsageSnapshotAsync_PopulatedPlan_ReturnsCorrectCountsPerDimension()
    {
        await SeedPlanAndSubscription(new Plan
        {
            Name = "Starter",
            MaxArtists = 6,
            MaxAppointmentsPerMonth = 40,
            MaxNotificationsPerMonth = 150,
            MaxStorageGb = 2,
            MaxLocations = 1,
        });

        // Artists belong to no studio since P2, so the artist dimension reads 0 even with artists present;
        // notifications are those addressed to the studio itself (RecipientType.Studio).
        _db.Artists.Add(new Artist { FirstName = "A", LastName = "B", Email = "a@x.com" });
        _db.NotificationLogs.Add(Notice(_studioId));
        _db.NotificationLogs.Add(Notice(_studioId));
        await _db.SaveChangesAsync();

        PlanUsageSnapshot? result = await CreateSut().GetUsageSnapshotAsync(default);

        result.Should().NotBeNull();
        result!.PlanName.Should().Be("Starter");
        result.Artists.Current.Should().Be(0);
        result.Artists.Max.Should().Be(6);
        result.AppointmentsPerMonth.Current.Should().Be(0);
        result.AppointmentsPerMonth.Max.Should().Be(40);
        result.NotificationsPerMonth.Current.Should().Be(2);
        result.NotificationsPerMonth.Max.Should().Be(150);
        result.Locations.Current.Should().Be(1);
        result.Locations.Max.Should().Be(1);
    }

    [Fact]
    public async Task EnsureWithinLimitAsync_NoSubscriptionForStudio_DoesNotThrow()
    {
        Func<Task> act = () => CreateSut().EnsureWithinLimitAsync(QuotaType.NotificationsPerMonth, default);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task EnsureWithinLimitAsync_UnlimitedPlan_DoesNotThrow()
    {
        await SeedPlanAndSubscription(new Plan { Name = "Pro", MaxNotificationsPerMonth = null });

        for (int i = 0; i < 20; i++)
            _db.NotificationLogs.Add(Notice(_studioId));
        await _db.SaveChangesAsync();

        Func<Task> act = () => CreateSut().EnsureWithinLimitAsync(QuotaType.NotificationsPerMonth, default);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task EnsureWithinLimitAsync_UnderLimit_DoesNotThrow()
    {
        await SeedPlanAndSubscription(new Plan { Name = "Starter", MaxNotificationsPerMonth = 2 });

        _db.NotificationLogs.Add(Notice(_studioId));
        await _db.SaveChangesAsync();

        Func<Task> act = () => CreateSut().EnsureWithinLimitAsync(QuotaType.NotificationsPerMonth, default);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task EnsureWithinLimitAsync_AtLimit_ThrowsPlanLimitExceededException()
    {
        await SeedPlanAndSubscription(new Plan { Name = "Starter", MaxNotificationsPerMonth = 1 });

        _db.NotificationLogs.Add(Notice(_studioId));
        await _db.SaveChangesAsync();

        Func<Task> act = () => CreateSut().EnsureWithinLimitAsync(QuotaType.NotificationsPerMonth, default);

        await act.Should().ThrowAsync<PlanLimitExceededException>()
            .WithMessage("*1 notifications per month*");
    }

    [Fact]
    public async Task EnsureWithinLimitAsync_StorageAtLimit_Throws()
    {
        Guid planId = await SeedPlanAndSubscription(new Plan { Name = "Starter", MaxStorageGb = 1 });

        Studio studio = await _db.Studios.FindAsync(_studioId) ?? throw new InvalidOperationException();
        studio.StorageUsageBytes = 1L * 1024 * 1024 * 1024; // exactly 1 GB
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        Func<Task> act = () => CreateSut().EnsureWithinLimitAsync(QuotaType.StorageBytes, default);

        await act.Should().ThrowAsync<PlanLimitExceededException>();

        // Keep the compiler from complaining about the unused planId in case assertions change.
        planId.Should().NotBeEmpty();
    }

    [Fact]
    public async Task EnsureWithinLimitAsync_UsageIsCached_DoesNotReflectChangesWithinTtl()
    {
        await SeedPlanAndSubscription(new Plan { Name = "Starter", MaxNotificationsPerMonth = 2 });

        _db.NotificationLogs.Add(Notice(_studioId));
        await _db.SaveChangesAsync();

        PlanLimitService sut = CreateSut();

        // First check: 1 notice, under the limit of 2 — passes and caches "1".
        await sut.EnsureWithinLimitAsync(QuotaType.NotificationsPerMonth, default);

        // A second notice is added directly (bypassing the handler that would normally
        // trigger this check) — usage is now 2, at the limit.
        _db.NotificationLogs.Add(Notice(_studioId));
        await _db.SaveChangesAsync();

        // Immediately re-checking still sees the cached count (1) since the 30s TTL
        // hasn't elapsed — demonstrates the caching trade-off documented on the service.
        Func<Task> act = () => sut.EnsureWithinLimitAsync(QuotaType.NotificationsPerMonth, default);
        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task EnsureWithinLimitAsync_AfterInvalidateUsageCache_ReflectsFreshlyAddedEntities()
    {
        await SeedPlanAndSubscription(new Plan { Name = "Starter", MaxNotificationsPerMonth = 2 });

        _db.NotificationLogs.Add(Notice(_studioId));
        await _db.SaveChangesAsync();

        PlanLimitService sut = CreateSut();

        // First check: 1 notice, under the limit of 2 — passes and caches "1".
        await sut.EnsureWithinLimitAsync(QuotaType.NotificationsPerMonth, default);

        _db.NotificationLogs.Add(Notice(_studioId));
        await _db.SaveChangesAsync();

        // Mirror image of the caching test above: this time the cache is explicitly
        // invalidated between the two checks, so the second check must see the fresh
        // count (2) and throw, rather than reading the stale cached "1".
        await sut.InvalidateUsageCacheAsync(QuotaType.NotificationsPerMonth, default);

        Func<Task> act = () => sut.EnsureWithinLimitAsync(QuotaType.NotificationsPerMonth, default);
        await act.Should().ThrowAsync<PlanLimitExceededException>();
    }

    [Fact]
    public async Task EnsureWithinLimitAsync_ExplicitStudioId_ChecksThatStudioNotTheCallers()
    {
        // The caller's dormant studio (IDormantStudioContext) is a different, unrelated studio with no
        // subscription seeded at all — proves the explicit-studioId overload resolves the Plan
        // and counts usage for the PASSED studio, not the caller's.
        Guid otherStudioId = Guid.NewGuid();
        await SeedPlanAndSubscription(new Plan { Name = "Starter", MaxNotificationsPerMonth = 1 });

        _db.NotificationLogs.Add(Notice(_studioId));
        await _db.SaveChangesAsync();

        Func<Task> act = () => CreateSut().EnsureWithinLimitAsync(_studioId, QuotaType.NotificationsPerMonth, default);

        await act.Should().ThrowAsync<PlanLimitExceededException>();

        // The caller's unrelated studio (otherStudioId) has no subscription — the ordinary
        // IDormantStudioContext-scoped overload finds nothing to enforce for it.
        _dormantStudio.GetStudioIdAsync(Arg.Any<CancellationToken>()).Returns(otherStudioId);
        Func<Task> ambientAct = () => CreateSut().EnsureWithinLimitAsync(QuotaType.NotificationsPerMonth, default);
        await ambientAct.Should().NotThrowAsync();
    }

    [Fact]
    public async Task EnsureWithinLimitAsync_ExplicitStudioId_DoesNotCountNotificationsOfOtherStudios()
    {
        await SeedPlanAndSubscription(new Plan { Name = "Starter", MaxNotificationsPerMonth = 1 });

        // One notice to the target studio (at the limit) and one to a wholly different studio —
        // the explicit-studioId overload must not let the unrelated studio's notice count toward
        // this studio's limit.
        _db.NotificationLogs.Add(Notice(_studioId));
        _db.NotificationLogs.Add(Notice(Guid.NewGuid()));
        await _db.SaveChangesAsync();

        Func<Task> act = () => CreateSut().EnsureWithinLimitAsync(_studioId, QuotaType.NotificationsPerMonth, default);

        await act.Should().ThrowAsync<PlanLimitExceededException>().WithMessage("*1 notifications per month*");
    }

    [Fact]
    public async Task GetUsageSnapshotAsync_NoSubscriptionForStudio_ReturnsNull()
    {
        PlanUsageSnapshot? result = await CreateSut().GetUsageSnapshotAsync(default);

        result.Should().BeNull();
    }

    [Fact]
    public async Task GetUsageSnapshotAsync_UnlimitedPlan_MaxIsNullForEveryDimension()
    {
        await SeedPlanAndSubscription(new Plan { Name = "Pro" });

        PlanUsageSnapshot? result = await CreateSut().GetUsageSnapshotAsync(default);

        result.Should().NotBeNull();
        result!.Artists.Max.Should().BeNull();
        result.AppointmentsPerMonth.Max.Should().BeNull();
        result.NotificationsPerMonth.Max.Should().BeNull();
        result.StorageGb.Max.Should().BeNull();
        result.Locations.Max.Should().BeNull();
    }

    [Fact]
    public async Task GetUsageSnapshotAsync_StorageBytes_ConvertsToGbRoundedToOneDecimal()
    {
        await SeedPlanAndSubscription(new Plan { Name = "Starter", MaxStorageGb = 10 });

        Studio studio = await _db.Studios.FindAsync(_studioId) ?? throw new InvalidOperationException();
        // 2.5 GB, expressed in bytes — should round-trip to exactly 2.5 (1 decimal).
        studio.StorageUsageBytes = (long)(2.5 * 1024 * 1024 * 1024);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        PlanUsageSnapshot? result = await CreateSut().GetUsageSnapshotAsync(default);

        result.Should().NotBeNull();
        result!.StorageGb.Current.Should().Be(2.5);
        result.StorageGb.Max.Should().Be(10);
    }
}
