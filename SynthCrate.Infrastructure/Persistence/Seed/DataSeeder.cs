using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SynthCrate.Application.Auth;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;

namespace SynthCrate.Infrastructure.Persistence.Seed;

/// <summary>
/// Baseline product data (the core plan tiers, always reconciled) and, behind Seeding:Enabled, three
/// demo accounts (DevAccounts; the creator with its creator profile). The template's demo tattoo studios, clients, appointments and designs were removed in
/// the extraction (2026-11-25). The demo password is the template's public one; this must never run
/// against a real database (see Program.cs).
/// </summary>
public static class DataSeeder
{
    private const string Password = "Password123";

    internal static readonly Guid FreePlanId = new("aaaa0006-0000-0000-0000-000000000000");

    // The demo creator's public profile slug (fixed, so a re-run finds it).
    internal const string DemoCreatorSlug = "cato-demo";

    public static async Task SeedAsync(IServiceProvider services)
    {
        using IServiceScope scope = services.CreateScope();
        AppDbContext db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        UserManager<IdentityUser> userManager =
            scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();

        // Demo accounts (DevAccounts; the local dev sign-in signs in as them). The creator also gets the creator
        // profile that creator sign-up makes (an Artist row by UserId), or every creator page would find none.
        await EnsureUserAsync(userManager, DevAccounts.AdminUserId, DevAccounts.AdminEmail, "admin", "Admin");
        await EnsureUserAsync(userManager, DevAccounts.ListenerUserId, DevAccounts.ListenerEmail, "listener", "Lena");
        await EnsureUserAsync(userManager, DevAccounts.CreatorUserId, DevAccounts.CreatorEmail, "creator", "Cato");
        await EnsureDemoCreatorProfileAsync(db);

        ILogger logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DataSeeder");
        await ReconcileCoreTiersAsync(db, logger);
    }

    // ─── Plans ────────────────────────────────────────────────────────────────

    private sealed record TierPrice(BillingInterval Interval, decimal Price);

    private sealed record CoreTier(
        Guid Id, string Name, int YearlyDiscountPercent, bool AllowBrandingRemoval,
        bool AllowApiAccess, bool PrioritySupport, bool AllowMarketingCampaigns,
        int? MaxArtists, int? MaxAppointmentsPerMonth, int? MaxNotificationsPerMonth,
        int? MaxStorageGb, int? MaxLocations, TierPrice[] Prices);

    // ─── Core tiers (always reconciled) ─────────────────────────────────────────
    //
    // Keyed on the fixed Plan.Id and on (PlanId, Interval) for prices, so a second row for a reserved
    // tier has nowhere to hide. An admin's in-place edit of a core tier is reverted on the next start;
    // to offer something different, create a new Plan row instead.
    //
    // SynthCrate seeds ONE tier, Free (extraction P4.3, 2026-11-26). The template's paid studio tiers
    // (Starter, Growth, Premium, and the already-retired Pro) and the retirement step that existed only
    // for Pro were removed: the baseline migration is fresh, so no database holds those rows. Plans stay
    // an active module (admin plan management is always mapped); what a SynthCrate plan limits is the
    // risk-areas run's to decide, so Free keeps the template's limit columns and values until then.
    //
    // Public and called unconditionally from Program.cs, unlike the rest of this class: a core tier is
    // baseline product data every environment needs, not demo data, so it must not sit behind
    // Seeding:Enabled (the template found production with zero plans that way, 2026-09-04).
    public static async Task ReconcileCoreTiersAsync(IAppDbContext db, ILogger? logger = null)
    {
        CoreTier[] tiers =
        [
            new CoreTier(FreePlanId, "Free", 0, false, false, false, false,
                1, 15, 50, 1, null,
                [new TierPrice(BillingInterval.Monthly, 0m)]),
        ];

        foreach (CoreTier tier in tiers)
        {
            Plan? plan = await db.Plans.FirstOrDefaultAsync(p => p.Id == tier.Id);
            if (plan is null)
            {
                plan = new Plan { Id = tier.Id };
                db.Plans.Add(plan);
            }

            plan.Name = tier.Name;
            plan.YearlyDiscountPercent = tier.YearlyDiscountPercent;
            plan.AllowBrandingRemoval = tier.AllowBrandingRemoval;
            plan.AllowApiAccess = tier.AllowApiAccess;
            plan.PrioritySupport = tier.PrioritySupport;
            plan.AllowMarketingCampaigns = tier.AllowMarketingCampaigns;
            plan.MaxArtists = tier.MaxArtists;
            plan.MaxAppointmentsPerMonth = tier.MaxAppointmentsPerMonth;
            plan.MaxNotificationsPerMonth = tier.MaxNotificationsPerMonth;
            plan.MaxStorageGb = tier.MaxStorageGb;
            plan.MaxLocations = tier.MaxLocations;

            foreach (TierPrice tp in tier.Prices)
            {
                PlanPrice? price = await db.PlanPrices
                    .FirstOrDefaultAsync(pp => pp.PlanId == tier.Id && pp.Interval == tp.Interval);

                if (price is null)
                {
                    db.PlanPrices.Add(new PlanPrice
                    {
                        PlanId = tier.Id,
                        Interval = tp.Interval,
                        Price = tp.Price,
                        // StripePriceId intentionally left null — populated by
                        // StripeDemoSeeder or an admin, never reconciled here (matches
                        // the established precedent from the pre-PlanPrice reconciler).
                    });
                }
                else if (price.StripePriceId is not null && price.Price != tp.Price)
                {
                    // G4 — a linked price is account-specific; overwriting it here would
                    // silently change reported revenue without changing what Stripe bills.
                    logger?.LogWarning(
                        "Core tier {PlanName} {Interval} is linked to a Stripe price; code price "
                        + "{CodePrice} ≠ stored {StoredPrice}. Not changed — create a new Stripe "
                        + "price and relink it in Plan management.",
                        tier.Name, tp.Interval, tp.Price, price.Price);
                }
                else
                {
                    price.Price = tp.Price; // reconcile price only — StripePriceId untouched
                }
            }
        }

        await db.SaveChangesAsync();
    }

    private static async Task EnsureDemoCreatorProfileAsync(AppDbContext db)
    {
        Guid userId = Guid.Parse(DevAccounts.CreatorUserId);
        // No IgnoreQueryFilters (it would need an approved-usage row): a soft-deleted demo profile is invisible here,
        // so the insert below then hits the unique slug index, and the catch leaves the deleted profile as it is.
        if (await db.Artists.AnyAsync(a => a.UserId == userId || a.Slug == DemoCreatorSlug))
            return;

        Artist artist = new()
        {
            UserId = userId,
            FirstName = "Cato",
            LastName = "Demo",
            Email = DevAccounts.CreatorEmail,
        };
        artist.SetSlug(DemoCreatorSlug);
        db.Artists.Add(artist);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // The soft-deleted demo profile (above) holds the slug. Demo data only: leave it deleted.
            db.Entry(artist).State = EntityState.Detached;
        }
    }

    private static async Task EnsureUserAsync(
        UserManager<IdentityUser> userManager,
        string userId,
        string email,
        string role,
        string firstName)
    {
        IdentityUser? existing = await userManager.FindByIdAsync(userId);

        if (existing is null)
        {
            // Confirmed (D68, PD191): the demo creator uploads and publishes, and no mail reaches these addresses.
            IdentityUser user = new() { Id = userId, UserName = email, Email = email, EmailConfirmed = true };
            IdentityResult result = await userManager.CreateAsync(user, Password);

            if (!result.Succeeded)
                throw new InvalidOperationException(
                    $"Seed user '{email}' failed: {string.Join(", ", result.Errors.Select(e => e.Description))}");

            await userManager.AddToRoleAsync(user, role);
            await userManager.AddClaimAsync(user, new Claim(JwtRegisteredClaimNames.GivenName, firstName));
        }
        else
        {
            if (!await userManager.CheckPasswordAsync(existing, Password))
            {
                await userManager.RemovePasswordAsync(existing);
                await userManager.AddPasswordAsync(existing, Password);
            }

            if (!existing.EmailConfirmed)
            {
                existing.EmailConfirmed = true;
                await userManager.UpdateAsync(existing);
            }

            // Sync given_name: add if absent, replace if the seed name changed.
            IList<Claim> claims = await userManager.GetClaimsAsync(existing);
            Claim? existingNameClaim = claims.FirstOrDefault(c => c.Type == JwtRegisteredClaimNames.GivenName);
            if (existingNameClaim is null)
                await userManager.AddClaimAsync(existing, new Claim(JwtRegisteredClaimNames.GivenName, firstName));
            else if (existingNameClaim.Value != firstName)
                await userManager.ReplaceClaimAsync(existing, existingNameClaim, new Claim(JwtRegisteredClaimNames.GivenName, firstName));
        }
    }
}
