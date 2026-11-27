using FluentAssertions;
using Microsoft.Extensions.Logging;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Infrastructure.Persistence.Seed;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Infrastructure;

// SynthCrate seeds one core tier, Free (extraction P4.3). The template's paid studio tiers and the
// retirement step for its Pro tier were removed with it; these tests keep the reconciler's behaviour
// (backfill, price drift, linked prices left alone, idempotence, custom plans untouched) on that one tier.
public class DataSeederPlanReconciliationTests
{
    private readonly FakeDbContext _db = FakeDbContext.Create();

    [Fact]
    public async Task ReconcileCoreTiersAsync_EmptyDatabase_InsertsOnlyTheFreePlan()
    {
        await DataSeeder.ReconcileCoreTiersAsync(_db);

        Plan free = _db.Plans.Should().ContainSingle().Subject;
        free.Id.Should().Be(DataSeeder.FreePlanId);
        free.Name.Should().Be("Free");
    }

    [Fact]
    public async Task ReconcileCoreTiersAsync_EmptyDatabase_InsertsOneFreeMonthlyPrice()
    {
        await DataSeeder.ReconcileCoreTiersAsync(_db);

        PlanPrice price = _db.PlanPrices.Should().ContainSingle().Subject;
        price.PlanId.Should().Be(DataSeeder.FreePlanId);
        price.Interval.Should().Be(BillingInterval.Monthly);
        price.Price.Should().Be(0m);
    }

    [Fact]
    public async Task ReconcileCoreTiersAsync_StaleFreeMissingMaxFields_BackfillsThem()
    {
        _db.Plans.Add(new Plan
        {
            Id = DataSeeder.FreePlanId,
            Name = "Free",
            MaxArtists = null,
            MaxAppointmentsPerMonth = null,
            MaxStorageGb = null,
        });
        await _db.SaveChangesAsync();

        await DataSeeder.ReconcileCoreTiersAsync(_db);

        Plan free = _db.Plans.Single(p => p.Id == DataSeeder.FreePlanId);
        free.MaxArtists.Should().Be(1);
        free.MaxAppointmentsPerMonth.Should().Be(15);
        free.MaxNotificationsPerMonth.Should().Be(50);
        free.MaxStorageGb.Should().Be(1);
        free.MaxLocations.Should().BeNull();
    }

    [Fact]
    public async Task ReconcileCoreTiersAsync_RenamedFree_IsRenamedBack()
    {
        _db.Plans.Add(new Plan { Id = DataSeeder.FreePlanId, Name = "Free (edited)" });
        await _db.SaveChangesAsync();

        await DataSeeder.ReconcileCoreTiersAsync(_db);

        _db.Plans.Single().Name.Should().Be("Free");
    }

    [Fact]
    public async Task ReconcileCoreTiersAsync_ExistingPlanPriceDrift_CorrectsPrice()
    {
        _db.Plans.Add(new Plan { Id = DataSeeder.FreePlanId, Name = "Free" });
        _db.PlanPrices.Add(new PlanPrice
        {
            PlanId = DataSeeder.FreePlanId,
            Interval = BillingInterval.Monthly,
            Price = 5m, // stale/drifted price
        });
        await _db.SaveChangesAsync();

        await DataSeeder.ReconcileCoreTiersAsync(_db);

        _db.PlanPrices.Single().Price.Should().Be(0m);
    }

    [Fact]
    public async Task ReconcileCoreTiersAsync_ExistingPlanPrice_DoesNotOverwriteStripePriceId()
    {
        _db.Plans.Add(new Plan { Id = DataSeeder.FreePlanId, Name = "Free" });
        _db.PlanPrices.Add(new PlanPrice
        {
            PlanId = DataSeeder.FreePlanId,
            Interval = BillingInterval.Monthly,
            Price = 0m,
            StripePriceId = "price_real_stripe_id",
        });
        await _db.SaveChangesAsync();

        await DataSeeder.ReconcileCoreTiersAsync(_db);

        _db.PlanPrices.Single().StripePriceId.Should().Be("price_real_stripe_id");
    }

    [Fact]
    public async Task ReconcileCoreTiersAsync_LinkedPriceDrift_DoesNotOverwrite_LogsWarning()
    {
        // A linked price is account-specific: the reconciler must not silently move revenue reporting
        // out from under a price the payment provider is actually charging (G4).
        _db.Plans.Add(new Plan { Id = DataSeeder.FreePlanId, Name = "Free" });
        _db.PlanPrices.Add(new PlanPrice
        {
            PlanId = DataSeeder.FreePlanId,
            Interval = BillingInterval.Monthly,
            Price = 3m,
            StripePriceId = "price_real_stripe_id",
        });
        await _db.SaveChangesAsync();

        CapturingLogger<DataSeederPlanReconciliationTests> logger = new();
        await DataSeeder.ReconcileCoreTiersAsync(_db, logger);

        _db.PlanPrices.Single().Price.Should().Be(3m); // unchanged, not corrected to code's 0m
        logger.Entries.Should().Contain(e =>
            e.Level == LogLevel.Warning && e.Message.Contains("linked to a Stripe price"));
    }

    [Fact]
    public async Task ReconcileCoreTiersAsync_CalledTwice_IsIdempotent()
    {
        await DataSeeder.ReconcileCoreTiersAsync(_db);
        await DataSeeder.ReconcileCoreTiersAsync(_db);

        _db.Plans.Should().ContainSingle();
        _db.PlanPrices.Should().ContainSingle();
    }

    [Fact]
    public async Task ReconcileCoreTiersAsync_DoesNotTouchDifferentlyNamedCustomPlan()
    {
        // A hand-created Plan (an admin's own tier) is not a core tier and must be left completely alone.
        Guid customPlanId = Guid.NewGuid();
        Plan custom = new() { Id = customPlanId, Name = "Label Custom Deal", MaxArtists = 20 };
        custom.Prices.Add(new PlanPrice { Interval = BillingInterval.Monthly, Price = 149m });
        _db.Plans.Add(custom);
        await _db.SaveChangesAsync();

        await DataSeeder.ReconcileCoreTiersAsync(_db);

        _db.Plans.Should().HaveCount(2); // Free + the untouched custom plan
        Plan stored = _db.Plans.Single(p => p.Id == customPlanId);
        stored.Name.Should().Be("Label Custom Deal");
        stored.MaxArtists.Should().Be(20);
        _db.PlanPrices.Single(pp => pp.PlanId == customPlanId).Price.Should().Be(149m);
    }
}
