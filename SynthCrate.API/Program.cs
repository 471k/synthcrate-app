using System.Reflection;
using FluentValidation;
using Hangfire;
using MediatR;
using SynthCrate.Infrastructure.Jobs;
using Microsoft.AspNetCore.Identity;
using SynthCrate.API.Endpoints;
using SynthCrate.API.Extensions;
using SynthCrate.API.Middleware;
using SynthCrate.Application.Common.Behaviors;
using SynthCrate.Infrastructure.Extensions;
using SynthCrate.Infrastructure.Hubs;
using Microsoft.EntityFrameworkCore;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Application.Persistence;
using SynthCrate.Infrastructure.Persistence.Seed;
using SynthCrate.Infrastructure.Services;
using SynthCrate.Infrastructure.Services.AiDetection;
using SynthCrate.Infrastructure.Services.Previews;
using Serilog;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

    builder.Host.UseSerilog((context, services, logConfig) =>
        logConfig
            .ReadFrom.Configuration(context.Configuration)
            .ReadFrom.Services(services)
            .Enrich.FromLogContext());

    builder.Services.AddInfrastructure(builder.Configuration);
    // Private audio bucket (PD4, D9): refuses to start outside Development/Testing without CloudflareR2:AudioBucketName (PD20).
    builder.Services.AddAudioStorage(builder.Configuration, builder.Environment);
    // Account confirmations without a password (D51): refuses to start outside Development/Testing without
    // AccountActionLink:Key (AC1); there, a key generated for this process, with the Warning logged below.
    builder.Services.AddAccountActionLinks(builder.Configuration, builder.Environment);
    // Previews (PD140-PD143): options validated at startup, the ffmpeg renderer and the uploader.
    builder.Services.AddPreviews(builder.Configuration);
    // Preview worker by default (Preview:Worker:Mode, PD143); the dev seam on an allow-list (Development + test environment
    // only) or not-configured stays the fallback and the Off mode (F12).
    builder.Services.AddAudioProcessing(builder.Configuration, builder.Environment);
    // AI detection (AI detection prompt 2026-11-28): the fake detector on the test environment only; SH Labs when its
    // key is set; otherwise not-configured, and scans wait as pending.
    builder.Services.AddAiDetection(builder.Configuration, builder.Environment);

    Assembly applicationAssembly = typeof(ValidationBehavior<,>).Assembly;
    builder.Services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(applicationAssembly));
    builder.Services.AddValidatorsFromAssembly(applicationAssembly);
    builder.Services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
    builder.Services.AddTransient(typeof(IPipelineBehavior<,>), typeof(PlanLimitBehavior<,>));
    builder.Services.AddTransient(typeof(IPipelineBehavior<,>), typeof(AuditLogBehavior<,>));

    builder.Services.AddApiAuthentication(builder.Configuration);
    builder.Services.AddApiAuthorization();
    builder.Services.AddApiOpenTelemetry(builder.Configuration);
    // Risk-areas P7.4: the audio cost gauge joins the existing Prometheus export (additive; the telemetry setup is unchanged).
    // AddOpenTelemetry() may be called again: it configures the same MeterProvider the setup above built.
    builder.Services.AddOpenTelemetry().WithMetrics(m => m.AddMeter(SynthCrate.Infrastructure.Jobs.AudioCostMetrics.MeterName));
    builder.Services.AddApiCors(builder.Configuration, builder.Environment);
    builder.Services.AddApiRateLimiting();

    Microsoft.Extensions.DependencyInjection.IHealthChecksBuilder healthChecksBuilder = builder.Services.AddHealthChecks()
        .AddCheck<RedisHealthCheck>("redis", tags: ["ready"])
        .AddCheck<DatabaseHealthCheck>("database", tags: ["ready"])
        .AddCheck<PlayRetentionHealthCheck>("play-retention", tags: ["config"]);

    // Skip registering the Stripe check entirely when no key is configured, rather than
    // letting it report Unhealthy — Cash deposits are a fully independent code path, so an
    // unconfigured Stripe key should not block pod readiness / the whole deployment.
    // Tagged "external", NOT "ready" (2026-10-23): readiness gates whether a pod gets traffic, so it
    // checks only this app's own dependencies (database, Redis). A Stripe call on every 5-second probe
    // made a Stripe slowdown or outage take every API pod out of service (only platform billing uses
    // Stripe), and its network round-trip could exceed the probe timeout. It still shows on /health.
    if (!string.IsNullOrWhiteSpace(builder.Configuration["Stripe:SecretKey"]))
        healthChecksBuilder.AddCheck<StripeHealthCheck>("stripe", tags: ["external"]);

    WebApplication app = builder.Build();

    // Dormant-module switches (Features:<Module>:Enabled, all off by default): see FeatureSwitchExtensions.
    FeatureSwitchOptions featureSwitches = FeatureSwitchOptions.From(builder.Configuration);

    // Refuses to start with per-pod Data Protection keys (see DataProtectionExtensions).
    DataProtectionExtensions.EnsureSharedKeyRepository(app.Services);

    // D51 (AC1): Development and the test environment only; everywhere else a missing key stopped the app above.
    if (app.Services.GetRequiredService<SynthCrate.Application.Account.AccountActionLinkKey>().Ephemeral)
        app.Logger.LogWarning(AccountActionLinkRegistration.EphemeralKeyWarning);

    // Gated behind Migrations:ApplyOnStartup (default true, so local dotnet run / docker
    // compose behavior is unchanged) — with 2+ K8s replicas rolling out simultaneously,
    // every pod running MigrateAsync() unguarded races on the same migration history table.
    // Production sets this to false and runs exactly one migration via a dedicated K8s Job
    // (k8s/base/migration-job.yaml) before the API Deployment rolls out.
    //
    // Reused below for Hangfire's recurring-job registration too: runs once, via the
    // migration Job only, never in an API replica — kept even though the schema itself no
    // longer races (see Migrations/20260904203339_AddHangfireSchema.cs and
    // MySqlStorageOptions.PrepareSchemaIfNecessary = false: Hangfire.MySqlStorage's own
    // lazy table-creation, with no cross-process locking, is disabled entirely now).
    // Original diagnosis from this cluster's first production deploy was incomplete — it
    // looked like a pure multi-replica race (two API replicas calling
    // IRecurringJobManager.AddOrUpdate concurrently, one process's "tables already exist"
    // check short-circuiting before another finished), but a single replica, zero
    // concurrency, hit the exact same missing-hangfire_DistributedLock failure on every
    // retry — the real cause was the library's own Install.sql defining that table with no
    // primary key at all, which DigitalOcean Managed MySQL's default
    // sql_require_primary_key=ON rejects deterministically. Found 2026-09-04; see that
    // migration's doc comment for the full story.
    bool isOneTimeSetupRun = builder.Configuration.GetValue("Migrations:ApplyOnStartup", defaultValue: true);

    if (isOneTimeSetupRun)
    {
        using IServiceScope migrationScope = app.Services.CreateScope();
        AppDbContext migDb = migrationScope.ServiceProvider.GetRequiredService<AppDbContext>();
        await migDb.Database.MigrateAsync();
    }

    await SeedRolesAsync(app);

    // Unconditional in every environment, including production — creates the platform's
    // first admin account exactly once, self-guarded on Bootstrap:AdminEmail/AdminPassword
    // being configured AND no admin already existing. See AdminBootstrapper's own doc comment.
    await AdminBootstrapper.RunAsync(app.Services, app.Configuration);

    // Unconditional, unlike the rest of DataSeeder below — Free/Starter/Growth/Premium/Pro
    // are baseline product data every environment needs, not demo data.
    // RegisterSoloArtistCommand hard-depends on a Plan named "Free" existing; bundling this
    // reconciler behind Seeding:Enabled (never true in production) left every real database
    // with zero Plan rows and solo-artist registration permanently 500ing — found 2026-09-04.
    using (IServiceScope planScope = app.Services.CreateScope())
    {
        IAppDbContext planDb = planScope.ServiceProvider.GetRequiredService<IAppDbContext>();
        Microsoft.Extensions.Logging.ILogger planLogger =
            planScope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DataSeeder");
        await DataSeeder.ReconcileCoreTiersAsync(planDb, planLogger);
    }

    // DataSeeder upserts demo accounts with known passwords (Password123) and, on a
    // fresh database, whole fake studios/subscriptions/appointments — must never run
    // against a real production database. Opt-in via config, not IsDevelopment(), so
    // a staging environment can still enable it without matching "Development".
    if (builder.Configuration.GetValue<bool>("Seeding:Enabled"))
        await DataSeeder.SeedAsync(app.Services);

    // Self-guarded: only provisions Stripe objects when Stripe:SecretKey is a
    // sk_test_ key, so it's inert against a live production key regardless of
    // Seeding:Enabled.
    await StripeDemoSeeder.SeedAsync(app.Services, app.Configuration);

    if (isOneTimeSetupRun)
    {
        using IServiceScope jobScope = app.Services.CreateScope();
        IRecurringJobManager recurringJobs = jobScope.ServiceProvider.GetRequiredService<IRecurringJobManager>();
        recurringJobs.AddOrUpdate<TrafficRollupJob>(
            "traffic-rollup",
            j => j.RunAsync(CancellationToken.None),
            Cron.Daily(hour: 2, minute: 30));

        // Report-only by default; OrphanedObjectSweep:Mode=Quarantine moves unreferenced objects to _quarantine/
        // and never hard-deletes (Phase 3, docs/infra/orphan-quarantine-runbook.md). Set it only after the lock rule.
        recurringJobs.AddOrUpdate<OrphanedObjectSweepJob>(
            "orphaned-object-sweep",
            j => j.RunAsync(CancellationToken.None),
            Cron.Daily(hour: 5, minute: 30));

        // Risk-areas P3.1: abandoned audio uploads (audio/incoming/ older than 24 hours) are deleted hourly.
        recurringJobs.AddOrUpdate<IncomingAudioCleanupJob>(
            "incoming-audio-cleanup",
            j => j.RunAsync(CancellationToken.None),
            Cron.Hourly(minute: 15));

        // Risk-areas P4: the play fraud sweep every two minutes, aggregates hourly, charts daily (after aggregation),
        // and the play-event retention purge daily (a no-op that says so while Retention:PlayEventDays is unset, F1).
        recurringJobs.AddOrUpdate<PlayFraudSweepJob>(
            "play-fraud-sweep",
            j => j.RunAsync(CancellationToken.None),
            "*/2 * * * *");
        recurringJobs.AddOrUpdate<PlayAggregationJob>(
            "play-aggregation",
            j => j.RunAsync(CancellationToken.None),
            Cron.Hourly(minute: 5));
        recurringJobs.AddOrUpdate<ChartComputeJob>(
            "chart-compute",
            j => j.RunAsync(CancellationToken.None),
            Cron.Daily(hour: 3, minute: 15));
        // Risk-areas P6.5: every sitemap shard daily; takedowns enqueue their affected types at once.
        recurringJobs.AddOrUpdate<SitemapRegenerationJob>(
            "sitemap-regeneration",
            j => j.RunAsync(null, CancellationToken.None),
            Cron.Daily(hour: 4, minute: 45));
        // Risk-areas P7.4: the audio cost guardrail, daily. It only reports; it never pauses anything.
        recurringJobs.AddOrUpdate<AudioCostBudgetJob>(
            "audio-cost-budget",
            j => j.RunAsync(CancellationToken.None),
            Cron.Daily(hour: 5, minute: 0));
        // D19 DL3: the audio of tracks deleted more than CatalogDelete:RestoreDays (30) days ago is removed daily.
        recurringJobs.AddOrUpdate<DeletedCatalogPurgeJob>(
            "deleted-catalog-purge",
            j => j.RunAsync(CancellationToken.None),
            Cron.Daily(hour: 4, minute: 30));
        // PD154: tracks that have an original but no preview get one, Preview:BackfillBatchSize (25) a day, newest first.
        recurringJobs.AddOrUpdate<PreviewBackfillJob>(
            "preview-backfill",
            j => j.RunAsync(CancellationToken.None),
            Cron.Daily(hour: 3, minute: 50));
        // PD140: preview objects no track points at (a failed attach, a replaced clip) are removed daily, after 24 hours.
        recurringJobs.AddOrUpdate<PreviewOrphanCleanupJob>(
            "preview-orphan-cleanup",
            j => j.RunAsync(CancellationToken.None),
            Cron.Daily(hour: 4, minute: 40));
        recurringJobs.AddOrUpdate<PlayEventRetentionPurgeJob>(
            "play-event-retention-purge",
            j => j.RunAsync(CancellationToken.None),
            Cron.Daily(hour: 4, minute: 15));

        // AI detection (overnight-prompt-ai-detection-2026-11-28 P2): the dispatcher drains pending scans every minute
        // under the vendor quota; the sweep queues the periodic catalog rescan daily. Both gated by AiDetection:Enabled.
        recurringJobs.AddOrUpdate<AiDetectionDispatchJob>(
            "ai-detection-dispatch",
            j => j.RunAsync(CancellationToken.None),
            Cron.Minutely());
        recurringJobs.AddOrUpdate<AiDetectionRescanSweepJob>(
            "ai-detection-rescan-sweep",
            j => j.RunAsync(CancellationToken.None),
            Cron.Daily(hour: 3, minute: 45));

        // D68: rows of sessions that ended or expired more than Sessions:KeepEndedDays (30) days ago are deleted daily.
        recurringJobs.AddOrUpdate<UserSessionCleanupJob>(
            "user-session-cleanup",
            j => j.RunAsync(CancellationToken.None),
            Cron.Daily(hour: 5, minute: 15));

        recurringJobs.AddOrUpdate<R2ExportJob>(
            "r2-export",
            j => j.RunAsync(CancellationToken.None),
            Cron.Daily(hour: 6)); // staggered after orphaned-object-sweep (5:30am)

        // The dormant modules' jobs (billing reminders and storage reconciliation; the POK Vault check and the lek
        // rate fetch) run only when their Features switch is on, and are removed when it is off (extraction P4).
        recurringJobs.RegisterDormantJobs(featureSwitches);
    }

    // k8s/base/migration-job.yaml runs this exact image as a one-off Job (restartPolicy:
    // Never) expecting the container to exit 0 once the block above finishes — but nothing
    // above this point ever did that. Every code path below runs app.Run(), which blocks
    // forever, so a migration Job that boots cleanly never completes; `kubectl wait
    // --for=condition=complete` just times out. The only reason this looked like it worked in
    // the past was almost certainly a startup exception being caught by this file's own
    // top-level try/catch (below), logged as Fatal, and then falling off the end of Program.cs
    // with a real exit code of 0 anyway — an accidental "success" that never actually proved
    // migrations/seeding ran, is indistinguishable from a genuinely completed Job, and stops
    // looking accidental the moment startup succeeds cleanly, as it does now. Found 2026-09-04
    // when a real migration hung a live production deploy. Migrations__ExitAfterMigrate is set
    // only by migration-job.yaml, never by the API Deployment's own ConfigMap.
    if (builder.Configuration.GetValue<bool>("Migrations:ExitAfterMigrate"))
    {
        Log.Information("Migration Job: setup complete, exiting.");
        return;
    }

    // Without a configured TrustedProxyCidr, the .NET runtime's own forwarded-headers hardening
    // (see ForwardedHeadersOptionsBuilder) ignores X-Forwarded-For entirely, so the API sees only
    // the K3s/Nginx ingress IP and every client shares one rate-limit bucket. Setting
    // ForwardedHeaders:TrustedProxyCidr to the ingress CIDR in production fixes that while still
    // rejecting a spoofed header from any untrusted direct client.
    app.UseForwardedHeaders(ForwardedHeadersOptionsBuilder.BuildForwardedHeadersOptions(
        app.Configuration, app.Logger));

    app.UseMiddleware<RequestIdMiddleware>();
    app.UseSerilogRequestLogging(options =>
        options.EnrichDiagnosticContext = RequestLoggingEnrichment.Enrich);
    app.UseMiddleware<ExceptionMiddleware>();
    app.UseCors();
    // UseRateLimiter must come after UseAuthentication: the "billing" policy (Phase 7 of the
    // 2026-07-26 security remediation) partitions by the caller's user-id claim, which isn't
    // populated on HttpContext.User until authentication middleware runs — verified empirically,
    // since the "auth"/"public-write"/"public-read" policies (IP-keyed, unaffected by this order)
    // predate that requirement. Moving it does not change those three policies' behavior.
    app.UseAuthentication();
    app.UseRateLimiter();
    app.UseAuthorization();

    app.UseHangfireDashboard(
        builder.Configuration["Hangfire:DashboardPath"] ?? "/hangfire",
        new DashboardOptions { Authorization = [new HangfireDashboardAuthFilter(builder.Configuration)] });

    // D68: a hub connection ends with the access token it was opened with, so an ended session can't keep listening.
    // The web client then renews the token and connects again (createHubConnection.ts).
    static void CloseWithTheToken(Microsoft.AspNetCore.Http.Connections.HttpConnectionDispatcherOptions options) =>
        options.CloseOnAuthenticationExpiration = true;
    app.MapHub<ScheduleHub>("/hubs/schedule", CloseWithTheToken);
    app.MapHub<NotificationHub>("/hubs/notification", CloseWithTheToken);
    app.MapHub<SupportHub>("/hubs/support", CloseWithTheToken);
    app.MapHub<TrafficHub>("/hubs/traffic", CloseWithTheToken);
    app.MapHealthChecks("/health");
    app.MapHealthChecks("/health/live", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
    {
        Predicate = _ => false
    });
    app.MapHealthChecks("/health/ready", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
    {
        Predicate = check => check.Tags.Contains("ready"),
    });
    app.MapPrometheusScrapingEndpoint();

    app.MapPublicEndpoints();
    app.MapAuthEndpoints();
    app.MapArtistEndpoints();
    app.MapSocialEndpoints();
    app.MapSocialCallbackEndpoint();
    app.MapPlanEndpoints();
    app.MapNotificationEndpoints();
    app.MapFileEndpoints();
    app.MapPlatformEndpoints();
    // Dormant modules behind Features:<Module>:Enabled, all off by default (extraction P4, architecture.md).
    app.MapDormantModules(featureSwitches);
    app.MapFeedbackEndpoints();
    app.MapHelpEndpoints();
    app.MapModerationEndpoints();
    app.MapCreatorCatalogEndpoints();
    app.MapCatalogEndpoints();
    app.MapAiDetectionEndpoints();
    app.MapPlayEndpoints();
    app.MapPreviewEndpoints();
    app.MapSeoEndpoints();
    app.MapAudioCostEndpoints();
    app.MapAccountEndpoints();
    app.MapSecurityEndpoints();

    // Local dev sign-in (2026-11-29): Development environment AND DevAuth:Enabled only; never mapped anywhere else.
    if (DevAuthEndpoints.IsAllowed(app.Environment, app.Configuration))
    {
        app.MapDevAuthEndpoints();
        app.Logger.LogWarning("Dev sign-in is mapped (Development, {ConfigKey}=true): local use only", DevAuthEndpoints.ConfigKey);
    }
    else if (app.Configuration.GetValue<bool>(DevAuthEndpoints.ConfigKey))
    {
        app.Logger.LogWarning("{ConfigKey} is ignored outside the Development environment", DevAuthEndpoints.ConfigKey);
    }

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "Application startup failed");
    // Non-zero, or the migration Job "completes" after a failed setup and CD carries on: on staging
    // the recurring-job registration timed out on every deploy from 26 to 28 Oct while CD stayed green.
    Environment.ExitCode = 1;
}
finally
{
    Log.CloseAndFlush();
}

static async Task SeedRolesAsync(WebApplication app)
{
    using IServiceScope scope = app.Services.CreateScope();
    RoleManager<IdentityRole> roleManager =
        scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();

    foreach (string role in new[] { "listener", "creator", "label_manager", "admin" })
    {
        if (!await roleManager.RoleExistsAsync(role))
            await roleManager.CreateAsync(new IdentityRole(role));
    }
}

public partial class Program { }
