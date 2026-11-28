namespace SynthCrate.Domain.Exceptions;

/// <summary>
/// A public page whose content was taken down by a moderation decision (design choice D11b, risk-areas P5.4): 410 Gone
/// with the standard error body and nothing of the content. Anything else not visible stays 404.
/// </summary>
public sealed class GoneException(string message) : DomainException(message);
