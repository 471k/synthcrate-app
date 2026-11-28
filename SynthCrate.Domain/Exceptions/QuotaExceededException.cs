namespace SynthCrate.Domain.Exceptions;

/// <summary>
/// A creator's upload quota is used up (risk-areas P3.3). Time-based limits carry <see cref="RetryAfter"/> and
/// answer 429 with a Retry-After header; the others answer 403. The message is plain language for the creator.
/// </summary>
public class QuotaExceededException(string message, TimeSpan? retryAfter = null) : DomainException(message)
{
    public TimeSpan? RetryAfter { get; } = retryAfter;
}
