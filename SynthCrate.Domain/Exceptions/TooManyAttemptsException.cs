namespace SynthCrate.Domain.Exceptions;

/// <summary>
/// D51 (AS4, AS10): too many attempts in a short time (failed account confirmations, or confirmation links asked
/// for). Answers 429 with a Retry-After header. The message is plain language and names no check.
/// </summary>
public class TooManyAttemptsException(string message, TimeSpan retryAfter) : DomainException(message)
{
    public TimeSpan RetryAfter { get; } = retryAfter;
}
