import type { AiClassification, VocalsMode } from "@/features/tracks/tracks.types";

/**
 * One track the player can play (D60): what the bar shows and what the preview is asked for with. The queue is the list
 * the row was played from, in that list's order (next and previous only; a visible queue is L4, PD123).
 */
export interface QueueTrack {
  id: string;
  slug: string;
  title: string;
  creatorName: string | null;
  creatorSlug: string | null;
  coverUrl: string | null;
  generatorName: string | null;
  vocalsMode?: VocalsMode | null;
  aiClassification?: AiClassification | null;
  partOrigins?: string | null;
  /**
   * The creator's own audition on `/creator/tracks/:id` (any state that has a preview, also unpublished): the link comes
   * from the creator endpoint, which checks ownership, instead of the public one.
   */
  audition?: boolean;
}

/**
 * `GET /api/v1/tracks/{slug}/preview` and `GET /api/v1/creator/tracks/{id}/preview` (PD141). `url` is a presigned read
 * that stops working at `expiresAt` (5 minutes): never store, log or share it. The clip starts `startMs` into the track
 * and lasts `durationMs` (120 s from the middle, or the whole track when it is 135 s or shorter, PD140).
 */
export interface TrackPreview {
  url: string;
  expiresAt: string;
  startMs: number;
  durationMs: number;
  trackDurationMs: number | null;
  /** The live `Plays:MinListenSeconds` in ms (P4): measured listening after which the play is completed. */
  minListenMs: number;
}
