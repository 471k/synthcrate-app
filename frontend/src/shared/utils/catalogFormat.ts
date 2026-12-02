/** Formatting shared by the public catalog's track lists and pages (D24). */

/** A track length as `m:ss` (`245000` → `4:05`). */
export function formatDuration(ms: number): string {
  const total = Math.round(ms / 1000);
  return `${Math.floor(total / 60)}:${String(total % 60).padStart(2, "0")}`;
}

/**
 * A release date as "15 Jun 2026" (day, short month, year; en-GB order on every locale, like the rest of the copy).
 * In UTC, like the chart weeks, so every visitor sees the same day for the same track.
 */
export function formatReleaseDate(iso: string): string {
  return new Date(iso).toLocaleDateString("en-GB", { day: "numeric", month: "short", year: "numeric", timeZone: "UTC" });
}
