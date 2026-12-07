using System.Text.Json.Serialization;

namespace SynthCrate.Contracts.Requests;

/// <summary>A new genre (admin, D50): a family, or with <c>ParentGenreId</c> a sub-genre of that family.</summary>
public record CreateGenreRequest(string Name, Guid? ParentGenreId = null);

/// <summary>
/// Renames a genre or switches it off or on (admin, D50). The slug never changes (GS3). <c>IsActive</c> must be in the
/// body: a rename that leaves it out is refused (400), so it can't switch the genre off by accident.
/// </summary>
public record UpdateGenreRequest(string Name, [property: JsonRequired] bool IsActive);
