using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SynthCrate.Application.Persistence;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Infrastructure.Services;

/// <summary>
/// The default audio-processing gateway while no worker exists (F12): the track stays <c>Uploaded</c>. Logs once per
/// process, not once per track, so an unconfigured environment does not flood the logs.
/// </summary>
public sealed class NotConfiguredAudioProcessingGateway(ILogger<NotConfiguredAudioProcessingGateway> logger)
    : IAudioProcessingGateway
{
    private static int _warned;

    public Task SubmitAsync(Guid trackId, CancellationToken ct)
    {
        if (Interlocked.Exchange(ref _warned, 1) == 0)
            logger.LogWarning("Audio processing is not configured; uploaded tracks stay Uploaded (first: {TrackId})", trackId);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Development and test seam (risk-areas P1.2): moves the track straight to <c>Processed</c> with no transcoding and
/// no renditions. Never registered outside the allow-list in <see cref="AudioProcessingRegistration"/>, so staging
/// and production never mark a track processed without renditions.
/// </summary>
public sealed class DevAudioProcessingGateway(IAppDbContext db, TimeProvider clock) : IAudioProcessingGateway
{
    public async Task SubmitAsync(Guid trackId, CancellationToken ct)
    {
        Track? track = await db.Tracks.FirstOrDefaultAsync(t => t.Id == trackId, ct);
        if (track is null) return;
        DateTime now = clock.GetUtcNow().UtcDateTime;
        track.BeginProcessing(now);
        track.MarkProcessed(now);
        await db.SaveChangesAsync(ct);
    }
}

/// <summary>
/// The only inspector while decision F12 is open (risk-areas P3.1): it inspects nothing and says so, so every
/// accepted original is marked pending inspection and the duration cap waits for a real inspector. No decoder here.
/// </summary>
public sealed class NotConfiguredAudioInspector : IAudioInspector
{
    public Task<AudioInspectionResult> InspectAsync(string objectKey, CancellationToken ct) =>
        Task.FromResult(AudioInspectionResult.Unavailable);
}

public static class AudioProcessingRegistration
{
    /// <summary>The environment name a test host uses to get the dev gateway.</summary>
    public const string TestEnvironmentName = "Testing";

    /// <summary>
    /// An allow-list, never "not production": only Development and the test environment get the dev gateway; every
    /// other environment (staging included) gets the not-configured one.
    /// </summary>
    public static bool UsesDevGateway(IHostEnvironment environment) =>
        environment.IsDevelopment() || environment.IsEnvironment(TestEnvironmentName);

    public static IServiceCollection AddAudioProcessing(this IServiceCollection services, IHostEnvironment environment)
    {
        if (UsesDevGateway(environment))
            services.AddScoped<IAudioProcessingGateway, DevAudioProcessingGateway>();
        else
            services.AddScoped<IAudioProcessingGateway, NotConfiguredAudioProcessingGateway>();
        // Audio inspection (duration, bitrate) is F12 as well: one not-configured inspector everywhere.
        services.AddSingleton<IAudioInspector, NotConfiguredAudioInspector>();
        return services;
    }
}
