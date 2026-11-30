using System.Net;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SynthCrate.Application.AiDetection;
using SynthCrate.Domain.AiDetection;
using SynthCrate.Infrastructure.Services.AiDetection;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.AiDetection;

/// <summary>AI detection P1.8: the SH Labs adapter's status mapping, request shape, parsing and logging.</summary>
public class ShLabsAiMusicDetectorTests
{
    // Hand-built from docs 2026-11-28 (https://shlabs.music/docs); replace with a real captured response, with any
    // personal data removed.
    private const string Success = """
        {
          "result": {
            "duration": 312.4,
            "probability_ai_generated": 97.31,
            "prediction": "Pure AI Generated",
            "confidence_score": 91.2,
            "spectral_probabilities": { "human": 2.1, "processed_ai": 10.4, "pure_ai": 87.5 },
            "temporal_probabilities": { "human": 3.0, "processed_ai": 9.0, "pure_ai": 88.0 },
            "most_likely_ai_type": "Suno",
            "stem_verdict": { "vocal": 93.5, "instrumental": null },
            "spectral_chunks": [
              { "start": 0, "ai": 88.0, "pure": 70.0 },
              { "start": 10, "ai": 50.0, "pure": 40.0 },
              { "start": 20, "ai": 12.0, "pure": 2.0 }
            ],
            "waveform": { "bin_ms": 250, "peaks": [1, 2, 3] },
            "analyzed_duration": 300,
            "something_new": "ignored"
          },
          "version": "v4.3",
          "response_time": 6120,
          "audio_source": "full",
          "usage": { "daily_remaining": 488, "monthly_remaining": 9876 }
        }
        """;

    private const string Key = "sk-test-not-a-real-key-0123456789";
    private static readonly Uri AudioUrl = new("https://r2.example.com/audio/original/abc/x.flac?X-Amz-Signature=secretsig");

    private static (ShLabsAiMusicDetector Detector, CapturingLogger<ShLabsAiMusicDetector> Logs, List<HttpRequestMessage> Requests, List<string> Bodies)
        Build(Func<HttpResponseMessage> respond, string key = Key, bool timeout = false)
    {
        List<HttpRequestMessage> requests = [];
        List<string> bodies = [];
        StubHandler handler = new(respond, requests, bodies, timeout);
        HttpClient http = new(handler) { BaseAddress = new Uri("https://shlabs.music/") };
        IOptions<AiDetectionOptions> options = Options.Create(new AiDetectionOptions { ShLabs = new ShLabsOptions { ApiKey = key } });
        CapturingLogger<ShLabsAiMusicDetector> logs = new();
        return (new ShLabsAiMusicDetector(http, options, TimeProvider.System, logs), logs, requests, bodies);
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task A200_MapsEveryDocumentedField_AndDropsTheWaveformFromTheStoredJson()
    {
        (ShLabsAiMusicDetector detector, _, List<HttpRequestMessage> requests, List<string> bodies) = Build(() => Json(HttpStatusCode.OK, Success));

        AiDetectionOutcome outcome = await detector.DetectAsync(AudioUrl, default);

        AiDetectionResult r = outcome.Should().BeOfType<AiDetectionOutcome.Success>().Subject.Result;
        r.ModelVersion.Should().Be("v4.3");
        r.AudioSource.Should().Be("full");
        r.DurationSeconds.Should().Be(312.4m);
        r.AnalyzedDurationSeconds.Should().Be(300m);
        r.ProbabilityAi.Should().Be(97.31m);
        r.Confidence.Should().Be(91.2m);
        r.Prediction.Should().Be(AiScanPrediction.PureAi);
        r.MostLikelyGenerator.Should().Be("Suno");
        r.VocalsAiProbability.Should().Be(93.5m);
        r.InstrumentalAiProbability.Should().BeNull();
        r.Windows.Should().HaveCount(3);
        r.Windows[1].Should().Be(new AiDetectionWindow(10, 50, 40));
        r.RemainingDaily.Should().Be(488);
        r.RemainingMonthly.Should().Be(9876);
        r.RawJson.Should().NotContain("waveform").And.Contain("spectral_chunks");

        HttpRequestMessage request = requests.Single();
        request.Method.Should().Be(HttpMethod.Post);
        request.RequestUri!.ToString().Should().Be("https://shlabs.music/api/v1/detect");
        request.Headers.GetValues("X-API-Key").Should().ContainSingle(Key);
        bodies.Single().Should().Contain("\"audioUrl\":\"https://r2.example.com/audio/original/abc/x.flac?X-Amz-Signature=secretsig\"")
            .And.Contain("\"include_chunks\":true").And.Contain("\"include_waveform\":false");
    }

    [Theory]
    [InlineData("Human Made", AiScanPrediction.HumanMade)]
    [InlineData("Pure AI Generated", AiScanPrediction.PureAi)]
    [InlineData("Processed AI Generated", AiScanPrediction.ProcessedAi)]
    [InlineData("Something else", null)]
    public void Predictions_MapToTheVendorNeutralEnum(string vendor, AiScanPrediction? expected) =>
        ShLabsAiMusicDetector.MapPrediction(vendor).Should().Be(expected);

    [Fact]
    public async Task A400ForShortAudio_IsPermanentTooShort_AndOtherwiseUnusableAudio()
    {
        (ShLabsAiMusicDetector shortOne, _, _, _) = Build(() => Json(HttpStatusCode.BadRequest, "{\"error\":\"Audio file is shorter than 10s.\"}"));
        (await shortOne.DetectAsync(AudioUrl, default)).Should().Be(new AiDetectionOutcome.PermanentFailure(AiScanFailureCodes.TooShort));

        (ShLabsAiMusicDetector corrupt, _, _, _) = Build(() => Json(HttpStatusCode.BadRequest, "{\"error\":\"Could not decode audio\",\"cached\":true}"));
        (await corrupt.DetectAsync(AudioUrl, default)).Should().Be(new AiDetectionOutcome.PermanentFailure(AiScanFailureCodes.UnusableAudio));
    }

    [Fact]
    public async Task A401_IsPermanentUnauthorized_AndLogsAWarningWithoutTheKeyOrUrl()
    {
        (ShLabsAiMusicDetector detector, CapturingLogger<ShLabsAiMusicDetector> logs, _, _) = Build(() => Json(HttpStatusCode.Unauthorized, "{\"error\":\"Invalid API key\"}"));
        (await detector.DetectAsync(AudioUrl, default)).Should().Be(new AiDetectionOutcome.PermanentFailure(AiScanFailureCodes.Unauthorized));
        logs.Entries.Should().OnlyContain(e => !e.Message.Contains(Key) && !e.Message.Contains("secretsig") && !e.Message.Contains("r2.example.com"));
    }

    [Fact]
    public async Task A429_IsRetryableRateLimited_WithRetryAfterWhenSent()
    {
        (ShLabsAiMusicDetector withHeader, _, _, _) = Build(() =>
        {
            HttpResponseMessage r = Json(HttpStatusCode.TooManyRequests, "{\"error\":\"Rate limit exceeded\"}");
            r.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(42));
            return r;
        });
        (await withHeader.DetectAsync(AudioUrl, default)).Should().Be(new AiDetectionOutcome.RetryableFailure(AiScanFailureCodes.RateLimited, TimeSpan.FromSeconds(42)));

        (ShLabsAiMusicDetector without, _, _, _) = Build(() => Json(HttpStatusCode.TooManyRequests, "{\"error\":\"Rate limit exceeded\"}"));
        (await without.DetectAsync(AudioUrl, default)).Should().Be(new AiDetectionOutcome.RetryableFailure(AiScanFailureCodes.RateLimited, null));
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task A5xx_IsRetryableVendorError(HttpStatusCode status)
    {
        (ShLabsAiMusicDetector detector, _, _, _) = Build(() => Json(status, "{\"error\":\"Detection service temporarily unavailable\"}"));
        (await detector.DetectAsync(AudioUrl, default)).Should().Be(new AiDetectionOutcome.RetryableFailure(AiScanFailureCodes.VendorError, null));
    }

    [Fact]
    public async Task ATimeout_IsRetryable()
    {
        (ShLabsAiMusicDetector detector, _, _, _) = Build(() => Json(HttpStatusCode.OK, Success), timeout: true);
        (await detector.DetectAsync(AudioUrl, default)).Should().Be(new AiDetectionOutcome.RetryableFailure(AiScanFailureCodes.Timeout, null));
    }

    [Fact]
    public async Task WithNoKey_ItIsNotConfigured_AndSendsNothing()
    {
        (ShLabsAiMusicDetector detector, _, List<HttpRequestMessage> requests, _) = Build(() => Json(HttpStatusCode.OK, Success), key: "");
        detector.IsConfigured.Should().BeFalse();
        (await detector.DetectAsync(AudioUrl, default)).Should().Be(new AiDetectionOutcome.PermanentFailure(AiScanFailureCodes.NotConfigured));
        requests.Should().BeEmpty();
    }

    [Fact]
    public async Task NoOutcome_EverLogsTheUrlTheKeyOrTheBody()
    {
        foreach (Func<HttpResponseMessage> respond in new Func<HttpResponseMessage>[]
        {
            () => Json(HttpStatusCode.OK, Success),
            () => Json(HttpStatusCode.BadRequest, "{\"error\":\"x\"}"),
            () => Json(HttpStatusCode.Unauthorized, "{}"),
            () => Json(HttpStatusCode.TooManyRequests, "{}"),
            () => Json(HttpStatusCode.InternalServerError, "{}"),
        })
        {
            (ShLabsAiMusicDetector detector, CapturingLogger<ShLabsAiMusicDetector> logs, _, _) = Build(respond);
            await detector.DetectAsync(AudioUrl, default);
            logs.Entries.Should().OnlyContain(e => !e.Message.Contains(Key) && !e.Message.Contains("secretsig") && !e.Message.Contains("audioUrl"));
        }
    }

    [Fact]
    public void AnUndocumented200Body_IsARetryableVendorError() =>
        ShLabsAiMusicDetector.Parse("{\"unexpected\":true}").Should().Be(new AiDetectionOutcome.RetryableFailure(AiScanFailureCodes.VendorError, null));

    private sealed class StubHandler(Func<HttpResponseMessage> respond, List<HttpRequestMessage> requests, List<string> bodies, bool timeout) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            requests.Add(request);
            bodies.Add(request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken));
            if (timeout) throw new TaskCanceledException("The request timed out.");
            return respond();
        }
    }
}
