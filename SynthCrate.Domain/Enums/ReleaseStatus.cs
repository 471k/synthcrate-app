namespace SynthCrate.Domain.Enums;

/// <summary>Lifecycle of a release. A single is a release with one track.</summary>
public enum ReleaseStatus
{
    Draft,
    Published,
    Hidden,
    TakenDown,
}
