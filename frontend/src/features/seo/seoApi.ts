import { createApi } from "@reduxjs/toolkit/query/react";
import { baseQuery } from "@/shared/api/baseQuery";

/** The SEO payload for a public page (risk-areas P6.2): the same one the crawler shell is rendered from. */
export interface SeoPayload {
  title: string;
  description: string;
  canonical: string;
  robots: string;
  og: { type: string; title: string; description: string; url: string; image: string; audio: string | null };
  jsonLd: string;
  heading: string;
  links: { text: string; href: string }[];
}

export type SeoPageType = "track" | "release" | "creator" | "genre" | "chart";

export const seoApi = createApi({
  reducerPath: "seoApi",
  baseQuery,
  endpoints: (builder) => ({
    getSeoPayload: builder.query<SeoPayload, { type: SeoPageType; slug: string }>({
      query: ({ type, slug }) => `public/seo/${type}/${encodeURIComponent(slug)}`,
    }),
  }),
});

export const { useGetSeoPayloadQuery } = seoApi;
