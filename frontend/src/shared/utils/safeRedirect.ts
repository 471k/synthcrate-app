/**
 * A `?redirect=` value, or "" when it isn't a path on this site. The address bar is anyone's to write, so an address of
 * another site is never handed to navigate(). The browser's own parser decides: it also reads `/\other.example` and
 * `/<tab>/other.example` as another site, which a look at the first characters misses.
 */
export function safeRedirect(value: string | null): string {
  if (!value?.startsWith("/")) return "";
  try {
    return new URL(value, window.location.origin).origin === window.location.origin ? value : "";
  } catch {
    return "";
  }
}
