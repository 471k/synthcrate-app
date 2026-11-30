using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using SynthCrate.Application.AiDetection;
using SynthCrate.Domain.AiDetection;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Infrastructure.Services.AiDetection;

/// <summary>No vendor key: never called by the dispatcher, which leaves scans pending ("not configured").</summary>
public sealed class NotConfiguredAiMusicDetector : IAiMusicDetector
{
    public string Vendor => ShLabsAiMusicDetector.VendorName;
    public bool IsConfigured => false;

    public Task<AiDetectionOutcome> DetectAsync(Uri audioUrl, CancellationToken ct) =>
        Task.FromResult<AiDetectionOutcome>(new AiDetectionOutcome.PermanentFailure(AiScanFailureCodes.NotConfigured));
}

/// <summary>
/// The test double (Testing environment only, never Development, so local dev with a key hits the real API).
/// Deterministic: the result is derived from the track id in the presigned URL (<c>audio/original/{trackId}/…</c>).
/// Tests can replace <see cref="Behavior"/> to return a failure, and read <see cref="Calls"/>.
/// </summary>
public sealed partial class FakeAiMusicDetector : IAiMusicDetector
{
    private int _calls;

    public string Vendor => ShLabsAiMusicDetector.VendorName;
    public bool IsConfigured { get; set; } = true;
    public int Calls => _calls;

    /// <summary>Replaces the default deterministic result, e.g. with a 429 or a 400.</summary>
    public Func<Uri, AiDetectionOutcome>? Behavior { get; set; }

    public Task<AiDetectionOutcome> DetectAsync(Uri audioUrl, CancellationToken ct)
    {
        Interlocked.Increment(ref _calls);
        return Task.FromResult(Behavior?.Invoke(audioUrl) ?? DefaultFor(audioUrl));
    }

    /// <summary>Twelve windows; the track id's first byte decides how many score as AI, so each track is stable.</summary>
    public static AiDetectionOutcome DefaultFor(Uri audioUrl)
    {
        Match m = TrackIdPattern().Match(audioUrl.ToString());
        byte seed = m.Success && Guid.TryParse(m.Value, out Guid id) ? id.ToByteArray()[0] : (byte)0;
        int aiWindows = seed % 13;
        List<AiDetectionWindow> windows = Enumerable.Range(0, 12)
            .Select(i => new AiDetectionWindow(i * 10, i < aiWindows ? 90 : 10, i < aiWindows ? 80 : 5))
            .ToList();
        AiDetectionResult result = new("fake-1", "full", 120, null, aiWindows * 8, 95,
            aiWindows >= 6 ? AiScanPrediction.PureAi : AiScanPrediction.HumanMade, aiWindows >= 6 ? "Suno" : null,
            null, null, windows, "{\"fake\":true}", 499, 9999);
        return new AiDetectionOutcome.Success(result);
    }

    [GeneratedRegex("[0-9a-fA-F]{8}-?[0-9a-fA-F]{4}-?[0-9a-fA-F]{4}-?[0-9a-fA-F]{4}-?[0-9a-fA-F]{12}")]
    private static partial Regex TrackIdPattern();
}

/// <summary>
/// The quota in Redis (AI detection P1.9): <c>aidetect:min:{yyyyMMddHHmm}</c>, <c>aidetect:day:{yyyyMMdd}</c>,
/// <c>aidetect:month:{yyyyMM}</c> (UTC) with <c>INCR</c> + <c>EXPIRE</c>, <c>aidetect:pause-until</c> after a 429, and
/// <c>aidetect:vendor-usage</c> with the vendor's last reported remaining requests. A reservation that would pass a
/// limit is rolled back. The dispatcher runs one at a time (<c>DisableConcurrentExecution</c>), so the brief window
/// between increment and rollback cannot be raced by another dispatcher.
/// </summary>
public sealed class RedisAiDetectionQuota(IConnectionMultiplexer redis) : IAiDetectionQuota
{
    internal const string PauseKey = "aidetect:pause-until";
    internal const string VendorUsageKey = "aidetect:vendor-usage";

    internal static string MinuteKey(DateTime now) => $"aidetect:min:{now:yyyyMMddHHmm}";
    internal static string DayKey(DateTime now) => $"aidetect:day:{now:yyyyMMdd}";
    internal static string MonthKey(DateTime now) => $"aidetect:month:{now:yyyyMM}";

    public async Task<bool> TryReserveAsync(AiDetectionLimits limits, DateTime now, CancellationToken ct)
    {
        IDatabase db = redis.GetDatabase();
        if (await PausedUntilAsync(db, now) is not null) return false;

        (string Key, int Limit, TimeSpan Ttl)[] counters =
        [
            (MinuteKey(now), limits.PerMinute, TimeSpan.FromMinutes(2)),
            (DayKey(now), limits.PerDay, TimeSpan.FromDays(2)),
            (MonthKey(now), limits.PerMonth, TimeSpan.FromDays(32)),
        ];
        List<string> incremented = [];
        foreach ((string key, int limit, TimeSpan ttl) in counters)
        {
            long value = await db.StringIncrementAsync(key);
            incremented.Add(key);
            if (value == 1) await db.KeyExpireAsync(key, ttl);
            if (value > limit)
            {
                foreach (string k in incremented) await db.StringDecrementAsync(k);
                return false;
            }
        }
        return true;
    }

    public async Task PauseUntilAsync(DateTime until, DateTime now, CancellationToken ct)
    {
        TimeSpan ttl = until > now ? until - now : TimeSpan.FromSeconds(1);
        await redis.GetDatabase().StringSetAsync(PauseKey, until.ToString("O", CultureInfo.InvariantCulture), ttl);
    }

    public async Task RecordVendorUsageAsync(int? remainingDaily, int? remainingMonthly, CancellationToken ct)
    {
        if (remainingDaily is null && remainingMonthly is null) return;
        await redis.GetDatabase().StringSetAsync(VendorUsageKey, $"{remainingDaily?.ToString(CultureInfo.InvariantCulture)}|{remainingMonthly?.ToString(CultureInfo.InvariantCulture)}");
    }

    public async Task<AiDetectionQuotaSnapshot> GetSnapshotAsync(DateTime now, CancellationToken ct)
    {
        IDatabase db = redis.GetDatabase();
        int minute = await IntAsync(db, MinuteKey(now));
        int day = await IntAsync(db, DayKey(now));
        int month = await IntAsync(db, MonthKey(now));
        DateTime? paused = await PausedUntilAsync(db, now);
        RedisValue usage = await db.StringGetAsync(VendorUsageKey);
        int? remainingDaily = null, remainingMonthly = null;
        if (!usage.IsNullOrEmpty)
        {
            string[] parts = usage.ToString().Split('|');
            remainingDaily = int.TryParse(parts[0], CultureInfo.InvariantCulture, out int d) ? d : null;
            remainingMonthly = parts.Length > 1 && int.TryParse(parts[1], CultureInfo.InvariantCulture, out int m) ? m : null;
        }
        return new AiDetectionQuotaSnapshot(minute, day, month, paused, remainingDaily, remainingMonthly);
    }

    private static async Task<int> IntAsync(IDatabase db, string key)
    {
        RedisValue value = await db.StringGetAsync(key);
        return value.IsNull ? 0 : (int)(long)value;
    }

    private static async Task<DateTime?> PausedUntilAsync(IDatabase db, DateTime now)
    {
        RedisValue value = await db.StringGetAsync(PauseKey);
        if (value.IsNull) return null;
        if (!DateTime.TryParse(value.ToString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime until)) return null;
        return until > now ? until : null;
    }
}

/// <summary>Scans can run when the detector has a key and storage can presign originals (not <see cref="NullR2Service"/>).</summary>
public sealed class AiDetectionReadiness(IAiMusicDetector detector, IR2Service r2) : IAiDetectionReadiness
{
    public bool IsConfigured => detector.IsConfigured && r2 is not NullR2Service;
}

/// <summary>Wires AI detection (AI detection P1.8): Testing gets the fake; elsewhere SH Labs when a key is set, else not-configured.</summary>
public static class AiDetectionRegistration
{
    /// <summary>An allow-list: only the test environment gets the fake (Development uses the real API when a key is set).</summary>
    public static bool UsesFakeDetector(IHostEnvironment environment) =>
        environment.IsEnvironment(AudioProcessingRegistration.TestEnvironmentName);

    public static IServiceCollection AddAiDetection(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddScoped<IAiScanRequester, AiScanRequester>();
        services.AddSingleton<IAiDetectionQuota, RedisAiDetectionQuota>();
        services.AddScoped<IAiDetectionReadiness, AiDetectionReadiness>();

        if (UsesFakeDetector(environment))
        {
            services.AddSingleton<FakeAiMusicDetector>();
            services.AddSingleton<IAiMusicDetector>(sp => sp.GetRequiredService<FakeAiMusicDetector>());
            return services;
        }

        string apiKey = configuration[$"{AiDetectionOptions.SectionName}:ShLabs:ApiKey"] ?? string.Empty;
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            services.AddSingleton<IAiMusicDetector, NotConfiguredAiMusicDetector>();
            return services;
        }

        services.AddHttpClient<IAiMusicDetector, ShLabsAiMusicDetector>(ShLabsAiMusicDetector.HttpClientName, (sp, client) =>
        {
            ShLabsOptions shLabs = sp.GetRequiredService<IOptions<AiDetectionOptions>>().Value.ShLabs;
            client.BaseAddress = new Uri(shLabs.BaseUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(shLabs.TimeoutSeconds);
        })
        // No HTTP client logging at all: the body carries the presigned URL and the header the key (§4.1).
        .RemoveAllLoggers();
        return services;
    }
}
