namespace SynthCrate.Domain.Exceptions;

public class ServiceUnavailableException(string message) : DomainException(message);
