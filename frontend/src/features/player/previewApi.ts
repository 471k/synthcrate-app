import { createApi } from "@reduxjs/toolkit/query/react";
import type { FetchBaseQueryError } from "@reduxjs/toolkit/query";
import { baseQuery } from "@/shared/api/baseQuery";
import { failed, previewResolved, previewUnavailable } from "./playerSlice";
import type { TrackPreview } from "./player.types";

/** A 404 from a preview endpoint; `off` when previews are switched off (`Preview:Enabled` false, code PREVIEWS_OFF). */
function notFound(error: unknown): { off: boolean } | null {
  const e = error as { error?: FetchBaseQueryError } | undefined;
  const fe = e?.error;
  if (!fe || fe.status !== 404) return null;
  const code = (fe.data as { code?: unknown } | undefined)?.code;
  return { off: code === "PREVIEWS_OFF" };
}

/**
 * Preview links (D60, PD141). The player asks for one when a track starts; the answer (a link, or a 404) stays in the
 * RTK Query cache per track and attempt, and a 404 also marks the track in the player slice so its row control hides
 * and lists don't ask again. The slice's `attempt` is part of the argument, so every start, retry and re-resolve asks
 * for a fresh link (a link is valid 5 minutes; an expired one is re-resolved once by `PlayerHost`).
 */
export const previewApi = createApi({
  reducerPath: "previewApi",
  baseQuery,
  keepUnusedDataFor: 60,
  endpoints: (builder) => ({
    getTrackPreview: builder.query<TrackPreview, { trackId: string; slug: string; attempt: number }>({
      query: ({ slug }) => `tracks/${encodeURIComponent(slug)}/preview`,
      async onQueryStarted({ trackId }, { dispatch, queryFulfilled }) {
        try {
          const { data } = await queryFulfilled;
          dispatch(previewResolved({ trackId, startMs: data.startMs, durationMs: data.durationMs, trackDurationMs: data.trackDurationMs }));
        } catch (error) {
          const missing = notFound(error);
          dispatch(missing ? previewUnavailable({ trackId, off: missing.off }) : failed());
        }
      },
    }),
    getCreatorTrackPreview: builder.query<TrackPreview, { trackId: string; attempt: number }>({
      query: ({ trackId }) => `creator/tracks/${encodeURIComponent(trackId)}/preview`,
      async onQueryStarted({ trackId }, { dispatch, queryFulfilled }) {
        try {
          const { data } = await queryFulfilled;
          dispatch(previewResolved({ trackId, startMs: data.startMs, durationMs: data.durationMs, trackDurationMs: data.trackDurationMs }));
        } catch (error) {
          const missing = notFound(error);
          dispatch(missing ? previewUnavailable({ trackId, off: missing.off }) : failed());
        }
      },
    }),
  }),
});

export const { useGetTrackPreviewQuery, useGetCreatorTrackPreviewQuery } = previewApi;
