import { createApi } from "@reduxjs/toolkit/query/react";
import { baseQuery } from "@/shared/api/baseQuery";
import type {
  AdminAiGenerator,
  AdminGenre,
  AdminAiScan,
  AdminAiScanDetail,
  AdminAiScanPage,
  AiDetectionStatus,
  AiGenerator,
  AttestationWording,
  CreatorAiDetection,
  CreatorQuota,
  CreatorRelease,
  CreatorReleasePage,
  CreatorTrack,
  CreatorTrackProvenance,
  DeletedCatalogPage,
  GenreOptions,
  PublicGenre,
  PublicCreator,
  PublicGenreList,
  PublicRelease,
  PublicTrack,
  PublicTrackList,
  PublicTrackListArgs,
  SaveTrackProvenanceRequest,
  StartOriginalUploadResponse,
  StartReleaseCoverUploadResponse,
  UpdateTrackArgs,
  CatalogSearchArgs,
  CatalogSearchResponse,
} from "./tracks.types";

/** Tracks, releases and their AI provenance (risk-areas P2): the creator's editor, public pages, admin lists. */
export const tracksApi = createApi({
  reducerPath: "tracksApi",
  baseQuery,
  tagTypes: ["MyCatalog", "Track", "Provenance", "Generators", "Wordings", "Quota", "AiDetection", "AiScans", "DeletedCatalog", "Genres"],
  endpoints: (builder) => ({
    getMyReleases: builder.query<CreatorReleasePage, { page?: number; pageSize?: number } | void>({
      query: (args) => ({ url: "creator/releases", params: { page: args?.page ?? 1, pageSize: args?.pageSize ?? 20 } }),
      providesTags: ["MyCatalog"],
    }),
    createRelease: builder.mutation<CreatorRelease, { title: string }>({
      query: (body) => ({ url: "creator/releases", method: "POST", body }),
      invalidatesTags: ["MyCatalog"],
    }),
    // D19: delete (owner or admin) and the admin's "Recently deleted" list and restore.
    deleteTrack: builder.mutation<void, string>({
      query: (id) => ({ url: `creator/tracks/${id}`, method: "DELETE" }),
      invalidatesTags: (_r, _e, id) => [{ type: "Track", id }, "MyCatalog", "Quota", "DeletedCatalog"],
    }),
    deleteRelease: builder.mutation<void, string>({
      query: (id) => ({ url: `creator/releases/${id}`, method: "DELETE" }),
      invalidatesTags: ["MyCatalog", "Quota", "DeletedCatalog"],
    }),
    getDeletedCatalog: builder.query<DeletedCatalogPage, { page: number; pageSize: number }>({
      query: (params) => ({ url: "platform/catalog/deleted", params }),
      providesTags: ["DeletedCatalog"],
    }),
    restoreDeletedTrack: builder.mutation<void, string>({
      query: (id) => ({ url: `platform/catalog/tracks/${id}/restore`, method: "POST" }),
      invalidatesTags: ["DeletedCatalog", "MyCatalog"],
    }),
    restoreDeletedRelease: builder.mutation<void, string>({
      query: (id) => ({ url: `platform/catalog/releases/${id}/restore`, method: "POST" }),
      invalidatesTags: ["DeletedCatalog", "MyCatalog"],
    }),
    // D18: release covers (start → browser PUT → complete; remove). The owner's catalog shows the new cover.
    startReleaseCoverUpload: builder.mutation<StartReleaseCoverUploadResponse, { releaseId: string; contentType: string }>({
      query: ({ releaseId, contentType }) => ({ url: `creator/releases/${releaseId}/cover/upload`, method: "POST", body: { contentType } }),
    }),
    completeReleaseCoverUpload: builder.mutation<CreatorRelease, { releaseId: string; uploadId: string }>({
      query: ({ releaseId, uploadId }) => ({ url: `creator/releases/${releaseId}/cover/complete`, method: "POST", body: { uploadId } }),
      invalidatesTags: ["MyCatalog"],
    }),
    removeReleaseCover: builder.mutation<CreatorRelease, string>({
      query: (releaseId) => ({ url: `creator/releases/${releaseId}/cover`, method: "DELETE" }),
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
    /** D50 GS7: the body always carries the genre and the sub-genre with the title; the API refuses one without them. */
    updateTrack: builder.mutation<CreatorTrack, UpdateTrackArgs>({
      query: ({ id, ...body }) => ({ url: `creator/tracks/${id}`, method: "PUT", body }),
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
    startOriginalUpload: builder.mutation<StartOriginalUploadResponse, string>({
      query: (id) => ({ url: `creator/tracks/${id}/original-upload`, method: "POST" }),
      invalidatesTags: ["Quota"],
    }),
    completeOriginalUpload: builder.mutation<CreatorTrack, string>({
      query: (id) => ({ url: `creator/tracks/${id}/original-upload/complete`, method: "POST" }),
      invalidatesTags: (_r, _e, id) => [{ type: "Track", id }, "MyCatalog", "Quota"],
    }),
    getMyUploadQuota: builder.query<CreatorQuota, void>({
      query: () => "creator/upload-quota",
      providesTags: ["Quota"],
    }),
    getCreatorUploadQuota: builder.query<CreatorQuota, string>({
      query: (artistId) => `platform/creators/${artistId}/upload-quota`,
      providesTags: (_r, _e, artistId) => [{ type: "Quota", id: artistId }],
    }),
    setUploadTier: builder.mutation<CreatorQuota, { artistId: string; tier: CreatorQuota["tier"] }>({
      query: ({ artistId, tier }) => ({ url: `platform/creators/${artistId}/upload-tier`, method: "PUT", body: { tier } }),
      invalidatesTags: (_r, _e, { artistId }) => [{ type: "Quota", id: artistId }],
    }),
    setLimitOverride: builder.mutation<CreatorQuota, { artistId: string; limitKey: string; value: number | null }>({
      query: ({ artistId, limitKey, value }) => ({
        url: `platform/creators/${artistId}/upload-limit-override`, method: "PUT", body: { limitKey, value },
      }),
      invalidatesTags: (_r, _e, { artistId }) => [{ type: "Quota", id: artistId }],
    }),
    /** AI detection (P5.3): the creator's scan view of an owned track. */
    getCreatorAiDetection: builder.query<CreatorAiDetection, string>({
      query: (id) => `creator/tracks/${id}/ai-detection`,
      providesTags: (_r, _e, id) => [{ type: "AiDetection", id }],
    }),
    requestAiReview: builder.mutation<void, string>({
      query: (id) => ({ url: `creator/tracks/${id}/ai-detection/review-request`, method: "POST" }),
      invalidatesTags: (_r, _e, id) => [{ type: "AiDetection", id }],
    }),
    /** AI detection admin (P6): status card, scans table, one scan, rescan and public-score visibility. */
    getAiDetectionStatus: builder.query<AiDetectionStatus, void>({
      query: () => "platform/ai-detection/status",
      providesTags: ["AiScans"],
    }),
    getAiScans: builder.query<AdminAiScanPage, { status?: string; trackId?: string; page?: number }>({
      query: ({ status, trackId, page }) => ({
        url: "platform/ai-detection/scans",
        params: { page: page ?? 1, ...(status ? { status } : {}), ...(trackId ? { trackId } : {}) },
      }),
      providesTags: ["AiScans"],
    }),
    getAiScan: builder.query<AdminAiScanDetail, string>({
      query: (id) => `platform/ai-detection/scans/${id}`,
      providesTags: ["AiScans"],
    }),
    rescanTrack: builder.mutation<AdminAiScan, string>({
      query: (trackId) => ({ url: `platform/tracks/${trackId}/ai-detection/rescan`, method: "POST" }),
      invalidatesTags: ["AiScans"],
    }),
    setAiScoreVisibility: builder.mutation<void, { trackId: string; hidden: boolean; reason?: string }>({
      query: ({ trackId, hidden, reason }) => ({ url: `platform/tracks/${trackId}/ai-detection/visibility`, method: "PUT", body: { hidden, reason: reason ?? null } }),
      invalidatesTags: ["AiScans"],
    }),
    getAiGenerators: builder.query<AiGenerator[], void>({
      query: () => "ai-generators",
      providesTags: ["Generators"],
    }),
    getPublicTrack: builder.query<PublicTrack, string>({
      query: (slug) => `tracks/${encodeURIComponent(slug)}`,
    }),
    getPublicRelease: builder.query<PublicRelease, string>({
      query: (slug) => `releases/${encodeURIComponent(slug)}`,
    }),
    /** A genre's public page; `sub` narrows the list to one of its sub-genres (D50 GS5). */
    getPublicGenre: builder.query<PublicGenre, { slug: string; sub?: string }>({
      query: ({ slug, sub }) => ({ url: `genres/${encodeURIComponent(slug)}`, params: sub ? { sub } : undefined }),
    }),
    /** The public music creator page (UX3). */
    getPublicCreator: builder.query<PublicCreator, string>({
      query: (slug) => `creators/${encodeURIComponent(slug)}`,
    }),
    /** Every visible track, newest first, paged and filtered (UX2 home page's "New tracks"; UX4 `/discover`). */
    getPublicTrackList: builder.query<PublicTrackList, PublicTrackListArgs>({
      query: ({ page, pageSize, genre, generator, vocals, classification, sort, released }) => ({
        url: "tracks",
        params: {
          page: page ?? 1,
          pageSize: pageSize ?? 12,
          ...(genre ? { genre } : {}),
          ...(generator ? { generator } : {}),
          ...(vocals ? { vocals } : {}),
          ...(classification ? { classification } : {}),
          ...(sort ? { sort } : {}),
          ...(released ? { released } : {}),
        },
      }),
    }),
    /** The managed genre list (D50): every genre with its sub-genres. The creator's picker and Discover's filter read it. */
    getGenreOptions: builder.query<GenreOptions, void>({
      query: () => "catalog/genres",
      providesTags: ["Genres"],
    }),
    /** The catalog front page's "Genres" (UX2): only genres with enough visible tracks to be indexed. */
    getPublicGenreList: builder.query<PublicGenreList, void>({
      query: () => "genres",
    }),
    /** D53 (PD85): catalog search. "all" leaves the page out (always the first). */
    searchCatalog: builder.query<CatalogSearchResponse, CatalogSearchArgs>({
      query: ({ q, type, page }) => ({
        url: "search",
        params: { q, ...(type !== "all" ? { type } : {}), ...(type !== "all" && page > 1 ? { page } : {}) },
      }),
    }),
    /** Admin (D50): the whole genre list, sub-genres included, with track counts. */
    getAdminGenres: builder.query<AdminGenre[], void>({
      query: () => "platform/genres",
      providesTags: ["Genres"],
    }),
    /** Admin: a new genre, or with `parentGenreId` a sub-genre of that genre. The server makes the slug. */
    createGenre: builder.mutation<AdminGenre, { name: string; parentGenreId: string | null }>({
      query: (body) => ({ url: "platform/genres", method: "POST", body }),
      invalidatesTags: ["Genres"],
    }),
    /** Admin: rename, or switch on or off. Both values are always sent; the slug never changes. */
    updateGenre: builder.mutation<AdminGenre, { id: string; name: string; isActive: boolean }>({
      query: ({ id, ...body }) => ({ url: `platform/genres/${id}`, method: "PUT", body }),
      invalidatesTags: ["Genres"],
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
  useDeleteTrackMutation,
  useDeleteReleaseMutation,
  useGetDeletedCatalogQuery,
  useRestoreDeletedTrackMutation,
  useRestoreDeletedReleaseMutation,
  useStartReleaseCoverUploadMutation,
  useCompleteReleaseCoverUploadMutation,
  useRemoveReleaseCoverMutation,
  useGetCreatorTrackQuery,
  useUpdateTrackMutation,
  useGetTrackProvenanceQuery,
  useSaveTrackProvenanceMutation,
  usePublishTrackMutation,
  useGetAiGeneratorsQuery,
  useGetCreatorAiDetectionQuery,
  useRequestAiReviewMutation,
  useGetAiDetectionStatusQuery,
  useGetAiScansQuery,
  useGetAiScanQuery,
  useRescanTrackMutation,
  useSetAiScoreVisibilityMutation,
  useGetPublicTrackQuery,
  useGetPublicReleaseQuery,
  useGetPublicGenreQuery,
  useGetPublicCreatorQuery,
  useGetPublicTrackListQuery,
  useGetPublicGenreListQuery,
  useSearchCatalogQuery,
  useGetGenreOptionsQuery,
  useGetAdminGenresQuery,
  useCreateGenreMutation,
  useUpdateGenreMutation,
  useGetAdminAiGeneratorsQuery,
  useCreateAiGeneratorMutation,
  useUpdateAiGeneratorMutation,
  useGetAttestationWordingsQuery,
  useCreateAttestationWordingMutation,
  useStartOriginalUploadMutation,
  useCompleteOriginalUploadMutation,
  useGetMyUploadQuotaQuery,
  useGetCreatorUploadQuotaQuery,
  useSetUploadTierMutation,
  useSetLimitOverrideMutation,
} = tracksApi;

/** The server's plain-language message from an RTK Query error, or a fallback. */
export function apiErrorMessage(error: unknown, fallback: string): string {
  if (typeof error === "object" && error !== null && "data" in error) {
    const data = (error as { data?: { message?: unknown } }).data;
    if (data && typeof data.message === "string") return data.message;
  }
  return fallback;
}
