using FluentAssertions;
using NSubstitute;
using SynthCrate.Application.Billing.Queries;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Billing;

public class GetSubscriptionHandlerTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();
    private readonly IDormantStudioContext _dormantStudio = Substitute.For<IDormantStudioContext>();
    private readonly Guid _studioId = Guid.NewGuid();

    public GetSubscriptionHandlerTests() =>
        _dormantStudio.GetStudioIdAsync(Arg.Any<CancellationToken>()).Returns(_studioId);

    private GetSubscriptionHandler CreateSut() => new(_db, _dormantStudio);

    [Fact]
    public async Task Handle_ExistingSubscription_ReturnsSubscriptionResponse()
    {
        Guid subId = await SeedSubscription(SubscriptionStatus.Trialing);

        SubscriptionResponse result = await CreateSut().Handle(new GetSubscriptionQuery(), default);

        result.Id.Should().Be(subId);
        result.StudioId.Should().Be(_studioId);
        result.Status.Should().Be(SubscriptionStatus.Trialing.ToString());
    }

    // Contract test: verifies the string values emitted over the wire match
    // the PascalCase cases the frontend switch statement expects.
    [Theory]
    [InlineData(SubscriptionStatus.Trialing, "Trialing")]
    [InlineData(SubscriptionStatus.Active, "Active")]
    [InlineData(SubscriptionStatus.PastDue, "PastDue")]
    [InlineData(SubscriptionStatus.Cancelled, "Cancelled")]
    [InlineData(SubscriptionStatus.GracePeriod, "GracePeriod")]
    public async Task Handle_Status_SerializesAsPascalCaseString(
        SubscriptionStatus status, string expected)
    {
        _db.Studios.Add(new Studio { Id = _studioId, Name = "Test", Slug = "test" });
        _db.Subscriptions.Add(new Subscription
        {
            StudioId = _studioId,
            Status = status,
            TrialExpiresAt = DateTime.UtcNow.AddDays(14),
            GracePeriodEnd = DateTime.UtcNow.AddDays(21),
            CurrentPeriodEnd = DateTime.UtcNow.AddDays(14),
        });
        await _db.SaveChangesAsync();

        SubscriptionResponse result = await CreateSut().Handle(new GetSubscriptionQuery(), default);

        result.Status.Should().Be(expected);
    }

    [Fact]
    public async Task Handle_NoSubscriptionForTenant_ThrowsNotFoundException()
    {
        Func<Task> act = () => CreateSut().Handle(new GetSubscriptionQuery(), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Handle_SubscriptionFromDifferentTenant_ThrowsNotFoundException()
    {
        _db.Subscriptions.Add(new Subscription
        {
            StudioId = Guid.NewGuid(),
            Status = SubscriptionStatus.Active,
            TrialExpiresAt = DateTime.UtcNow.AddDays(14),
            GracePeriodEnd = DateTime.UtcNow.AddDays(21),
            CurrentPeriodEnd = DateTime.UtcNow.AddMonths(1)
        });
        await _db.SaveChangesAsync();

        Func<Task> act = () => CreateSut().Handle(new GetSubscriptionQuery(), default);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    private async Task<Guid> SeedSubscription(SubscriptionStatus status)
    {
        // Studio must exist so Include(s => s.Studio) resolves correctly in InMemory
        _db.Studios.Add(new Studio { Id = _studioId, Name = "Test Studio", Slug = "test" });

        Subscription sub = new()
        {
            StudioId = _studioId,
            Status = status,
            TrialExpiresAt = DateTime.UtcNow.AddDays(14),
            GracePeriodEnd = DateTime.UtcNow.AddDays(21),
            CurrentPeriodEnd = DateTime.UtcNow.AddDays(14)
        };
        _db.Subscriptions.Add(sub);
        await _db.SaveChangesAsync();
        return sub.Id;
    }
}
