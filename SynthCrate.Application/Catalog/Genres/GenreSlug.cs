using SynthCrate.Application.Seo;

namespace SynthCrate.Application.Catalog.Genres;

/// <summary>
/// Genre slugs (D50 GS3, GS4): made once from the name, never changed afterwards. ASCII, lower case, "&amp;" becomes
/// "and", every other run of punctuation or spaces one hyphen, at most <see cref="MaxLength"/> characters. A
/// sub-genre's slug starts with its family's, so "Raw / Deep / Hypnotic" can exist under Techno and under Trance.
/// </summary>
public static class GenreSlug
{
    public const int MaxLength = SlugGenerator.MaxLength;

    /// <summary>The slug of a family called <paramref name="name"/>; empty when the name has no letter or digit.</summary>
    public static string From(string name) => SlugGenerator.Generate(name.Replace("&", " and "));

    /// <summary>The slug of a sub-genre: the family's slug, a hyphen, the sub-genre's own; empty when the name gives none.</summary>
    public static string ForSubGenre(string familySlug, string name)
    {
        string own = From(name);
        if (own.Length == 0) return string.Empty;
        string slug = $"{familySlug}-{own}";
        return slug.Length > MaxLength ? slug[..MaxLength].TrimEnd('-') : slug;
    }

    /// <summary>
    /// <paramref name="slug"/> when it is free, else the first of <c>slug-2</c>, <c>slug-3</c>… that is, kept within
    /// <see cref="MaxLength"/> by shortening the base.
    /// </summary>
    public static string Unique(string slug, IReadOnlySet<string> taken)
    {
        if (!taken.Contains(slug)) return slug;
        for (int n = 2; ; n++)
        {
            string suffix = $"-{n}";
            string head = slug.Length + suffix.Length > MaxLength ? slug[..(MaxLength - suffix.Length)].TrimEnd('-') : slug;
            string candidate = head + suffix;
            if (!taken.Contains(candidate)) return candidate;
        }
    }
}
