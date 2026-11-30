using System.Reflection;
using Amazon.S3;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Extensions;
using SynthCrate.Infrastructure.Services;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Infrastructure;

/// <summary>
/// Private audio bucket P1 (PD4, PD20, PB1, PB2): which storage each configuration and environment gets, the startup
/// refusal outside Development and Testing, the one fallback Warning, and which token the audio client uses. The
/// values below are test placeholders, not credentials.
/// </summary>
public class AudioStorageRegistrationTests
{
    private sealed class Env(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "SynthCrate.API";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private const string PublicBucket = "public-bucket";
    private const string AudioBucket = "audio-bucket";

    private static R2Options Options(bool configured, string audioBucket = "", string audioKeyId = "", string audioSecret = "") => new()
    {
        AccountId = configured ? "test-account" : "",
        AccessKeyId = configured ? "primary-key-id" : "",
        SecretAccessKey = configured ? "primary-secret" : "",
        BucketName = configured ? PublicBucket : "",
        AudioBucketName = audioBucket,
        AudioAccessKeyId = audioKeyId,
        AudioSecretAccessKey = audioSecret,
    };

    private static (ServiceProvider Provider, CapturingLogger<R2AudioStorage> Logs) Build(R2Options options, string environment)
    {
        Dictionary<string, string?> settings = new()
        {
            ["CloudflareR2:AccountId"] = options.AccountId,
            ["CloudflareR2:AccessKeyId"] = options.AccessKeyId,
            ["CloudflareR2:SecretAccessKey"] = options.SecretAccessKey,
            ["CloudflareR2:BucketName"] = options.BucketName,
            ["CloudflareR2:AudioBucketName"] = options.AudioBucketName,
            ["CloudflareR2:AudioAccessKeyId"] = options.AudioAccessKeyId,
            ["CloudflareR2:AudioSecretAccessKey"] = options.AudioSecretAccessKey,
        };
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        CapturingLogger<R2AudioStorage> logs = new();
        ServiceCollection services = new();
        services.AddAudioStorage(configuration, new Env(environment));
        services.AddSingleton<ILogger<R2AudioStorage>>(logs);
        return (services.BuildServiceProvider(), logs);
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    [InlineData("Production")]
    public void R2NotConfigured_GetsTheNullStorage_InEveryEnvironment(string environment)
    {
        (ServiceProvider sp, _) = Build(Options(configured: false), environment);
        using (sp)
        {
            IAudioStorage storage = sp.GetRequiredService<IAudioStorage>();
            storage.Should().BeOfType<NullAudioStorage>();
            storage.IsConfigured.Should().BeFalse();
            sp.GetRequiredService<AudioStoragePlacement>().Should().Be(AudioStoragePlacement.NotConfigured);
            sp.GetKeyedService<IAmazonS3>(AudioStorageRegistration.AudioS3ClientKey).Should().BeNull();
        }
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    [InlineData("Production")]
    public void AudioBucketSet_GetsThePrivateBucket_WithNoWarning(string environment)
    {
        (ServiceProvider sp, CapturingLogger<R2AudioStorage> logs) = Build(Options(configured: true, AudioBucket), environment);
        using (sp)
        {
            sp.GetRequiredService<IAudioStorage>().Should().BeOfType<R2AudioStorage>().Which.IsConfigured.Should().BeTrue();
            sp.GetRequiredService<AudioStoragePlacement>().Should().Be(new AudioStoragePlacement(AudioBucket, SharesPublicBucket: false));
            sp.GetRequiredKeyedService<IAmazonS3>(AudioStorageRegistration.AudioS3ClientKey).Should().NotBeNull();
            logs.Entries.Should().BeEmpty();
        }
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Testing")]
    public void AudioBucketEmpty_InDevelopmentOrTesting_FallsBackToThePublicBucket_WithOneWarning(string environment)
    {
        (ServiceProvider sp, CapturingLogger<R2AudioStorage> logs) = Build(Options(configured: true), environment);
        using (sp)
        {
            sp.GetRequiredService<IAudioStorage>().Should().BeOfType<R2AudioStorage>();
            sp.GetRequiredService<IAudioStorage>(); // a singleton: resolving again logs nothing more
            sp.GetRequiredService<AudioStoragePlacement>().Should().Be(new AudioStoragePlacement(PublicBucket, SharesPublicBucket: true));
            logs.Entries.Should().ContainSingle()
                .Which.Should().Match<(LogLevel Level, string Message)>(e =>
                    e.Level == LogLevel.Warning && e.Message.Contains("set CloudflareR2:AudioBucketName"));
        }
    }

    [Theory]
    [InlineData("Production", "")]
    [InlineData("Staging", "")]
    [InlineData("Production", PublicBucket)] // naming the public bucket as the audio bucket is no private bucket
    [InlineData("Production", "PUBLIC-BUCKET")]
    public void NoPrivateBucket_OutsideDevelopmentAndTesting_RefusesToStart(string environment, string audioBucket)
    {
        Action build = () => Build(Options(configured: true, audioBucket), environment);
        build.Should().Throw<InvalidOperationException>()
            .WithMessage("*CloudflareR2:AudioBucketName*docs/infra/private-audio-bucket.md*");
    }

    [Fact]
    public void TheRefusal_NamesNoBucketOrCredential()
    {
        Action resolve = () => AudioStorageRegistration.ResolvePlacement(Options(configured: true), new Env("Production"));
        string message = resolve.Should().Throw<InvalidOperationException>().Which.Message;
        message.Should().NotContain(PublicBucket).And.NotContain("primary-key-id").And.NotContain("primary-secret");
    }

    [Fact]
    public void Credentials_UseTheAudioToken_WhenBothHalvesAreSet()
    {
        (string id, string secret, bool scoped) = AudioStorageRegistration.ResolveCredentials(
            Options(configured: true, AudioBucket, "audio-key-id", "audio-secret"));
        (id, secret, scoped).Should().Be(("audio-key-id", "audio-secret", true));
    }

    [Fact]
    public void Credentials_FallBackToThePrimaryToken_WhenNoAudioTokenIsSet()
    {
        (string id, string secret, bool scoped) = AudioStorageRegistration.ResolveCredentials(Options(configured: true, AudioBucket));
        (id, secret, scoped).Should().Be(("primary-key-id", "primary-secret", false));
    }

    [Theory]
    [InlineData("audio-key-id", "")]
    [InlineData("", "audio-secret")]
    public void HalfAnAudioToken_RefusesToStart(string keyId, string secret)
    {
        Action build = () => Build(Options(configured: true, AudioBucket, keyId, secret), "Development");
        build.Should().Throw<InvalidOperationException>().WithMessage("*AudioAccessKeyId*AudioSecretAccessKey*");
    }

    [Fact]
    public void IAudioStorage_HasNoPublicUrlMember()
    {
        IEnumerable<string> names = typeof(IAudioStorage)
            .GetMembers(BindingFlags.Public | BindingFlags.Instance)
            .Select(m => m.Name);
        names.Should().NotContain(n => n.Contains("Public", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task NullAudioStorage_Throws_ExceptForTheCleanupCalls()
    {
        NullAudioStorage storage = new();
        await storage.Invoking(s => s.GeneratePresignedUploadUrlAsync("audio/incoming/x", "application/octet-stream", default))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("Cloudflare R2 is not configured.");
        await storage.Invoking(s => s.OpenReadAsync("audio/original/x", default)).Should().ThrowAsync<InvalidOperationException>();
        await storage.Invoking(s => s.DeleteAsync("audio/incoming/x", default)).Should().NotThrowAsync();
        (await storage.ListByPrefixAsync("audio/incoming/", default)).Should().BeEmpty();
    }
}
