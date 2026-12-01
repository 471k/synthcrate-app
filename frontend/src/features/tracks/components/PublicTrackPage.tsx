import { Link, useParams } from "react-router-dom";
import { PublicCatalogLayout } from "@/features/public/components/PublicCatalogLayout";
import { SeoHead } from "@/features/seo/SeoHead";
import { apiErrorMessage, useGetPublicTrackQuery } from "../tracksApi";
import { ProvenanceBadge, ProvenancePanel } from "./ProvenanceBadge";
import { AiDetectionPanel } from "./AiDetectionPanel";
import { ReportDialog } from "@/features/moderation/components/ReportDialog";

function formatDuration(ms: number): string {
  const total = Math.round(ms / 1000);
  return `${Math.floor(total / 60)}:${String(total % 60).padStart(2, "0")}`;
}

/** A public track page (risk-areas P2.4): details and the declared AI provenance. No player in this run. */
export function PublicTrackPage() {
  const { slug = "" } = useParams<{ slug: string }>();
  const { data: track, isLoading, isError, error } = useGetPublicTrackQuery(slug);
  const gone = typeof error === "object" && error !== null && "status" in error && error.status === 410;
  // D19 DL5: a 410 is either a moderation takedown or the creator's own delete; the server's message says which.
  const deletedByCreator = gone && apiErrorMessage(error, "").includes("deleted by its creator");

  return (
    <PublicCatalogLayout>
      <SeoHead type="track" slug={slug} />
      {isLoading && <p className="text-sm text-muted-foreground" role="status">Loading the track…</p>}
      {isError && (
        <div role="alert" className="space-y-2">
          <h1 className="text-xl font-semibold">{deletedByCreator ? "This track was deleted" : gone ? "This track was removed" : "Track not found"}</h1>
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
          <header className="space-y-2">
            <h1 className="text-2xl font-semibold">{track.title}</h1>
            <p className="text-sm text-muted-foreground">
              by{" "}
              {track.creatorSlug ? (
                <Link to={`/artist/${track.creatorSlug}`} className="underline">{track.creatorName}</Link>
              ) : (
                track.creatorName
              )}
              {" · "}from {track.releaseTitle}
              {track.genreName && <> · {track.genreName}</>}
              {track.durationMs !== null && <> · {formatDuration(track.durationMs)}</>}
            </p>
            {track.provenance && <ProvenanceBadge provenance={track.provenance} />}
          </header>
          {track.provenance && <ProvenancePanel provenance={track.provenance} />}
          <AiDetectionPanel detection={track.aiDetection} />
          <div className="flex justify-end">
            <ReportDialog targetType="Track" targetId={track.id} targetTitle={track.title} />
          </div>
        </article>
      )}
    </PublicCatalogLayout>
  );
}
