namespace SynthCrate.Domain.Interfaces;

/// <summary>
/// Hands an uploaded track's original to audio processing (renditions, duration, loudness). The real worker is open
/// decision F12 (docs/specs/audio-inspection-and-worker.md), so two implementations exist:
/// <c>NotConfiguredAudioProcessingGateway</c> (the default everywhere: the track stays <c>Uploaded</c>) and
/// <c>DevAudioProcessingGateway</c> (Development and the test environment only: moves the track straight to
/// <c>Processed</c> with no transcoding, so end-to-end tests can publish).
/// </summary>
public interface IAudioProcessingGateway
{
    Task SubmitAsync(Guid trackId, CancellationToken ct);
}
