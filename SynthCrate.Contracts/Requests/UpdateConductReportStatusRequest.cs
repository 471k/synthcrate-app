namespace SynthCrate.Contracts.Requests;

public record UpdateConductReportStatusRequest(string Status, string? ResolutionNote = null);
