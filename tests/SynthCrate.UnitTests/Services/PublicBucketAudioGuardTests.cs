using Amazon.S3;
using Amazon.S3.Model;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Extensions;
using SynthCrate.Infrastructure.Services;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Services;

/// <summary>Private audio bucket P3: the public bucket warns on audio keys, except under the Development fallback (PB1).</summary>
public class PublicBucketAudioGuardTests
{
    private readonly IAmazonS3 _s3 = Substitute.For<IAmazonS3>();
    private readonly CapturingLogger<PublicBucketAudioGuard> _logs = new();

    private R2Service Sut(bool sharesPublicBucket) =>
        new(_s3, Options.Create(new R2Options { BucketName = "public-bucket", PublicUrl = "https://media.example.com" }),
            new PublicBucketAudioGuard(new AudioStoragePlacement(sharesPublicBucket ? "public-bucket" : "audio-bucket", sharesPublicBucket), _logs));

    [Fact]
    public async Task AnAudioKey_OnThePublicBucket_LogsOneWarning_WithThePrefixOnly()
    {
        await Sut(sharesPublicBucket: false).DeleteAsync("audio/original/0123abcd/9f8e.flac", default);

        _logs.Entries.Should().ContainSingle().Which.Should().Match<(LogLevel Level, string Message)>(e =>
            e.Level == LogLevel.Warning && e.Message.Contains("audio/original/") && !e.Message.Contains("0123abcd"));
        await _s3.Received(1).DeleteObjectAsync(Arg.Is<DeleteObjectRequest>(r => r.Key == "audio/original/0123abcd/9f8e.flac"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EveryKeyTakingCall_IsGuarded()
    {
        R2Service sut = Sut(sharesPublicBucket: false);
        _s3.ListObjectsV2Async(Arg.Any<ListObjectsV2Request>(), Arg.Any<CancellationToken>()).Returns(new ListObjectsV2Response());
        _s3.GetObjectMetadataAsync(Arg.Any<GetObjectMetadataRequest>(), Arg.Any<CancellationToken>()).Returns(new GetObjectMetadataResponse());
        _s3.GetObjectAsync(Arg.Any<GetObjectRequest>(), Arg.Any<CancellationToken>()).Returns(_ => new GetObjectResponse { ResponseStream = new MemoryStream([1]) });
        _s3.GetPreSignedURL(Arg.Any<GetPreSignedUrlRequest>()).Returns("https://signed.test");

        await sut.GeneratePresignedUploadUrlAsync("audio/incoming/a/b", "application/octet-stream", default);
        await sut.GeneratePresignedReadUrlAsync("audio/original/a/b.flac", TimeSpan.FromMinutes(1), default);
        await sut.GeneratePresignedReadUrlAsync("audio/original/a/b.flac", default);
        sut.GetPublicUrl("audio/original/a/b.flac");
        await sut.UploadAsync("audio/original/a/b.flac", [1], "audio/flac", default);
        await sut.DeleteAsync("audio/original/a/b.flac", default);
        await sut.ListByPrefixAsync("audio/incoming/", default);
        await sut.CopyAsync("audio/incoming/a/b", "audio/original/a/b.flac", default);
        await sut.HeadAsync("audio/original/a/b.flac", default);
        await sut.ReadPrefixAsync("audio/incoming/a/b", 1, default);
        (await sut.OpenReadAsync("audio/original/a/b.flac", default)).Dispose();

        _logs.Entries.Should().HaveCount(12).And.OnlyContain(e => e.Level == LogLevel.Warning); // the copy names two keys
    }

    [Fact]
    public async Task UnderTheDevelopmentFallback_AudioKeysAreSilent()
    {
        await Sut(sharesPublicBucket: true).DeleteAsync("audio/original/a/b.flac", default);
        _logs.Entries.Should().BeEmpty();
    }

    [Fact]
    public async Task NonAudioKeys_AreSilent()
    {
        _s3.ListObjectsV2Async(Arg.Any<ListObjectsV2Request>(), Arg.Any<CancellationToken>()).Returns(new ListObjectsV2Response());
        await Sut(sharesPublicBucket: false).DeleteAsync("profiles/a/avatar.webp", default);
        await Sut(sharesPublicBucket: false).ListByPrefixAsync("", default);
        _logs.Entries.Should().BeEmpty();
    }

    [Theory]
    [InlineData("audio/original/a/b.flac", "audio/original/")]
    [InlineData("audio/incoming/", "audio/incoming/")]
    [InlineData("audio/x", "audio/")]
    public void PrefixOf_KeepsTheFirstTwoSegments(string key, string expected) =>
        PublicBucketAudioGuard.PrefixOf(key).Should().Be(expected);

    [Fact]
    public async Task TheRegisteredPublicBucket_GetsTheGuard()
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["CloudflareR2:AccountId"] = "test-account",
            ["CloudflareR2:BucketName"] = "public-bucket",
            ["CloudflareR2:AudioBucketName"] = "audio-bucket",
        }).Build();
        ServiceCollection services = new();
        services.AddLogging();
        services.Configure<R2Options>(configuration.GetSection(R2Options.Section));
        services.AddSingleton(_s3);
        services.AddSingleton<IR2Service, R2Service>();
        services.AddAudioStorage(configuration, new Env());
        services.AddSingleton<ILogger<PublicBucketAudioGuard>>(_logs);
        await using ServiceProvider sp = services.BuildServiceProvider();

        await sp.GetRequiredService<IR2Service>().DeleteAsync("audio/original/a/b.flac", default);

        _logs.Entries.Should().ContainSingle();
    }

    private sealed class Env : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "SynthCrate.API";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
