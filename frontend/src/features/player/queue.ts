import type { AiClassification, VocalsMode } from "@/features/tracks/tracks.types";
import type { QueueTrack } from "./player.types";

/** What a list row or a page knows about a track; a release page's rows have no creator or cover of their own. */
export interface PlayableSource {
  id: string;
  slug: string;
  title: string;
  creatorName?: string | null;
  creatorSlug?: string | null;
  coverUrl?: string | null;
  generatorName?: string | null;
  vocalsMode?: VocalsMode | null;
  aiClassification?: AiClassification | null;
  partOrigins?: string | null;
  hasPreview?: boolean;
}

export function toQueueTrack(t: PlayableSource, extra?: Partial<QueueTrack>): QueueTrack {
  return {
    id: t.id,
    slug: t.slug,
    title: t.title,
    creatorName: t.creatorName ?? null,
    creatorSlug: t.creatorSlug ?? null,
    coverUrl: t.coverUrl ?? null,
    generatorName: t.generatorName ?? null,
    vocalsMode: t.vocalsMode ?? null,
    aiClassification: t.aiClassification ?? null,
    partOrigins: t.partOrigins ?? null,
    ...extra,
  };
}

/** A list's play queue: its tracks that have a preview, in the list's order. */
export function toQueue(tracks: readonly PlayableSource[], extra?: Partial<QueueTrack>): QueueTrack[] {
  return tracks.filter((t) => t.hasPreview).map((t) => toQueueTrack(t, extra));
}
