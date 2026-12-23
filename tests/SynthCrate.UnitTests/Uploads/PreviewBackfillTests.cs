using FluentAssertions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using SynthCrate.Application.Persistence;
using SynthCrate.Application.Previews;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Jobs;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Uploads;

/// <summary>
/// PD154, the daily preview sweep: its two options and the four reasons it does nothing. What it picks is tested on the
/// real database (<c>PreviewBackfillJobTests</c>).
/// </summary>
public class PreviewBackfillTests
{
    [Fact]
    public void Defaults_Are25TracksARun_AndSevenDaysBetweenTries()
    {
        PreviewOptions o = new();
        (o.BackfillBatchSize, o.BackfillRetryHours).Should().Be((25, 168));
    }

    [Theory]
    [InlineData(-1, 168, false)]
    [InlineData(0, 168, true)]
    [InlineData(200, 168, true)]
    [InlineData(201, 168, false)]
    [InlineData(25, 23, false)]
    [InlineData(25, 24, true)]
    [InlineData(25, 720, true)]
    [InlineData(25, 721, false)]
    public void Validator_BoundsTheBatchAndTheRetry(int batchSize, int retryHours, bool valid) =>
        new PreviewOptionsValidator()
            .Validate(new PreviewOptions { BackfillBatchSize = batchSize, BackfillRetryHours = retryHours })
            .IsValid.Should().Be(valid);

    [Theory]
    [InlineData(0, PreviewWorkerMode.InProcess, true, true, "batch size 0")]
    [InlineData(25, PreviewWorkerMode.Off, true, true, "worker is off")]
    [InlineData(25, PreviewWorkerMode.InProcess, false, true, "audio storage is not configured")]
    [InlineData(25, PreviewWorkerMode.InProcess, true, false, "ffmpeg is not available")]
    public async Task WithoutAWorkingWorker_NothingIsReadMarkedOrQueued_AndOneLineSaysWhy(
        int batchSize, PreviewWorkerMode mode, bool storageConfigured, bool ffmpegAvailable, string reason)
    {
        IAppDbContext db = Substitute.For<IAppDbContext>();
        IAudioStorage audio = Substitute.For<IAudioStorage>();
        audio.IsConfigured.Returns(storageConfigured);
        IPreviewRenderer renderer = Substitute.For<IPreviewRenderer>();
        renderer.IsAvailableAsync(Arg.Any<CancellationToken>()).Returns(ffmpegAvailable);
        IPreviewBackfillMarks marks = Substitute.For<IPreviewBackfillMarks>();
        IJobScheduler jobs = Substitute.For<IJobScheduler>();
        ListLogger<PreviewBackfillJob> logger = new();
        PreviewOptions options = new() { BackfillBatchSize = batchSize, Worker = { Mode = mode } };

        await new PreviewBackfillJob(db, audio, renderer, marks, jobs, Options.Create(options), logger).RunAsync();

        _ = db.DidNotReceive().Tracks;
        marks.ReceivedCalls().Should().BeEmpty();
        jobs.ReceivedCalls().Should().BeEmpty();
        logger.Entries.Should().ContainSingle()
            .Which.Should().Match<ListLogger<PreviewBackfillJob>.Entry>(e => e.Level == LogLevel.Information && e.Message.Contains(reason));
    }

    [Fact]
    public async Task TheKillSwitch_StopsTheSweepToo()
    {
        IAudioStorage audio = Substitute.For<IAudioStorage>();
        audio.IsConfigured.Returns(true);
        IJobScheduler jobs = Substitute.For<IJobScheduler>();
        ListLogger<PreviewBackfillJob> logger = new();

        await new PreviewBackfillJob(Substitute.For<IAppDbContext>(), audio, Substitute.For<IPreviewRenderer>(),
            Substitute.For<IPreviewBackfillMarks>(), jobs, Options.Create(new PreviewOptions { Enabled = false }), logger).RunAsync();

        jobs.ReceivedCalls().Should().BeEmpty();
        logger.Messages(LogLevel.Information).Single().Should().Contain("worker is off");
    }
}
