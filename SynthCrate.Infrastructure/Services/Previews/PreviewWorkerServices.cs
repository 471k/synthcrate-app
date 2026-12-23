using System.Net.Http.Headers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SynthCrate.Application.Previews;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Infrastructure.Services.Previews;

/// <summary>Stores a rendered preview file under a server-built key in the private audio bucket and returns its stored size.</summary>
public interface IPreviewObjectWriter
{
    Task<long> WriteAsync(string objectKey, string localPath, CancellationToken ct);
}

/// <summary>
/// Writes through the audio bucket's existing presigned PUT (<see cref="IAudioStorage.GeneratePresignedUploadUrlAsync"/>),
/// so <see cref="IAudioStorage"/>'s member list stays as it is (PD4), then reads the size back with a HEAD. The URL is
/// never logged; a failed PUT throws with its status code only.
/// </summary>
public sealed class PresignedPutPreviewWriter(IAudioStorage audio, IHttpClientFactory httpClients) : IPreviewObjectWriter
{
    public const string HttpClientName = "audio-preview-upload";
    public const string ContentType = "audio/mp4";

    public async Task<long> WriteAsync(string objectKey, string localPath, CancellationToken ct)
    {
        string url = await audio.GeneratePresignedUploadUrlAsync(objectKey, ContentType, ct);
        HttpClient client = httpClients.CreateClient(HttpClientName);
        await using FileStream file = File.OpenRead(localPath);
        using StreamContent content = new(file);
        content.Headers.ContentType = new MediaTypeHeaderValue(ContentType);
        content.Headers.ContentLength = file.Length;
        using HttpResponseMessage response = await client.PutAsync(url, content, ct);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"The preview upload was refused ({(int)response.StatusCode}).");
        R2ObjectStat stat = await audio.HeadAsync(objectKey, ct)
            ?? throw new InvalidOperationException("The preview upload did not arrive.");
        return stat.SizeBytes;
    }
}

/// <summary>
/// The worker mode <c>InProcess</c>'s gateway (PD140): hands the track to <c>PreviewRenderJob</c>, which makes the preview
/// and then moves the track to Processed. When the job finds no ffmpeg or no configured audio storage it hands the track to
/// <see cref="AudioProcessingFallback"/>, the gateway this environment had before previews, so a missing worker never
/// breaks upload or publish.
/// </summary>
public sealed class PreviewAudioProcessingGateway(IJobScheduler jobs) : IAudioProcessingGateway
{
    public Task SubmitAsync(Guid trackId, CancellationToken ct)
    {
        jobs.EnqueuePreviewRender(trackId);
        return Task.CompletedTask;
    }
}

/// <summary>The environment's gateway without previews: Dev (Development, Testing) or NotConfigured (everywhere else).</summary>
public sealed record AudioProcessingFallback(IAudioProcessingGateway Gateway);

/// <summary>Turns <see cref="PreviewOptions"/>'s FluentValidation rules into startup validation (a bad value refuses to start).</summary>
public sealed class PreviewOptionsStartupValidator : IValidateOptions<PreviewOptions>
{
    private readonly PreviewOptionsValidator _rules = new();

    public ValidateOptionsResult Validate(string? name, PreviewOptions options)
    {
        FluentValidation.Results.ValidationResult result = _rules.Validate(options);
        return result.IsValid
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(result.Errors.Select(e => e.ErrorMessage));
    }
}

public static class PreviewRegistration
{
    /// <summary>
    /// Options (validated at startup), the renderer, the writer and the uploader's HTTP client. Which gateway runs is
    /// <see cref="AudioProcessingRegistration.AddAudioProcessing"/>'s choice.
    /// </summary>
    public static IServiceCollection AddPreviews(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<PreviewOptions>().Bind(configuration.GetSection(PreviewOptions.SectionName)).ValidateOnStart();
        services.AddSingleton<IValidateOptions<PreviewOptions>, PreviewOptionsStartupValidator>();
        services.AddSingleton<IProcessRunner, SystemProcessRunner>();
        services.AddSingleton<IPreviewRenderer, FfmpegPreviewRenderer>();
        services.AddScoped<IPreviewObjectWriter, PresignedPutPreviewWriter>();
        services.AddSingleton<IPreviewBackfillMarks, RedisPreviewBackfillMarks>();
        services.AddHttpClient(PresignedPutPreviewWriter.HttpClientName, client => client.Timeout = TimeSpan.FromMinutes(2));
        return services;
    }

    /// <summary>The worker mode in force for this configuration (see <see cref="PreviewOptions.EffectiveWorkerMode"/>).</summary>
    public static PreviewWorkerMode ResolveWorkerMode(IConfiguration configuration) =>
        (configuration.GetSection(PreviewOptions.SectionName).Get<PreviewOptions>() ?? new PreviewOptions()).EffectiveWorkerMode;
}
