namespace SynthCrate.Application.Catalog.Search;

/// <summary>
/// D53 (DS3): what a search box's text becomes. Full-text search (MySQL <c>MATCH … AGAINST</c> in boolean mode) takes
/// each word of three characters or more as <c>+word*</c> (every word required, each a prefix), after the boolean
/// operators <c>+ - &lt; &gt; ( ) ~ * " @</c> are taken out so nobody can write their own operators. Words shorter than
/// the index's smallest token (3, MySQL's default) and InnoDB's default stopwords can't be found by the index, so they
/// are left out of it; when no word is left the search is a prefix <c>LIKE</c> on the whole text, with
/// <c>%</c>, <c>_</c> and <c>\</c> escaped. The text is never logged or stored.
/// </summary>
public sealed record CatalogSearchTerms(string? BooleanQuery, string LikePrefix, string LikeWordPrefix)
{
    public const char LikeEscape = '\\';

    /// <summary>The words a search keeps at most (the rest are ignored).</summary>
    public const int MaxWords = 8;

    private static readonly char[] Operators = ['+', '-', '<', '>', '(', ')', '~', '*', '"', '@'];

    /// <summary>InnoDB's default full-text stopwords of three letters or more: the index never holds them.</summary>
    private static readonly HashSet<string> Stopwords = new(StringComparer.OrdinalIgnoreCase)
    {
        "about", "are", "com", "for", "from", "how", "that", "the", "this", "was", "what", "when", "where", "who",
        "will", "with", "und", "www",
    };

    public bool UsesFullText => BooleanQuery is not null;

    public static CatalogSearchTerms Parse(string text)
    {
        string trimmed = text.Trim();
        char[] cleaned = trimmed.Select(c => Array.IndexOf(Operators, c) >= 0 ? ' ' : c).ToArray();
        List<string> words = new string(cleaned)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(w => w.Length >= 3 && !Stopwords.Contains(w))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaxWords)
            .ToList();
        string? booleanQuery = words.Count == 0 ? null : string.Join(' ', words.Select(w => $"+{w}*"));
        string escaped = EscapeLike(trimmed);
        return new CatalogSearchTerms(booleanQuery, escaped + "%", "% " + escaped + "%");
    }

    public static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}
