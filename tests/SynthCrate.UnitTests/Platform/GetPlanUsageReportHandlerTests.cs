using FluentAssertions;
using SynthCrate.Application.Platform.Queries;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Platform;

public class GetPlanUsageReportHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();

    private GetPlanUsageReportHandler CreateSut() => new(_db);

    private static NotificationLog StudioNotice(Guid studioId) =>
        new() { RecipientId = studioId, RecipientType = NotificationRecipientType.Studio, Body = "b", Channel = NotificationChannel.Email };

    private Studio SeedStudioWithPlan(Plan plan)
    {
        Studio studio = new()
        {
            Name = $"Studio-{Guid.NewGuid():N}"[..20],
            Slug = Guid.NewGuid().ToString("N")[..20],
            City = "Porto",
            OwnerEmail = $"{Guid.NewGuid():N}@test.com",
            IsActive = true,
            TrialExpiresAt = DateTime.UtcNow.AddDays(14),
        };
        _db.Studios.Add(studio);
        _db.Plans.Add(plan);
        _db.Subscriptions.Add(new Subscription
        {
            StudioId = studio.Id,
            PlanId = plan.Id,
            Status = SubscriptionStatus.Active,
            CurrentPeriodEnd = DateTime.UtcNow.AddDays(30),
            GracePeriodEnd = DateTime.UtcNow.AddDays(37),
        });
        return studio;
    }

    [Fact]
    public async Task Handle_SingleStudioWithPartialUsage_ReturnsCorrectCounts()
    {
        Studio studio = SeedStudioWithPlan(new Plan
        {
            Name = "Starter",
            MaxArtists = 6,
            MaxNotificationsPerMonth = 150,
            MaxStorageGb = 2,
        });
        await _db.SaveChangesAsync();

        // Artists belong to no studio since P2, so the artist dimension reads 0 even with artists present;
        // notifications are those addressed to the studio itself.
        _db.Artists.Add(new Artist { FirstName = "A", LastName = "B", Email = "a@x.com" });
        _db.NotificationLogs.Add(StudioNotice(studio.Id));
        _db.NotificationLogs.Add(StudioNotice(studio.Id));
        _db.NotificationLogs.Add(new NotificationLog { RecipientId = studio.Id, RecipientType = NotificationRecipientType.Artist, Body = "b" });
        studio.StorageUsageBytes = (long)(1.5 * 1024 * 1024 * 1024);
        await _db.SaveChangesAsync();

        PlanUsageReportResponse result = await CreateSut().Handle(new GetPlanUsageReportQuery(), default);

        result.Studios.Should().HaveCount(1);
        StudioPlanUsageRow row = result.Studios[0];
        row.PlanName.Should().Be("Starter");
        row.ArtistCount.Should().Be(0);
        row.MaxArtists.Should().Be(6);
        row.NotificationsThisMonth.Should().Be(2);
        row.MaxNotificationsPerMonth.Should().Be(150);
        row.StorageGbUsed.Should().Be(1.5);
        row.MaxStorageGb.Should().Be(2);
    }

    [Fact]
    public async Task Handle_UnlimitedPlan_MaxFieldsAreNull()
    {
        SeedStudioWithPlan(new Plan { Name = "Pro" });
        await _db.SaveChangesAsync();

        PlanUsageReportResponse result = await CreateSut().Handle(new GetPlanUsageReportQuery(), default);

        result.Studios.Should().HaveCount(1);
        StudioPlanUsageRow row = result.Studios[0];
        row.MaxArtists.Should().BeNull();
        row.MaxNotificationsPerMonth.Should().BeNull();
        row.MaxStorageGb.Should().BeNull();
    }

    [Fact]
    public async Task Handle_NoStudios_ReturnsEmptyList()
    {
        PlanUsageReportResponse result = await CreateSut().Handle(new GetPlanUsageReportQuery(), default);

        result.Studios.Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_StudioWithNoSubscription_IsExcluded()
    {
        _db.Studios.Add(new Studio
        {
            Name = "No Plan",
            Slug = "no-plan",
            City = "Porto",
            OwnerEmail = "owner@test.com",
            IsActive = true,
        });
        await _db.SaveChangesAsync();

        PlanUsageReportResponse result = await CreateSut().Handle(new GetPlanUsageReportQuery(), default);

        result.Studios.Should().BeEmpty();
    }

    [Fact]
    public async Task Handle_MultipleStudios_SortsClosestToCapFirst()
    {
        // Studio A: 1 of 6 notifications (17%) — far from cap
        Studio studioA = SeedStudioWithPlan(new Plan { Name = "Pro", MaxNotificationsPerMonth = 6 });
        // Studio B: 5 of 6 notifications (83%) — close to cap
        Studio studioB = SeedStudioWithPlan(new Plan { Name = "Pro", MaxNotificationsPerMonth = 6 });
        await _db.SaveChangesAsync();

        _db.NotificationLogs.Add(StudioNotice(studioA.Id));

        for (int i = 0; i < 5; i++)
            _db.NotificationLogs.Add(StudioNotice(studioB.Id));

        await _db.SaveChangesAsync();

        PlanUsageReportResponse result = await CreateSut().Handle(new GetPlanUsageReportQuery(), default);

        result.Studios.Should().HaveCount(2);
        result.Studios[0].StudioId.Should().Be(studioB.Id); // closest to cap first
        result.Studios[1].StudioId.Should().Be(studioA.Id);
    }
}
