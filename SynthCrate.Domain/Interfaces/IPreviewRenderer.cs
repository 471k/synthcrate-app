namespace SynthCrate.Domain.Interfaces;

/// <summary>How one preview render ended.</summary>
public enum PreviewRenderOutcome
{
    Rendered,

    /// <summary>The encoder ran and failed (a non-zero exit, or no output).</summary>
    Failed,

    /// <summary>The encoder ran past its time budget and was stopped.</summary>
    TimedOut,

    /// <summary>The encoder binary could not be started (not on the PATH, or no such file).</summary>
    Unavailable,
}

/// <summary>A render's outcome and a short reason for the logs (never a path, key or URL).</summary>
public sealed record PreviewRenderResult(PreviewRenderOutcome Outcome, string? Detail = null)
{
    public static readonly PreviewRenderResult Rendered = new(PreviewRenderOutcome.Rendered);
}

/// <summary>
/// Makes a preview clip from an original on local disk (PD140; spec desktop-spec-preview-rendition-2026-12-17 §4.2). The
/// worker job downloads the original through <see cref="IAudioStorage.OpenReadAsync"/> to a temp file, calls this, and
/// uploads the result to a server-built key: this port never sees storage, keys or URLs. The implementation is
/// <c>FfmpegPreviewRenderer</c> (a system binary, run with an argument list, never a shell string).
/// </summary>
public interface IPreviewRenderer
{
    /// <summary>Whether the encoder can be started here. Checked once per process and remembered.</summary>
    Task<bool> IsAvailableAsync(CancellationToken ct);

    /// <summary>The file's duration in milliseconds, or null when it can't be measured.</summary>
    Task<int?> MeasureDurationMsAsync(string inputPath, CancellationToken ct);

    /// <summary>
    /// Encodes <paramref name="durationMs"/> from <paramref name="startMs"/> of the input to AAC in MP4 with the index at
    /// the front, 44.1 kHz stereo at <paramref name="bitrateKbps"/>, with a 150 ms fade in and out.
    /// </summary>
    Task<PreviewRenderResult> RenderAsync(string inputPath, string outputPath, int startMs, int durationMs, int bitrateKbps, CancellationToken ct);
}
