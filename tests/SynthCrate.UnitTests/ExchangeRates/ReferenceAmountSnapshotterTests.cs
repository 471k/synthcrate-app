using FluentAssertions;
using SynthCrate.Domain.Money;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.ExchangeRates;

public class ReferenceAmountSnapshotterTests
{
    [Fact]
    public async Task FreezeAsync_AlbanianEuroStudio_SetsAllFiveFields()
    {
        Priced payment = new() { Amount = 50m, Currency = "EUR" };

        await ReferenceSnapshots.With(90.74m).FreezeAsync(payment, "AL", "EUR", payment.Amount, default);

        payment.ReferenceCurrency.Should().Be("ALL");
        payment.ReferenceRate.Should().Be(90.74m);
        payment.ReferenceRateDate.Should().Be(ReferenceSnapshots.RateDate);
        payment.ReferenceRateSource.Should().Be("BoA-Fix");
        payment.ReferenceAmount.Should().Be(4537m);
    }

    [Theory]
    [InlineData("AL", "ALL")]
    [InlineData("XK", "EUR")]
    [InlineData("AL", "USD")]
    public async Task FreezeAsync_StudioThatIsNotAlbanianEuro_LeavesNoReference(string country, string currency)
    {
        Priced card = new() { Amount = 50m, Currency = currency };

        await ReferenceSnapshots.With(90.74m).FreezeAsync(card, country, currency, card.Amount, default);

        card.ReferenceAmount.Should().BeNull();
        card.ReferenceRate.Should().BeNull();
        card.ReferenceCurrency.Should().BeNull();
        card.ReferenceRateDate.Should().BeNull();
        card.ReferenceRateSource.Should().BeNull();
    }

    [Fact]
    public async Task FreezeAsync_NoRateEverStored_LeavesNoReferenceAndDoesNotThrow()
    {
        Priced purchase = new() { Amount = 120m, Currency = "EUR" };

        Func<Task> act = () => ReferenceSnapshots.With(null).FreezeAsync(purchase, "AL", "EUR", purchase.Amount, default);

        await act.Should().NotThrowAsync();
        purchase.ReferenceAmount.Should().BeNull();
        purchase.ReferenceRate.Should().BeNull();
    }

    [Fact]
    public async Task FreezeAsync_StaleRate_IsStillFrozenWithItsOwnDate()
    {
        Priced payment = new() { Amount = 10m, Currency = "EUR" };

        await ReferenceSnapshots.With(90.74m, stale: true).FreezeAsync(payment, "AL", "EUR", payment.Amount, default);

        payment.ReferenceAmount.Should().Be(907m);
        payment.ReferenceRateDate.Should().Be(ReferenceSnapshots.RateDate);
    }

    [Fact]
    public async Task FreezeAsync_FreshOrderOnARecordThatHadAReference_ReplacesIt()
    {
        Priced payment = new()
        {
            Amount = 50m,
            Currency = "EUR",
            ReferenceCurrency = "ALL",
            ReferenceRate = 99m,
            ReferenceRateDate = new DateOnly(2026, 1, 2),
            ReferenceRateSource = "BoA-Fix",
            ReferenceAmount = 4950m,
        };

        await ReferenceSnapshots.With(90.74m).FreezeAsync(payment, "AL", "EUR", payment.Amount, default);

        payment.ReferenceRate.Should().Be(90.74m);
        payment.ReferenceAmount.Should().Be(4537m);
    }

    /// <summary>A stand-in money row. The template's Payment, GiftCard and PackagePurchase were removed in
    /// the extraction (2026-11-25); the snapshotter is kept dormant for paid downloads.</summary>
    private sealed class Priced : IHasReferenceAmount
    {
        public decimal Amount { get; init; }
        public string Currency { get; init; } = string.Empty;
        public string? ReferenceCurrency { get; set; }
        public decimal? ReferenceRate { get; set; }
        public DateOnly? ReferenceRateDate { get; set; }
        public string? ReferenceRateSource { get; set; }
        public decimal? ReferenceAmount { get; set; }
    }
}
