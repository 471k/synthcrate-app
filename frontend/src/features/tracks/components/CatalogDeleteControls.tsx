import { useState } from "react";
import { useNavigate } from "react-router-dom";
import { Loader2, Trash2 } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/shared/components/ui/button";
import { suspendedButtonProps } from "@/features/artists/suspendedCreator";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/shared/components/ui/alert-dialog";
import { apiErrorMessage, useDeleteReleaseMutation, useDeleteTrackMutation } from "../tracksApi";
import type { CreatorRelease, CreatorTrack } from "../tracks.types";

const DESTRUCTIVE = "bg-destructive text-destructive-foreground hover:bg-destructive/90";

/**
 * The danger zone at the bottom of a creator's track page (D19 P4): "Delete track" with a confirmation whose wording
 * depends on whether the track is published. When the server would refuse (DL2: under review or removed by
 * moderation) the button is replaced by the reason. After a delete: a toast and back to My Tracks.
 */
export function TrackDeleteSection({ track, suspended = false }: { track: CreatorTrack; suspended?: boolean }) {
  const navigate = useNavigate();
  const [deleteTrack, { isLoading, error }] = useDeleteTrackMutation();
  const [open, setOpen] = useState(false);
  const published = track.status === "Published";

  async function onDelete() {
    setOpen(false);
    const result = await deleteTrack(track.id);
    if ("error" in result) return;
    toast.success("Track deleted.");
    void navigate("/creator/tracks");
  }

  return (
    <section aria-labelledby="delete-track-heading" className="space-y-2 rounded-lg border border-destructive/40 p-4">
      <h2 id="delete-track-heading" className="text-base font-semibold">Delete this track</h2>
      {track.deleteBlockedReason ? (
        <p className="text-sm text-muted-foreground">{track.deleteBlockedReason}</p>
      ) : (
        <>
          <p className="text-sm text-muted-foreground">
            {published
              ? "Deleting removes it from its public page, your profile, charts and search results."
              : "Deleting removes it from your catalog."}
          </p>
          <Button type="button" variant="outline" className="min-h-11 gap-1.5 border-destructive/60 text-destructive-text"
            disabled={isLoading} {...suspendedButtonProps(suspended)} onClick={() => setOpen(true)}>
            {isLoading ? <Loader2 className="h-4 w-4 animate-spin motion-reduce:animate-none" aria-hidden="true" /> : <Trash2 className="h-4 w-4" aria-hidden="true" />}
            Delete track
          </Button>
        </>
      )}
      {error && <p className="text-sm text-destructive-text" role="alert">{apiErrorMessage(error, "The track could not be deleted.")}</p>}

      <AlertDialog open={open} onOpenChange={setOpen}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>Delete this track?</AlertDialogTitle>
            <AlertDialogDescription>
              {published
                ? "It will disappear from its public page, your profile, charts and search results. Its plays stay in SynthCrate's records. This can't be undone."
                : "It will be removed from your catalog. This can't be undone."}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>Cancel</AlertDialogCancel>
            <AlertDialogAction className={DESTRUCTIVE} onClick={() => void onDelete()}>Delete track</AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </section>
  );
}

/**
 * "Delete release" on a release card of My Tracks (D19 P4): the confirmation states how many tracks go with it, and
 * uses the published wording when any of them is published. Replaced by the reason when the server would refuse.
 */
export function ReleaseDeleteButton({ release, tracks, suspended = false }: { release: CreatorRelease; tracks: CreatorTrack[]; suspended?: boolean }) {
  const [deleteRelease, { isLoading, error }] = useDeleteReleaseMutation();
  const [open, setOpen] = useState(false);
  const anyPublished = release.status === "Published" || tracks.some((t) => t.status === "Published");
  const count = tracks.length === 1 ? "its 1 track" : `its ${tracks.length} tracks`;

  async function onDelete() {
    setOpen(false);
    const result = await deleteRelease(release.id);
    if (!("error" in result)) toast.success("Release deleted.");
  }

  if (release.deleteBlockedReason) {
    return <p className="text-xs text-muted-foreground">{release.deleteBlockedReason}</p>;
  }

  return (
    <>
      <Button type="button" variant="ghost" size="sm" className="min-h-11 gap-1.5 text-destructive-text" disabled={isLoading}
        aria-label={`Delete release ${release.title}`} {...suspendedButtonProps(suspended)} onClick={() => setOpen(true)}>
        <Trash2 className="h-4 w-4" aria-hidden="true" />
        Delete release
      </Button>
      {error && <p className="text-sm text-destructive-text" role="alert">{apiErrorMessage(error, "The release could not be deleted.")}</p>}
      <AlertDialog open={open} onOpenChange={setOpen}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>Delete this release?</AlertDialogTitle>
            <AlertDialogDescription>
              {tracks.length === 0
                ? "This deletes the release. "
                : `This deletes the release and ${count}. `}
              {anyPublished
                ? "They will disappear from their public pages, your profile, charts and search results. Their plays stay in SynthCrate's records. This can't be undone."
                : "This can't be undone."}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>Cancel</AlertDialogCancel>
            <AlertDialogAction className={DESTRUCTIVE} onClick={() => void onDelete()}>Delete release</AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </>
  );
}
