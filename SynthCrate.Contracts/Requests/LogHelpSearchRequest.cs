namespace SynthCrate.Contracts.Requests;

public record LogHelpSearchRequest(
    string Query,
    int ResultCount);
