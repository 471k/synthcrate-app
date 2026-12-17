import type { ReactNode } from "react";
import { Link } from "react-router-dom";
import { Music } from "lucide-react";
import { PublicCatalogLayout } from "./PublicCatalogLayout";
import { SITE_TAGLINE, SITE_META_DESCRIPTION, SITE_URL } from "@/shared/constants/legalEntity";
import { useDocumentMeta } from "@/shared/utils/useDocumentMeta";
import { Wordmark } from "@/shared/components/Wordmark";
import { ResourceEmptyState } from "@/shared/components/ResourceEmptyState";
import { TrackList } from "@/features/tracks/components/catalog/TrackList";
import { TrackRow } from "@/features/tracks/components/catalog/TrackRow";
import { TrackRowSkeleton } from "@/features/tracks/components/catalog/TrackRowSkeleton";
import { Button } from "@/shared/components/ui/button";
import { useGetChartQuery } from "@/features/plays/playsApi";
import type { ChartEntry } from "@/features/plays/plays.types";
import { useGetPublicGenreListQuery, useGetPublicTrackListQuery } from "@/features/tracks/tracksApi";

interface SectionState {
  isLoading: boolean;
  isError: boolean;
  refetch: () => unknown;
}

/** One home-page list: its own heading, loading, error (with retry) and empty states, so one failing read never
 *  blanks the page. */
function HomeSection({ id, heading, state, isEmpty, emptyText, viewAll, className, skeletonRows, children }: {
  id: string;
  heading: string;
  state: SectionState;
  isEmpty: boolean;
  emptyText: string;
  viewAll?: { to: string; label: string };
  className?: string;
  /** Track lists load as skeleton rows (D24 DP11); others keep the loading line. */
  skeletonRows?: number;
  children: ReactNode;
}) {
  return (
    <section aria-labelledby={id} className={`space-y-3 ${className ?? ""}`}>
      <h2 id={id} className="text-lg font-semibold">{heading}</h2>
      {state.isLoading && (skeletonRows
        ? <TrackRowSkeleton rows={skeletonRows} variant="compact" leading={id !== "home-new-tracks"} label={`Loading ${heading}`} />
        : <p className="text-sm text-muted-foreground" role="status">Loading {heading}…</p>)}
      {state.isError && (
        <div role="alert" className="space-y-2 text-sm">
          <p className="text-destructive-text">This list could not be loaded.</p>
          <Button variant="outline" className="min-h-11" onClick={() => void state.refetch()}>Try again</Button>
        </div>
      )}
      {!state.isLoading && !state.isError && (isEmpty ? <p className="text-sm text-muted-foreground">{emptyText}</p> : children)}
      {viewAll && !state.isError && (
        <p className="text-sm">
          <Link to={viewAll.to} className="text-link underline underline-offset-2">{viewAll.label}</Link>
        </p>
      )}
    </section>
  );
}

/** A home-page Top 10 (compact rows: the genre, date and length are in each row's actions menu). */
function ChartList({ label, entries }: { label: string; entries: ChartEntry[] }) {
  return (
    <TrackList label={label} variant="compact" ordered tracks={entries.map((e) => e.track)}>
      {entries.map((entry) => (
        <TrackRow key={entry.track.id} track={entry.track}
          leading={<span className="w-6 shrink-0 text-right text-sm font-semibold tabular-nums">{entry.rank}</span>} />
      ))}
    </TrackList>
  );
}

/**
 * The catalog front page for signed-out visitors (UX2, 2026-11-28): this week's Top 10, Hype 10 and Staff picks, the
 * newest tracks and the genres with enough visible tracks to be indexed. Rows show the release cover (D18); no BPM, key,
 * play or price slots (ui-reference §16). The copy is neutral placeholder text; final wording is Marketing's.
 */
export function HomePage() {
  // `/` is deliberately not in ROUTE_META (siteRoutes.ts): its head is set here.
  useDocumentMeta({ title: SITE_TAGLINE, description: SITE_META_DESCRIPTION, canonical: `${SITE_URL}/` });

  const top = useGetChartQuery({ type: "top-100", limit: 10 });
  const hype = useGetChartQuery({ type: "hype", limit: 10 });
  const picks = useGetChartQuery({ type: "staff-picks", limit: 10 });
  const latest = useGetPublicTrackListQuery({ pageSize: 12 });
  const genres = useGetPublicGenreListQuery();

  const topEntries = top.data?.entries ?? [];
  const hypeEntries = hype.data?.entries ?? [];
  const pickEntries = picks.data?.entries ?? [];
  const latestTracks = latest.data?.tracks ?? [];
  const genreList = genres.data?.genres ?? [];

  // A new catalog: every read answered and every list is empty. One empty state instead of five empty boxes.
  const everyListEmpty =
    [top, hype, picks, latest, genres].every((q) => q.isSuccess) &&
    topEntries.length + hypeEntries.length + pickEntries.length + latestTracks.length + genreList.length === 0;

  return (
    <PublicCatalogLayout width="wide">
      <header className="space-y-3">
        <h1 className="text-3xl">
          <Wordmark />
        </h1>
        <p className="text-muted-foreground">New music made with AI, charted every week. Every track shows how it was made.</p>
      </header>

      {everyListEmpty ? (
        <ResourceEmptyState
          icon={<Music className="h-10 w-10" />}
          heading="No music yet"
          body="New tracks appear here as creators publish them."
          action={
            <Link to="/creator-register" className="inline-flex min-h-11 items-center rounded-md border px-4 text-sm font-medium text-link hover:bg-accent">
              Upload your music
            </Link>
          }
        />
      ) : (
        <>
          <div className="grid gap-10 page-lg:grid-cols-3">
            <HomeSection id="home-top-10" heading="Top 10 this week" state={top} isEmpty={topEntries.length === 0}
              emptyText="No tracks have charted yet this week." viewAll={{ to: "/charts/top-100", label: "View the Top 100" }} skeletonRows={5}>
              <ChartList label="Top 10 this week" entries={topEntries} />
            </HomeSection>
            <HomeSection id="home-hype-10" heading="Hype 10" state={hype} isEmpty={hypeEntries.length === 0}
              emptyText="No tracks have charted yet this week." viewAll={{ to: "/charts/hype", label: "View Hype" }} skeletonRows={5}>
              <ChartList label="Hype 10" entries={hypeEntries} />
            </HomeSection>
            <HomeSection id="home-staff-picks" heading="Staff picks" state={picks} isEmpty={pickEntries.length === 0}
              emptyText="No staff picks yet." viewAll={{ to: "/charts/staff-picks", label: "View all staff picks" }} skeletonRows={5}>
              <ChartList label="Staff picks" entries={pickEntries} />
            </HomeSection>
          </div>

          <HomeSection id="home-new-tracks" heading="New tracks" state={latest} isEmpty={latestTracks.length === 0}
            emptyText="No tracks have been published yet." skeletonRows={6}>
            <TrackList label="New tracks" variant="compact" tracks={latestTracks} listClassName="grid page-md:grid-cols-2 page-md:gap-x-6 page-md:divide-y-0">
              {latestTracks.map((t) => <TrackRow key={t.id} track={t} className="page-md:border-b page-md:border-rule" />)}
            </TrackList>
          </HomeSection>

          {/* Hidden, not empty, when no genre has enough visible tracks to be indexed. */}
          {!(genres.isSuccess && genreList.length === 0) && (
            <HomeSection id="home-genres" heading="Genres" state={genres} isEmpty={false} emptyText="">
              <ul className="flex flex-wrap gap-2" aria-label="Genres">
                {genreList.map((g) => (
                  <li key={g.id}>
                    <Link to={`/genre/${g.slug}`} className="inline-flex min-h-11 items-center rounded-md border px-3 text-sm hover:bg-accent">
                      {g.name}
                    </Link>
                  </li>
                ))}
              </ul>
            </HomeSection>
          )}
        </>
      )}
    </PublicCatalogLayout>
  );
}
