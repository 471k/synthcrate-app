import { Link, useParams } from "react-router-dom";
import { PublicCatalogLayout } from "@/features/public/components/PublicCatalogLayout";
import { SeoHead } from "@/features/seo/SeoHead";
import { CoverArt } from "@/shared/components/CoverArt";
import { PlayButton } from "@/features/player/components/PlayButton";
import { toQueueTrack } from "@/features/player/queue";
import { apiErrorMessage, useGetPublicTrackQuery } from "../tracksApi";
import { ProvenanceBadge } from "./ProvenanceBadge";
import { TrackOriginBlock } from "./TrackOriginBlock";
import { ReportDialog } from "@/features/moderation/components/ReportDialog";
import { formatDuration } from "@/shared/utils/catalogFormat";
import { usePermission } from "@/shared/hooks/usePermission";
import { Role } from "@/shared/types/roles";


/** A public track page (risk-areas P2.4): details, then how it was made (declared and detected, D39). No player in this run. */
export function PublicTrackPage() {
  const { slug = "" } = useParams<{ slug: string }>();
  const { data: track, isLoading, isError, error } = useGetPublicTrackQuery(slug);
  // D50 GS7b: an admin changes a published track's genre on the track's own page; this is the way there.
  const isAdmin = usePermission(Role.Admin);
  const gone = typeof error === "object" && error !== null && "status" in error && error.status === 410;
  // D19 DL5: a 410 is either a moderation takedown or the creator's own delete; the server's message says which.
  const deletedByCreator = gone && apiErrorMessage(error, "").includes("deleted by its creator");

  return (
    <PublicCatalogLayout>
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
        <article className="space-y-4">
          <header className="flex items-start gap-4">
            {/* D18: the release's cover, linking to the release (a public track's release is always public). */}
            <Link to={`/release/${track.releaseSlug}`} className="shrink-0 rounded-md focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring">
              <CoverArt url={track.coverUrl} size="md" releaseTitle={track.releaseTitle} placeholderKey={track.releaseSlug} loading="eager" />
            </Link>
            <div className="min-w-0 space-y-2">
              <h1 className="font-display break-words text-2xl font-bold tracking-tight">{track.title}</h1>
              <p className="text-sm text-muted-foreground">
                by{" "}
                {track.creatorSlug ? (
                  <Link to={`/artist/${track.creatorSlug}`} className="underline">{track.creatorName}</Link>
                ) : (
                  track.creatorName
                )}
                {" · "}from {track.releaseTitle}
                {/* D50: the genre, then the sub-genre when the track has one ("House › Deep House"). */}
                {track.genreName && <> · {track.genreName}{track.subGenreName && <> › {track.subGenreName}</>}</>}
                {track.durationMs !== null && <> · {formatDuration(track.durationMs)}</>}
              </p>
              <div className="flex flex-wrap items-center gap-3">
                {/* D60 (ui-reference §6): the action row's play button, for a track with a preview. */}
                {track.hasPreview && (
                  <PlayButton variant="standalone" track={toQueueTrack({
                    ...track, generatorName: track.provenance?.generatorName ?? null, vocalsMode: track.provenance?.vocalsMode ?? null,
                    aiClassification: track.provenance?.classification ?? null,
                  })} />
                )}
                {track.provenance && <ProvenanceBadge provenance={track.provenance} />}
              </div>
            </div>
          </header>
          {/* D39 LD1: the declared label and the detection result in one block. */}
          <TrackOriginBlock provenance={track.provenance} detection={track.aiDetection} seed={track.id} />
          <div className="flex flex-wrap items-center justify-end gap-3">
            {isAdmin && (
              <Link to={`/creator/tracks/${track.id}`} className="inline-flex min-h-11 items-center text-sm font-medium text-link underline underline-offset-4">
                Manage this track
              </Link>
            )}
            <ReportDialog targetType="Track" targetId={track.id} targetTitle={track.title} />
          </div>
        </article>
      )}
    </PublicCatalogLayout>
  );
}
