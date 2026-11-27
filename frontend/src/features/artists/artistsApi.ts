import { createApi } from "@reduxjs/toolkit/query/react";
import { baseQuery } from "@/shared/api/baseQuery";

export interface ArtistPortfolioImage {
  imageId:  string;
  imageUrl: string;
  style:    string | null;
  category: string | null;
}

export interface ArtistResponse {
  id:              string;
  userId:          string | null;
  firstName:       string;
  lastName:        string;
  email:           string;
  isActive:        boolean;
  avatarUrl:       string | null;
  portfolioImages: ArtistPortfolioImage[];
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
    updateArtistPortfolio: builder.mutation<
      ArtistResponse,
      { id: string; images: { imageUrl: string; style: string | null; category: string | null }[] }
    >({
      query: ({ id, images }) => ({
        url:    `artists/${id}/portfolio-images`,
        method: "PUT",
        body:   { images },
      }),
      async onQueryStarted({ id }, { dispatch, queryFulfilled }) {
        try {
          const { data: updated } = await queryFulfilled;
          dispatch(artistsApi.util.updateQueryData("getArtistById", id, () => updated));
          dispatch(artistsApi.util.updateQueryData("getMyArtist", undefined, () => updated));
        } catch {
          // Mutation failed — invalidatesTags below will handle any cleanup.
        }
      },
      invalidatesTags: (_result, _error, { id }) => [{ type: "Artist", id }, "Artist"],
    }),
  }),
});

export const {
  useGetMyArtistQuery,
  useGetArtistByIdQuery,
  useUpdateArtistMutation,
  useUpdateArtistPortfolioMutation,
} = artistsApi;
