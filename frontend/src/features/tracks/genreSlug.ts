/**
 * The slug a new genre will get (D50 GS3, GS4), so the admin dialog can show it before saving. This mirrors the
 * server's `GenreSlug` (`Application/Catalog/Genres/GenreSlug.cs`), which decides: lower-case ASCII letters and digits,
 * "&" read as "and", every other run of characters one hyphen, at most 80 characters; a sub-genre's slug starts with its
 * family's; a slug that is taken gets "-2", "-3"…
 */
export const GENRE_NAME_MAX_LENGTH = 100;
const SLUG_MAX_LENGTH = 80;

function slugOf(text: string): string {
  const ascii = text.replace(/&/g, " and ").normalize("NFD").replace(/\p{Mn}/gu, "").toLowerCase();
  const slug = ascii.replace(/[^a-z0-9]+/g, "-").replace(/^-+|-+$/g, "");
  return slug.length > SLUG_MAX_LENGTH ? slug.slice(0, SLUG_MAX_LENGTH).replace(/-+$/, "") : slug;
}

function unique(slug: string, taken: ReadonlySet<string>): string {
  if (!taken.has(slug)) return slug;
  for (let n = 2; ; n++) {
    const suffix = `-${n}`;
    const head = slug.length + suffix.length > SLUG_MAX_LENGTH ? slug.slice(0, SLUG_MAX_LENGTH - suffix.length).replace(/-+$/, "") : slug;
    if (!taken.has(head + suffix)) return head + suffix;
  }
}

/** The slug `name` would get, under `familySlug` for a sub-genre; null while the name has no letter or digit. */
export function genreSlugPreview(name: string, familySlug: string | null, taken: ReadonlySet<string>): string | null {
  const own = slugOf(name);
  if (own.length === 0) return null;
  if (familySlug === null) return unique(own, taken);
  const joined = `${familySlug}-${own}`;
  return unique(joined.length > SLUG_MAX_LENGTH ? joined.slice(0, SLUG_MAX_LENGTH).replace(/-+$/, "") : joined, taken);
}

/** Why a genre name can't be saved, in the server's words, or null when it can. */
export function genreNameError(name: string): string | null {
  const trimmed = name.trim();
  if (trimmed.length === 0) return "Give the genre a name.";
  if (trimmed.length > GENRE_NAME_MAX_LENGTH) return `A genre name can have at most ${GENRE_NAME_MAX_LENGTH} characters.`;
  if (slugOf(trimmed).length === 0) return "Give the genre a name with letters or numbers in it.";
  return null;
}
