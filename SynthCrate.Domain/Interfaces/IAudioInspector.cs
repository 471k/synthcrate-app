namespace SynthCrate.Domain.Interfaces;

/// <summary>What an audio inspection found. <see cref="Unavailable"/> means no inspector is configured (F12).</summary>
public record AudioInspectionResult(bool Available, int? DurationMs, int? BitrateKbps)
{
    public static readonly AudioInspectionResult Unavailable = new(false, null, null);
}

/// <summary>
/// Reads an uploaded original's duration and bitrate (risk-areas P3.1). The real inspector is decision F12
/// (docs/specs/audio-inspection-and-worker.md); until then only <c>NotConfiguredAudioInspector</c> exists, so
/// duration and bitrate caps are not enforced and each accepted track is marked pending inspection.
/// </summary>
public interface IAudioInspector
{
    Task<AudioInspectionResult> InspectAsync(string objectKey, CancellationToken ct);
}
