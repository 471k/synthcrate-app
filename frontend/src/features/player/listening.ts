/**
 * Measured listening time for one play session of a track (D60 P4, spec §4.6). The player sends `startPlay` once when
 * the session's playback first starts, and `completePlay` once when the session has accumulated the server's
 * `MinListenSeconds` (sent with the preview link as `minListenMs`). Only time actually played counts: a seek, scrubbing
 * on the slider, a pause and a gap between ticks larger than {@link MAX_TICK_SECONDS} add nothing. The server stays the
 * judge (timing, single use, dedupe, caps).
 */
export interface ListeningSession {
  /** The player slice's `session`: a new one for every track started (not for a resume or a re-resolved link). */
  session: number;
  trackId: string;
  clientEventId: string;
  /** The play token, once `startPlay` has answered; null while counting is off or refused (then nothing completes). */
  token: string | null;
  started: boolean;
  completed: boolean;
  listenedMs: number;
  /** The element's time at the last tick, or null right after a start, a resume or a seek. */
  lastTime: number | null;
}

/** Ticks (`timeupdate`) come every 15 to 250 ms, slower in a background tab; a larger jump is a seek, not listening. */
export const MAX_TICK_SECONDS = 5;

function uuid(): string {
  if (typeof crypto.randomUUID === "function") return crypto.randomUUID();
  const b = crypto.getRandomValues(new Uint8Array(16));
  b[6] = (b[6] & 0x0f) | 0x40;
  b[8] = (b[8] & 0x3f) | 0x80;
  const h = Array.from(b, (x) => x.toString(16).padStart(2, "0")).join("");
  return `${h.slice(0, 8)}-${h.slice(8, 12)}-${h.slice(12, 16)}-${h.slice(16, 20)}-${h.slice(20)}`;
}

export function newSession(session: number, trackId: string): ListeningSession {
  return { session, trackId, clientEventId: uuid(), token: null, started: false, completed: false, listenedMs: 0, lastTime: null };
}

/** Start measuring again from here (playback started or resumed, or the listener moved the position). */
export function resetBaseline(s: ListeningSession, currentTime: number): void {
  s.lastTime = currentTime;
}

/** A tick while playing: adds the time played since the last tick, unless the element is seeking or jumped. */
export function addListening(s: ListeningSession, currentTime: number, seeking: boolean): void {
  if (seeking || s.lastTime === null) {
    s.lastTime = currentTime;
    return;
  }
  const delta = currentTime - s.lastTime;
  s.lastTime = currentTime;
  if (delta > 0 && delta <= MAX_TICK_SECONDS) s.listenedMs += delta * 1000;
}

/** Complete once: a token is in hand, it hasn't been sent, and the session has listened long enough. */
export function shouldComplete(s: ListeningSession, minListenMs: number): boolean {
  return typeof s.token === "string" && s.token.length > 0 && !s.completed && minListenMs > 0 && s.listenedMs >= minListenMs;
}
