namespace SynthCrate.Domain.Exceptions;

/// <summary>D68 (SE11): the caller has to confirm their email first. 403 with the code <c>EMAIL_NOT_CONFIRMED</c>.</summary>
public class EmailNotConfirmedException()
    : DomainException("Confirm your email address first. We can send the link again.");
