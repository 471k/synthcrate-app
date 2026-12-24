using FluentValidation;

namespace SynthCrate.Application.Previews;

/// <summary>Where preview clips are made (<c>Preview:Worker:Mode</c>).</summary>
public enum PreviewWorkerMode
{
    /// <summary>No preview worker: uploads go to the gateway this environment had before previews (F12).</summary>
    Off,

    /// <summary>A Hangfire job in the API process runs ffmpeg (it must be on the PATH or at <c>Preview:FfmpegPath</c>).</summary>
    InProcess,
}

/// <summary>
/// Preview clips and their delivery (configuration section <c>Preview</c>; spec desktop-spec-preview-rendition-2026-12-17).
/// <see cref="Enabled"/> is on by default (PD143) and is the kill switch: off, the preview endpoints answer 404, no play
/// control renders and no new preview is made, with no code change. Clip length and placement are PD140; delivery by
/// short presigned reads from the private audio bucket is PD141.
/// </summary>
public class PreviewOptions
{
    public const string SectionName = "Preview";

    /// <summary>PD143: on. Turning it off hides every preview at once (the endpoints answer 404).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>PD140: a 120-second clip from the middle of the track.</summary>
    public int ClipSeconds { get; set; } = 120;

    /// <summary>PD140: 128 kbps AAC.</summary>
    public int BitrateKbps { get; set; } = 128;

    /// <summary>PD141: how long a presigned preview URL lives (5 minutes).</summary>
    public int UrlTtlSeconds { get; set; } = 300;

    /// <summary>PD140: a track this long or shorter is previewed whole (the clip plus 15 seconds).</summary>
    public int ShortTrackFullSeconds { get; set; } = 135;

    /// <summary>The ffmpeg binary: a name looked up on the PATH, or a full path. A system binary, not a package.</summary>
    public string FfmpegPath { get; set; } = "ffmpeg";

    /// <summary>ffprobe, shipped with ffmpeg: measures the original's duration while no audio inspector exists (F12).</summary>
    public string FfprobePath { get; set; } = "ffprobe";

    /// <summary>
    /// PD154: how many tracks without a preview the daily sweep (<c>PreviewBackfillJob</c>) queues a run. 0 turns the
    /// sweep off.
    /// </summary>
    public int BackfillBatchSize { get; set; } = 25;

    /// <summary>PD154: how long the sweep leaves a track alone after queueing it (7 days), whatever came of the render.</summary>
    public int BackfillRetryHours { get; set; } = 168;

    public PreviewWorkerOptions Worker { get; set; } = new();

    /// <summary>The worker mode in force: the configured one, else <c>InProcess</c> while previews are enabled.</summary>
    public PreviewWorkerMode EffectiveWorkerMode =>
        !Enabled ? PreviewWorkerMode.Off : Worker.Mode ?? PreviewWorkerMode.InProcess;
}

public class PreviewWorkerOptions
{
    /// <summary>Unset: <c>InProcess</c> while <see cref="PreviewOptions.Enabled"/>, else <c>Off</c>.</summary>
    public PreviewWorkerMode? Mode { get; set; }

    /// <summary>Attempts per preview before the track fails (each a full download, render and upload).</summary>
    public int MaxAttempts { get; set; } = 3;

    /// <summary>The longest one ffmpeg or ffprobe run may take before it is stopped.</summary>
    public int TimeoutSeconds { get; set; } = 300;
}

/// <summary>Bounds for <see cref="PreviewOptions"/>; checked at startup, so a bad value refuses to start.</summary>
public class PreviewOptionsValidator : AbstractValidator<PreviewOptions>
{
    public PreviewOptionsValidator()
    {
        RuleFor(o => o.ClipSeconds).InclusiveBetween(30, 300).WithMessage("Preview:ClipSeconds must be between 30 and 300.");
        RuleFor(o => o.UrlTtlSeconds).InclusiveBetween(60, 900).WithMessage("Preview:UrlTtlSeconds must be between 60 and 900.");
        RuleFor(o => o.BitrateKbps).InclusiveBetween(64, 320).WithMessage("Preview:BitrateKbps must be between 64 and 320.");
        RuleFor(o => o.ShortTrackFullSeconds)
            .GreaterThanOrEqualTo(o => o.ClipSeconds)
            .WithMessage("Preview:ShortTrackFullSeconds must be at least Preview:ClipSeconds.")
            .LessThanOrEqualTo(900)
            .WithMessage("Preview:ShortTrackFullSeconds must be 900 or less.");
        RuleFor(o => o.FfmpegPath).NotEmpty().WithMessage("Preview:FfmpegPath must name the ffmpeg binary.");
        RuleFor(o => o.FfprobePath).NotEmpty().WithMessage("Preview:FfprobePath must name the ffprobe binary.");
        RuleFor(o => o.BackfillBatchSize).InclusiveBetween(0, 200).WithMessage("Preview:BackfillBatchSize must be between 0 and 200.");
        RuleFor(o => o.BackfillRetryHours).InclusiveBetween(24, 720).WithMessage("Preview:BackfillRetryHours must be between 24 and 720.");
        RuleFor(o => o.Worker.MaxAttempts).InclusiveBetween(1, 3).WithMessage("Preview:Worker:MaxAttempts must be between 1 and 3.");
        RuleFor(o => o.Worker.TimeoutSeconds).InclusiveBetween(10, 300).WithMessage("Preview:Worker:TimeoutSeconds must be between 10 and 300.");
    }
}

/// <summary>The part of a track a preview covers.</summary>
public readonly record struct PreviewWindow(int StartMs, int DurationMs)
{
    /// <summary>
    /// PD140: a track of <paramref name="shortTrackFullSeconds"/> or less is previewed whole from 0; a longer one gets
    /// <paramref name="clipSeconds"/> centred on its middle: <c>start = clamp((duration - clip) / 2, 0, duration - clip)</c>.
    /// A duration of 0 or less gives an empty window, which the worker refuses.
    /// </summary>
    public static PreviewWindow For(int trackDurationMs, int clipSeconds, int shortTrackFullSeconds)
    {
        if (trackDurationMs <= 0) return new PreviewWindow(0, 0);
        int clipMs = clipSeconds * 1000;
        if (trackDurationMs <= shortTrackFullSeconds * 1000L || trackDurationMs <= clipMs)
            return new PreviewWindow(0, trackDurationMs);
        int start = Math.Clamp((trackDurationMs - clipMs) / 2, 0, trackDurationMs - clipMs);
        return new PreviewWindow(start, clipMs);
    }
}
