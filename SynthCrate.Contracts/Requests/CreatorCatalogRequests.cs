using System.Text.Json.Serialization;

namespace SynthCrate.Contracts.Requests;

/// <summary>A new release for the caller's own creator profile; it starts as a draft.</summary>
public record CreateReleaseRequest(string Title);

public record UpdateReleaseRequest(string Title);

/// <summary>
/// A new track on one of the caller's releases; it starts as Uploaded, awaiting its audio file. <c>GenreId</c> is a
/// family and <c>SubGenreId</c> one of that family's sub-genres (D50 GS1); both may be null here, the genre is chosen
/// on the track's page before publishing (GS6).
/// </summary>
public record CreateTrackRequest(Guid ReleaseId, string Title, Guid? GenreId, Guid? SubGenreId);

/// <summary>
/// A track's details (D50 GS7). <c>GenreId</c> and <c>SubGenreId</c> have no default and must both be in the body, as a
/// value or as an explicit null: a body without them is refused (400), so a title-only update can never clear the
/// genre. An explicit null clears it.
/// </summary>
public record UpdateTrackRequest(string Title, [property: JsonRequired] Guid? GenreId, [property: JsonRequired] Guid? SubGenreId);
