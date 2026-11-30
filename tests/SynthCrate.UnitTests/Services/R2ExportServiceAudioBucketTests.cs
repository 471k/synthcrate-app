using System.Net;
using Amazon.S3;
using Amazon.S3.Model;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Extensions;
using SynthCrate.Infrastructure.Services;

namespace SynthCrate.UnitTests.Services;

/// <summary>Private audio bucket P4 (PB3): the daily export also copies the audio bucket, under "audio-bucket/".</summary>
public class R2ExportServiceAudioBucketTests
{
    private readonly IAmazonS3 _sourceS3 = Substitute.For<IAmazonS3>();
    private readonly IAmazonS3 _backupS3 = Substitute.For<IAmazonS3>();
    private readonly IAmazonS3 _audioS3 = Substitute.For<IAmazonS3>();
    private const string PublicBucket = "synthcrate-public";
    private const string AudioBucket = "synthcrate-audio";
    private const string BackupBucket = "synthcrate-backup";

    public R2ExportServiceAudioBucketTests()
    {
        _backupS3.GetObjectMetadataAsync(Arg.Any<GetObjectMetadataRequest>(), Arg.Any<CancellationToken>())
            .Returns<GetObjectMetadataResponse>(_ => throw new AmazonS3Exception("not found") { StatusCode = HttpStatusCode.NotFound });
        Serve(_sourceS3, "profiles/a/avatar.webp");
        Serve(_audioS3, "audio/original/t1/x.flac");
    }

    private static void Serve(IAmazonS3 s3, params string[] keys)
    {
        s3.ListObjectsV2Async(Arg.Any<ListObjectsV2Request>(), Arg.Any<CancellationToken>())
            .Returns(new ListObjectsV2Response { S3Objects = keys.Select(k => new S3Object { Key = k, ETag = "\"e\"" }).ToList(), IsTruncated = false });
        s3.GetObjectAsync(Arg.Any<GetObjectRequest>(), Arg.Any<CancellationToken>())
            .Returns(_ => new GetObjectResponse { ResponseStream = new MemoryStream([1, 2, 3]) });
    }

    private R2ExportService Sut(string audioBucket = AudioBucket, bool withAudioClient = true) =>
        new(_sourceS3, _backupS3,
            Options.Create(new R2Options { BucketName = PublicBucket, BackupBucketName = BackupBucket, AudioBucketName = audioBucket }),
            NullLogger<R2ExportService>.Instance,
            withAudioClient ? _audioS3 : null);

    [Fact]
    public async Task BothPassesRun_AndAudioObjectsLandUnderThePrefix()
    {
        R2ExportResult result = await Sut().RunAsync(default);

        result.Should().Be(new R2ExportResult(2, 0, 0));
        await _audioS3.Received(1).ListObjectsV2Async(Arg.Is<ListObjectsV2Request>(r => r.BucketName == AudioBucket), Arg.Any<CancellationToken>());
        await _audioS3.Received(1).GetObjectAsync(
            Arg.Is<GetObjectRequest>(r => r.BucketName == AudioBucket && r.Key == "audio/original/t1/x.flac"), Arg.Any<CancellationToken>());
        await _backupS3.Received(1).PutObjectAsync(
            Arg.Is<PutObjectRequest>(r => r.BucketName == BackupBucket && r.Key == "audio-bucket/audio/original/t1/x.flac"), Arg.Any<CancellationToken>());
        await _backupS3.Received(1).PutObjectAsync(
            Arg.Is<PutObjectRequest>(r => r.BucketName == BackupBucket && r.Key == "profiles/a/avatar.webp"), Arg.Any<CancellationToken>());
        await _backupS3.Received(1).GetObjectMetadataAsync(
            Arg.Is<GetObjectMetadataRequest>(r => r.Key == "audio-bucket/audio/original/t1/x.flac"), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("")]
    [InlineData(PublicBucket)] // the Development fallback: audio already lives in the primary bucket
    public async Task TheAudioPass_IsSkipped_WhenNoSeparateBucketIsSet(string audioBucket)
    {
        R2ExportResult result = await Sut(audioBucket).RunAsync(default);

        result.Should().Be(new R2ExportResult(1, 0, 0));
        await _audioS3.DidNotReceiveWithAnyArgs().ListObjectsV2Async(default!, default);
    }

    [Fact]
    public async Task TheAudioPass_IsSkipped_WithoutTheAudioClient()
    {
        (await Sut(withAudioClient: false).RunAsync(default)).Should().Be(new R2ExportResult(1, 0, 0));
    }

    [Fact]
    public async Task OneAudioFailure_DoesNotStopTheRun()
    {
        Serve(_audioS3, "audio/original/t1/bad.flac", "audio/original/t2/good.flac");
        _audioS3.GetObjectAsync(Arg.Is<GetObjectRequest>(r => r.Key.EndsWith("bad.flac")), Arg.Any<CancellationToken>())
            .Returns<GetObjectResponse>(_ => throw new AmazonS3Exception("storage unavailable"));

        R2ExportResult result = await Sut().RunAsync(default);

        result.Should().Be(new R2ExportResult(2, 0, 1));
        await _backupS3.Received(1).PutObjectAsync(
            Arg.Is<PutObjectRequest>(r => r.Key == "audio-bucket/audio/original/t2/good.flac"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task EveryAudioObjectFailing_Throws_EvenWhenThePrimaryPassIsHealthy()
    {
        _audioS3.GetObjectAsync(Arg.Any<GetObjectRequest>(), Arg.Any<CancellationToken>())
            .Returns<GetObjectResponse>(_ => throw new AmazonS3Exception("forbidden") { StatusCode = HttpStatusCode.Forbidden });

        Func<Task> act = () => Sut().RunAsync(default);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*audio bucket*");
        await _backupS3.Received(1).PutObjectAsync(
            Arg.Is<PutObjectRequest>(r => r.Key == "profiles/a/avatar.webp"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheRegisteredExportService_GetsTheAudioClient()
    {
        IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["CloudflareR2:AccountId"] = "test-account",
            ["CloudflareR2:BucketName"] = PublicBucket,
            ["CloudflareR2:AudioBucketName"] = AudioBucket,
            ["CloudflareR2:BackupBucketName"] = BackupBucket,
        }).Build();
        ServiceCollection services = new();
        services.AddLogging();
        services.Configure<R2Options>(configuration.GetSection(R2Options.Section));
        services.AddSingleton(_sourceS3);
        services.AddKeyedSingleton("r2-backup", _backupS3);
        services.AddSingleton<IR2ExportService, R2ExportService>();
        services.AddAudioStorage(configuration, new Env());
        services.AddKeyedSingleton(AudioStorageRegistration.AudioS3ClientKey, _audioS3); // the last registration wins
        using ServiceProvider sp = services.BuildServiceProvider();

        sp.GetRequiredService<IR2ExportService>().Should().BeOfType<R2ExportService>();
        await sp.GetRequiredService<IR2ExportService>().RunAsync(default);
        await _audioS3.ReceivedWithAnyArgs(1).ListObjectsV2Async(default!, default);
    }

    [Fact]
    public void WithoutTheAudioClientRegistered_TheExportServiceStillResolves()
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.Configure<R2Options>(_ => { });
        services.AddSingleton(_sourceS3);
        services.AddKeyedSingleton("r2-backup", _backupS3);
        services.AddSingleton<IR2ExportService, R2ExportService>();
        using ServiceProvider sp = services.BuildServiceProvider();

        sp.GetRequiredService<IR2ExportService>().Should().BeOfType<R2ExportService>();
    }

    private sealed class Env : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "SynthCrate.API";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
