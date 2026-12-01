import type { ReactNode } from "react";
import { Link } from "react-router-dom";
import { Music } from "lucide-react";
import { PublicCatalogLayout } from "./PublicCatalogLayout";
import { SITE_TAGLINE, SITE_META_DESCRIPTION, SITE_URL } from "@/shared/constants/legalEntity";
import { useDocumentMeta } from "@/shared/utils/useDocumentMeta";
import { Wordmark } from "@/shared/components/Wordmark";
import { ResourceEmptyState } from "@/shared/components/ResourceEmptyState";
import { CoverArt } from "@/shared/components/CoverArt";
import { Button } from "@/shared/components/ui/button";
import { useGetChartQuery } from "@/features/plays/playsApi";
import type { ChartEntry } from "@/features/plays/plays.types";
import { useGetPublicGenreListQuery, useGetPublicTrackListQuery } from "@/features/tracks/tracksApi";
import type { PublicCatalogTrack } from "@/features/tracks/tracks.types";

interface SectionState {
  isLoading: boolean;
  isError: boolean;
  refetch: () => unknown;
}

/** One home-page list: its own heading, loading, error (with retry) and empty states, so one failing read never
 *  blanks the page. */
function HomeSection({ id, heading, state, isEmpty, emptyText, viewAll, className, children }: {
  id: string;
  heading: string;
  state: SectionState;
  isEmpty: boolean;
  emptyText: string;
  viewAll?: { to: string; label: string };
  className?: string;
  children: ReactNode;
}) {
  return (
    <section aria-labelledby={id} className={`space-y-3 ${className ?? ""}`}>
      <h2 id={id} className="text-lg font-semibold">{heading}</h2>
      {state.isLoading && <p className="text-sm text-muted-foreground" role="status">Loading {heading}…</p>}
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

/** A track's cover, title (to its page), its creator (to their page, when public) and the generator that made it. */
function TrackLine({ track }: { track: PublicCatalogTrack }) {
  return (
    <>
      <CoverArt url={track.coverUrl} size="sm" />
      <span className="min-w-0 flex-1">
        <Link to={`/track/${track.slug}`} className="block truncate text-sm font-medium underline-offset-2 hover:underline">
          {track.title}
        </Link>
        <span className="block truncate text-xs text-muted-foreground">
          {track.creatorSlug ? <Link to={`/artist/${track.creatorSlug}`} className="hover:underline">{track.creatorName}</Link> : track.creatorName}
          {track.generatorName && <> · Made with {track.generatorName}</>}
        </span>
      </span>
    </>
  );
}

function ChartList({ label, entries }: { label: string; entries: ChartEntry[] }) {
  return (
    <ol className="divide-y rounded-md border" aria-label={label}>
      {entries.map((entry) => (
        <li key={entry.track.id} className="flex items-center gap-3 px-3 py-2">
          <span className="w-6 text-right text-sm font-semibold tabular-nums">{entry.rank}</span>
          <TrackLine track={entry.track} />
        </li>
      ))}
    </ol>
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
              emptyText="No tracks have charted yet this week." viewAll={{ to: "/charts/top-100", label: "View the Top 100" }}>
              <ChartList label="Top 10 this week" entries={topEntries} />
            </HomeSection>
            <HomeSection id="home-hype-10" heading="Hype 10" state={hype} isEmpty={hypeEntries.length === 0}
              emptyText="No tracks have charted yet this week." viewAll={{ to: "/charts/hype", label: "View Hype" }}>
              <ChartList label="Hype 10" entries={hypeEntries} />
            </HomeSection>
            <HomeSection id="home-staff-picks" heading="Staff picks" state={picks} isEmpty={pickEntries.length === 0}
              emptyText="No staff picks yet." viewAll={{ to: "/charts/staff-picks", label: "View all staff picks" }}>
              <ChartList label="Staff picks" entries={pickEntries} />
            </HomeSection>
          </div>

          <HomeSection id="home-new-tracks" heading="New tracks" state={latest} isEmpty={latestTracks.length === 0}
            emptyText="No tracks have been published yet.">
            <ul className="grid divide-y rounded-md border page-md:grid-cols-2 page-md:divide-y-0" aria-label="New tracks">
              {latestTracks.map((t) => (
                <li key={t.id} className="flex items-center gap-3 px-3 py-2 page-md:border-b">
                  <TrackLine track={t} />
                </li>
              ))}
            </ul>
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
