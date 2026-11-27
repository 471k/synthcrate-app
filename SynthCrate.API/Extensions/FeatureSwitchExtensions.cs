using Hangfire;
using SynthCrate.API.Endpoints;
using SynthCrate.Infrastructure.Jobs;

namespace SynthCrate.API.Extensions;

/// <summary>One dormant module's switch: <c>Features:&lt;Module&gt;:Enabled</c>, false unless configured.</summary>
public sealed class FeatureSwitch
{
    public bool Enabled { get; set; }
}

/// <summary>
/// The switches for the dormant modules (extraction P4). A module that is off has its endpoint groups NOT mapped and its
/// recurring jobs NOT registered (and removed if an earlier run registered them); its code still compiles and its unit
/// tests still run. Every switch defaults to off. Existing finer switches inside a module (e.g.
/// <c>Payments:SavedCardsEnabled</c>) stay as they are and only matter when the module is on.
///
/// <list type="bullet">
/// <item><b>Billing</b>: studio subscriptions and Stripe billing, the admin's subscription, revenue, refund and plan-usage
/// screens, the Stripe billing webhook, and the PastDueReminder and StorageReconciliation jobs. Plans themselves are
/// active and always mapped (MapPlanEndpoints).</item>
/// <item><b>Payments</b>: the POK connect, status and capabilities endpoints, and the VaultHealthCheck and
/// ExchangeRateFetch jobs (POK credentials live in Vault; the lek rate was shown next to euro prices).</item>
/// <item><b>PromoCodes</b>: the studio promo-code endpoints.</item>
/// <item><b>Referrals</b>: the studio referral endpoints and the admin's referral-code screens.</item>
/// </list>
/// </summary>
public sealed class FeatureSwitchOptions
{
    public const string SectionName = "Features";

    public FeatureSwitch Billing { get; set; } = new();
    public FeatureSwitch Payments { get; set; } = new();
    public FeatureSwitch PromoCodes { get; set; } = new();
    public FeatureSwitch Referrals { get; set; } = new();

    public static FeatureSwitchOptions From(IConfiguration configuration) =>
        configuration.GetSection(SectionName).Get<FeatureSwitchOptions>() ?? new FeatureSwitchOptions();
}

public static class FeatureSwitchExtensions
{
    /// <summary>Maps the dormant modules whose switch is on. Everything else is mapped unconditionally in Program.cs.</summary>
    public static void MapDormantModules(this IEndpointRouteBuilder app, FeatureSwitchOptions switches)
    {
        if (switches.Billing.Enabled)
        {
            app.MapBillingEndpoints();
            app.MapPlatformBillingEndpoints();
        }

        if (switches.Payments.Enabled)
            app.MapPaymentEndpoints();

        if (switches.PromoCodes.Enabled)
            app.MapPromoCodeEndpoints();

        if (switches.Referrals.Enabled)
        {
            app.MapReferralEndpoints();
            app.MapPlatformReferralEndpoints();
        }
    }

    /// <summary>
    /// Registers the dormant modules' recurring jobs when their switch is on, and removes them when it is off, so a
    /// module switched off after a deploy that ran it stops running too.
    /// </summary>
    public static void RegisterDormantJobs(this IRecurringJobManager recurringJobs, FeatureSwitchOptions switches)
    {
        if (switches.Billing.Enabled)
        {
            recurringJobs.AddOrUpdate<PastDueReminderJob>(
                "past-due-reminder", j => j.RunAsync(CancellationToken.None), Cron.Daily(hour: 7));
            recurringJobs.AddOrUpdate<StorageReconciliationJob>(
                "storage-reconciliation", j => j.RunAsync(CancellationToken.None), Cron.Daily(hour: 8));
        }
        else
        {
            recurringJobs.RemoveIfExists("past-due-reminder");
            recurringJobs.RemoveIfExists("storage-reconciliation");
        }

        if (switches.Payments.Enabled)
        {
            // C-8: a sealed Vault (single-node, manually unsealed — ADR-0002) alerts within minutes.
            recurringJobs.AddOrUpdate<VaultHealthCheckJob>(
                "vault-health-check", j => j.RunAsync(CancellationToken.None), "*/5 * * * *");

            // Bank of Albania EUR/ALL official rate: three weekday runs in Tirane time catch a late publication.
            RecurringJobOptions tiraneTime = new() { TimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Tirane") };
            recurringJobs.AddOrUpdate<ExchangeRateFetchJob>(
                "exchange-rate-fetch-1240", j => j.RunAsync(CancellationToken.None), "40 12 * * 1-5", tiraneTime);
            recurringJobs.AddOrUpdate<ExchangeRateFetchJob>(
                "exchange-rate-fetch-1400", j => j.RunAsync(CancellationToken.None), "0 14 * * 1-5", tiraneTime);
            recurringJobs.AddOrUpdate<ExchangeRateFetchJob>(
                "exchange-rate-fetch-1700", j => j.RunAsync(CancellationToken.None), "0 17 * * 1-5", tiraneTime);
            recurringJobs.AddOrUpdate<ExchangeRateFetchJob>(
                "exchange-rate-stale-check", j => j.CheckStaleAsync(CancellationToken.None), "0 9 * * *", tiraneTime);
        }
        else
        {
            foreach (string id in new[] { "vault-health-check", "exchange-rate-fetch-1240", "exchange-rate-fetch-1400",
                         "exchange-rate-fetch-1700", "exchange-rate-stale-check" })
                recurringJobs.RemoveIfExists(id);
        }
    }
}
