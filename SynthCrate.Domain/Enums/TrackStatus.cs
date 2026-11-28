namespace SynthCrate.Domain.Enums;

/// <summary>Lifecycle of a track (instructions §9.1). Only <see cref="Published"/> can be publicly visible.</summary>
public enum TrackStatus
{
    Uploaded,
    Processing,
    Processed,
    Published,
    Failed,
    Hidden,
    TakenDown,
}
