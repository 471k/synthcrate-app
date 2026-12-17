namespace SynthCrate.Contracts.Responses;

/// <summary>
/// A preview clip's short-lived link (PD141) and where the clip sits in the track (PD140). <paramref name="Url"/> is a
/// presigned read that stops working at <paramref name="ExpiresAt"/> (5 minutes): never cache, store or log it.
/// <paramref name="TrackDurationMs"/> is null when the track's length is not known. <paramref name="MinListenMs"/> is the
/// live <c>Plays:MinListenSeconds</c> (D60 P4): after that much measured listening the player completes the play, so the
/// client never keeps a second copy of the rule.
/// </summary>
public record TrackPreviewResponse(string Url, DateTime ExpiresAt, int StartMs, int DurationMs, int? TrackDurationMs, int MinListenMs);
