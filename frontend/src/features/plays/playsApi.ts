import { createApi } from "@reduxjs/toolkit/query/react";
import { baseQuery } from "@/shared/api/baseQuery";
import type { Chart, ChartSlug, CompletePlayRequest, StaffPick, StartPlayRequest, StartPlayResponse, TrackPlayExclusions, TrackStats } from "./plays.types";

/** Play counts, public charts, the admin play inspector and staff picks (risk-areas P4). */
export const playsApi = createApi({
  reducerPath: "playsApi",
  baseQuery,
  tagTypes: ["Stats", "Chart", "StaffPicks"],
  endpoints: (builder) => ({
    getTrackStats: builder.query<TrackStats, string>({
      query: (trackId) => `creator/tracks/${trackId}/stats`,
      providesTags: (_r, _e, id) => [{ type: "Stats", id }],
    }),
    getChart: builder.query<Chart, { type: ChartSlug; genre?: string; limit?: number }>({
      query: ({ type, genre, limit }) => ({ url: `charts/${type}`, params: { limit: limit ?? 100, ...(genre ? { genre } : {}) } }),
      providesTags: (_r, _e, { type }) => [{ type: "Chart", id: type }],
    }),
    getTrackPlayExclusions: builder.query<TrackPlayExclusions, string>({
      query: (trackId) => `platform/tracks/${trackId}/play-exclusions`,
    }),
    getStaffPicks: builder.query<StaffPick[], void>({
      query: () => "platform/staff-picks",
      providesTags: ["StaffPicks"],
    }),
    addStaffPick: builder.mutation<StaffPick, { trackSlug: string }>({
      query: (body) => ({ url: "platform/staff-picks", method: "POST", body }),
      invalidatesTags: ["StaffPicks", { type: "Chart", id: "staff-picks" }],
    }),
    // D60 P4: the player's play counting (risk-areas P4.1). Start when a preview first plays, complete after the
    // measured MinListenSeconds. While counting is off (404 or 503) or rate limited (429) the player ignores the error.
    startPlay: builder.mutation<StartPlayResponse, StartPlayRequest>({
      query: (body) => ({ url: "plays/start", method: "POST", body }),
    }),
    completePlay: builder.mutation<void, CompletePlayRequest>({
      query: (body) => ({ url: "plays/complete", method: "POST", body }),
    }),
    removeStaffPick: builder.mutation<void, string>({
      query: (id) => ({ url: `platform/staff-picks/${id}`, method: "DELETE" }),
      invalidatesTags: ["StaffPicks", { type: "Chart", id: "staff-picks" }],
    }),
  }),
});

export const {
  useGetTrackStatsQuery,
  useGetChartQuery,
  useLazyGetTrackPlayExclusionsQuery,
  useGetStaffPicksQuery,
  useAddStaffPickMutation,
  useRemoveStaffPickMutation,
  useStartPlayMutation,
  useCompletePlayMutation,
} = playsApi;
