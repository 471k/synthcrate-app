namespace SynthCrate.Domain.Exceptions;

/// <summary>
/// A public slug that moved (risk-areas P6.1): 301 Moved Permanently with <see cref="Location"/>, the path of the same
/// resource under its current slug.
/// </summary>
public sealed class MovedPermanentlyException(string location) : DomainException($"Moved to {location}.")
{
    public string Location { get; } = location;
}
