import { createApi } from "@reduxjs/toolkit/query/react";
import { baseQuery } from "@/shared/api/baseQuery";

export interface ArtistResponse {
  id:              string;
  userId:          string | null;
  firstName:       string;
  lastName:        string;
  email:           string;
  isActive:        boolean;
  /** Obsolete (CP1, D16): never written; `profileImageUrl` is the profile photo. */
  avatarUrl:       string | null;
  slug:            string | null;
  createdAt:       string;
  updatedAt:       string;
  bio:             string | null;
  profileImageUrl: string | null;
  headerImageUrl:  string | null;
  /** SF3 (D29): set only by GET /artists/me (the owner's own read); null on every other read. */
  isSuspended?:    boolean | null;
}

export interface CreateArtistRequest {
  firstName:       string;
  lastName:        string;
  email:           string;
}

export interface CreateOwnArtistProfileRequest {
  firstName:       string;
  lastName:        string;
}

export interface UpdateArtistRequest {
  firstName:       string;
  lastName:        string;
  email:           string;
  slug?:           string;
  /** Full replacement: send the current bio; empty clears it (D16 P2). */
  bio:             string;
}

/** The two profile images (D16): a square photo and a wide 4:1 header. */
export type ProfileImageKind = "photo" | "header";

export interface StartProfileImageUploadResponse {
  uploadUrl:   string;
  uploadId:    string;
  contentType: string;
  expiresAt:   string;
  maxBytes:    number;
}

export const artistsApi = createApi({
  reducerPath: "artistsApi",
  baseQuery,
  tagTypes: ["Artist"],
  endpoints: (builder) => ({
    getMyArtist: builder.query<ArtistResponse, void>({
      query: () => "artists/me",
      providesTags: ["Artist"],
    }),
    getArtistById: builder.query<ArtistResponse, string>({
      query: (id) => `artists/${id}`,
      providesTags: (_result, _error, id) => [{ type: "Artist", id }],
    }),
    updateArtist: builder.mutation<ArtistResponse, { id: string; body: UpdateArtistRequest }>({
      query: ({ id, body }) => ({ url: `artists/${id}`, method: "PUT", body }),
      invalidatesTags: (_result, _error, { id }) => [{ type: "Artist", id }, "Artist"],
    }),
    // D16 P3/P4: start → PUT to storage (putWithProgress) → complete; remove. The start changes nothing on the server.
    startProfileImageUpload: builder.mutation<StartProfileImageUploadResponse, { id: string; kind: ProfileImageKind; contentType: string }>({
      query: ({ id, kind, contentType }) => ({ url: `artists/${id}/images/${kind}/upload`, method: "POST", body: { contentType } }),
    }),
    completeProfileImageUpload: builder.mutation<ArtistResponse, { id: string; kind: ProfileImageKind; uploadId: string }>({
      query: ({ id, kind, uploadId }) => ({ url: `artists/${id}/images/${kind}/complete`, method: "POST", body: { uploadId } }),
      invalidatesTags: (_result, _error, { id }) => [{ type: "Artist", id }, "Artist"],
    }),
    removeProfileImage: builder.mutation<ArtistResponse, { id: string; kind: ProfileImageKind }>({
      query: ({ id, kind }) => ({ url: `artists/${id}/images/${kind}`, method: "DELETE" }),
      invalidatesTags: (_result, _error, { id }) => [{ type: "Artist", id }, "Artist"],
    }),
  }),
});

export const {
  useGetMyArtistQuery,
  useGetArtistByIdQuery,
  useUpdateArtistMutation,
  useStartProfileImageUploadMutation,
  useCompleteProfileImageUploadMutation,
  useRemoveProfileImageMutation,
} = artistsApi;
