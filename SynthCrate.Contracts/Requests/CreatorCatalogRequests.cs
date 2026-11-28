namespace SynthCrate.Contracts.Requests;

/// <summary>A new release for the caller's own creator profile; it starts as a draft.</summary>
public record CreateReleaseRequest(string Title);

public record UpdateReleaseRequest(string Title);

/// <summary>A new track on one of the caller's releases; it starts as Uploaded, awaiting its audio file.</summary>
public record CreateTrackRequest(Guid ReleaseId, string Title, Guid? GenreId = null);

public record UpdateTrackRequest(string Title, Guid? GenreId = null);
