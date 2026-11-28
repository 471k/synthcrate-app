namespace SynthCrate.Domain.Entities;

/// <summary>A catalog genre. Genres can nest through <see cref="ParentGenreId"/>.</summary>
public class Genre
{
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
}
