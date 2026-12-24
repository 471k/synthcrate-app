import { Link, Navigate, useParams, useSearchParams } from "react-router-dom";
import { ArrowDown, ArrowUp, Minus } from "lucide-react";
import { PublicCatalogLayout } from "@/features/public/components/PublicCatalogLayout";
import { useMemo } from "react";
import { SITE_URL } from "@/shared/constants/legalEntity";
import { Button } from "@/shared/components/ui/button";
import { SeoHead } from "@/features/seo/SeoHead";
import { TrackList } from "@/features/tracks/components/catalog/TrackList";
import { TrackRow } from "@/features/tracks/components/catalog/TrackRow";
import { TrackRowSkeleton } from "@/features/tracks/components/catalog/TrackRowSkeleton";
import { COLUMNS_WITHOUT_PARTS } from "@/features/tracks/components/catalog/trackListContext";
import { ProvenanceLinesKey } from "@/features/tracks/components/ProvenanceLinesKey";
import { useSeoHead } from "@/features/seo/useSeoHead";
import { DEFAULT_OG_IMAGE } from "@/shared/seo/siteRoutes";
import type { SeoPayload } from "@/features/seo/seoApi";
import { useGetChartQuery } from "../playsApi";
import { CHART_DESCRIPTIONS, CHART_TITLES, isChartSlug, type ChartEntry, type ChartSlug } from "../plays.types";

const NAV: ChartSlug[] = ["top-100", "hype", "staff-picks"];

function formatDay(day: string): string {
  return new Date(`${day}T00:00:00Z`).toLocaleDateString(undefined, { day: "numeric", month: "short", timeZone: "UTC" });
}

function Movement({ entry }: { entry: ChartEntry }) {
  if (entry.previousRank === null) return <span className="text-xs font-medium text-link">New</span>;
  const delta = entry.previousRank - entry.rank;
  if (delta > 0)
    return (
      <span className="inline-flex items-center text-xs text-success-text">
        <ArrowUp className="h-3 w-3" aria-hidden="true" />
        <span className="sr-only">Up from {entry.previousRank}</span>
        <span aria-hidden="true">{delta}</span>
      </span>
    );
  if (delta < 0)
    return (
      <span className="inline-flex items-center text-xs text-destructive-text">
        <ArrowDown className="h-3 w-3" aria-hidden="true" />
        <span className="sr-only">Down from {entry.previousRank}</span>
        <span aria-hidden="true">{-delta}</span>
      </span>
    );
  return (
    <span className="inline-flex items-center text-xs text-muted-foreground">
      <Minus className="h-3 w-3" aria-hidden="true" />
      <span className="sr-only">Same position as last week</span>
    </span>
  );
}

/**
 * A public weekly chart (risk-areas P4.6): Top 100, Hype, Staff picks, or a genre's Top 100 (`?genre=`). Charts are
 * computed once a day from plays that passed the fraud filters; anonymous and embedded plays do not count yet (F7).
 */
export function ChartPage() {
  const { type = "top-100" } = useParams<{ type: string }>();
  const [params] = useSearchParams();
  const genre = params.get("genre") ?? undefined;
  const valid = isChartSlug(type);
  const needsGenre = type === "genre-top-100" && !genre;
  const { data, isLoading, isError, refetch } = useGetChartQuery(
    { type: valid ? type : "top-100", genre },
    { skip: !valid || needsGenre },
  );
  const title = valid ? (type === "genre-top-100" && genre ? `${CHART_TITLES[type]}: ${genre}` : CHART_TITLES[type]) : "Charts";
  // A genre's chart is a filtered URL: noindex, canonical to the genre page. The weekly charts use the server payload.
  const genreHead = useMemo<SeoPayload | undefined>(() => {
    if (type !== "genre-top-100" || !genre) return undefined;
    const canonical = `${SITE_URL}/genre/${encodeURIComponent(genre)}`;
    const t = `${title} chart | SynthCrate`;
    return {
      title: t, description: CHART_DESCRIPTIONS["genre-top-100"], canonical, robots: "noindex,follow", jsonLd: "{}", heading: title, links: [],
      og: { type: "website", title: t, description: CHART_DESCRIPTIONS["genre-top-100"], url: canonical, image: DEFAULT_OG_IMAGE, audio: null },
    };
  }, [type, genre, title]);
  useSeoHead(genreHead);

  if (!valid) return <Navigate to="/charts/top-100" replace />;

  return (
    <PublicCatalogLayout>
      {type !== "genre-top-100" && <SeoHead type="chart" slug={type} />}
      <div className="space-y-6">
        <header className="space-y-3">
          <h1 className="font-display text-2xl font-bold tracking-tight">{title}</h1>
          <p className="text-sm text-muted-foreground">{CHART_DESCRIPTIONS[type]}</p>
          <nav aria-label="Charts" className="flex flex-wrap gap-2">
            {NAV.map((slug) => (
              <Link
                key={slug}
                to={`/charts/${slug}`}
                aria-current={slug === type ? "page" : undefined}
                className={`inline-flex min-h-11 items-center rounded-md border px-3 text-sm ${slug === type ? "bg-muted font-medium" : "hover:bg-muted/40"}`}
              >
                {CHART_TITLES[slug]}
              </Link>
            ))}
          </nav>
        </header>

        {needsGenre && <p className="text-sm text-muted-foreground">Open a genre's chart from that genre's page.</p>}
        {isLoading && <TrackRowSkeleton rows={10} leading columns={COLUMNS_WITHOUT_PARTS} label="Loading the chart" />}
        {isError && (
          <div role="alert" className="space-y-2 text-sm">
            <p className="text-destructive-text">This chart could not be loaded.</p>
            <Button variant="outline" className="min-h-11" onClick={() => void refetch()}>Try again</Button>
          </div>
        )}
        {data && (
          <section aria-label={`${title} entries`} className="space-y-3">
            {data.periodStart && data.periodEnd && (
              <p className="text-xs text-muted-foreground">
                Week of {formatDay(data.periodStart)} to {formatDay(data.periodEnd)}
                {data.computedAt && <> · updated {new Date(data.computedAt).toLocaleString()}</>}
              </p>
            )}
            {data.entries.length === 0 ? (
              <p className="text-sm text-muted-foreground">
                {type === "staff-picks" ? "No staff picks yet." : "No tracks have charted yet this week. Check back soon."}
              </p>
            ) : (
              <>
                {/* D58 (PD131): the key to the five lines, once, before the list. */}
                <ProvenanceLinesKey />
                <TrackList label={`${title} entries`} variant="table" columns={COLUMNS_WITHOUT_PARTS} ordered
                  tracks={data.entries.map((e) => e.track)}>
                  {data.entries.map((entry) => (
                    <TrackRow key={entry.track.id} track={entry.track} leading={
                      <>
                        <span className="w-8 shrink-0 text-right text-sm font-semibold tabular-nums">{entry.rank}</span>
                        {type !== "staff-picks" && <span className="w-10 shrink-0"><Movement entry={entry} /></span>}
                      </>
                    } />
                  ))}
                </TrackList>
              </>
            )}
            {type !== "staff-picks" && (
              <p className="text-xs text-muted-foreground">
                Ranked by how many different listeners played each track. Plays filtered as automated, repeated or by the
                creator do not count, and for now neither do plays by visitors who aren't signed in or plays in embedded players.
              </p>
            )}
          </section>
        )}
      </div>
    </PublicCatalogLayout>
  );
}
