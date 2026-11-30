import { createApi } from "@reduxjs/toolkit/query/react";
import { baseQuery } from "@/shared/api/baseQuery";

export interface ArtistResponse {
  id:              string;
  userId:          string | null;
  firstName:       string;
  lastName:        string;
  email:           string;
  isActive:        boolean;
  avatarUrl:       string | null;
  slug:            string | null;
  createdAt:       string;
  updatedAt:       string;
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
  }),
});

export const {
  useGetMyArtistQuery,
  useGetArtistByIdQuery,
  useUpdateArtistMutation,
} = artistsApi;
