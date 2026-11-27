import { createApi } from "@reduxjs/toolkit/query/react";
import { baseQuery } from "@/shared/api/baseQuery";
import type {
  AdminAiGenerator,
  AiGenerator,
  AttestationWording,
  CreatorRelease,
  CreatorReleasePage,
  CreatorTrack,
  CreatorTrackProvenance,
  PublicTrack,
  SaveTrackProvenanceRequest,
} from "./tracks.types";

/** Tracks, releases and their AI provenance (risk-areas P2): the creator's editor, public pages, admin lists. */
export const tracksApi = createApi({
  reducerPath: "tracksApi",
  baseQuery,
  tagTypes: ["MyCatalog", "Track", "Provenance", "Generators", "Wordings"],
  endpoints: (builder) => ({
    getMyReleases: builder.query<CreatorReleasePage, { page?: number; pageSize?: number } | void>({
      query: (args) => ({ url: "creator/releases", params: { page: args?.page ?? 1, pageSize: args?.pageSize ?? 20 } }),
      providesTags: ["MyCatalog"],
    }),
    createRelease: builder.mutation<CreatorRelease, { title: string }>({
      query: (body) => ({ url: "creator/releases", method: "POST", body }),
      invalidatesTags: ["MyCatalog"],
    }),
    createTrack: builder.mutation<CreatorTrack, { releaseId: string; title: string }>({
      query: (body) => ({ url: "creator/tracks", method: "POST", body }),
      invalidatesTags: ["MyCatalog"],
    }),
    getCreatorTrack: builder.query<CreatorTrack, string>({
      query: (id) => `creator/tracks/${id}`,
      providesTags: (_r, _e, id) => [{ type: "Track", id }],
    }),
    updateTrack: builder.mutation<CreatorTrack, { id: string; title: string }>({
      query: ({ id, title }) => ({ url: `creator/tracks/${id}`, method: "PUT", body: { title } }),
      invalidatesTags: (_r, _e, { id }) => [{ type: "Track", id }, "MyCatalog"],
    }),
    getTrackProvenance: builder.query<CreatorTrackProvenance, string>({
      query: (id) => `creator/tracks/${id}/provenance`,
      providesTags: (_r, _e, id) => [{ type: "Provenance", id }],
    }),
    saveTrackProvenance: builder.mutation<CreatorTrackProvenance, { id: string; body: SaveTrackProvenanceRequest }>({
      query: ({ id, body }) => ({ url: `creator/tracks/${id}/provenance`, method: "PUT", body }),
      invalidatesTags: (_r, _e, { id }) => [{ type: "Provenance", id }],
    }),
    publishTrack: builder.mutation<CreatorTrack, string>({
      query: (id) => ({ url: `creator/tracks/${id}/publish`, method: "POST" }),
      invalidatesTags: (_r, _e, id) => [{ type: "Track", id }, "MyCatalog"],
    }),
    getAiGenerators: builder.query<AiGenerator[], void>({
      query: () => "ai-generators",
      providesTags: ["Generators"],
    }),
    getPublicTrack: builder.query<PublicTrack, string>({
      query: (slug) => `tracks/${encodeURIComponent(slug)}`,
    }),
    getAdminAiGenerators: builder.query<AdminAiGenerator[], void>({
      query: () => "platform/ai-generators",
      providesTags: ["Generators"],
    }),
    createAiGenerator: builder.mutation<AdminAiGenerator, { name: string; sortOrder: number }>({
      query: (body) => ({ url: "platform/ai-generators", method: "POST", body }),
      invalidatesTags: ["Generators"],
    }),
    updateAiGenerator: builder.mutation<AdminAiGenerator, { id: string; name: string; isActive: boolean; sortOrder: number }>({
      query: ({ id, ...body }) => ({ url: `platform/ai-generators/${id}`, method: "PUT", body }),
      invalidatesTags: ["Generators"],
    }),
    getAttestationWordings: builder.query<AttestationWording[], void>({
      query: () => "platform/attestation-wordings",
      providesTags: ["Wordings"],
    }),
    createAttestationWording: builder.mutation<AttestationWording, { text: string }>({
      query: (body) => ({ url: "platform/attestation-wordings", method: "POST", body }),
      invalidatesTags: ["Wordings", "Provenance"],
    }),
  }),
});

export const {
  useGetMyReleasesQuery,
  useCreateReleaseMutation,
  useCreateTrackMutation,
  useGetCreatorTrackQuery,
  useUpdateTrackMutation,
  useGetTrackProvenanceQuery,
  useSaveTrackProvenanceMutation,
  usePublishTrackMutation,
  useGetAiGeneratorsQuery,
  useGetPublicTrackQuery,
  useGetAdminAiGeneratorsQuery,
  useCreateAiGeneratorMutation,
  useUpdateAiGeneratorMutation,
  useGetAttestationWordingsQuery,
  useCreateAttestationWordingMutation,
} = tracksApi;

/** The server's plain-language message from an RTK Query error, or a fallback. */
export function apiErrorMessage(error: unknown, fallback: string): string {
  if (typeof error === "object" && error !== null && "data" in error) {
    const data = (error as { data?: { message?: unknown } }).data;
    if (data && typeof data.message === "string") return data.message;
  }
  return fallback;
}
