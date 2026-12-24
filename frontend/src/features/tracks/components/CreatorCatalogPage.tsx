import { useState } from "react";
import { Link } from "react-router-dom";
import { Disc3, Loader2, Plus, Settings2, Upload } from "lucide-react";
import { Button } from "@/shared/components/ui/button";
import { Input } from "@/shared/components/ui/input";
import { Label } from "@/shared/components/ui/label";
import { Card, CardContent, CardHeader, CardTitle } from "@/shared/components/ui/card";
import { ResourceEmptyState } from "@/shared/components/ResourceEmptyState";
import { LiveAnnouncement } from "@/shared/components/LiveAnnouncement";
import { apiErrorMessage, useCreateReleaseMutation, useCreateTrackMutation, useGetMyReleasesQuery } from "../tracksApi";
import { STATUS_LABELS, type CreatorReleaseWithTracks } from "../tracks.types";
import { ReleaseDeleteButton } from "./CatalogDeleteControls";
import { ReleaseCoverEditor } from "./ReleaseCoverEditor";
import { TRACK_GENRE_FIELD_ID } from "./TrackGenreForm";
import { SuspendedCreatorBanner } from "@/features/artists/components/SuspendedCreatorBanner";
import { suspendedButtonProps, suspendedFieldProps } from "@/features/artists/suspendedCreator";
import { useCreatorSuspended } from "@/features/artists/hooks/useCreatorSuspended";
import { TakenDownNotice } from "./TakenDownNotice";

/**
 * The creator's releases and tracks (risk-areas P2): create a release, give it a cover (D18), add tracks, open a track to
 * finish it. PD75: a taken-down release shows its cover and tracks read-only, with a notice, and no "add track".
 * D50 GS8: a published track with no genre has a "Choose a genre" link to the genre field on its page.
 */
export function CreatorCatalogPage() {
  const { data, isLoading, isError, refetch } = useGetMyReleasesQuery();
  const [createRelease, createState] = useCreateReleaseMutation();
  const [title, setTitle] = useState("");
  const [announcement, setAnnouncement] = useState("");
  const suspended = useCreatorSuspended();

  async function onCreateRelease(e: React.FormEvent) {
    e.preventDefault();
    if (!title.trim()) return;
    setAnnouncement("");
    const result = await createRelease({ title: title.trim() });
    if (!("error" in result)) {
      setTitle("");
      setAnnouncement("Release created.");
    }
  }

  return (
    <div className="mx-auto max-w-3xl space-y-6 px-4 py-8">
      <h1 className="font-display text-xl font-bold tracking-tight">My tracks</h1>
      {suspended && <SuspendedCreatorBanner />}

      <Card>
        <CardHeader><CardTitle className="text-base">New release</CardTitle></CardHeader>
        <CardContent>
          <form onSubmit={onCreateRelease} className="flex flex-col gap-2 sm:flex-row sm:items-end" noValidate>
            <div className="flex-1 space-y-1.5">
              <Label htmlFor="new-release-title">Release title</Label>
              <Input id="new-release-title" value={title} maxLength={200} onChange={(e) => setTitle(e.target.value)} {...suspendedFieldProps(suspended)} />
            </div>
            <Button type="submit" className="min-h-11" disabled={createState.isLoading || !title.trim()} {...suspendedButtonProps(suspended)}>
              {createState.isLoading ? <Loader2 className="mr-2 h-4 w-4 animate-spin motion-reduce:animate-none" aria-hidden="true" /> : <Plus className="mr-2 h-4 w-4" aria-hidden="true" />}
              Create release
            </Button>
          </form>
          {createState.error && (
            <p className="mt-2 text-sm text-destructive-text" role="alert">
              {apiErrorMessage(createState.error, "The release could not be created.")}
            </p>
          )}
          <p className="mt-2 text-xs text-muted-foreground">A single is a release with one track.</p>
        </CardContent>
      </Card>
      <LiveAnnouncement message={announcement} />

      {isLoading && <p className="text-sm text-muted-foreground" role="status">Loading your releases…</p>}
      {isError && (
        <div role="alert" className="space-y-2 text-sm">
          <p className="text-destructive-text">Your releases could not be loaded.</p>
          <Button variant="outline" className="min-h-11" onClick={() => void refetch()}>Try again</Button>
        </div>
      )}
      {data && data.items.length === 0 && (
        <ResourceEmptyState
          icon={<Disc3 className="h-10 w-10" />}
          heading="No releases yet"
          body="Create a release above, then add your first track to it."
        />
      )}
      {data?.items.map((item) => <ReleaseCard key={item.release.id} item={item} suspended={suspended} />)}
    </div>
  );
}

function ReleaseCard({ item, suspended }: { item: CreatorReleaseWithTracks; suspended: boolean }) {
  const [createTrack, state] = useCreateTrackMutation();
  const [title, setTitle] = useState("");
  const inputId = `new-track-${item.release.id}`;
  const locked = item.release.status === "TakenDown";

  async function onAddTrack(e: React.FormEvent) {
    e.preventDefault();
    if (!title.trim()) return;
    const result = await createTrack({ releaseId: item.release.id, title: title.trim() });
    if (!("error" in result)) setTitle("");
  }

  return (
    <Card>
      <CardHeader className="flex flex-row items-center justify-between gap-2">
        <CardTitle className="text-base">{item.release.title}</CardTitle>
        <div className="flex flex-wrap items-center justify-end gap-2">
          <span className="text-xs text-muted-foreground">{STATUS_LABELS[item.release.status]}</span>
          <ReleaseDeleteButton release={item.release} tracks={item.tracks} suspended={suspended} />
        </div>
      </CardHeader>
      <CardContent className="space-y-3">
        {locked && <TakenDownNotice />}
        <ReleaseCoverEditor releaseId={item.release.id} releaseTitle={item.release.title} coverUrl={item.release.coverUrl} suspended={suspended} locked={locked} />
        {item.tracks.length === 0 ? (
          <p className="text-sm text-muted-foreground">No tracks on this release yet.</p>
        ) : (
          <ul className="divide-y">
            {item.tracks.map((t) => {
              // SF2 (D29): a visible next step on every row, not only the title link. "Upload audio" until the audio is in.
              const needsAudio = t.status === "Uploaded" && !locked;
              // D50 GS8: a track published before genres were required. The link lands on the genre field.
              const needsGenre = t.status === "Published" && t.genreId == null && !locked;
              return (
                <li key={t.id} className="flex flex-wrap items-center gap-x-3 gap-y-1 py-2">
                  <Link to={`/creator/tracks/${t.id}`} className="min-h-11 min-w-0 flex-1 truncate leading-[2.75rem] text-sm font-medium underline-offset-4 hover:underline">
                    {t.title}
                  </Link>
                  <span className="text-xs text-muted-foreground">{STATUS_LABELS[t.status]}</span>
                  {needsGenre && (
                    <Link to={`/creator/tracks/${t.id}#${TRACK_GENRE_FIELD_ID}`} aria-label={`Choose a genre for ${t.title}`}
                      className="inline-flex min-h-11 items-center text-sm font-medium text-link underline underline-offset-4">
                      Choose a genre
                    </Link>
                  )}
                  <Button asChild variant="outline" className="min-h-11">
                    <Link to={`/creator/tracks/${t.id}`} aria-label={needsAudio ? `Upload audio for ${t.title}` : locked ? `View ${t.title}` : `Manage ${t.title}`}>
                      {needsAudio ? <Upload className="mr-2 h-4 w-4" aria-hidden="true" /> : <Settings2 className="mr-2 h-4 w-4" aria-hidden="true" />}
                      {needsAudio ? "Upload audio" : locked ? "View" : "Manage"}
                    </Link>
                  </Button>
                </li>
              );
            })}
          </ul>
        )}
        {!locked && (
          <form onSubmit={onAddTrack} className="flex flex-col gap-2 sm:flex-row sm:items-end" noValidate>
            <div className="flex-1 space-y-1.5">
              <Label htmlFor={inputId}>New track title</Label>
              <Input id={inputId} value={title} maxLength={200} onChange={(e) => setTitle(e.target.value)} {...suspendedFieldProps(suspended)} />
            </div>
            <Button type="submit" variant="outline" className="min-h-11" disabled={state.isLoading || !title.trim()} {...suspendedButtonProps(suspended)}>
              Add track
            </Button>
          </form>
        )}
        {state.error && (
          <p className="text-sm text-destructive-text" role="alert">{apiErrorMessage(state.error, "The track could not be added.")}</p>
        )}
      </CardContent>
    </Card>
  );
}
