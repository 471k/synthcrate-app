import type { ReactNode } from "react";
import { Link, useParams } from "react-router-dom";
import { Link2, Share2 } from "lucide-react";
import { useAppSelector } from "@/app/hooks";
import { PublicCatalogLayout } from "@/features/public/components/PublicCatalogLayout";
import { SeoHead } from "@/features/seo/SeoHead";
import { RecordArt } from "@/shared/components/RecordArt";
import { Button } from "@/shared/components/ui/button";
import { PlayButton } from "@/features/player/components/PlayButton";
import { selectTrackStatus } from "@/features/player/playerSlice";
import { toQueueTrack } from "@/features/player/queue";
import { apiErrorMessage, useGetPublicTrackQuery } from "../tracksApi";
import type { PublicTrack } from "../tracks.types";
import { useShareTrack } from "../useShareTrack";
import { ProvenanceBadge } from "./ProvenanceBadge";
import { TrackOriginBlock } from "./TrackOriginBlock";
import { ReportDialog } from "@/features/moderation/components/ReportDialog";
import { formatDuration, formatReleaseDate } from "@/shared/utils/catalogFormat";
import { cn } from "@/shared/utils/cn";
import { titleSizeClass } from "@/shared/utils/displayTitle";
import { usePermission } from "@/shared/hooks/usePermission";
import { Role } from "@/shared/types/roles";

/** Where the rings behind the first screen have their middle: on the record's disc, at each layout. */
const GROOVES =
  "-top-[235px] [--groove-x:calc(50%+54px)] page-md:[--groove-x:230px] page-lg:-top-[185px] page-lg:[--groove-x:calc(50%-260px)]";

/** The release's cover, linking to the release (D18: a public track's release is always public). Its rings turn while
 *  this track plays. */
function TrackRecord({ track }: { track: PublicTrack }) {
  const playing = useAppSelector((s) => selectTrackStatus(s, track.id) === "playing");
  return (
    <RecordArt coverUrl={track.coverUrl} placeholderKey={track.releaseSlug} releaseTitle={track.releaseTitle}
      to={`/release/${track.releaseSlug}`} playing={playing} priority className="mx-auto max-w-80 page-md:mx-0 page-md:max-w-none" />
  );
}

/** Where and when it came out, and how long it is. A value the track doesn't have is left out with its name. */
function TrackFacts({ track }: { track: PublicTrack }) {
  const facts: { name: string; value: ReactNode }[] = [
    { name: "Release", value: <Link to={`/release/${track.releaseSlug}`} className="underline underline-offset-2">{track.releaseTitle}</Link> },
  ];
  // D50: the genre, then the sub-genre when the track has one ("House › Deep House").
  if (track.genreName) facts.push({ name: "Genre", value: track.subGenreName ? `${track.genreName} › ${track.subGenreName}` : track.genreName });
  if (track.publishedAt) facts.push({ name: "Released", value: formatReleaseDate(track.publishedAt) });
  if (track.durationMs !== null) facts.push({ name: "Length", value: formatDuration(track.durationMs) });
  return (
    <dl data-testid="track-facts" className="surface-well grid grid-cols-2 gap-x-6 gap-y-4 rounded-xl p-4 text-sm page-md:auto-cols-fr page-md:grid-flow-col page-md:grid-cols-none page-md:px-5">
      {facts.map((fact) => (
        <div key={fact.name} className="min-w-0">
          <dt className="text-muted-foreground">{fact.name}</dt>
          <dd className="break-words font-medium tabular-nums">{fact.value}</dd>
        </div>
      ))}
    </dl>
  );
}

/**
 * A public track page (risk-areas P2.4; D64): the record, the title, how it is labelled, play, share and report on the
 * first screen; then the facts, and how it was made (declared and detected, D39).
 */
export function PublicTrackPage() {
  const { slug = "" } = useParams<{ slug: string }>();
  const { data: track, isLoading, isError, error } = useGetPublicTrackQuery(slug);
  // D50 GS7b: an admin changes a published track's genre on the track's own page; this is the way there.
  const isAdmin = usePermission(Role.Admin);
  const { canShare, share, copyLink } = useShareTrack({ title: track?.title ?? "", slug });
  const gone = typeof error === "object" && error !== null && "status" in error && error.status === 410;
  // D19 DL5: a 410 is either a moderation takedown or the creator's own delete; the server's message says which.
  const deletedByCreator = gone && apiErrorMessage(error, "").includes("deleted by its creator");

  return (
    <PublicCatalogLayout width="wide" grooves={track ? GROOVES : undefined}>
      <SeoHead type="track" slug={slug} />
      {isLoading && <p className="text-sm text-muted-foreground" role="status">Loading the track…</p>}
      {isError && (
        <div role="alert" className="space-y-2">
          <h1 className="font-display text-xl font-bold tracking-tight">{deletedByCreator ? "This track was deleted" : gone ? "This track was removed" : "Track not found"}</h1>
          <p className="text-sm text-muted-foreground">
            {deletedByCreator
              ? "Its creator deleted it, so it's no longer available."
              : gone ? "It was taken down and is no longer available." : "It may have been unpublished, or the link is wrong."}
          </p>
          <Link to="/discover" className="text-sm underline">Browse SynthCrate</Link>
        </div>
      )}
      {track && (
        <article className="space-y-8">
          <header className="grid items-start gap-8 page-md:grid-cols-[minmax(0,20rem)_minmax(0,1fr)] page-lg:grid-cols-[minmax(0,28rem)_minmax(0,1fr)] page-lg:gap-12">
            <TrackRecord track={track} />
            <div className="min-w-0 space-y-4 self-center">
              <h1 className={cn("break-words font-display font-bold leading-none tracking-tight", titleSizeClass(track.title, "track"))}>{track.title}</h1>
              <p className="text-muted-foreground">
                by{" "}
                {track.creatorSlug ? (
                  <Link to={`/artist/${track.creatorSlug}`} className="underline underline-offset-2">{track.creatorName}</Link>
                ) : (
                  track.creatorName
                )}
              </p>
              {track.provenance && <p><ProvenanceBadge provenance={track.provenance} /></p>}
              <div className="flex flex-wrap items-center gap-x-4 gap-y-3 pt-2">
                {/* D60 (ui-reference §6): the action row's play button, for a track with a preview. */}
                {track.hasPreview && (
                  <PlayButton variant="dome" className="mr-4" track={toQueueTrack({
                    ...track, generatorName: track.provenance?.generatorName ?? null, vocalsMode: track.provenance?.vocalsMode ?? null,
                    aiClassification: track.provenance?.classification ?? null,
                  })} />
                )}
                {canShare ? (
                  <Button variant="outline" className="min-h-11" onClick={() => void share()}>
                    <Share2 className="h-4 w-4" aria-hidden="true" /> Share
                  </Button>
                ) : (
                  <Button variant="outline" className="min-h-11" onClick={() => void copyLink()}>
                    <Link2 className="h-4 w-4" aria-hidden="true" /> Copy link
                  </Button>
                )}
                <ReportDialog targetType="Track" targetId={track.id} targetTitle={track.title} />
                {isAdmin && (
                  <Link to={`/creator/tracks/${track.id}`} className="inline-flex min-h-11 items-center text-sm font-medium text-link underline underline-offset-4">
                    Manage this track
                  </Link>
                )}
              </div>
            </div>
          </header>
          <TrackFacts track={track} />
          {/* D39 LD1: the declared label and the detection result in one block. */}
          <TrackOriginBlock provenance={track.provenance} detection={track.aiDetection} seed={track.id} />
        </article>
      )}
    </PublicCatalogLayout>
  );
}
