using SynthCrate.Domain.Exceptions;

namespace SynthCrate.Domain.Interfaces;

/// <summary>
/// The studio the caller owns, for DORMANT code only (Billing, Subscriptions, Referrals, PromoCodes, the POK
/// plumbing and PlanLimitService). It stands in for the template's tenant context service, which read a tenant claim that
/// SynthCrate no longer issues (global catalog, P2). A studio is found by Studio.OwnerEmail matching the caller's
/// email; a caller who owns none gets <see cref="Guid.Empty"/>, which matches no row.
///
/// Temporary: monetization rekeys these modules from studio to user and deletes this interface. Never use it in
/// retained code: retained code checks ownership with OwnershipGuard.
/// </summary>
public interface IDormantStudioContext
{
    /// <summary>The caller's studio, or <see cref="Guid.Empty"/> when they own none.</summary>
    Task<Guid> GetStudioIdAsync(CancellationToken ct = default);
}

public static class DormantStudioContextExtensions
{
    /// <summary>The caller's studio; throws NotFoundException when they own none, so no dormant write can ever
    /// create a row keyed on <see cref="Guid.Empty"/>. An extension, not a default interface method, so a test
    /// substitute of the interface still runs this check.</summary>
    public static async Task<Guid> RequireStudioIdAsync(this IDormantStudioContext context, CancellationToken ct = default)
    {
        Guid studioId = await context.GetStudioIdAsync(ct);
        return studioId == Guid.Empty
            ? throw new NotFoundException("Studio", "for the current user")
            : studioId;
    }
}
