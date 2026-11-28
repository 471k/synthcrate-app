import { useState } from "react";
import { Button } from "@/shared/components/ui/button";
import { Label } from "@/shared/components/ui/label";
import { Textarea } from "@/shared/components/ui/textarea";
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
import { LiveAnnouncement } from "@/shared/components/LiveAnnouncement";
import { apiErrorMessage } from "@/features/tracks/tracksApi";
import { moderationApi } from "../moderationApi";
import { GROUNDS, GROUND_LABELS, type GroundCode } from "../moderation.types";

const SELECT_CLASS =
  "flex h-10 w-full rounded-md border border-input bg-background px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-ring focus:ring-offset-2";

interface CreatorStatus {
  artistId: string;
  isSuspended: boolean;
  suspendedAt: string | null;
  strikes: number;
  openFlags: number;
}

const creatorModerationApi = moderationApi.injectEndpoints({
  endpoints: (builder) => ({
    getCreatorStatus: builder.query<CreatorStatus, string>({
      query: (id) => `platform/creators/${id}/moderation`,
    }),
    suspendCreator: builder.mutation<void, { id: string; groundCode: GroundCode; factsAndCircumstances: string }>({
      query: ({ id, ...body }) => ({ url: `platform/creators/${id}/suspend`, method: "POST", body: { ...body, countsAsStrike: true } }),
    }),
    unsuspendCreator: builder.mutation<void, string>({
      query: (id) => ({ url: `platform/creators/${id}/unsuspend`, method: "POST" }),
    }),
  }),
});

const { useGetCreatorStatusQuery, useSuspendCreatorMutation, useUnsuspendCreatorMutation } = creatorModerationApi;

/**
 * Admin: suspend or reinstate one creator (risk-areas P5.3). Suspending records a decision with its statement of
 * reasons (the creator is told and can appeal) and hides everything they published; both steps ask for confirmation.
 */
export function CreatorSuspensionPanel({ artistId }: { artistId: string }) {
  const { data, isLoading, isError, refetch } = useGetCreatorStatusQuery(artistId);
  const [suspend, suspendState] = useSuspendCreatorMutation();
  const [unsuspend, unsuspendState] = useUnsuspendCreatorMutation();
  const [ground, setGround] = useState<GroundCode>("Other");
  const [facts, setFacts] = useState("");
  const [confirm, setConfirm] = useState<"suspend" | "unsuspend" | null>(null);
  const [announcement, setAnnouncement] = useState("");

  async function run(kind: "suspend" | "unsuspend") {
    setAnnouncement("");
    const result = kind === "suspend"
      ? await suspend({ id: artistId, groundCode: ground, factsAndCircumstances: facts.trim() })
      : await unsuspend(artistId);
    if (!("error" in result)) {
      setFacts("");
      setAnnouncement(kind === "suspend" ? "The creator was suspended." : "The suspension was lifted.");
      void refetch();
    }
  }

  const error = suspendState.error ?? unsuspendState.error;
  return (
    <Card data-tour="admin-creator-suspension">
      <CardHeader><CardTitle className="text-base">Suspension</CardTitle></CardHeader>
      <CardContent className="space-y-3">
        {isLoading && <p className="text-sm text-muted-foreground" role="status">Loading…</p>}
        {isError && (
          <div role="alert" className="space-y-2 text-sm">
            <p className="text-destructive-text">This creator&apos;s moderation status could not be loaded.</p>
            <Button variant="outline" className="min-h-11" onClick={() => void refetch()}>Try again</Button>
          </div>
        )}
        {data && (
          <>
            <p className="text-sm">
              {data.isSuspended
                ? `Suspended since ${data.suspendedAt ? new Date(data.suspendedAt).toLocaleDateString() : "earlier"}.`
                : "Not suspended."}{" "}
              {data.strikes} strike(s), {data.openFlags} open flag(s).
            </p>
            {data.isSuspended ? (
              <Button variant="outline" className="min-h-11" disabled={unsuspendState.isLoading} onClick={() => setConfirm("unsuspend")}>
                Lift the suspension
              </Button>
            ) : (
              <form onSubmit={(e) => { e.preventDefault(); if (facts.trim()) setConfirm("suspend"); }} className="space-y-3" noValidate>
                <div className="space-y-1">
                  <Label htmlFor="suspend-ground">Ground</Label>
                  <select id="suspend-ground" className={SELECT_CLASS} value={ground} onChange={(e) => setGround(e.target.value as GroundCode)}>
                    {GROUNDS.map((g) => <option key={g} value={g}>{GROUND_LABELS[g]}</option>)}
                  </select>
                </div>
                <div className="space-y-1">
                  <Label htmlFor="suspend-facts">Facts and circumstances (the creator sees this)</Label>
                  <Textarea id="suspend-facts" rows={3} maxLength={4000} value={facts} onChange={(e) => setFacts(e.target.value)} />
                </div>
                <Button type="submit" variant="destructive" className="min-h-11" disabled={suspendState.isLoading || !facts.trim()}>Suspend creator</Button>
              </form>
            )}
          </>
        )}
        {error && <p className="text-sm text-destructive-text" role="alert">{apiErrorMessage(error, "That did not work. Try again.")}</p>}
        <LiveAnnouncement message={announcement} />
      </CardContent>
      <AlertDialog open={confirm !== null} onOpenChange={(open) => { if (!open) setConfirm(null); }}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>{confirm === "suspend" ? "Suspend this creator?" : "Lift the suspension?"}</AlertDialogTitle>
            <AlertDialogDescription>
              {confirm === "suspend"
                ? "Everything they published disappears from SynthCrate at once and they can't upload. They are told why and can appeal."
                : "Their published work becomes public again at once."}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>Cancel</AlertDialogCancel>
            <AlertDialogAction onClick={() => { if (confirm) void run(confirm); setConfirm(null); }}>
              {confirm === "suspend" ? "Suspend" : "Lift suspension"}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </Card>
  );
}
