using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using SynthCrate.Application.Persistence;
using SynthCrate.Application.Previews;
using SynthCrate.Application.Uploads;
using SynthCrate.Domain.Entities;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;
using SynthCrate.Infrastructure.Jobs;
using SynthCrate.Infrastructure.Services;
using SynthCrate.Infrastructure.Services.Previews;
using SynthCrate.UnitTests.Helpers;

namespace SynthCrate.UnitTests.Uploads;

/// <summary>PD140 to PD143, preview P1: the track's preview state, the window maths, the key, the options and the renderer.</summary>
public class PreviewTests
{
    private static readonly DateTime Now = new(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
    private const string Key = "audio/preview/abc/def.m4a";

    private static Track NewTrack() => new Track(Guid.NewGuid(), Guid.NewGuid(), "Title", "title", Guid.NewGuid()).WithAttestedProvenance(Now);

    private static Track InStatus(TrackStatus status)
    {
        Track t = NewTrack();
        if (status == TrackStatus.Uploaded) return t;
        if (status == TrackStatus.Failed) { t.MarkFailed("bad", Now); return t; }
        t.BeginProcessing(Now);
        if (status == TrackStatus.Processing) return t;
        t.MarkProcessed(Now);
        if (status == TrackStatus.Processed) return t;
        t.Publish(Now, ProvenanceFakes.KnownVersions);
        if (status == TrackStatus.Published) return t;
        if (status == TrackStatus.Hidden) t.Hide("reason", Now);
        else t.TakeDown(Guid.NewGuid(), Now);
        return t;
    }

    // ── Track.AttachPreview ─────────────────────────────────────────────────

    [Theory]
    [InlineData(TrackStatus.Uploaded)]
    [InlineData(TrackStatus.Processing)]
    [InlineData(TrackStatus.Processed)]
    [InlineData(TrackStatus.Published)]
    public void AttachPreview_WhileProcessedOrPublished_SetsEveryField(TrackStatus status)
    {
        Track t = InStatus(status);
        t.HasPreview.Should().BeFalse();
        t.AttachPreview(Key, 1_920_000, 40_000, 120_000, 128, Now);
        t.Should().BeEquivalentTo(new
        {
            PreviewObjectKey = Key,
            PreviewBytes = 1_920_000L,
            PreviewStartMs = 40_000,
            PreviewDurationMs = 120_000,
            PreviewBitrateKbps = 128,
            PreviewReadyAt = Now,
            HasPreview = true,
            Status = status,
        }, o => o.ExcludingMissingMembers());
    }

    [Theory]
    [InlineData(TrackStatus.Failed)]
    [InlineData(TrackStatus.Hidden)]
    [InlineData(TrackStatus.TakenDown)]
    public void AttachPreview_OnAFailedHiddenOrTakenDownTrack_IsRefused(TrackStatus status)
    {
        Track t = InStatus(status);
        t.Invoking(x => x.AttachPreview(Key, 10, 0, 1000, 128, Now)).Should().Throw<BusinessRuleViolationException>();
        t.PreviewObjectKey.Should().BeNull();
    }

    [Theory]
    [InlineData("", 10, 0, 1000, 128)]
    [InlineData(Key, 0, 0, 1000, 128)]
    [InlineData(Key, 10, -1, 1000, 128)]
    [InlineData(Key, 10, 0, 0, 128)]
    [InlineData(Key, 10, 0, 1000, 0)]
    public void AttachPreview_WithAnEmptyKeyFileOrWindow_IsRefused(string key, long bytes, int start, int duration, int kbps) =>
        NewTrack().Invoking(x => x.AttachPreview(key, bytes, start, duration, kbps, Now)).Should().Throw<BusinessRuleViolationException>();

    [Fact]
    public void DropPreview_ReturnsTheKeyAndClearsEveryField_ThenNull()
    {
        Track t = InStatus(TrackStatus.Published);
        t.AttachPreview(Key, 10, 0, 1000, 128, Now);
        t.DropPreview(Now).Should().Be(Key);
        t.Should().BeEquivalentTo(new
        {
            PreviewObjectKey = (string?)null,
            PreviewBytes = (long?)null,
            PreviewStartMs = (int?)null,
            PreviewDurationMs = (int?)null,
            PreviewBitrateKbps = (int?)null,
            PreviewReadyAt = (DateTime?)null,
            HasPreview = false,
        }, o => o.ExcludingMissingMembers());
        t.DropPreview(Now).Should().BeNull();
    }

    [Fact]
    public void PurgeStorage_ClearsThePreviewToo()
    {
        Track t = NewTrack();
        t.AttachOriginal("audio/original/x/y.wav", "audio/wav", 100, true, Now);
        t.AttachPreview(Key, 10, 0, 1000, 128, Now);
        t.PurgeStorage(Now);
        (t.PreviewObjectKey, t.PreviewBytes, t.PreviewStartMs, t.PreviewDurationMs, t.PreviewBitrateKbps, t.PreviewReadyAt, t.HasPreview)
            .Should().Be((null, null, null, null, null, null, false));
    }

    [Fact]
    public void RecordMeasuredDuration_FillsOnlyAnUnknownDuration()
    {
        Track t = NewTrack();
        t.RecordMeasuredDuration(0, Now);
        t.DurationMs.Should().BeNull();
        t.RecordMeasuredDuration(200_000, Now);
        t.DurationMs.Should().Be(200_000);
        t.RecordMeasuredDuration(100_000, Now);
        t.DurationMs.Should().Be(200_000);
    }

    // ── Window maths (PD140) ────────────────────────────────────────────────

    [Theory]
    [InlineData(0, 0, 0)]             // nothing to play: the worker refuses an empty window
    [InlineData(134_000, 0, 134_000)] // 134 s: whole
    [InlineData(135_000, 0, 135_000)] // 135 s: whole (the clip plus 15 s)
    [InlineData(136_000, 8_000, 120_000)] // 136 s: 120 s centred, (136 − 120) / 2 = 8 s
    [InlineData(900_000, 390_000, 120_000)] // 15 min: (900 − 120) / 2 = 390 s
    [InlineData(-5, 0, 0)]
    public void Window_IsTheMiddleTwoMinutes_OrTheWholeShortTrack(int durationMs, int startMs, int clipMs) =>
        PreviewWindow.For(durationMs, 120, 135).Should().Be(new PreviewWindow(startMs, clipMs));

    [Fact]
    public void Window_NeverRunsPastTheEnd()
    {
        for (int d = 121_000; d <= 1_000_000; d += 7_919)
        {
            PreviewWindow w = PreviewWindow.For(d, 120, 120);
            w.StartMs.Should().BeGreaterThanOrEqualTo(0);
            (w.StartMs + w.DurationMs).Should().BeLessThanOrEqualTo(d);
        }
    }

    // ── Key ─────────────────────────────────────────────────────────────────

    [Fact]
    public void PreviewKey_IsBuiltFromTheTrackIdAndANewUuidOnly()
    {
        Guid id = Guid.NewGuid();
        string a = AudioKeys.Preview(id), b = AudioKeys.Preview(id);
        a.Should().MatchRegex($"^audio/preview/{id:N}/[0-9a-f]{{32}}\\.m4a$");
        a.Should().NotBe(b);
        a.Should().StartWith(AudioKeys.PreviewPrefix).And.NotContain(AudioKeys.OriginalPrefix);
    }

    // ── Options ─────────────────────────────────────────────────────────────

    [Fact]
    public void Defaults_AreOn_120s_128kbps_5Minutes_135s_InProcess()
    {
        PreviewOptions o = new();
        (o.Enabled, o.ClipSeconds, o.BitrateKbps, o.UrlTtlSeconds, o.ShortTrackFullSeconds, o.FfmpegPath)
            .Should().Be((true, 120, 128, 300, 135, "ffmpeg"));
        o.EffectiveWorkerMode.Should().Be(PreviewWorkerMode.InProcess);
        new PreviewOptionsValidator().Validate(o).IsValid.Should().BeTrue();
    }

    [Fact]
    public void TheCommittedAppsettings_KeepsPreviewsOn()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "SynthCrate.API", "appsettings.json");
        IConfiguration config = new ConfigurationBuilder().AddJsonFile(Path.GetFullPath(path)).Build();
        PreviewOptions o = config.GetSection(PreviewOptions.SectionName).Get<PreviewOptions>()!;
        o.Enabled.Should().BeTrue();
        o.EffectiveWorkerMode.Should().Be(PreviewWorkerMode.InProcess);
    }

    [Fact]
    public void Disabled_TurnsTheWorkerOff_WhateverItsMode()
    {
        new PreviewOptions { Enabled = false, Worker = { Mode = PreviewWorkerMode.InProcess } }.EffectiveWorkerMode.Should().Be(PreviewWorkerMode.Off);
        new PreviewOptions { Worker = { Mode = PreviewWorkerMode.Off } }.EffectiveWorkerMode.Should().Be(PreviewWorkerMode.Off);
    }

    [Theory]
    [InlineData(29, 300, 128, false)]
    [InlineData(30, 300, 128, true)]
    [InlineData(300, 300, 128, true)]
    [InlineData(301, 400, 128, false)]
    [InlineData(120, 59, 128, false)]
    [InlineData(120, 60, 128, true)]
    [InlineData(120, 900, 128, true)]
    [InlineData(120, 901, 128, false)]
    [InlineData(120, 300, 63, false)]
    [InlineData(120, 300, 64, true)]
    [InlineData(120, 300, 320, true)]
    [InlineData(120, 300, 321, false)]
    public void Validator_Bounds(int clip, int ttl, int kbps, bool valid) =>
        new PreviewOptionsValidator().Validate(new PreviewOptions
        {
            ClipSeconds = clip,
            UrlTtlSeconds = ttl,
            BitrateKbps = kbps,
            ShortTrackFullSeconds = Math.Max(clip, 135),
        }).IsValid.Should().Be(valid);

    [Fact]
    public void Validator_RefusesAShortTrackRuleShorterThanTheClip()
    {
        new PreviewOptionsValidator().Validate(new PreviewOptions { ClipSeconds = 120, ShortTrackFullSeconds = 100 }).IsValid.Should().BeFalse();
        new PreviewOptionsStartupValidator().Validate(null, new PreviewOptions { UrlTtlSeconds = 5 }).Failed.Should().BeTrue();
    }

    // ── Renderer (fake process runner) ──────────────────────────────────────

    private sealed class FakeRunner(ProcessRunResult result) : IProcessRunner
    {
        public List<(string File, IReadOnlyList<string> Args, TimeSpan Timeout)> Calls { get; } = [];

        public Task<ProcessRunResult> RunAsync(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken ct)
        {
            Calls.Add((fileName, arguments, timeout));
            return Task.FromResult(result);
        }
    }

    private static FfmpegPreviewRenderer Renderer(FakeRunner runner, PreviewOptions? o = null) => new(runner, Options.Create(o ?? new PreviewOptions()));

    [Fact]
    public async Task Render_BuildsTheExactArgumentList_AsAList()
    {
        FakeRunner runner = new(new ProcessRunResult(true, false, 0, "", ""));
        PreviewRenderResult r = await Renderer(runner, new PreviewOptions { FfmpegPath = "/usr/bin/ffmpeg" })
            .RenderAsync("/tmp/in file.wav", "/tmp/out.m4a", 390_000, 120_000, 128, default);
        r.Outcome.Should().Be(PreviewRenderOutcome.Rendered);
        runner.Calls.Should().ContainSingle();
        (string file, IReadOnlyList<string> args, TimeSpan timeout) = runner.Calls[0];
        file.Should().Be("/usr/bin/ffmpeg");
        timeout.Should().Be(TimeSpan.FromMinutes(5));
        args.Should().Equal(
            "-hide_banner", "-nostdin", "-loglevel", "error", "-y",
            "-ss", "390.000", "-t", "120.000", "-i", "/tmp/in file.wav",
            "-vn", "-map_metadata", "-1", "-ac", "2", "-ar", "44100",
            "-c:a", "aac", "-b:a", "128k",
            "-af", "afade=t=in:d=0.15,afade=t=out:st=119.850:d=0.15",
            "-movflags", "+faststart",
            "/tmp/out.m4a");
    }

    [Fact]
    public async Task Render_ReportsNonZeroExit_Timeout_AndMissingBinary()
    {
        (await Renderer(new FakeRunner(new ProcessRunResult(true, false, 1, "", "boom"))).RenderAsync("i", "o", 0, 1000, 128, default))
            .Outcome.Should().Be(PreviewRenderOutcome.Failed);
        (await Renderer(new FakeRunner(new ProcessRunResult(true, true, -1, "", ""))).RenderAsync("i", "o", 0, 1000, 128, default))
            .Outcome.Should().Be(PreviewRenderOutcome.TimedOut);
        (await Renderer(new FakeRunner(ProcessRunResult.NotStarted)).RenderAsync("i", "o", 0, 1000, 128, default))
            .Outcome.Should().Be(PreviewRenderOutcome.Unavailable);
    }

    [Fact]
    public async Task Failure_Details_NeverQuoteStderr()
    {
        PreviewRenderResult r = await Renderer(new FakeRunner(new ProcessRunResult(true, false, 1, "", "/tmp/secret/path: Invalid data")))
            .RenderAsync("i", "o", 0, 1000, 128, default);
        r.Detail.Should().Be("ffmpeg exited with code 1");
    }

    [Theory]
    [InlineData("200.000000\n", 200_000)]
    [InlineData("134.9995", 135_000)]
    [InlineData("N/A", null)]
    [InlineData("", null)]
    [InlineData("-3", null)]
    public async Task MeasureDuration_ParsesFfprobe(string stdout, int? expected)
    {
        FakeRunner runner = new(new ProcessRunResult(true, false, 0, stdout, ""));
        (await Renderer(runner).MeasureDurationMsAsync("in.wav", default)).Should().Be(expected);
        runner.Calls[0].File.Should().Be("ffprobe");
        runner.Calls[0].Args.Should().Equal("-v", "error", "-show_entries", "format=duration", "-of", "default=noprint_wrappers=1:nokey=1", "in.wav");
    }

    [Fact]
    public async Task MeasureDuration_IsNullWhenFfprobeIsMissingOrFails()
    {
        (await Renderer(new FakeRunner(ProcessRunResult.NotStarted)).MeasureDurationMsAsync("x", default)).Should().BeNull();
        (await Renderer(new FakeRunner(new ProcessRunResult(true, false, 1, "12", ""))).MeasureDurationMsAsync("x", default)).Should().BeNull();
    }

    [Fact]
    public async Task Availability_IsCheckedOnce()
    {
        FakeRunner missing = new(ProcessRunResult.NotStarted);
        FfmpegPreviewRenderer renderer = Renderer(missing);
        (await renderer.IsAvailableAsync(default)).Should().BeFalse();
        (await renderer.IsAvailableAsync(default)).Should().BeFalse();
        missing.Calls.Should().ContainSingle().Which.Args.Should().Equal("-hide_banner", "-version");
        (await Renderer(new FakeRunner(new ProcessRunResult(true, false, 0, "ffmpeg version 9", ""))).IsAvailableAsync(default)).Should().BeTrue();
    }

    [Fact]
    public async Task SystemProcessRunner_ReportsAMissingBinary_AsNotStarted()
    {
        ProcessRunResult r = await new SystemProcessRunner().RunAsync($"no-such-binary-{Guid.NewGuid():N}", ["-version"], TimeSpan.FromSeconds(5), default);
        r.Started.Should().BeFalse();
    }

    // ── Gateway selection (Preview:Worker:Mode) ──────────────────────────────

    private sealed class Env(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;
        public string ApplicationName { get; set; } = "SynthCrate.API";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static IAudioProcessingGateway GatewayFor(string environment, Dictionary<string, string?> settings)
    {
        IConfiguration config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton(Substitute.For<IAppDbContext>());
        services.AddSingleton(Substitute.For<IJobScheduler>());
        services.AddSingleton(TimeProvider.System);
        services.AddAudioProcessing(config, new Env(environment));
        return services.BuildServiceProvider().CreateScope().ServiceProvider.GetRequiredService<IAudioProcessingGateway>();
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public void ByDefault_TheGatewayIsThePreviewWorker(string environment) =>
        GatewayFor(environment, []).Should().BeOfType<PreviewAudioProcessingGateway>();

    [Fact]
    public void ModeOff_OrPreviewsOff_KeepTheEnvironmentsGateway()
    {
        GatewayFor("Development", new() { ["Preview:Worker:Mode"] = "Off" }).Should().BeOfType<DevAudioProcessingGateway>();
        GatewayFor("Production", new() { ["Preview:Enabled"] = "false" }).Should().BeOfType<NotConfiguredAudioProcessingGateway>();
    }

    [Fact]
    public async Task ThePreviewGateway_EnqueuesTheRenderJob()
    {
        IJobScheduler jobs = Substitute.For<IJobScheduler>();
        Guid id = Guid.NewGuid();
        await new PreviewAudioProcessingGateway(jobs).SubmitAsync(id, default);
        jobs.Received(1).EnqueuePreviewRender(id);
    }

    // ── Sync rule (PD147) ───────────────────────────────────────────────────

    [Fact]
    public void Sync_DropsThePreviewOfHiddenTakenDownOrDeletedTracks_Only()
    {
        PreviewSyncJob.MustNotBeHeard(InStatus(TrackStatus.Published)).Should().BeFalse();
        PreviewSyncJob.MustNotBeHeard(InStatus(TrackStatus.Processed)).Should().BeFalse();
        PreviewSyncJob.MustNotBeHeard(InStatus(TrackStatus.Hidden)).Should().BeTrue();
        PreviewSyncJob.MustNotBeHeard(InStatus(TrackStatus.TakenDown)).Should().BeTrue();
        Track deleted = InStatus(TrackStatus.Published);
        deleted.Delete(Now);
        PreviewSyncJob.MustNotBeHeard(deleted).Should().BeTrue();
    }

    [Fact]
    public void Logs_OfTheRenderer_AreNeverWritten() =>
        // The renderer takes no logger: nothing it sees (paths, stderr) can reach a log line.
        typeof(FfmpegPreviewRenderer).GetConstructors().Single().GetParameters()
            .Should().NotContain(p => typeof(ILogger).IsAssignableFrom(p.ParameterType));
}
