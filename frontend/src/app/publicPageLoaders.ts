/**
 * PD77 (D45): the import of each public catalog page, in one place, so the routes (router.tsx) and the idle prefetch
 * (prefetchPublicPages.ts) ask for the very same chunk. A chunk fetched by the prefetch is then already in the
 * browser's module cache when the route needs it.
 */
export const PUBLIC_PAGE_LOADERS = {
  home: () => import("@/features/public/components/HomePage"),
  discover: () => import("@/features/public/components/DiscoverPage"),
  charts: () => import("@/features/plays/components/ChartPage"),
  track: () => import("@/features/tracks/components/PublicTrackPage"),
  /** The release and genre pages share one module. */
  catalog: () => import("@/features/tracks/components/PublicCatalogPages"),
  creator: () => import("@/features/public/components/PublicCreatorPage"),
} as const;
