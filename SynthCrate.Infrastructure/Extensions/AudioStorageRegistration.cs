using Amazon.Runtime;
using Amazon.S3;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Services;

namespace SynthCrate.Infrastructure.Extensions;

/// <summary>
/// Wires <see cref="IAudioStorage"/> (PD4, private audio bucket). Separate from AddInfrastructure because the bucket
/// rule depends on the environment, like AddAudioProcessing and AddAiDetection:
/// <list type="bullet">
/// <item>R2 not configured (no <c>CloudflareR2:AccountId</c>): <see cref="NullAudioStorage"/>.</item>
/// <item><c>CloudflareR2:AudioBucketName</c> set and different from <c>BucketName</c>: the private bucket.</item>
/// <item>Otherwise, in Development or Testing: the public bucket, with one Warning per process (PB1).</item>
/// <item>Otherwise: the app refuses to start (PD20, Phi 2026-11-30).</item>
/// </list>
/// </summary>
public static class AudioStorageRegistration
{
    public const string AudioS3ClientKey = "r2-audio";

    internal const string MissingBucketMessage =
        "CloudflareR2:AudioBucketName must name a private bucket (different from CloudflareR2:BucketName) outside " +
        "Development and Testing when Cloudflare R2 is configured. Audio originals are never stored in the public " +
        "bucket. See docs/infra/private-audio-bucket.md.";

    internal const string HalfTokenMessage =
        "Set both CloudflareR2:AudioAccessKeyId and CloudflareR2:AudioSecretAccessKey, or neither (then the primary " +
        "token is used for the audio bucket).";

    /// <summary>
    /// The audio bucket for these options, null when R2 isn't configured. Throws (startup refusal, PD20) when no
    /// private bucket is set outside Development and Testing.
    /// </summary>
    public static AudioStoragePlacement? ResolvePlacement(R2Options options, IHostEnvironment environment)
    {
        if (string.IsNullOrWhiteSpace(options.AccountId)) return null;

        bool hasPrivateBucket = !string.IsNullOrWhiteSpace(options.AudioBucketName)
            && !string.Equals(options.AudioBucketName.Trim(), options.BucketName.Trim(), StringComparison.OrdinalIgnoreCase);
        if (hasPrivateBucket) return new AudioStoragePlacement(options.AudioBucketName.Trim(), SharesPublicBucket: false);

        if (AudioProcessingRegistration.UsesDevGateway(environment))
            return new AudioStoragePlacement(options.BucketName, SharesPublicBucket: true);

        throw new InvalidOperationException(MissingBucketMessage);
    }

    /// <summary>
    /// The audio token when both halves are set (PB2), else the primary one. Half a token is a configuration mistake
    /// and refuses to start in every environment.
    /// </summary>
    internal static (string AccessKeyId, string SecretAccessKey, bool Scoped) ResolveCredentials(R2Options options)
    {
        bool hasId = !string.IsNullOrWhiteSpace(options.AudioAccessKeyId);
        bool hasSecret = !string.IsNullOrWhiteSpace(options.AudioSecretAccessKey);
        if (hasId != hasSecret) throw new InvalidOperationException(HalfTokenMessage);
        return hasId
            ? (options.AudioAccessKeyId, options.AudioSecretAccessKey, true)
            : (options.AccessKeyId, options.SecretAccessKey, false);
    }

    public static IServiceCollection AddAudioStorage(this IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        R2Options options = configuration.GetSection(R2Options.Section).Get<R2Options>() ?? new R2Options();
        AudioStoragePlacement? placement = ResolvePlacement(options, environment);
        if (placement is null)
        {
            services.AddSingleton(AudioStoragePlacement.NotConfigured);
            services.AddSingleton<IAudioStorage, NullAudioStorage>();
            return services;
        }

        (string accessKeyId, string secretAccessKey, _) = ResolveCredentials(options);
        services.AddSingleton(placement);
        // R2Service (the public bucket) takes it as an optional dependency and warns on audio keys (P3).
        services.AddSingleton<PublicBucketAudioGuard>();
        services.AddKeyedSingleton<IAmazonS3>(AudioS3ClientKey,
            new AmazonS3Client(new BasicAWSCredentials(accessKeyId, secretAccessKey),
                InfrastructureServiceExtensions.CreateR2S3Config(options.AccountId)));
        services.AddSingleton<IAudioStorage>(sp => new R2AudioStorage(
            sp.GetRequiredKeyedService<IAmazonS3>(AudioS3ClientKey),
            placement,
            sp.GetRequiredService<ILogger<R2AudioStorage>>()));
        return services;
    }
}
