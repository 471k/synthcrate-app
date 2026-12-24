using System.Text;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using SynthCrate.Application.Catalog.Delete;
using SynthCrate.Application.Previews;
using SynthCrate.Application.Uploads;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Jobs;
using SynthCrate.Infrastructure.Persistence;
using SynthCrate.Infrastructure.Services;
using SynthCrate.Infrastructure.Services.Previews;

namespace SynthCrate.IntegrationTests.Infrastructure;

/// <summary>
/// Preview P1 (PD140, PD147) on the real database: the worker job attaches a preview and the track is processed; a
/// failing render fails the track; no worker falls back; takedown, hide and delete remove the preview object, a restore
/// makes it again; the purge removes it; the two sweeps (the public bucket's orphan sweep and the private bucket's
/// preview cleanup) keep a live or fresh preview and remove an orphan. One test runs the real ffmpeg when it is on the
/// PATH and is reported as skipped (with the reason) when it is not.
/// </summary>
[Collection("Database")]
public class PreviewJobTests(DatabaseFixture fixture)
{
    // ── Fixtures ────────────────────────────────────────────────────────────

    /// <summary>A short, valid PCM WAV (8 kHz mono 16-bit) of <paramref name="seconds"/> of a quiet tone.</summary>
    internal static byte[] Wav(int seconds)
    {
        const int rate = 8000;
        int samples = rate * seconds;
        using MemoryStream ms = new();
        using BinaryWriter w = new(ms);
        w.Write(Encoding.ASCII.GetBytes("RIFF"));
        w.Write(36 + samples * 2);
        w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        w.Write(16);
        w.Write((short)1);
        w.Write((short)1);
        w.Write(rate);
        w.Write(rate * 2);
        w.Write((short)2);
        w.Write((short)16);
        w.Write(Encoding.ASCII.GetBytes("data"));
        w.Write(samples * 2);
        for (int i = 0; i < samples; i++) w.Write((short)(Math.Sin(2 * Math.PI * 440 * i / rate) * 3000));
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>A renderer that "encodes" by writing fixed bytes; records each window it was asked for.</summary>
    private sealed class FakeRenderer(bool available = true, PreviewRenderOutcome outcome = PreviewRenderOutcome.Rendered, int? measuredMs = 200_000)
        : IPreviewRenderer
    {
        public List<(int Start, int Duration, int Kbps)> Renders { get; } = [];

        public Task<bool> IsAvailableAsync(CancellationToken ct) => Task.FromResult(available);

        public Task<int?> MeasureDurationMsAsync(string inputPath, CancellationToken ct)
        {
            File.Exists(inputPath).Should().BeTrue("the original is copied to a local temp file first");
            return Task.FromResult(measuredMs);
        }

        public async Task<PreviewRenderResult> RenderAsync(string inputPath, string outputPath, int startMs, int durationMs, int bitrateKbps, CancellationToken ct)
        {
            Renders.Add((startMs, durationMs, bitrateKbps));
            if (outcome != PreviewRenderOutcome.Rendered) return new PreviewRenderResult(outcome, "fake failure");
            await File.WriteAllBytesAsync(outputPath, Encoding.ASCII.GetBytes("ftypM4A fake preview"), ct);
            return PreviewRenderResult.Rendered;
        }
    }

    /// <summary>Stands in for the presigned PUT: puts the file into the in-memory bucket and returns the stored size.</summary>
    private sealed class InMemoryWriter(InMemoryAudioStorage audio) : IPreviewObjectWriter
    {
        public async Task<long> WriteAsync(string objectKey, string localPath, CancellationToken ct)
        {
            await audio.GeneratePresignedUploadUrlAsync(objectKey, PresignedPutPreviewWriter.ContentType, ct);
            audio.Put(objectKey, await File.ReadAllBytesAsync(localPath, ct));
            return (await audio.HeadAsync(objectKey, ct))!.SizeBytes;
        }
    }

    private async Task<Track> UploadedTrackAsync(InMemoryAudioStorage audio, int seconds = 3)
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (Release release, _) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        Track track = new(release.Id, artist.Id, "Preview me", CatalogSeed.Unique("track"), null);
        string key = $"audio/original/{track.Id:N}/{Guid.NewGuid():N}.wav";
        byte[] wav = Wav(seconds);
        audio.Put(key, wav);
        track.AttachOriginal(key, "audio/wav", wav.Length, inspectionPending: true, DateTime.UtcNow);
        await using AppDbContext db = fixture.CreateDbContext();
        db.Tracks.Add(track);
        await db.SaveChangesAsync();
        return track;
    }

    private async Task<Track> ReloadAsync(Guid id)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        return await db.Tracks.IgnoreQueryFilters().SingleAsync(t => t.Id == id);
    }

    private async Task<string> RenderAsync(Guid trackId, InMemoryAudioStorage audio, IPreviewRenderer renderer,
        IAudioProcessingGateway? fallback = null, PreviewOptions? options = null, ListLogger<PreviewRenderJob>? logger = null)
    {
        logger ??= new ListLogger<PreviewRenderJob>();
        await using AppDbContext db = fixture.CreateDbContext();
        await new PreviewRenderJob(db, audio, renderer, new InMemoryWriter(audio),
            new AudioProcessingFallback(fallback ?? Substitute.For<IAudioProcessingGateway>()),
            Options.Create(options ?? new PreviewOptions()), TimeProvider.System, logger).RunAsync(trackId);
        return logger.Messages(LogLevel.Information).Last();
    }

    // ── Render job ──────────────────────────────────────────────────────────

    [Fact]
    public async Task TheJob_AttachesAPreviewFromTheMiddle_AndTheTrackIsProcessed()
    {
        InMemoryAudioStorage audio = new();
        Track seeded = await UploadedTrackAsync(audio);
        FakeRenderer renderer = new(measuredMs: 200_000);

        string outcome = await RenderAsync(seeded.Id, audio, renderer);

        Track track = await ReloadAsync(seeded.Id);
        track.Status.Should().Be(TrackStatus.Processed);
        track.HasPreview.Should().BeTrue();
        track.PreviewObjectKey.Should().MatchRegex($"^audio/preview/{seeded.Id:N}/[0-9a-f]{{32}}\\.m4a$");
        audio.Exists(track.PreviewObjectKey!).Should().BeTrue();
        (track.PreviewStartMs, track.PreviewDurationMs, track.PreviewBitrateKbps).Should().Be((40_000, 120_000, 128));
        track.PreviewBytes.Should().Be((await audio.HeadAsync(track.PreviewObjectKey!, default))!.SizeBytes);
        track.DurationMs.Should().Be(200_000, "the measured duration fills an unknown one");
        track.PreviewReadyAt.Should().NotBeNull();
        renderer.Renders.Should().Equal((40_000, 120_000, 128));
        outcome.Should().Contain("preview attached").And.Contain("track processed").And.NotContain("audio/");
    }

    [Fact]
    public async Task AFailingRender_IsTriedThreeTimes_ThenTheTrackFails_WithAPlainReason_AndNoObjectIsLeft()
    {
        InMemoryAudioStorage audio = new();
        Track seeded = await UploadedTrackAsync(audio);
        FakeRenderer renderer = new(outcome: PreviewRenderOutcome.Failed);
        ListLogger<PreviewRenderJob> logger = new();

        await RenderAsync(seeded.Id, audio, renderer, logger: logger);

        Track track = await ReloadAsync(seeded.Id);
        track.Status.Should().Be(TrackStatus.Failed);
        track.FailureReason.Should().Be(PreviewRenderJob.FailureReason);
        track.PreviewObjectKey.Should().BeNull();
        renderer.Renders.Should().HaveCount(3);
        audio.Keys.Should().NotContain(k => k.StartsWith(AudioKeys.PreviewPrefix, StringComparison.Ordinal));
        logger.Entries.Should().NotContain(e => e.Message.Contains("audio/"));
    }

    [Fact]
    public async Task AnUnreadableDuration_FailsAtOnce_WithItsOwnReason()
    {
        InMemoryAudioStorage audio = new();
        Track seeded = await UploadedTrackAsync(audio);
        FakeRenderer renderer = new(measuredMs: null);

        await RenderAsync(seeded.Id, audio, renderer);

        Track track = await ReloadAsync(seeded.Id);
        track.Status.Should().Be(TrackStatus.Failed);
        track.FailureReason.Should().Be(PreviewRenderJob.UnreadableReason);
        renderer.Renders.Should().BeEmpty();
    }

    [Fact]
    public async Task NoFfmpeg_HandsTheTrackToTheFallbackGateway_AndLeavesItAsItWas()
    {
        InMemoryAudioStorage audio = new();
        Track seeded = await UploadedTrackAsync(audio);
        IAudioProcessingGateway fallback = Substitute.For<IAudioProcessingGateway>();

        string outcome = await RenderAsync(seeded.Id, audio, new FakeRenderer(available: false), fallback);

        await fallback.Received(1).SubmitAsync(seeded.Id, Arg.Any<CancellationToken>());
        Track track = await ReloadAsync(seeded.Id);
        track.Status.Should().Be(TrackStatus.Uploaded);
        track.PreviewObjectKey.Should().BeNull();
        outcome.Should().Contain("fallback");
    }

    [Fact]
    public async Task APublishedTrackWithoutAPreview_GetsOne_AndKeepsItsStatus()
    {
        InMemoryAudioStorage audio = new();
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (_, Track published) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            Track t = await db.Tracks.SingleAsync(x => x.Id == published.Id);
            // Seeded tracks skip the upload; give this one an original the way the purge test does.
            typeof(Track).GetProperty(nameof(Track.OriginalObjectKey))!.SetValue(t, $"audio/original/{t.Id:N}/x.wav");
            await db.SaveChangesAsync();
        }
        audio.Put($"audio/original/{published.Id:N}/x.wav", Wav(2));

        await RenderAsync(published.Id, audio, new FakeRenderer(measuredMs: 100_000));

        Track track = await ReloadAsync(published.Id);
        track.Status.Should().Be(TrackStatus.Published);
        track.HasPreview.Should().BeTrue();
        (track.PreviewStartMs, track.PreviewDurationMs).Should().Be((0, 100_000), "a 100-second track is previewed whole");
    }

    [Fact]
    public async Task AHiddenTrack_GetsNoPreview()
    {
        InMemoryAudioStorage audio = new();
        Track seeded = await UploadedTrackAsync(audio);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            Track t = await db.Tracks.SingleAsync(x => x.Id == seeded.Id);
            t.Hide("moderation", DateTime.UtcNow);
            await db.SaveChangesAsync();
        }
        FakeRenderer renderer = new();

        string outcome = await RenderAsync(seeded.Id, audio, renderer);

        outcome.Should().Contain("skipped");
        renderer.Renders.Should().BeEmpty();
    }

    // ── Takedown, hide, delete, restore (PD147) ─────────────────────────────

    private async Task<Track> PublishedWithPreviewAsync(InMemoryAudioStorage audio)
    {
        Artist artist = await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid());
        (_, Track published) = await CatalogSeed.PublishedTrackAsync(fixture, artist);
        string key = AudioKeys.Preview(published.Id);
        audio.Put(key, [1, 2, 3]);
        await using AppDbContext db = fixture.CreateDbContext();
        Track t = await db.Tracks.SingleAsync(x => x.Id == published.Id);
        typeof(Track).GetProperty(nameof(Track.OriginalObjectKey))!.SetValue(t, $"audio/original/{t.Id:N}/x.wav");
        t.AttachPreview(key, 3, 0, 1000, 128, DateTime.UtcNow);
        await db.SaveChangesAsync();
        return t;
    }

    private async Task SyncAsync(InMemoryAudioStorage audio, IJobScheduler jobs, params Guid[] ids)
    {
        await using AppDbContext db = fixture.CreateDbContext();
        await new PreviewSyncJob(db, audio, jobs, Options.Create(new PreviewOptions()), TimeProvider.System,
            new ListLogger<PreviewSyncJob>()).RunAsync(ids);
    }

    [Theory]
    [InlineData("takedown")]
    [InlineData("hide")]
    [InlineData("delete")]
    [InlineData("release-takedown")]
    public async Task TakedownHideAndDelete_RemoveThePreviewObject(string action)
    {
        InMemoryAudioStorage audio = new();
        Track seeded = await PublishedWithPreviewAsync(audio);
        string key = seeded.PreviewObjectKey!;
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            Track t = await db.Tracks.Include(x => x.Release).SingleAsync(x => x.Id == seeded.Id);
            switch (action)
            {
                case "takedown": t.TakeDown(Guid.NewGuid(), DateTime.UtcNow); break;
                case "hide": t.Hide("reason", DateTime.UtcNow); break;
                case "delete": t.Delete(DateTime.UtcNow); break;
                default: t.Release.TakeDown(Guid.NewGuid(), DateTime.UtcNow); break;
            }
            await db.SaveChangesAsync();
        }

        await SyncAsync(audio, Substitute.For<IJobScheduler>(), seeded.Id);

        audio.Exists(key).Should().BeFalse();
        Track track = await ReloadAsync(seeded.Id);
        (track.PreviewObjectKey, track.PreviewBytes).Should().Be((null, null));
    }

    [Fact]
    public async Task ARestoredTrackWithoutAPreview_GetsOneMadeAgain_AndAVisibleOneIsLeftAlone()
    {
        InMemoryAudioStorage audio = new();
        Track withPreview = await PublishedWithPreviewAsync(audio);
        Track restored = await PublishedWithPreviewAsync(audio);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            Track t = await db.Tracks.SingleAsync(x => x.Id == restored.Id);
            t.DropPreview(DateTime.UtcNow);
            await db.SaveChangesAsync();
        }
        IJobScheduler jobs = Substitute.For<IJobScheduler>();

        await SyncAsync(audio, jobs, withPreview.Id, restored.Id);

        jobs.Received(1).EnqueuePreviewRender(restored.Id);
        jobs.DidNotReceive().EnqueuePreviewRender(withPreview.Id);
        audio.Exists(withPreview.PreviewObjectKey!).Should().BeTrue();
    }

    [Fact]
    public async Task ThePurge_RemovesThePreviewObject_WithTheOriginal()
    {
        InMemoryAudioStorage audio = new();
        Track seeded = await PublishedWithPreviewAsync(audio);
        string previewKey = seeded.PreviewObjectKey!;
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            Track t = await db.Tracks.SingleAsync(x => x.Id == seeded.Id);
            t.Delete(DateTime.UtcNow.AddDays(-40));
            await db.SaveChangesAsync();
        }

        await using (AppDbContext db = fixture.CreateDbContext())
            await new DeletedCatalogPurgeJob(db, audio, new InMemoryR2Service(rejectAudioKeys: true),
                Options.Create(new CatalogDeleteOptions()), TimeProvider.System, new ListLogger<DeletedCatalogPurgeJob>()).RunAsync();

        audio.Exists(previewKey).Should().BeFalse();
        Track track = await ReloadAsync(seeded.Id);
        (track.PreviewObjectKey, track.OriginalObjectKey, track.StoragePurged).Should().Be((null, null, true));
    }

    // ── The two sweeps ──────────────────────────────────────────────────────

    [Fact]
    public async Task PreviewCleanup_KeepsReferencedAndFreshPreviews_AndDeletesAnOldOrphan()
    {
        InMemoryAudioStorage audio = new();
        Track seeded = await PublishedWithPreviewAsync(audio);
        string live = seeded.PreviewObjectKey!;
        audio.Put(live, [1, 2, 3], DateTime.UtcNow.AddDays(-30));
        string orphan = AudioKeys.Preview(Guid.NewGuid());
        string fresh = AudioKeys.Preview(Guid.NewGuid());
        string original = $"audio/original/{Guid.NewGuid():N}/x.wav";
        audio.Put(orphan, [9], DateTime.UtcNow.AddDays(-2));
        audio.Put(fresh, [9], DateTime.UtcNow.AddHours(-1));
        audio.Put(original, [9], DateTime.UtcNow.AddDays(-30));
        ListLogger<PreviewOrphanCleanupJob> logger = new();

        await using (AppDbContext db = fixture.CreateDbContext())
            await new PreviewOrphanCleanupJob(db, audio, TimeProvider.System, logger).RunAsync();

        audio.Exists(live).Should().BeTrue();
        audio.Exists(fresh).Should().BeTrue();
        audio.Exists(original).Should().BeTrue("only audio/preview/ is swept here");
        audio.Exists(orphan).Should().BeFalse();
        logger.Messages(LogLevel.Information).Single().Should().Contain("1 deleted").And.NotContain("audio/");
    }

    [Fact]
    public async Task TheOrphanSweep_CountsAPreviewKeyAsReferenced_EvenOnADeletedTrack()
    {
        InMemoryAudioStorage audio = new();
        Track live = await PublishedWithPreviewAsync(audio);
        Track deleted = await PublishedWithPreviewAsync(audio);
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            Track t = await db.Tracks.SingleAsync(x => x.Id == deleted.Id);
            t.Delete(DateTime.UtcNow);
            await db.SaveChangesAsync();
        }
        string orphan = AudioKeys.Preview(Guid.NewGuid());

        await using AppDbContext reader = fixture.CreateDbContext();
        StoredObjectReferences references = await new StoredObjectReferenceReader(reader, Substitute.For<IR2Service>()).ReadAsync(default);

        references.IsReferenced(live.PreviewObjectKey!).Should().BeTrue();
        references.IsReferenced(deleted.PreviewObjectKey!).Should().BeTrue();
        references.IsReferenced(orphan).Should().BeFalse();
    }

    // ── Real ffmpeg ─────────────────────────────────────────────────────────

    [FfmpegFact]
    public async Task RealFfmpeg_MakesA120SecondAacClipFromTheMiddle()
    {
        InMemoryAudioStorage audio = new();
        Track seeded = await UploadedTrackAsync(audio, seconds: 140);
        PreviewOptions options = new();
        FfmpegPreviewRenderer renderer = new(new SystemProcessRunner(), Options.Create(options));

        string outcome = await RenderAsync(seeded.Id, audio, renderer, options: options);

        Track track = await ReloadAsync(seeded.Id);
        outcome.Should().Contain("preview attached");
        track.Status.Should().Be(TrackStatus.Processed);
        (track.PreviewStartMs, track.PreviewDurationMs, track.DurationMs).Should().Be((10_000, 120_000, 140_000));
        byte[] clip = (await audio.ReadPrefixAsync(track.PreviewObjectKey!, 64, default));
        Encoding.ASCII.GetString(clip, 4, 4).Should().Be("ftyp", "an MP4 container");
        Encoding.ASCII.GetString(clip).Should().Contain("moov", "faststart puts the index at the front");
        string probe = Path.Combine(Path.GetTempPath(), $"preview-check-{Guid.NewGuid():N}.m4a");
        try
        {
            await using (Stream s = await audio.OpenReadAsync(track.PreviewObjectKey!, default))
            await using (FileStream f = File.Create(probe))
                await s.CopyToAsync(f);
            (await renderer.MeasureDurationMsAsync(probe, default)).Should().BeInRange(119_900, 120_100);
        }
        finally
        {
            File.Delete(probe);
        }

        // PD154, PD148: a track published before previews existed, found by the daily sweep, gets its preview and its
        // duration from the same render.
        FakeBackfillMarks marks = new();
        await using (AppDbContext db = fixture.CreateDbContext())
            await marks.MarkAsync(await db.Tracks.IgnoreQueryFilters().Select(t => t.Id).ToListAsync(), TimeSpan.FromDays(1), default);
        (_, Track old) = await CatalogSeed.PublishedTrackAsync(fixture, await CatalogSeed.ArtistAsync(fixture, Guid.NewGuid()));
        string original = $"audio/original/{old.Id:N}/x.wav";
        audio.Put(original, Wav(3));
        await using (AppDbContext db = fixture.CreateDbContext())
        {
            Track t = await db.Tracks.SingleAsync(x => x.Id == old.Id);
            typeof(Track).GetProperty(nameof(Track.OriginalObjectKey))!.SetValue(t, original);
            await db.SaveChangesAsync();
        }
        IJobScheduler jobs = Substitute.For<IJobScheduler>();
        await using (AppDbContext db = fixture.CreateDbContext())
            await new PreviewBackfillJob(db, audio, renderer, marks, jobs, Options.Create(options), new ListLogger<PreviewBackfillJob>()).RunAsync();
        jobs.Received(1).EnqueuePreviewSync(Arg.Is<Guid[]>(ids => ids.SequenceEqual(new[] { old.Id })));
        await SyncAsync(audio, jobs, old.Id);
        jobs.Received(1).EnqueuePreviewRender(old.Id);

        await RenderAsync(old.Id, audio, renderer, options: options);

        Track backfilled = await ReloadAsync(old.Id);
        backfilled.Status.Should().Be(TrackStatus.Published);
        backfilled.HasPreview.Should().BeTrue();
        backfilled.DurationMs.Should().Be(3_000);
    }
}

/// <summary>
/// A fact that runs only when ffmpeg and ffprobe are on the PATH. xUnit 2.9.3 has no dynamic skip, so the check is made
/// when tests are discovered and a missing binary shows as Skipped with this reason (never a silent pass). CI has no
/// ffmpeg: there it is reported as skipped.
/// </summary>
public sealed class FfmpegFactAttribute : FactAttribute
{
    public FfmpegFactAttribute()
    {
        if (!OnPath("ffmpeg") || !OnPath("ffprobe"))
            Skip = "Not run: ffmpeg or ffprobe is not on the PATH (expected in CI, which has no ffmpeg).";
    }

    private static bool OnPath(string name)
    {
        string[] names = OperatingSystem.IsWindows() ? [name + ".exe", name] : [name];
        return (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Any(dir => names.Any(n => File.Exists(Path.Combine(dir, n))));
    }
}
