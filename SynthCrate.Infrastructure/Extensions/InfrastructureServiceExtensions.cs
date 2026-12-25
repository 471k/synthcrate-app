using Amazon.Runtime;
using Amazon.S3;
using Hangfire;
using Hangfire.MySql;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using MySqlConnector;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Jobs;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Services;
using SynthCrate.Infrastructure.Services.ExchangeRates;
using SynthCrate.Infrastructure.Services.MailKit;
using SynthCrate.Infrastructure.Services.Pok;
using SynthCrate.Infrastructure.Services.Marketing;
using SynthCrate.Infrastructure.Services.Social;
using Resend;
using StackExchange.Redis;
using Twilio;

namespace SynthCrate.Infrastructure.Extensions;

public static class InfrastructureServiceExtensions
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default")!;

        services.AddScoped<SubscriptionCacheInvalidationInterceptor>();
        services.AddDbContext<AppDbContext>((sp, options) =>
            options.UseMySql(
                connectionString,
                DatabaseServerVersion.MySql,
                mysql => mysql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName))
            .AddInterceptors(sp.GetRequiredService<SubscriptionCacheInvalidationInterceptor>()));
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());

        // IAppDbContextFactory hands out independent IAppDbContext instances for code that needs
        // to run several queries concurrently (a single DbContext can't serve overlapping
        // operations — see GetTrafficBreakdownQuery). EF Core's own IDbContextFactory<T> can't be
        // used here: it resolves against the root provider, so it can't inject AppDbContext's
        // scoped constructor dependencies (the interceptor above) — confirmed via
        // a real startup failure, not a theoretical concern. AppDbContextRuntimeFactory instead
        // opens a genuine new DI scope per call via IServiceScopeFactory, so AppDbContext gets
        // built exactly like it is for a normal HTTP request.
        services.AddSingleton<IAppDbContextFactory, AppDbContextRuntimeFactory>();

        services.AddIdentityCore<IdentityUser>(options =>
        {
            options.Password.RequireDigit = true;
            options.Password.RequiredLength = 8;
            options.Password.RequireNonAlphanumeric = false;
            options.Lockout.MaxFailedAccessAttempts = 5;
        })
        .AddRoles<IdentityRole>()
        .AddEntityFrameworkStores<AppDbContext>()
        .AddDefaultTokenProviders();

        // Default token lifespan is 1 day; tighten to 1 hour for password-reset and
        // email-confirmation links (both use the "Default" provider). A user whose
        // verification link expires can request a new one via /auth/resend-verification.
        services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromHours(1));
        services.AddSharedDataProtection();

        var redisConnectionString = configuration["Redis:ConnectionString"]!;
        services.AddStackExchangeRedisCache(options =>
            options.Configuration = redisConnectionString + ",abortConnect=false");
        services.AddSingleton<IConnectionMultiplexer>(
            ConnectionMultiplexer.Connect(redisConnectionString + ",abortConnect=false"));

        string hangfireConnectionString = BuildHangfireConnectionString(connectionString);

        services.AddHangfire((serviceProvider, config) => config
            .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
            .UseSimpleAssemblyNameTypeSerializer()
            .UseRecommendedSerializerSettings()
            .UseStorage(new MySqlStorage(hangfireConnectionString, new MySqlStorageOptions
            {
                TablesPrefix = "hangfire_",
                // Hangfire.MySqlStorage 2.0.3's own installer defines hangfire_DistributedLock
                // with NO primary key at all — DigitalOcean Managed MySQL enforces
                // sql_require_primary_key=ON by default (most local/CI MySQL doesn't), which
                // rejects that exact CREATE TABLE deterministically, every time, leaving the
                // schema permanently stuck 3 tables short. Invisible to any test suite whose
                // MySQL uses default settings. The corrected schema (a real migration, not this
                // library) now owns table creation — see
                // Migrations/20260904210000_AddHangfireSchema.cs. Found and fixed 2026-09-04.
                PrepareSchemaIfNecessary = false
            }))
            .UseFilter(new HangfireJobOutcomeLogFilter(
                serviceProvider.GetRequiredService<ILogger<HangfireJobOutcomeLogFilter>>())));
        services.AddHangfireServer();

        // Redis backplane: production runs two API replicas, so a hub message sent from one pod
        // (a chat message, a notification, a live-traffic snapshot) must also reach the clients
        // whose connections live on the other pod. Without it those messages silently never
        // arrive. The backplane only distributes messages between servers — it does NOT make
        // negotiate + connect land on the same pod; the frontend avoids that by connecting over
        // WebSockets with skipNegotiation (see frontend/src/shared/signalr/createHubConnection.ts).
        // The prefix keeps SignalR's channels apart from any other pub/sub use of the same Redis.
        // ConnectionFactory waits (max 5 s) for the connection before the backplane subscribes — see
        // RedisConnectionWait for the pod-start race this closes ("Not connected to Redis." on every deploy).
        services.AddSignalR()
            .AddStackExchangeRedis(redisConnectionString + ",abortConnect=false", options =>
            {
                options.Configuration.ChannelPrefix = RedisChannel.Literal("synthcrate:signalr");
                options.ConnectionFactory = async writer =>
                {
                    IConnectionMultiplexer connection = await ConnectionMultiplexer.ConnectAsync(options.Configuration, writer);
                    await RedisConnectionWait.WaitUntilConnectedAsync(
                        connection, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(250));
                    return connection;
                };
            });

        // Stripe.net stays for Flow B (billing/subscriptions) only. The Flow-A payment-intent /
        // refund services were removed with the deleted Stripe aggregator payment service.
        Stripe.StripeConfiguration.ApiKey = configuration["Stripe:SecretKey"]!;
        services.AddSingleton<Stripe.CustomerService>();
        services.AddSingleton<Stripe.SubscriptionService>();
        services.AddSingleton<Stripe.SubscriptionScheduleService>();
        services.AddSingleton<Stripe.Checkout.SessionService>();
        services.AddSingleton<Stripe.BillingPortal.SessionService>();
        services.AddSingleton<Stripe.CouponService>();
        services.AddSingleton<Stripe.BalanceService>();
        services.AddSingleton<Stripe.PriceService>();
        services.AddSingleton<Stripe.CustomerBalanceTransactionService>();
        services.AddSingleton<Stripe.RefundService>();
        services.AddSingleton<Stripe.InvoiceService>();

        TwilioClient.Init(
            configuration["Twilio:AccountSid"]!,
            configuration["Twilio:AuthToken"]!);

        // Options-lambda overload, not the string overload — the latter throws eagerly on an
        // empty API key, which would crash startup in any environment where Resend isn't yet
        // configured (matches Stripe/Twilio here, which also don't validate at startup).
        services.AddResend(options => options.ApiToken = configuration["Resend:ApiKey"] ?? "");

        services.Configure<R2Options>(configuration.GetSection(R2Options.Section));
        R2Options r2Opts = configuration.GetSection(R2Options.Section).Get<R2Options>()!;
        if (!string.IsNullOrEmpty(r2Opts.AccountId))
        {
            AmazonS3Config s3Config = CreateR2S3Config(r2Opts.AccountId);
            services.AddSingleton<IAmazonS3>(
                new AmazonS3Client(new BasicAWSCredentials(r2Opts.AccessKeyId, r2Opts.SecretAccessKey), s3Config));
            services.AddSingleton<IR2Service, R2Service>();

            // Deliberately a SEPARATE credential from the primary IAmazonS3 above — see
            // R2Options.BackupAccessKeyId's comment for why (R2ExportService downloads via the
            // primary client and uploads via this one, so a misconfigured/compromised backup
            // token can never touch the app's actual production storage path).
            services.AddKeyedSingleton<IAmazonS3>("r2-backup",
                new AmazonS3Client(new BasicAWSCredentials(r2Opts.BackupAccessKeyId, r2Opts.BackupSecretAccessKey), s3Config));
            services.AddSingleton<IR2ExportService, R2ExportService>();
        }
        else
        {
            services.AddSingleton<IR2Service, NullR2Service>();
            services.AddSingleton<IR2ExportService, NullR2ExportService>();
        }
        services.AddTransient<R2ExportJob>();

        services.AddTransient<StoredObjectReferenceReader>();
        services.Configure<OrphanedObjectSweepOptions>(configuration.GetSection(OrphanedObjectSweepOptions.Section));
        services.AddTransient<OrphanedObjectSweepJob>();

        // Secrets backend (Vault by default — see docs/infra/ADR-0002-secrets-management.md).
        // Real VaultClient construction is deferred to first use via LazyVaultClient — its
        // constructor validates Vault:Address eagerly and throws on an empty/invalid URI, which
        // would otherwise crash DI resolution (not just "fails closed at use time") in any
        // environment where Vault isn't configured, since PokPaymentProvider resolves
        // ISecretsProvider in its own constructor. Real consumer: ConnectPokAccountCommand writes
        // here, PokPaymentProvider reads here (ADR-0001 per-tenant POK credentials).
        // IVaultClient is its own registration so VaultSecretsProvider can be unit-tested against
        // a substitute client instead of a real Vault server.
        services.Configure<VaultOptions>(configuration.GetSection(VaultOptions.Section));
        services.AddSingleton<VaultSharp.IVaultClient, LazyVaultClient>();
        services.AddSingleton<ISecretsProvider, VaultSecretsProvider>();

        services.AddHttpContextAccessor();
        services.AddScoped<IDormantStudioContext, DormantStudioContext>();
        services.AddScoped<ICurrentUser, CurrentUserService>();
        services.AddScoped<IIdentityService, IdentityService>();
        // Sign-in sessions (D68): rows in user_sessions, ended ones marked in Redis while an access token could still work.
        services.AddOptions<SynthCrate.Application.Auth.Sessions.SessionOptions>()
            .Bind(configuration.GetSection(SynthCrate.Application.Auth.Sessions.SessionOptions.SectionName))
            .Validate(o => o.KeepEndedDays is >= 1 and <= 365, "Sessions:KeepEndedDays must be between 1 and 365.")
            .ValidateOnStart();
        services.AddScoped<IClientDevice, HttpClientDevice>();
        services.AddSingleton<IEndedSessionMarks, RedisEndedSessionMarks>();
        services.AddScoped<IUserSessionService, UserSessionService>();
        services.AddScoped<SynthCrate.Application.Account.AccountNotices>();
        services.AddOptions<SynthCrate.Application.Auth.SignIn.SignInAttemptOptions>()
            .Bind(configuration.GetSection(SynthCrate.Application.Auth.SignIn.SignInAttemptOptions.SectionName));
        services.AddScoped<IClientAddress, HttpClientAddress>();
        services.AddScoped<SynthCrate.Application.Auth.SignIn.ISignInAttempts, SynthCrate.Application.Auth.SignIn.SignInAttempts>();
        services.AddScoped<IRealtimeNotifier, RealtimeNotifier>();
        services.AddScoped<IJobScheduler, JobScheduler>();
        // Flow A card provider: POK (ADR-0001). Per-studio credentials, resolved inside the
        // provider — a studio with none connected gets PaymentProviderNotConnectedException, not
        // NullPaymentProvider (kept only as a standalone class for tests/seeder compilation).
        services.Configure<PokOptions>(configuration.GetSection(PokOptions.Section));
        services.Configure<CardDepositOptions>(configuration.GetSection(CardDepositOptions.Section));
        services.AddPokHttpClient();
        services.AddScoped<PokAuthClient>();
        services.AddScoped<IPokCredentialVerifier, PokCredentialVerifier>();
        services.AddScoped<IPaymentProvider, PokPaymentProvider>();
        services.AddScoped<IPokCardTokenService, PokCardTokenService>();
        services.AddScoped<IStripeBillingService, StripeBillingService>();
        services.AddScoped<IStripeDiscountService, StripeDiscountService>();
        services.AddScoped<IReferralRewardService, ReferralRewardService>();

        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<ISubscriptionAccessService, SubscriptionAccessService>();
        services.AddScoped<IPlanLimitService, PlanLimitService>();
        // Upload limits and rules (risk-areas P3); every value is a placeholder (F5), defaults in UploadOptions.
        services.Configure<SynthCrate.Application.Uploads.UploadOptions>(configuration.GetSection(SynthCrate.Application.Uploads.UploadOptions.SectionName));
        services.Configure<SynthCrate.Application.Catalog.Delete.CatalogDeleteOptions>(configuration.GetSection(SynthCrate.Application.Catalog.Delete.CatalogDeleteOptions.SectionName));
        // Profile photo and header image limits (D16 CP4); default 5 MiB per image.
        services.Configure<SynthCrate.Application.Artists.Images.ProfileImageOptions>(
            configuration.GetSection(SynthCrate.Application.Artists.Images.ProfileImageOptions.SectionName));
        services.Configure<SynthCrate.Application.Catalog.Covers.ReleaseCoverOptions>(
            configuration.GetSection(SynthCrate.Application.Catalog.Covers.ReleaseCoverOptions.SectionName));
        // AI music detection (AI detection prompt 2026-11-28): on by default (AD3); thresholds are placeholders (O4),
        // limits default to SH Labs' free plan (O1); the key comes from AiDetection__ShLabs__ApiKey or Vault only.
        services.AddOptions<SynthCrate.Application.AiDetection.AiDetectionOptions>()
            .Bind(configuration.GetSection(SynthCrate.Application.AiDetection.AiDetectionOptions.SectionName))
            .Validate(o => o.RescanIntervalDays is >= 1 and <= 365, "AiDetection:RescanIntervalDays must be between 1 and 365.")
            .Validate(o => o.ChunkAiThreshold is >= 0 and <= 100, "AiDetection:ChunkAiThreshold must be between 0 and 100.")
            .Validate(o => o.MaxAttempts >= 1, "AiDetection:MaxAttempts must be at least 1.");

        // Play counting and charts (risk-areas P4). Ingestion is off by default; the token key and hash pepper come from
        // the environment or Vault only (Plays__TokenKey, Plays__HashPepper). Thresholds are placeholders (F7, F8).
        services.Configure<SynthCrate.Application.Plays.PlayOptions>(configuration.GetSection(SynthCrate.Application.Plays.PlayOptions.SectionName));
        services.Configure<SynthCrate.Application.Plays.ChartOptions>(configuration.GetSection(SynthCrate.Application.Plays.ChartOptions.SectionName));
        services.Configure<SynthCrate.Application.Plays.RetentionOptions>(configuration.GetSection(SynthCrate.Application.Plays.RetentionOptions.SectionName));
        services.AddScoped<IPlayClientContext, HttpPlayClientContext>();
        services.AddSingleton<IPlayTokenReplayStore, RedisPlayTokenReplayStore>();
        services.AddScoped<SynthCrate.Application.Plays.PlayFraudSweeper>();
        services.AddScoped<SynthCrate.Application.Plays.PlayAggregator>();
        services.AddScoped<SynthCrate.Application.Plays.PlayRetentionPurger>();
        services.AddScoped<SynthCrate.Application.Charts.ChartComputer>();

        // Email preview links (D32, PD49): the signing key comes from the environment or Vault only
        // (NotificationPreview__LinkKey, base64, 32+ bytes); single use through Redis.
        services.Configure<SynthCrate.Application.Notifications.NotificationPreviewOptions>(
            configuration.GetSection(SynthCrate.Application.Notifications.NotificationPreviewOptions.SectionName));
        services.AddSingleton<INotificationPreviewReplayStore, RedisNotificationPreviewReplayStore>();

        // Moderation (risk-areas P5). Signals' thresholds are unset by default (F14); AutoSuspend has no code path.
        services.Configure<SynthCrate.Application.Moderation.ModerationOptions>(configuration.GetSection(SynthCrate.Application.Moderation.ModerationOptions.SectionName));
        services.AddScoped<SynthCrate.Application.Catalog.ICatalogCache, DistributedCatalogCache>();
        // D53 (DS3): catalog search's MySQL full-text match.
        services.AddScoped<SynthCrate.Application.Catalog.Search.ICatalogTextMatch, CatalogTextMatch>();
        services.AddScoped<SynthCrate.Application.Moderation.ModerationPropagation>();
        // D19 DL6: the same side effects for the delete flow and restores.
        services.AddScoped<SynthCrate.Application.Catalog.CatalogChangeEffects>();
        services.AddScoped<SynthCrate.Application.Moderation.ModerationNotifier>();
        services.AddScoped<SynthCrate.Application.Moderation.ModerationSignals>();

        // SEO (risk-areas P6): payloads, crawler shell, sitemaps. Thresholds are placeholders.
        services.Configure<SynthCrate.Application.Seo.SeoOptions>(configuration.GetSection(SynthCrate.Application.Seo.SeoOptions.SectionName));
        services.AddScoped<SynthCrate.Application.Seo.SeoPayloadBuilder>();
        services.AddScoped<SynthCrate.Application.Seo.SitemapBuilder>();

        // Audio cost estimates (risk-areas P7): rates from configuration; no budget by default (F6).
        services.Configure<SynthCrate.Application.AudioCost.AudioCostOptions>(configuration.GetSection(SynthCrate.Application.AudioCost.AudioCostOptions.SectionName));
        services.AddSingleton<AudioCostMetrics>();
        services.AddSingleton<IEmailRenderer, EmailRenderer>();
        services.AddSingleton<IAppSettings, AppSettings>();

        services.Configure<TokenEncryptionOptions>(configuration.GetSection(TokenEncryptionOptions.Section));
        services.AddSingleton<ITokenEncryptor, AesTokenEncryptor>();

        // Social verification (TikTok/Facebook/X/YouTube) — config-gated, see
        // ISocialOAuthProvider.IsConfigured. Instagram's provider and checker were removed with
        // the Instagram sync they depended on (extraction, 2026-11-25).
        services.Configure<SocialSigningOptions>(configuration.GetSection(SocialSigningOptions.Section));
        services.Configure<TikTokOptions>(configuration.GetSection(TikTokOptions.Section));
        services.Configure<FacebookOptions>(configuration.GetSection(FacebookOptions.Section));
        services.Configure<XOptions>(configuration.GetSection(XOptions.Section));
        services.Configure<YouTubeOptions>(configuration.GetSection(YouTubeOptions.Section));
        services.AddHttpClient("TikTok");
        services.AddHttpClient("Facebook");
        services.AddHttpClient("X");
        services.AddHttpClient("YouTube");
        services.AddSingleton<ISocialOAuthStateSigner, SocialOAuthStateSigner>();

        services.Configure<MarketingOptOutOptions>(configuration.GetSection(MarketingOptOutOptions.Section));
        services.AddSingleton<IMarketingOptOutSigner, MarketingOptOutSigner>();
        // Over the shared Data Protection key ring (AddSharedDataProtection); no key of its own.
        services.AddTransient<StorageReconciliationJob>();
        services.AddTransient<VaultHealthCheckJob>();
        // Polled every 5 minutes — no framework request logging, or it would log a line each run.
        services.AddHttpClient(VaultHealthCheckJob.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(5))
            .RemoveAllLoggers();

        // Bank of Albania EUR/ALL rate for the lek shown next to euro amounts (Albanian EUR studios).
        services.TryAddSingleton(TimeProvider.System);
        services.AddHttpClient(BankOfAlbaniaRateFetcher.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(15));
        services.AddTransient<BankOfAlbaniaRateFetcher>();
        services.AddScoped<IExchangeRateProvider, ExchangeRateProvider>();
        services.AddScoped<IReferenceAmountSnapshotter, ReferenceAmountSnapshotter>();
        services.AddTransient<ExchangeRateFetchJob>();


        services.AddScoped<ISocialOAuthProvider, TikTokSocialOAuthProvider>();
        services.AddScoped<ISocialOAuthProvider, FacebookSocialOAuthProvider>();
        services.AddScoped<ISocialOAuthProvider, XSocialOAuthProvider>();
        services.AddScoped<ISocialOAuthProvider, YouTubeSocialOAuthProvider>();
        services.AddScoped<ISocialOAuthProviderFactory, SocialOAuthProviderFactory>();

        services.AddScoped<ISocialBioChecker, TikTokBioChecker>();
        services.AddScoped<ISocialBioChecker, FacebookBioChecker>();
        services.AddScoped<ISocialBioChecker, XBioChecker>();
        services.AddScoped<ISocialBioChecker, YouTubeBioChecker>();
        services.AddScoped<ISocialBioCheckerFactory, SocialBioCheckerFactory>();

        services.Configure<GoogleOptions>(configuration.GetSection(GoogleOptions.Section));
        services.Configure<AppleOptions>(configuration.GetSection(AppleOptions.Section));
        services.AddHttpClient("OAuthJwks");
        services.AddScoped<IOAuthTokenValidator, OAuthTokenValidator>();

        // GeoIpService/UserAgentParserService are stateless wrappers over thread-safe underlying
        // readers/parsers (DatabaseReader, UAParser.Parser) — safe as singletons.
        services.AddSingleton<IGeoIpService, GeoIpService>();
        services.AddSingleton<IUserAgentParser, UserAgentParserService>();
        services.AddSingleton<ITrafficConnectionCounter, TrafficConnectionCounter>();
        services.AddScoped<ITrafficPresenceReader, TrafficPresenceService>();
        services.AddHostedService<TrafficBroadcastService>();

        return services;
    }

    // Hangfire's own connection only, never EF Core's:
    // - AllowUserVariables: Hangfire.MySqlStorage's dashboard (the Recurring Jobs page) uses a MySQL
    //   user variable (@rownum); MySqlConnector rejects that unless allowed, so the page returned 500.
    // - UseXaTransactions = false: Hangfire.MySqlStorage writes inside a TransactionScope, which
    //   MySqlConnector runs as an XA transaction by default. An XA transaction whose client goes away
    //   at the wrong moment stays on the server with its locks until an admin rolls it back by XID —
    //   which DigitalOcean's doadmin can't even list (no XA_RECOVER_ADMIN). Found 2026-10-28: one left
    //   by the 15 Oct migration Job held staging's hangfire_Set for 13 days, so every new recurring
    //   job and scheduled job insert there timed out. A plain transaction is rolled back by the server
    //   when its connection drops; Hangfire uses one connection per scope, so it needs nothing more.
    internal static string BuildHangfireConnectionString(string connectionString) =>
        new MySqlConnectionStringBuilder(connectionString)
        {
            AllowUserVariables = true,
            UseXaTransactions = false,
        }.ConnectionString;

    // AWSSDK.S3 4.x defaults both checksum settings to WHEN_SUPPORTED, which sends uploads as
    // STREAMING-AWS4-HMAC-SHA256-PAYLOAD-TRAILER. Cloudflare R2 does not implement that and
    // answers "not implemented" (found 2026-10-02: the monthly industry-report upload failed).
    // WHEN_REQUIRED restores the pre-4.x behaviour R2 supports.
    internal static AmazonS3Config CreateR2S3Config(string accountId) => new()
    {
        ServiceURL = $"https://{accountId}.r2.cloudflarestorage.com",
        ForcePathStyle = true,
        RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
        ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED
    };

    // POK puts the merchant id and full order ids in the request path
    // (/merchants/{merchantId}/sdk-orders/{orderId}/...), and IHttpClientFactory's default logging
    // handlers write every request URI at Information ("Sending HTTP request {HttpMethod} {Uri}") —
    // .NET only redacts the query string. Seen in the 2026-10-14 staging gate (C-17), so this client
    // gets no framework loggers; PokPaymentProvider logs its own order references (8-char prefixes).
    internal static IHttpClientBuilder AddPokHttpClient(this IServiceCollection services) =>
        services.AddHttpClient("Pok", client => client.Timeout = TimeSpan.FromSeconds(20))
            .RemoveAllLoggers();
}
