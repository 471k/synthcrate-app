namespace SynthCrate.Contracts.Requests;

public record RequestChangeEmailRequest(string CurrentPassword, string NewEmail);
