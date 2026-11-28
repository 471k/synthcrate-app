using System.Globalization;
using System.Text;

namespace SynthCrate.Application.Seo;

/// <summary>
/// Public slugs for catalog pages (risk-areas P6.1, built in P1 because tracks and releases need one from creation).
/// Unicode is normalised to FormD and diacritics are stripped; the result is lowercase ASCII letters, digits and
/// single hyphens, at most <see cref="MaxLength"/> characters. A title with nothing usable left (only emoji, say) gets
/// the short id alone. Collisions are resolved by the caller with <see cref="WithShortId"/>. No package.
/// </summary>
public static class SlugGenerator
{
    public const int MaxLength = 80;
    private const int ShortIdLength = 8;

    public static string Generate(string text)
    {
        string decomposed = text.Normalize(NormalizationForm.FormD);
        StringBuilder slug = new(decomposed.Length);
        bool pendingHyphen = false;
        foreach (char c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                continue;
            char lower = char.ToLowerInvariant(c);
            if (lower is (>= 'a' and <= 'z') or (>= '0' and <= '9'))
            {
                if (pendingHyphen && slug.Length > 0) slug.Append('-');
                pendingHyphen = false;
                slug.Append(lower);
            }
            else
            {
                pendingHyphen = true;
            }
        }

        string result = slug.ToString();
        if (result.Length > MaxLength) result = result[..MaxLength].TrimEnd('-');
        return result;
    }

    /// <summary>
    /// The slug with a short id appended (<c>{slug}-{shortId}</c>), kept within <see cref="MaxLength"/>; the short id
    /// alone when the slug is empty.
    /// </summary>
    public static string WithShortId(string slug, Guid id)
    {
        string shortId = id.ToString("N")[..ShortIdLength];
        if (slug.Length == 0) return shortId;
        int room = MaxLength - ShortIdLength - 1;
        string head = slug.Length > room ? slug[..room].TrimEnd('-') : slug;
        return $"{head}-{shortId}";
    }
}
