import { createApi, fetchBaseQuery } from "@reduxjs/toolkit/query/react";
import type { RootState } from "@/app/store";

export interface PublicArtistSummary {
  artistId:        string;
  name:            string;
  slug:            string;
  bio:             string | null;
  profileImageUrl: string | null;
  specializations: string[];
  averageRating:   number | null;
  reviewCount:     number;
}

export interface PublicSocialLinkResponse {
  platform:   string;
  handle:     string;
  isVerified: boolean;
  profileUrl: string;
}

export interface CountryDefaultCurrencyResponse {
  countryCode: string;
  currency:    string | null;
}

/** Where the visitor's IP resolves to; each field is null when it can't be resolved. Used only to
 * default form fields (country, timezone), never shown. */
export interface VisitorGeoResponse {
  countryCode: string | null;
  timeZone:    string | null;
}

export interface ArtistPortfolioImage {
  imageId:  string;
  imageUrl: string;
  style:    string | null;
  category: string | null;
}

export interface PublicArtistResponse {
  artistId:        string;
  name:            string;
  slug:            string;
  bio:             string | null;
  profileImageUrl: string | null;
  portfolioImages: ArtistPortfolioImage[];
  averageRating:   number | null;
  reviewCount:     number;
  isOwnProfile:    boolean;
  socialLinks:     PublicSocialLinkResponse[];
}

/** The newest Bank of Albania EUR/ALL official rate (lek per euro). */
export interface ExchangeRateResponse {
  rate:     number;
  /** "yyyy-MM-dd" */
  rateDate: string;
  source:   string;
  /** More than 7 days old (BoA publishes on business days only). */
  isStale:  boolean;
}

export interface ReviewResponse {
  id:                string;
  authorName:        string;
  rating:            number;
  body:              string;
  createdAt:         string;
  isVerifiedBooking: boolean;
  ownerResponse:     string | null;
  ownerResponseAt:   string | null;
}

/**
 * A public review list with its own summary. `reviews` is the newest 50; `averageRating` and
 * `reviewCount` cover every review and come from the server's one rounding rule (exact mean, one
 * decimal, half up), so this header and the page's own rating are always the same number.
 */
export interface ReviewListResponse {
  reviews:       ReviewResponse[];
  averageRating: number | null;  // null = no reviews
  reviewCount:   number;
}

export interface PortfolioImageResponse {
  imageId:             string;
  imageUrl:            string;
  style:               string | null;   // nullable — untagged images are valid
  category:            string | null;   // nullable — uncategorized images are valid; fresh/healed/design
  artistName:          string;
  artistSlug:          string;
  averageRating:       number | null;
  reviewCount:         number;
  imageAverageRating:  number | null;
  imageReviewCount:    number;
  viewCount:           number;
}

export interface PortfolioImageReviewArgs {
  imageId: string;
  rating:  number;
  body:    string;
}

// ── Guest checkout booking (2026-08-31) ─────────────────────────────────────

export interface PortfolioFeedArgs {
  page:      number;
  pageSize?: number;
  style?:    string;
  category?: string;
  search?:   string;
}

// Attaches the JWT when available so authenticated endpoints (e.g. POST reviews)
// work without triggering the global session-expired redirect for anonymous calls.
const publicBaseQuery = fetchBaseQuery({
  baseUrl: "/api/v1/public/",
  prepareHeaders: (headers, { getState }) => {
    const token = (getState() as RootState).auth?.token;
    if (token) headers.set("Authorization", `Bearer ${token}`);
    return headers;
  },
});

export interface PublicPlanPriceResponse {
  interval: string;
  price:    number;
}

// Anonymous marketing view of a subscription tier (GET /public/plans). A null limit
// means unlimited.
export interface PublicPlanResponse {
  name:                      string;
  currency:                  string;
  prices:                    PublicPlanPriceResponse[];
  yearlyMonthsFree:          number | null;
  allowBrandingRemoval:      boolean;
  allowMarketingCampaigns:   boolean;
  allowApiAccess:            boolean;
  maxArtists:                number | null;
  maxAppointmentsPerMonth:   number | null;
  maxNotificationsPerMonth:  number | null;
  maxStorageGb:              number | null;
  maxLocations:              number | null;
}

export const publicApi = createApi({
  reducerPath: "publicApi",
  baseQuery: publicBaseQuery,
  tagTypes: [
    "PublicStudio", "PublicArtist",
    "StudioReviews", "ArtistReviews", "PortfolioImageReviews", "PortfolioFeed",
    "PublicPlans",
  ],
  endpoints: (builder) => ({
    getPublicPlans: builder.query<PublicPlanResponse[], void>({
      query: () => "plans",
      providesTags: ["PublicPlans"],
    }),
    getCountryDefaultCurrency: builder.query<CountryDefaultCurrencyResponse, string>({
      query: (countryCode) => `countries/${countryCode}/default-currency`,
    }),
    getVisitorGeo: builder.query<VisitorGeoResponse, void>({
      query: () => "geo/visitor",
    }),
    // BoA publishes at most once per business day; the API also sends Cache-Control max-age=600.
    getEurAllRate: builder.query<ExchangeRateResponse, void>({
      query: () => "exchange-rates/eur-all",
      keepUnusedDataFor: 600,
    }),
    getPublicArtist: builder.query<PublicArtistResponse, string>({
      query: (slug) => `artists/${slug}`,
      providesTags: ["PublicArtist"],
    }),
    getPortfolioFeed: builder.query<PortfolioImageResponse[], PortfolioFeedArgs>({
      query: ({ page, pageSize = 24, style, category, search }) => {
        const params = new URLSearchParams();
        params.set("page",     String(page));
        params.set("pageSize", String(pageSize));
        if (style)        params.set("style",    style);
        if (category)     params.set("category", category);
        if (search)       params.set("search", search);
        return `portfolio/feed?${params.toString()}`;
      },
      providesTags: ["PortfolioFeed"],
      // Evict immediately on unmount — navigating back to /discover always
      // fetches fresh data; newly uploaded images won't hide behind stale cache.
      keepUnusedDataFor: 0,
    }),
    recordArtistView: builder.mutation<void, string>({
      query: (slug) => ({ url: `artists/${slug}/view`, method: "POST" }),
    }),
    getArtistReviews: builder.query<ReviewListResponse, string>({
      query: (slug) => `artists/${slug}/reviews`,
      providesTags: (_result, _err, slug) => [{ type: "ArtistReviews", id: slug }],
    }),
    getPortfolioImageReviews: builder.query<ReviewListResponse, string>({
      query: (imageId) => `portfolio/${imageId}/reviews`,
      providesTags: (_result, _err, imageId) => [{ type: "PortfolioImageReviews", id: imageId }],
    }),
    createPortfolioImageReview: builder.mutation<void, PortfolioImageReviewArgs>({
      query: ({ imageId, rating, body }) => ({
        url:    `portfolio/${imageId}/reviews`,
        method: "POST",
        body:   { rating, body },
      }),
      invalidatesTags: (_result, _err, { imageId }) => [{ type: "PortfolioImageReviews", id: imageId }],
    }),

  }),
});

export const {
  useGetPublicPlansQuery,
  useGetCountryDefaultCurrencyQuery,
  useGetVisitorGeoQuery,
  useGetEurAllRateQuery,
  useGetPublicArtistQuery,
  useGetPortfolioFeedQuery,
  useRecordArtistViewMutation,
  useGetArtistReviewsQuery,
  useGetPortfolioImageReviewsQuery,
  useCreatePortfolioImageReviewMutation,
} = publicApi;
