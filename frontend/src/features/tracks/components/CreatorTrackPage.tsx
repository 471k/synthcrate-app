import { useState } from "react";
import { Link, useParams } from "react-router-dom";
import { Loader2 } from "lucide-react";
import { Button } from "@/shared/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/shared/components/ui/card";
import { LiveAnnouncement } from "@/shared/components/LiveAnnouncement";
import { apiErrorMessage, useGetCreatorTrackQuery, usePublishTrackMutation } from "../tracksApi";
import { STATUS_LABELS } from "../tracks.types";
import { ProvenanceForm } from "./ProvenanceForm";
import { TrackGenreForm } from "./TrackGenreForm";
import { TrackAudioUpload } from "./TrackAudioUpload";
import { CreatorAiDetectionPanel } from "./CreatorAiDetectionPanel";
import { TrackStatsPanel } from "@/features/plays/components/TrackStatsPanel";
import { TrackDeleteSection } from "./CatalogDeleteControls";
import { SuspendedCreatorBanner } from "@/features/artists/components/SuspendedCreatorBanner";
import { suspendedButtonProps } from "@/features/artists/suspendedCreator";
import { CONFIRM_EMAIL_REASON, useEmailUnconfirmed } from "@/features/account/useEmailUnconfirmed";
import { useCreatorSuspended } from "@/features/artists/hooks/useCreatorSuspended";
import { TakenDownNotice } from "./TakenDownNotice";
import { PlayButton } from "@/features/player/components/PlayButton";
import { toQueueTrack } from "@/features/player/queue";

const TAKEN_DOWN_NOTICE_ID = "track-taken-down-notice";
/** D50 GS6: the reason on the Publish button, and the line under it, while the track has no genre. */
const GENRE_NEEDED = "Choose a genre to publish.";

/**
 * One of the creator's tracks (risk-areas P2): its status, the AI provenance form, and publishing. Later phases add
 * the audio upload (P3), stats (P4) and moderation notices (P5) here, and the AI detection result (AI detection P5.3).
 * PD75: when the track or its release is taken down, the page is read-only: the provenance shows disabled, and the
 * audio upload and publishing aren't offered.
 * D50: "Track details" holds the genre and the sub-genre. A track needs a genre to be published; the server decides
 * (422), and the Publish button says so beforehand. D68: the same for an email that isn't confirmed yet, here and on
 * "Upload audio"; the notice that sends the link again is at the top of the layout.
 */
export function CreatorTrackPage() {
  const { id = "" } = useParams<{ id: string }>();
  const { data: track, isLoading, isError, refetch } = useGetCreatorTrackQuery(id);
  const [publish, publishState] = usePublishTrackMutation();
  const [announcement, setAnnouncement] = useState("");
  const suspended = useCreatorSuspended();
  const emailUnconfirmed = useEmailUnconfirmed();

  if (isLoading) return <p className="px-4 py-8 text-sm text-muted-foreground" role="status">Loading the track…</p>;
  if (isError || !track) {
    return (
      <div role="alert" className="space-y-2 px-4 py-8 text-sm">
        <p className="text-destructive-text">This track could not be loaded. It may not exist, or it isn't yours.</p>
        <Button variant="outline" className="min-h-11" onClick={() => void refetch()}>Try again</Button>
        <p><Link to="/creator/tracks" className="underline">Back to my tracks</Link></p>
      </div>
    );
  }

  const locked = track.lockedByModeration === true;
  // Only before the first publish: a track that is already out isn't told to choose a genre "to publish".
  const needsGenre = track.genreId == null && track.publishedAt == null;

  async function onPublish() {
    setAnnouncement("");
    const result = await publish(id);
    if (!("error" in result)) setAnnouncement("Track published.");
  }

  return (
    <div className="mx-auto max-w-2xl space-y-6 px-4 py-8">
      <p><Link to="/creator/tracks" className="text-sm underline">← My tracks</Link></p>
      <header className="space-y-1">
        <h1 className="font-display text-xl font-bold tracking-tight">{track.title}</h1>
        <p className="text-sm text-muted-foreground">Status: {STATUS_LABELS[track.status]}</p>
        {track.status === "Published" && (
          <p className="text-sm">
            <Link to={`/track/${track.slug}`} className="underline" data-tour="creator-public-page-link">View the public page</Link>
          </p>
        )}
      </header>

      {suspended && <SuspendedCreatorBanner />}
      {locked && <TakenDownNotice id={TAKEN_DOWN_NOTICE_ID} what="track" />}

      {(track.status === "Published" || track.status === "Hidden" || track.status === "TakenDown") && (
        <Card>
          <CardContent className="pt-6">
            <TrackStatsPanel trackId={id} />
          </CardContent>
        </Card>
      )}

      {/* AI detection P5.3: the scan result (also public) and the review request. */}
      <Card>
        <CardContent className="pt-6">
          <CreatorAiDetectionPanel trackId={id} suspended={suspended} />
        </CardContent>
      </Card>

      {/* D60: the owner's audition, beside the audio block: the preview listeners hear, in any state that has one. */}
      {track.hasPreview && (
        <Card>
          <CardContent className="flex items-center gap-3 pt-6">
            <PlayButton variant="standalone" track={toQueueTrack(track, { audition: true })} />
            <p className="text-sm text-muted-foreground">Hear the preview listeners get: 2 minutes from the middle of the track, or all of it when it is short.</p>
          </CardContent>
        </Card>
      )}

      {!locked && (
          <Card>
            <CardContent className="pt-6">
              <TrackAudioUpload track={track} suspended={suspended} emailUnconfirmed={emailUnconfirmed} />
            </CardContent>
          </Card>
        )}

        <Card>
          <CardContent className="pt-6">
            <ProvenanceForm trackId={id} suspended={suspended} locked={locked} lockedNoticeId={TAKEN_DOWN_NOTICE_ID} />
          </CardContent>
        </Card>

        <Card>
          <CardHeader><CardTitle className="text-base">Track details</CardTitle></CardHeader>
          <CardContent>
            <TrackGenreForm track={track} suspended={suspended} locked={locked} lockedNoticeId={TAKEN_DOWN_NOTICE_ID} />
          </CardContent>
        </Card>

        {!locked && (
        <Card>
          <CardHeader><CardTitle className="text-base">Publish</CardTitle></CardHeader>
          <CardContent className="space-y-2">
            <p className="text-sm text-muted-foreground">
              A track can be published once its audio is processed, it has a genre and its AI provenance is saved with
              the attestation accepted. Publishing a track also publishes its release if that is still a draft.
            </p>
            {publishState.error && (
              <p className="text-sm text-destructive-text" role="alert">
                {apiErrorMessage(publishState.error, "The track could not be published.")}
              </p>
            )}
            <Button className="min-h-11" onClick={onPublish} disabled={publishState.isLoading || track.status !== "Processed"}
              {...(needsGenre ? { disabledReason: GENRE_NEEDED } : {})}
              {...(emailUnconfirmed ? { disabledReason: CONFIRM_EMAIL_REASON } : {})}
              {...suspendedButtonProps(suspended)}>
              {publishState.isLoading && <Loader2 className="mr-2 h-4 w-4 animate-spin motion-reduce:animate-none" aria-hidden="true" />}
              Publish track
            </Button>
            {needsGenre && <p className="text-sm text-muted-foreground">{GENRE_NEEDED}</p>}
            {track.status !== "Processed" && track.status !== "Published" && (
              <p className="text-xs text-muted-foreground">Publishing unlocks when the track is ready ({STATUS_LABELS[track.status]} now).</p>
            )}
            <LiveAnnouncement message={announcement} />
          </CardContent>
        </Card>
      )}

      <TrackDeleteSection track={track} suspended={suspended} />
    </div>
  );
}
