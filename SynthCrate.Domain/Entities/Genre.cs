using SynthCrate.Domain.Exceptions;

namespace SynthCrate.Domain.Entities;

/// <summary>
/// A catalog genre (D50, PD99). A genre is a <em>family</em> (<see cref="ParentGenreId"/> null) or a <em>sub-genre</em> of
/// one family; families never nest deeper (GS1, checked where genres are created). A genre is never deleted: it is
/// switched off (<see cref="IsActive"/>, GS2), so tracks that have it keep it. The slug is set once and never changes
/// (GS3), so a rename keeps the genre page's address.
/// </summary>
public class Genre
{
    public const int NameMaxLength = 100;

    private Genre() { }

    public Genre(string name, string slug, Guid? parentGenreId = null)
    {
        Name = name;
        Slug = slug;
        ParentGenreId = parentGenreId;
    }

    public Guid Id { get; private set; } = Guid.NewGuid();
    public string Name { get; private set; } = string.Empty;
    public string Slug { get; private set; } = string.Empty;
    public Guid? ParentGenreId { get; private set; }

    /// <summary>False: not offered for new choices. Tracks that have it keep it, and its page and chart stay (GS2).</summary>
    public bool IsActive { get; private set; } = true;

    public bool IsFamily => ParentGenreId is null;

    /// <summary>Changes the display name. The slug stays as it is (GS3).</summary>
    public void Rename(string name)
    {
        string trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length == 0) throw new BusinessRuleViolationException("Give the genre a name.");
        if (trimmed.Length > NameMaxLength) throw new BusinessRuleViolationException($"A genre name can have at most {NameMaxLength} characters.");
        Name = trimmed;
    }

    public void SetActive(bool active) => IsActive = active;
}
