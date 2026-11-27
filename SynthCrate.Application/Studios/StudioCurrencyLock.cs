using SynthCrate.Application.Persistence;

namespace SynthCrate.Application.Studios;

/// <summary>
/// A studio's currency locks the moment money has moved in it. In the template that meant the first
/// Payment, GiftCard, PackagePurchase or BoothRentCharge row; the extraction (2026-11-25) deleted all
/// four with the tattoo domain, so no table can lock a currency today and this always answers false.
/// Kept as the one place the rule lives: when monetization adds a money table, its check goes here.
/// </summary>
public static class StudioCurrencyLock
{
    public static Task<bool> IsLockedAsync(IAppDbContext db, Guid studioId, CancellationToken ct)
    {
        _ = db;
        _ = studioId;
        _ = ct;
        return Task.FromResult(false);
    }
}
