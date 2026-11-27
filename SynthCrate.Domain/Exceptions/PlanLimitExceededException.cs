namespace SynthCrate.Domain.Exceptions;

public class PlanLimitExceededException(string message) : DomainException(message);
