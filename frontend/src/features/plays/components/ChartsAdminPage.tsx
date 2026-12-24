import { useState } from "react";
import { Star } from "lucide-react";
import { Button } from "@/shared/components/ui/button";
import { Input } from "@/shared/components/ui/input";
import { Label } from "@/shared/components/ui/label";
import { Card, CardContent, CardHeader, CardTitle } from "@/shared/components/ui/card";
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
import { ResourceEmptyState } from "@/shared/components/ResourceEmptyState";
import { LiveAnnouncement } from "@/shared/components/LiveAnnouncement";
import { apiErrorMessage } from "@/features/tracks/tracksApi";
import {
  useAddStaffPickMutation,
  useGetStaffPicksQuery,
  useLazyGetTrackPlayExclusionsQuery,
  useRemoveStaffPickMutation,
} from "../playsApi";
import type { StaffPick } from "../plays.types";

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/** Admin: the staff picks list and the play inspector for disputes (risk-areas P4.6–P4.7). */
export function ChartsAdminPage() {
  return (
    <div className="mx-auto max-w-3xl space-y-6 px-4 py-8">
      <h1 className="font-display text-xl font-bold tracking-tight">Charts</h1>
      <StaffPicksCard />
      <PlayInspectorCard />
    </div>
  );
}

function StaffPicksCard() {
  const { data, isLoading, isError, refetch } = useGetStaffPicksQuery();
  const [add, addState] = useAddStaffPickMutation();
  const [remove, removeState] = useRemoveStaffPickMutation();
  const [slug, setSlug] = useState("");
  const [pending, setPending] = useState<StaffPick | null>(null);
  const [announcement, setAnnouncement] = useState("");

  async function onAdd(e: React.FormEvent) {
    e.preventDefault();
    const trackSlug = slug.trim().replace(/^.*\/track\//, "");
    if (!trackSlug) return;
    setAnnouncement("");
    const result = await add({ trackSlug });
    if (!("error" in result) && result.data) {
      setSlug("");
      setAnnouncement(`${result.data.track.title} added to the staff picks.`);
    }
  }

  async function onRemove(pick: StaffPick) {
    setAnnouncement("");
    const result = await remove(pick.id);
    if (!("error" in result)) setAnnouncement(`${pick.track.title} removed from the staff picks.`);
  }

  return (
    <Card data-tour="admin-staff-picks">
      <CardHeader><CardTitle className="text-base">Staff picks</CardTitle></CardHeader>
      <CardContent className="space-y-4">
        <p className="text-sm text-muted-foreground">
          The Staff picks chart shows these tracks in this order. A track that stops being public drops off the chart
          automatically and is marked here.
        </p>
        {isLoading && <p className="text-sm text-muted-foreground" role="status">Loading staff picks…</p>}
        {isError && (
          <div role="alert" className="space-y-2 text-sm">
            <p className="text-destructive-text">The staff picks could not be loaded.</p>
            <Button variant="outline" className="min-h-11" onClick={() => void refetch()}>Try again</Button>
          </div>
        )}
        {data && data.length === 0 && (
          <ResourceEmptyState icon={<Star className="h-10 w-10" />} heading="No staff picks" body="Add a public track below." />
        )}
        {data && data.length > 0 && (
          <ol className="divide-y">
            {data.map((pick) => (
              <li key={pick.id} className="flex items-center justify-between gap-2 py-2">
                <span className="text-sm">
                  {pick.track.title} <span className="text-muted-foreground">by {pick.track.creatorName}</span>
                  {!pick.isPubliclyVisible && (
                    <span className="ml-1 text-xs text-destructive-text">(not public, hidden from the chart)</span>
                  )}
                </span>
                <Button variant="outline" className="min-h-11" onClick={() => setPending(pick)} disabled={removeState.isLoading}>
                  Remove
                </Button>
              </li>
            ))}
          </ol>
        )}
        {removeState.error && (
          <p className="text-sm text-destructive-text" role="alert">{apiErrorMessage(removeState.error, "The pick could not be removed.")}</p>
        )}
        <form onSubmit={onAdd} className="flex flex-col gap-2 sm:flex-row sm:items-end" noValidate>
          <div className="flex-1 space-y-1.5">
            <Label htmlFor="staff-pick-slug">Add a track (its link or slug)</Label>
            <Input id="staff-pick-slug" value={slug} maxLength={300} onChange={(e) => setSlug(e.target.value)} />
          </div>
          <Button type="submit" className="min-h-11" disabled={addState.isLoading || !slug.trim()}>Add</Button>
        </form>
        {addState.error && (
          <p className="text-sm text-destructive-text" role="alert">
            {apiErrorMessage(addState.error, "That track could not be added. Check it is public.")}
          </p>
        )}
        <LiveAnnouncement message={announcement} />
      </CardContent>

      <AlertDialog open={pending !== null} onOpenChange={(open) => { if (!open) setPending(null); }}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>Remove {pending?.track.title} from the staff picks?</AlertDialogTitle>
            <AlertDialogDescription>It leaves the Staff picks chart straight away. You can add it again later.</AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>Keep it</AlertDialogCancel>
            <AlertDialogAction onClick={() => { if (pending) void onRemove(pending); setPending(null); }}>Remove</AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </Card>
  );
}

function PlayInspectorCard() {
  const [trackId, setTrackId] = useState("");
  const [load, { data, isFetching, error }] = useLazyGetTrackPlayExclusionsQuery();
  const valid = GUID.test(trackId.trim());

  return (
    <Card data-tour="admin-play-inspector">
      <CardHeader><CardTitle className="text-base">Play inspector</CardTitle></CardHeader>
      <CardContent className="space-y-4">
        <p className="text-sm text-muted-foreground">
          For answering a creator&apos;s question about their counts: every excluded play by its exact reason. Creators only
          see broad categories.
        </p>
        <form
          onSubmit={(e) => { e.preventDefault(); if (valid) void load(trackId.trim()); }}
          className="flex flex-col gap-2 sm:flex-row sm:items-end"
          noValidate
        >
          <div className="flex-1 space-y-1.5">
            <Label htmlFor="inspector-track-id">Track id</Label>
            <Input
              id="inspector-track-id"
              value={trackId}
              onChange={(e) => setTrackId(e.target.value)}
              aria-invalid={trackId !== "" && !valid}
            />
          </div>
          <Button type="submit" className="min-h-11" disabled={!valid || isFetching}>Inspect</Button>
        </form>
        {error && <p className="text-sm text-destructive-text" role="alert">{apiErrorMessage(error, "No track with that id.")}</p>}
        {data && (
          <div className="space-y-2 text-sm">
            <p>{data.qualifiedPlays.toLocaleString()} plays, {data.chartEligiblePlays.toLocaleString()} counting toward charts.</p>
            {data.exclusions.length === 0 ? (
              <p className="text-muted-foreground">No excluded plays.</p>
            ) : (
              <table className="w-full text-left">
                <caption className="sr-only">Excluded plays by reason</caption>
                <thead>
                  <tr>
                    <th scope="col" className="py-1 font-medium">Reason</th>
                    <th scope="col" className="py-1 text-right font-medium">Plays</th>
                  </tr>
                </thead>
                <tbody className="divide-y">
                  {data.exclusions.map((x) => (
                    <tr key={x.reason}>
                      <td className="py-1 font-mono text-xs">{x.reason}</td>
                      <td className="py-1 text-right tabular-nums">{x.count.toLocaleString()}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </div>
        )}
      </CardContent>
    </Card>
  );
}
