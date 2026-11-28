import { createApi, fetchBaseQuery } from "@reduxjs/toolkit/query/react";
import type { RootState } from "@/app/store";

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

/** The newest Bank of Albania EUR/ALL official rate (lek per euro). */
export interface ExchangeRateResponse {
  rate:     number;
  /** "yyyy-MM-dd" */
  rateDate: string;
  source:   string;
  /** More than 7 days old (BoA publishes on business days only). */
  isStale:  boolean;
}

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
  tagTypes: ["PublicPlans"],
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

  }),
});

export const {
  useGetPublicPlansQuery,
  useGetCountryDefaultCurrencyQuery,
  useGetVisitorGeoQuery,
  useGetEurAllRateQuery,
} = publicApi;
