namespace SynthCrate.Domain.Exceptions;

public class ChangeEmailTokenInvalidException()
    : DomainException("This email-change link is invalid or has expired.");
