import { useState, type ReactNode } from "react";
import { Link } from "react-router-dom";
import { Music } from "lucide-react";
import { useAppSelector } from "@/app/hooks";
import { PublicCatalogLayout } from "./PublicCatalogLayout";
import { TrackCrate, TrackCrateSkeleton } from "./TrackCrate";
import { featuredWhenSettled, type FeaturedKind, type FeaturedTrack } from "../featuredTrack";
import { SITE_TAGLINE, SITE_META_DESCRIPTION, SITE_URL } from "@/shared/constants/legalEntity";
import { FIVE_PARTS_HELP_HREF } from "@/shared/constants/help";
import { useDocumentMeta } from "@/shared/utils/useDocumentMeta";
import { formatDuration } from "@/shared/utils/catalogFormat";
import { titleSizeClass } from "@/shared/utils/displayTitle";
import { cn } from "@/shared/utils/cn";
import { RecordArt } from "@/shared/components/RecordArt";
import { ResourceEmptyState } from "@/shared/components/ResourceEmptyState";
import { Button, buttonVariants } from "@/shared/components/ui/button";
import { Skeleton } from "@/shared/components/ui/skeleton";
import { PlayButton } from "@/features/player/components/PlayButton";
import { selectTrackStatus } from "@/features/player/playerSlice";
import { toQueue, toQueueTrack } from "@/features/player/queue";
import { TrackList } from "@/features/tracks/components/catalog/TrackList";
import { TrackRow } from "@/features/tracks/components/catalog/TrackRow";
import { TrackRowSkeleton } from "@/features/tracks/components/catalog/TrackRowSkeleton";
import { ProvenanceLine } from "@/features/tracks/components/ProvenanceLine";
import { parsePartOrigins } from "@/features/tracks/components/provenanceLinePaths";
import { ORIGIN_SHORT_LABELS, PART_ORDER, PART_SHORT_LABELS, type PartOrigins } from "@/features/tracks/provenanceParts";
import { useGetChartQuery } from "@/features/plays/playsApi";
import type { ChartEntry } from "@/features/plays/plays.types";
import { useGetPublicGenreListQuery, useGetPublicTrackListQuery } from "@/features/tracks/tracksApi";
import type { PublicCatalogTrack } from "@/features/tracks/tracks.types";

const SECTION_LINK =
  "inline-flex min-h-11 items-center rounded-sm text-sm text-link underline underline-offset-2 focus-visible:outline-hidden focus-visible:ring-2 focus-visible:ring-ring";
const INLINE_LINK = "rounded-sm py-1 hover:text-foreground hover:underline focus-visible:outline-hidden focus-visible:ring-2 focus-visible:ring-ring";
/** A raised panel; below page-md its padding is small, so a row at 320 px keeps 72 px for its title. */
const PLATE = "surface-plate rounded-xl p-2 page-md:p-5";
/**
 * Top 10 and Hype 10 from page-lg: two columns, filled downwards (1 to 5, then 6 to 10), without a rule under the fifth.
 * The gap keeps the text column between 120 and 152 px at 1100 and 1280: room for the title, and under the width where
 * the "Fully AI" tag would take 89 px of it (D48-C2).
 */
const TWO_COLUMNS =
  "page-lg:grid page-lg:grid-flow-col page-lg:grid-cols-2 page-lg:grid-rows-5 page-lg:gap-x-10 page-lg:[&>*:nth-child(5)]:border-b-0";
/** Where the rings behind the first screen have their middle: on the record's disc, at each layout. */
const GROOVES =
  "-top-[235px] [--groove-x:calc(50%+54px)] page-md:-top-[120px] page-md:[--groove-x:calc(100%-122px)] page-lg:[--groove-x:calc(50%+391px)]";

interface SectionState {
  isLoading: boolean;
  isError: boolean;
  refetch: () => unknown;
}

/** A heading in the headline face, with its link to the right. */
function SectionHeading({ id, children, link }: { id: string; children: ReactNode; link?: ReactNode }) {
  return (
    <div className="flex min-h-11 flex-wrap items-center justify-between gap-x-4 max-page-md:px-1">
      <h2 id={id} className="font-display text-2xl font-bold tracking-tight">{children}</h2>
      {link}
    </div>
  );
}

/** One home-page list: its own heading, loading, error (with retry) and empty states, so one failing read never
 *  blanks the page. */
function HomeSection({ id, heading, state, isEmpty, emptyText, viewAll, plate = false, skeleton, children }: {
  id: string;
  heading: string;
  state: SectionState;
  isEmpty: boolean;
  emptyText: string;
  viewAll?: { to: string; label: string };
  /** On a raised panel (the charts); otherwise straight on the page. */
  plate?: boolean;
  /** Shown while loading, at the list's own height; without one, a line of text. */
  skeleton?: ReactNode;
  children: ReactNode;
}) {
  return (
    <section aria-labelledby={id} className={cn("space-y-3", plate && PLATE)}>
      <SectionHeading id={id} link={viewAll && !state.isError && <Link to={viewAll.to} className={SECTION_LINK}>{viewAll.label}</Link>}>
        {heading}
      </SectionHeading>
      {state.isLoading && (skeleton ?? <p className="text-sm text-muted-foreground" role="status">Loading {heading}…</p>)}
      {state.isError && (
        <div role="alert" className="space-y-2 text-sm">
          <p className="text-destructive-text">This list could not be loaded.</p>
          <Button variant="outline" className="min-h-11" onClick={() => void state.refetch()}>Try again</Button>
        </div>
      )}
      {!state.isLoading && !state.isError && (isEmpty ? <p className="text-sm text-muted-foreground">{emptyText}</p> : children)}
    </section>
  );
}

/** Top 10 and Hype 10: rows on a plate. */
function ChartList({ label, entries }: { label: string; entries: ChartEntry[] }) {
  return (
    <TrackList label={label} variant="plate" ordered tracks={entries.map((e) => e.track)}
      listClassName={entries.length > 5 ? TWO_COLUMNS : undefined}>
      {entries.map((entry) => (
        <TrackRow key={entry.track.id} track={entry.track}
          leading={<span className="w-6 shrink-0 text-center font-display text-xl font-bold tracking-tight tabular-nums page-md:w-7">{entry.rank}</span>} />
      ))}
    </TrackList>
  );
}

const KIND_LABELS: Record<FeaturedKind, string> = { "number-one": "No. 1 this week", "staff-pick": "Staff pick", newest: "New" };

/** Creator, genre and length, with commas between the ones the track has. */
function FeaturedFacts({ track }: { track: PublicCatalogTrack }) {
  const facts: { key: string; node: ReactNode }[] = [];
  if (track.creatorName) {
    facts.push({
      key: "creator",
      node: track.creatorSlug ? <Link to={`/artist/${track.creatorSlug}`} className={INLINE_LINK}>{track.creatorName}</Link> : track.creatorName,
    });
  }
  if (track.genreName) {
    facts.push({
      key: "genre",
      node: track.genreSlug ? <Link to={`/genre/${track.genreSlug}`} className={INLINE_LINK}>{track.genreName}</Link> : track.genreName,
    });
  }
  if (track.durationMs != null) facts.push({ key: "length", node: <span className="tabular-nums">{formatDuration(track.durationMs)}</span> });
  if (facts.length === 0) return null;
  return (
    <p data-testid="featured-facts" className="break-words text-muted-foreground">
      {facts.map((fact, i) => <span key={fact.key}>{i > 0 && ", "}{fact.node}</span>)}
    </p>
  );
}

/** The first screen's text: which track and why, its play button and its page. `queue` is what it plays in. */
function FeaturedText({ featured, queue }: { featured: FeaturedTrack; queue: PublicCatalogTrack[] }) {
  const { kind, track } = featured;
  const list = toQueue(queue);
  const index = list.findIndex((q) => q.id === track.id);
  return (
    <section aria-labelledby="home-featured" className="space-y-3">
      <p className="font-semibold text-success-text">{KIND_LABELS[kind]}</p>
      <h2 id="home-featured" className={cn("break-words font-display font-bold leading-none tracking-tight", titleSizeClass(track.title, "home"))}>
        {track.title}
      </h2>
      <FeaturedFacts track={track} />
      <div className="flex min-h-[110px] flex-wrap items-center gap-x-8 gap-y-4 pt-2">
        {track.hasPreview && (
          <PlayButton variant="dome" track={index >= 0 ? list[index] : toQueueTrack(track)} queue={index >= 0 ? list : undefined}
            index={index >= 0 ? index : undefined} />
        )}
        <Button variant="outline" asChild className="min-h-11">
          <Link to={`/track/${track.slug}`} aria-label={`Open track: ${track.title}`}>Open track</Link>
        </Button>
      </div>
    </section>
  );
}

/** The record beside it, whose rings turn while this track plays. */
function FeaturedRecord({ track }: { track: PublicCatalogTrack }) {
  const playing = useAppSelector((s) => selectTrackStatus(s, track.id) === "playing");
  return <RecordArt coverUrl={track.coverUrl} placeholderKey={track.id} playing={playing} priority />;
}

/** The first screen while its track isn't known yet, at the heights of a one-line title. */
function FeaturedTextSkeleton() {
  return (
    <div role="status" aria-label="Loading the track" className="space-y-3">
      <span className="sr-only">Loading the track…</span>
      <div aria-hidden="true" className="space-y-3">
        <div className="flex h-6 items-center"><Skeleton className="h-4 w-32" /></div>
        <div className="flex h-12 items-center page-md:h-16 page-lg:h-21"><Skeleton className="h-4/5 w-4/5" /></div>
        <div className="flex h-6 items-center"><Skeleton className="h-4 w-1/2" /></div>
        <div className="flex h-[118px] items-center gap-8 pt-2">
          <Skeleton className="h-[110px] w-[110px] rounded-full" />
          <Skeleton className="h-11 w-28" />
        </div>
      </div>
    </div>
  );
}

const FIVE_PARTS_GRID =
  "grid grid-cols-[1fr_auto] items-center gap-x-4 gap-y-1.5 page-md:grid-cols-[11rem_minmax(0,1fr)_8.5rem]";
const FIVE_PARTS_WELL = "surface-well col-span-2 flex h-[30px] items-center rounded-sm px-2 page-md:col-span-1 page-md:order-2";

/** The featured track's five parts: the part, its line and the word for it (PD131, PD133). The words carry the facts. */
function HowItWasMade({ seed, origins }: { seed: string; origins: PartOrigins | null }) {
  return (
    <section aria-labelledby="home-how-made" className={cn("space-y-3", PLATE)}>
      <SectionHeading id="home-how-made" link={<a href={FIVE_PARTS_HELP_HREF} className={SECTION_LINK}>What the five parts are</a>}>
        How it was made
      </SectionHeading>
      <ul className="space-y-3 text-sm max-page-md:px-1 page-md:space-y-2">
        {PART_ORDER.map((part, i) => (
          <li key={part} className={FIVE_PARTS_GRID}>
            <span className="text-muted-foreground page-md:order-1">{PART_SHORT_LABELS[part]}</span>
            <span className="text-right font-medium page-md:order-3 page-md:text-left">
              {origins ? ORIGIN_SHORT_LABELS[origins[part]] : <Skeleton className="h-3.5 w-20" />}
            </span>
            <span aria-hidden="true" className={FIVE_PARTS_WELL}>
              {origins && <ProvenanceLine origin={origins[part]} seed={seed} index={i} pitch={14} width={560} className="h-3.5 w-full text-foreground" />}
            </span>
          </li>
        ))}
      </ul>
    </section>
  );
}

/**
 * The catalog front page for signed-out visitors (UX2, 2026-11-28; D64, PD158, PD159): one featured track on a first
 * screen, how it was made, this week's Top 10, Staff picks, Hype 10, the newest tracks, the genres with enough visible
 * tracks to be indexed, and where to upload. No price or buy slot (ui-reference §16). The copy is neutral placeholder
 * text; final wording is Marketing's (UX8).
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

  // PD159, from the reads above, no request of its own. Kept once chosen (a render-time set, not an effect), so a list
  // that is read again, or a retry that works, never swaps the track the visitor is looking at.
  const [featured, setFeatured] = useState<FeaturedTrack | null>();
  if (featured === undefined) {
    const settled = (q: { isSuccess: boolean; isError: boolean }) => q.isSuccess || q.isError;
    const choice = featuredWhenSettled(
      { settled: settled(top), items: topEntries },
      { settled: settled(picks), items: pickEntries },
      { settled: settled(latest), items: latestTracks },
    );
    if (choice !== undefined) setFeatured(choice);
  }
  const origins = featured ? parsePartOrigins(featured.track.partOrigins) : null;

  return (
    <PublicCatalogLayout width="wide" grooves={featured === null ? undefined : GROOVES}>
      <div data-testid="home-first-screen"
        className={cn(featured !== null && "grid items-center gap-8 page-md:min-h-[24rem] page-md:grid-cols-[minmax(0,1fr)_minmax(0,20rem)] page-lg:min-h-[30rem] page-lg:grid-cols-[minmax(0,1fr)_minmax(0,30rem)]")}>
        <div className="min-w-0 space-y-6">
          <h1 className="max-w-[25rem] font-display text-2xl font-bold tracking-tight">New music made with AI, charted every week.</h1>
          {featured && (
            <FeaturedText featured={featured} queue={featured.kind === "number-one" ? topEntries.map((e) => e.track) : [featured.track]} />
          )}
          {featured === undefined && <FeaturedTextSkeleton />}
        </div>
        {/* Below page-md the record comes first. It takes no focus, so the order on screen can differ from the source. */}
        {featured !== null && (
          <div className="mx-auto w-full max-w-80 max-page-md:order-first page-md:mx-0 page-md:max-w-none page-lg:pr-4">
            {featured
              ? <FeaturedRecord track={featured.track} />
              : <div aria-hidden="true" className="relative aspect-[1.28/1] w-full"><Skeleton className="absolute left-0 top-1/2 aspect-square w-[67%] -translate-y-1/2" /></div>}
          </div>
        )}
      </div>

      {everyListEmpty ? (
        <ResourceEmptyState
          icon={<Music className="h-10 w-10" />}
          heading="No music yet"
          body="New tracks appear here as creators publish them."
          action={
            <Link to="/creator-register" className={cn(buttonVariants({ variant: "outline" }), "min-h-11")}>
              Upload your music
            </Link>
          }
        />
      ) : (
        <>
          {/* Left out when the track carries no readable code for its five parts. Its frame holds the place while waiting. */}
          {(featured === undefined || origins) && <HowItWasMade seed={featured?.track.id ?? ""} origins={origins} />}

          <HomeSection id="home-top-10" heading="Top 10 this week" state={top} isEmpty={topEntries.length === 0} plate
            emptyText="No tracks have charted yet this week." viewAll={{ to: "/charts/top-100", label: "View the Top 100" }}
            skeleton={<TrackRowSkeleton rows={10} variant="plate" leading listClassName={TWO_COLUMNS} label="Loading Top 10 this week" />}>
            <ChartList label="Top 10 this week" entries={topEntries} />
          </HomeSection>

          <HomeSection id="home-staff-picks" heading="Staff picks" state={picks} isEmpty={pickEntries.length === 0}
            emptyText="No staff picks yet." viewAll={{ to: "/charts/staff-picks", label: "View all staff picks" }}
            skeleton={<TrackCrateSkeleton label="Loading Staff picks" />}>
            <TrackCrate label="Staff picks" tracks={pickEntries.map((e) => e.track)} />
          </HomeSection>

          <HomeSection id="home-hype-10" heading="Hype 10" state={hype} isEmpty={hypeEntries.length === 0} plate
            emptyText="No tracks have charted yet this week." viewAll={{ to: "/charts/hype", label: "View Hype" }}
            skeleton={<TrackRowSkeleton rows={10} variant="plate" leading listClassName={TWO_COLUMNS} label="Loading Hype 10" />}>
            <ChartList label="Hype 10" entries={hypeEntries} />
          </HomeSection>

          <HomeSection id="home-new-tracks" heading="New tracks" state={latest} isEmpty={latestTracks.length === 0}
            emptyText="No tracks have been published yet." viewAll={{ to: "/discover", label: "Discover all tracks" }}
            skeleton={<TrackCrateSkeleton label="Loading New tracks" />}>
            <TrackCrate label="New tracks" tracks={latestTracks} />
          </HomeSection>

          {/* Hidden, not empty, when no genre has enough visible tracks to be indexed. */}
          {!(genres.isSuccess && genreList.length === 0) && (
            <HomeSection id="home-genres" heading="Genres" state={genres} isEmpty={false} emptyText="">
              <ul className="flex flex-wrap gap-3" aria-label="Genres">
                {genreList.map((g) => (
                  <li key={g.id}>
                    <Link to={`/genre/${g.slug}`} className={cn(buttonVariants({ variant: "outline" }), "min-h-11")}>{g.name}</Link>
                  </li>
                ))}
              </ul>
            </HomeSection>
          )}

          <section aria-labelledby="home-upload" className={cn("space-y-3", PLATE)}>
            <SectionHeading id="home-upload">Upload your music</SectionHeading>
            <div className="flex flex-wrap items-center justify-between gap-4 max-page-md:px-1 max-page-md:pb-2">
              <p className="max-w-prose text-sm text-muted-foreground">
                Say how each part was made, choose a genre and publish. Your track then shows its five lines wherever it is listed.
              </p>
              <Link to="/creator-register" className={cn(buttonVariants({ variant: "outline" }), "h-auto min-h-11 whitespace-normal py-2")}>Create a creator account</Link>
            </div>
          </section>
        </>
      )}
    </PublicCatalogLayout>
  );
}
