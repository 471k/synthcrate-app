using FluentAssertions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using SynthCrate.Application.Billing.Commands;
using SynthCrate.Application.Referrals.Commands;
using SynthCrate.Application.Referrals.Queries;
using SynthCrate.Contracts.Requests;
using SynthCrate.Contracts.Responses;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Services;
using SynthCrate.IntegrationTests.Infrastructure;

namespace SynthCrate.IntegrationTests.Application;

[Collection("Database")]
public class ReferralFlowIntegrationTests(DatabaseFixture fixture)
{
    // ── GenerateReferralCode ────────────────────────────────────────────────────

    [Fact]
    public async Task GenerateReferralCode_NewStudio_PersistsCodeAndReturnsShareUrl()
    {
        Guid studioId = await SeedReferringStudio();

        await using AppDbContext db = fixture.CreateDbContext();
        GenerateReferralCodeHandler handler = new(db, MakeTenant(studioId), new TestAppSettings(), NullLogger<GenerateReferralCodeHandler>.Instance);

        ReferralCodeResponse result =
            await handler.Handle(new GenerateReferralCodeCommand(studioId), default);

        result.Code.Should().HaveLength(8);
        result.IsActive.Should().BeTrue();
        result.ShareUrl.Should().Be($"https://synthcrate.test/register?ref={result.Code}");

        ReferralCode? stored = await db.ReferralCodes
            .FirstOrDefaultAsync(r => r.Id == result.Id);
        stored.Should().NotBeNull();
        stored!.Code.Should().Be(result.Code);
    }

    // ── GetReferralCode ─────────────────────────────────────────────────────────

    [Fact]
    public async Task GetReferralCode_AfterGenerate_ReturnsActiveCode()
    {
        Guid studioId = await SeedReferringStudio();
        string code = await GenerateCode(studioId);

        await using AppDbContext db = fixture.CreateDbContext();
        GetReferralCodeHandler handler = new(db, MakeTenant(studioId), new TestAppSettings());

        ReferralCodeResponse? result =
            await handler.Handle(new GetReferralCodeQuery(studioId), default);

        result.Should().NotBeNull();
        result!.Code.Should().Be(code);
    }

    [Fact]
    public async Task GetReferralCode_NoCodeGenerated_ReturnsNull()
    {
        Guid studioId = await SeedReferringStudio();

        await using AppDbContext db = fixture.CreateDbContext();
        GetReferralCodeHandler handler = new(db, MakeTenant(studioId), new TestAppSettings());

        ReferralCodeResponse? result =
            await handler.Handle(new GetReferralCodeQuery(studioId), default);

        result.Should().BeNull();
    }

    // ── Full referral flow ──────────────────────────────────────────────────────

    private async Task<Guid> SeedReferringStudio()
    {
        await using AppDbContext db = fixture.CreateDbContext();
        Studio studio = new()
        {
            Name = "Referring Studio",
            Slug = ("ref-src-" + Guid.NewGuid().ToString("N"))[..20],
            City = "Porto",
            OwnerEmail = $"ref{Guid.NewGuid():N}@test.com",
            IsActive = true,
            TrialExpiresAt = DateTime.UtcNow.AddDays(14),
        };
        db.Studios.Add(studio);
        await db.SaveChangesAsync();
        return studio.Id;
    }

    private async Task<string> GenerateCode(Guid studioId)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        GenerateReferralCodeHandler handler = new(db, MakeTenant(studioId), new TestAppSettings(), NullLogger<GenerateReferralCodeHandler>.Instance);
        ReferralCodeResponse result = await handler.Handle(new GenerateReferralCodeCommand(studioId), default);
        return result.Code;
    }

    private static IDormantStudioContext MakeTenant(Guid studioId)
    {
        IDormantStudioContext tenant = Substitute.For<IDormantStudioContext>();
        tenant.GetStudioIdAsync(Arg.Any<CancellationToken>()).Returns(studioId);
        return tenant;
    }

    private async Task<Guid> SeedPlan()
    {
        await using AppDbContext db = fixture.CreateDbContext();
        Plan plan = new() { Name = "Pro" };
        plan.Prices.Add(new PlanPrice { Interval = BillingInterval.Monthly, Price = 49m });
        db.Plans.Add(plan);
        await db.SaveChangesAsync();
        return plan.Id;
    }

    private async Task<string> SeedReferrerSubscription(Guid studioId)
    {
        string stripeSubId = $"sub_referrer_{studioId:N}";
        await using AppDbContext db = fixture.CreateDbContext();

        Plan plan = new() { Name = "Referrer Plan" };
        plan.Prices.Add(new PlanPrice { Interval = BillingInterval.Monthly, Price = 49m });
        db.Plans.Add(plan);

        Subscription? existing = await db.Subscriptions.FirstOrDefaultAsync(s => s.StudioId == studioId);
        if (existing is not null)
        {
            existing.PlanId = plan.Id;
            existing.Status = SubscriptionStatus.Active;
            existing.StripeSubscriptionId = stripeSubId;
            existing.CurrentPeriodEnd = DateTime.UtcNow.AddMonths(1);
        }
        else
        {
            db.Subscriptions.Add(new Subscription
            {
                StudioId = studioId,
                PlanId = plan.Id,
                Status = SubscriptionStatus.Active,
                StripeSubscriptionId = stripeSubId,
                CurrentPeriodEnd = DateTime.UtcNow.AddMonths(1),
            });
        }
        await db.SaveChangesAsync();
        return stripeSubId;
    }

    private static string UniqueTestNipt() => $"L{(uint)Guid.NewGuid().GetHashCode() % 100000000:D8}A";
}
