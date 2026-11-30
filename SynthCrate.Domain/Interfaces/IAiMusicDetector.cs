using SynthCrate.Domain.AiDetection;

namespace SynthCrate.Domain.Interfaces;

/// <summary>
/// An AI-music detector (AI detection P1.7, AD1): vendor-neutral, so a second vendor (SoundPatrol,
/// <c>docs/specs/ai-detection-soundpatrol.md</c>) can sit beside SH Labs. The audio URL is a short-lived presigned
/// read URL: a bearer credential to unreleased audio, so implementations must never log it.
/// </summary>
public interface IAiMusicDetector
{
    /// <summary>The vendor name stored on each scan, e.g. "ShLabs".</summary>
    string Vendor { get; }

    /// <summary>False when the vendor has no credentials; the dispatcher then leaves scans pending.</summary>
    bool IsConfigured { get; }

    Task<AiDetectionOutcome> DetectAsync(Uri audioUrl, CancellationToken ct);
}
