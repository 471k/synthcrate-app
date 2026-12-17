namespace SynthCrate.Contracts.Responses;

/// <summary>
/// A preview clip's short-lived link (PD141) and where the clip sits in the track (PD140). <paramref name="Url"/> is a
/// presigned read that stops working at <paramref name="ExpiresAt"/> (5 minutes): never cache, store or log it.
/// <paramref name="TrackDurationMs"/> is null when the track's length is not known.
/// </summary>
public record TrackPreviewResponse(string Url, DateTime ExpiresAt, int StartMs, int DurationMs, int? TrackDurationMs);
