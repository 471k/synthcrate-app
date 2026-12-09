/**
 * D53 (L6, DX2): the generated cover placeholder. A release (or, where the row carries no release, a track) always gets
 * the same one of eight two-colour gradients, from a stable hash of its key. The class strings are written out whole so
 * Tailwind generates them; the colours are theme tokens (`--color-cover-N-from/to`, light and dark).
 */
export const COVER_GRADIENTS = [
  "from-cover-1-from to-cover-1-to",
  "from-cover-2-from to-cover-2-to",
  "from-cover-3-from to-cover-3-to",
  "from-cover-4-from to-cover-4-to",
  "from-cover-5-from to-cover-5-to",
  "from-cover-6-from to-cover-6-to",
  "from-cover-7-from to-cover-7-to",
  "from-cover-8-from to-cover-8-to",
] as const;

/** FNV-1a (32-bit) over the key's UTF-16 code units: fast, stable across sessions and browsers. */
export function hashKey(key: string): number {
  let hash = 0x811c9dc5;
  for (let i = 0; i < key.length; i++) {
    hash ^= key.charCodeAt(i);
    hash = Math.imul(hash, 0x01000193);
  }
  return hash >>> 0;
}

/** Which of the eight pairs a key gets (0–7). No key: the first. */
export function coverGradientIndex(key: string | null | undefined): number {
  return key ? hashKey(key) % COVER_GRADIENTS.length : 0;
}

export function coverGradientClass(key: string | null | undefined): string {
  return COVER_GRADIENTS[coverGradientIndex(key)];
}
