using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SynthCrate.Application.AiDetection;
using SynthCrate.Domain.AiDetection;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Infrastructure.Services.AiDetection;

/// <summary>
/// SH Labs' AI-music detector (AI detection P1.8; <c>https://shlabs.music/docs</c>, re-read 2026-11-28).
/// <c>POST /api/v1/detect</c> with <c>X-API-Key</c> and <c>{ audioUrl, include_chunks: true, include_waveform: false }</c>;
/// the answer is synchronous. Status mapping: 200 success; 400 permanent (<c>too_short</c> or <c>unusable_audio</c>);
/// 401 permanent <c>unauthorized</c>; 429 retryable <c>rate_limited</c> (after <c>Retry-After</c> when sent); 5xx,
/// timeouts and connection errors retryable.
///
/// Never logs the audio URL (a bearer credential to unreleased audio), the key or the request body, and adds no
/// HTTP request logging of its own.
/// </summary>
public sealed class ShLabsAiMusicDetector(
    HttpClient http, IOptions<AiDetectionOptions> options, TimeProvider clock, ILogger<ShLabsAiMusicDetector> logger)
    : IAiMusicDetector
{
    public const string HttpClientName = "ShLabs";
    public const string VendorName = "ShLabs";
    private const string DetectPath = "api/v1/detect";

    private static int _unauthorizedLogged;

    public string Vendor => VendorName;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(options.Value.ShLabs.ApiKey);

    public async Task<AiDetectionOutcome> DetectAsync(Uri audioUrl, CancellationToken ct)
    {
        if (!IsConfigured) return new AiDetectionOutcome.PermanentFailure(AiScanFailureCodes.NotConfigured);

        using HttpRequestMessage request = new(HttpMethod.Post, DetectPath)
        {
            Content = JsonContent.Create(new ShLabsDetectRequest(audioUrl.ToString(), IncludeChunks: true, IncludeWaveform: false)),
        };
        request.Headers.Add("X-API-Key", options.Value.ShLabs.ApiKey);

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, ct);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return new AiDetectionOutcome.RetryableFailure(AiScanFailureCodes.Timeout, null);
        }
        catch (HttpRequestException)
        {
            return new AiDetectionOutcome.RetryableFailure(AiScanFailureCodes.VendorError, null);
        }

        using (response)
        {
            string body = await response.Content.ReadAsStringAsync(ct);
            return response.StatusCode switch
            {
                HttpStatusCode.OK => Parse(body),
                HttpStatusCode.BadRequest => new AiDetectionOutcome.PermanentFailure(
                    MentionsTooShort(body) ? AiScanFailureCodes.TooShort : AiScanFailureCodes.UnusableAudio),
                HttpStatusCode.Unauthorized => Unauthorized(),
                HttpStatusCode.TooManyRequests => new AiDetectionOutcome.RetryableFailure(AiScanFailureCodes.RateLimited, RetryAfter(response)),
                >= HttpStatusCode.InternalServerError => new AiDetectionOutcome.RetryableFailure(AiScanFailureCodes.VendorError, null),
                _ => new AiDetectionOutcome.PermanentFailure(AiScanFailureCodes.VendorError),
            };
        }
    }

    private AiDetectionOutcome Unauthorized()
    {
        if (Interlocked.Exchange(ref _unauthorizedLogged, 1) == 0)
            logger.LogWarning("SH Labs rejected the API key");
        return new AiDetectionOutcome.PermanentFailure(AiScanFailureCodes.Unauthorized);
    }

    private TimeSpan? RetryAfter(HttpResponseMessage response)
    {
        if (response.Headers.RetryAfter?.Delta is TimeSpan delta) return delta;
        if (response.Headers.RetryAfter?.Date is DateTimeOffset date)
        {
            TimeSpan wait = date - clock.GetUtcNow();
            return wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
        }
        return null;
    }

    private static bool MentionsTooShort(string body) =>
        body.Contains("shorter than 10", StringComparison.OrdinalIgnoreCase);

    /// <summary>Maps a 200 body. A body that is not the documented shape is a vendor error worth retrying.</summary>
    internal static AiDetectionOutcome Parse(string body)
    {
        ShLabsDetectResponse? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize<ShLabsDetectResponse>(body);
        }
        catch (JsonException)
        {
            return new AiDetectionOutcome.RetryableFailure(AiScanFailureCodes.VendorError, null);
        }
        if (parsed?.Result is not { } r) return new AiDetectionOutcome.RetryableFailure(AiScanFailureCodes.VendorError, null);

        List<AiDetectionWindow> windows = (r.SpectralChunks ?? [])
            .Select(c => new AiDetectionWindow(c.Start ?? 0, c.Ai ?? 0, c.Pure ?? 0))
            .ToList();
        AiDetectionResult result = new(
            parsed.Version,
            parsed.AudioSource,
            r.Duration,
            r.AnalyzedDuration,
            r.ProbabilityAiGenerated,
            r.ConfidenceScore,
            MapPrediction(r.Prediction),
            r.MostLikelyAiType,
            r.StemVerdict?.Vocal,
            r.StemVerdict?.Instrumental,
            windows,
            WithoutWaveform(body),
            parsed.Usage?.DailyRemaining,
            parsed.Usage?.MonthlyRemaining);
        return new AiDetectionOutcome.Success(result);
    }

    internal static AiScanPrediction? MapPrediction(string? prediction) => prediction switch
    {
        "Human Made" => AiScanPrediction.HumanMade,
        "Pure AI Generated" => AiScanPrediction.PureAi,
        "Processed AI Generated" => AiScanPrediction.ProcessedAi,
        _ => null,
    };

    /// <summary>The response as stored: any waveform removed (it can be large and says nothing a dispute needs).</summary>
    internal static string WithoutWaveform(string body)
    {
        try
        {
            if (JsonNode.Parse(body) is not JsonObject root) return body;
            root.Remove("waveform");
            if (root["result"] is JsonObject result) result.Remove("waveform");
            return root.ToJsonString();
        }
        catch (JsonException)
        {
            return body;
        }
    }
}

internal sealed record ShLabsDetectRequest(
    [property: JsonPropertyName("audioUrl")] string AudioUrl,
    [property: JsonPropertyName("include_chunks")] bool IncludeChunks,
    [property: JsonPropertyName("include_waveform")] bool IncludeWaveform);

// Field names from https://shlabs.music/docs (re-read 2026-11-28). Unknown fields are ignored.
internal sealed class ShLabsDetectResponse
{
    [JsonPropertyName("result")] public ShLabsResult? Result { get; set; }
    [JsonPropertyName("version")] public string? Version { get; set; }
    [JsonPropertyName("response_time")] public decimal? ResponseTime { get; set; }
    [JsonPropertyName("audio_source")] public string? AudioSource { get; set; }
    [JsonPropertyName("notice")] public string? Notice { get; set; }
    [JsonPropertyName("usage")] public ShLabsUsage? Usage { get; set; }
}

internal sealed class ShLabsResult
{
    [JsonPropertyName("duration")] public decimal? Duration { get; set; }
    [JsonPropertyName("analyzed_duration")] public decimal? AnalyzedDuration { get; set; }
    [JsonPropertyName("probability_ai_generated")] public decimal? ProbabilityAiGenerated { get; set; }
    [JsonPropertyName("confidence_score")] public decimal? ConfidenceScore { get; set; }
    [JsonPropertyName("prediction")] public string? Prediction { get; set; }
    [JsonPropertyName("most_likely_ai_type")] public string? MostLikelyAiType { get; set; }
    [JsonPropertyName("treblo_probability")] public decimal? TrebloProbability { get; set; }
    [JsonPropertyName("stem_verdict")] public ShLabsStemVerdict? StemVerdict { get; set; }
    [JsonPropertyName("spectral_chunks")] public List<ShLabsChunk>? SpectralChunks { get; set; }
}

internal sealed class ShLabsStemVerdict
{
    [JsonPropertyName("vocal")] public decimal? Vocal { get; set; }
    [JsonPropertyName("instrumental")] public decimal? Instrumental { get; set; }
}

internal sealed class ShLabsChunk
{
    [JsonPropertyName("start")] public decimal? Start { get; set; }
    [JsonPropertyName("ai")] public decimal? Ai { get; set; }
    [JsonPropertyName("pure")] public decimal? Pure { get; set; }
}

internal sealed class ShLabsUsage
{
    [JsonPropertyName("daily_remaining")] public int? DailyRemaining { get; set; }
    [JsonPropertyName("monthly_remaining")] public int? MonthlyRemaining { get; set; }
}
