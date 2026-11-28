import { useState } from "react";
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
import { LiveAnnouncement } from "@/shared/components/LiveAnnouncement";
import { apiErrorMessage, useGetCreatorUploadQuotaQuery, useSetLimitOverrideMutation, useSetUploadTierMutation } from "../tracksApi";
import type { CreatorQuota, CreatorQuotaItem } from "../tracks.types";
import { QuotaList } from "./UploadQuotaSummary";

const TIERS: CreatorQuota["tier"][] = ["New", "Standard", "Trusted"];
const SELECT_CLASS = "flex h-10 w-full rounded-md border border-input bg-background px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-ring";

type PendingChange =
  | { kind: "tier"; tier: CreatorQuota["tier"] }
  | { kind: "override"; limitKey: CreatorQuotaItem["key"]; value: number | null };

/** Admin: a creator's upload limits, trust tier and per-creator overrides, each change confirmed (risk-areas P3.5). */
export function CreatorQuotaAdminPanel({ artistId }: { artistId: string }) {
  const { data, isLoading, isError, refetch } = useGetCreatorUploadQuotaQuery(artistId);
  const [setTier, tierState] = useSetUploadTierMutation();
  const [setOverride, overrideState] = useSetLimitOverrideMutation();
  const [tier, setTierChoice] = useState<CreatorQuota["tier"] | "">("");
  const [limitKey, setLimitKey] = useState<CreatorQuotaItem["key"]>("uploads_per_day");
  const [value, setValue] = useState("");
  const [pending, setPending] = useState<PendingChange | null>(null);
  const [announcement, setAnnouncement] = useState("");
  const error = tierState.error ?? overrideState.error;

  async function apply() {
    const change = pending;
    setPending(null);
    if (!change) return;
    setAnnouncement("");
    const result = change.kind === "tier"
      ? await setTier({ artistId, tier: change.tier })
      : await setOverride({ artistId, limitKey: change.limitKey, value: change.value });
    if (!("error" in result)) setAnnouncement("Upload limits updated.");
  }

  return (
    <Card>
      <CardHeader><CardTitle className="text-base">Upload limits</CardTitle></CardHeader>
      <CardContent className="space-y-4">
        {isLoading && <p className="text-sm text-muted-foreground" role="status">Loading upload limits…</p>}
        {isError && (
          <div role="alert" className="space-y-2 text-sm">
            <p className="text-destructive-text">Upload limits could not be loaded.</p>
            <Button variant="outline" className="min-h-11" onClick={() => void refetch()}>Try again</Button>
          </div>
        )}
        {data && (
          <>
            <p className="text-sm">Trust tier: <strong>{data.tier}</strong></p>
            <QuotaList quota={data} />
            <div className="grid gap-2 sm:grid-cols-[1fr_auto] sm:items-end">
              <div className="space-y-1.5">
                <Label htmlFor="quota-tier">Trust tier</Label>
                <select id="quota-tier" className={SELECT_CLASS} value={tier} onChange={(e) => setTierChoice(e.target.value as CreatorQuota["tier"])}>
                  <option value="">Choose…</option>
                  {TIERS.map((t) => <option key={t} value={t}>{t}</option>)}
                </select>
              </div>
              <Button className="min-h-11" disabled={!tier || tier === data.tier} onClick={() => tier && setPending({ kind: "tier", tier })}>
                Set tier
              </Button>
            </div>
            <div className="grid gap-2 sm:grid-cols-[1fr_1fr_auto] sm:items-end">
              <div className="space-y-1.5">
                <Label htmlFor="quota-limit">Limit</Label>
                <select id="quota-limit" className={SELECT_CLASS} value={limitKey} onChange={(e) => setLimitKey(e.target.value as CreatorQuotaItem["key"])}>
                  {data.items.map((i) => <option key={i.key} value={i.key}>{i.label}</option>)}
                </select>
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="quota-value">Override value (empty removes it)</Label>
                <Input id="quota-value" inputMode="numeric" value={value} onChange={(e) => setValue(e.target.value.replace(/[^0-9]/g, ""))} />
              </div>
              <Button className="min-h-11" onClick={() => setPending({ kind: "override", limitKey, value: value === "" ? null : Number(value) })}>
                Save override
              </Button>
            </div>
          </>
        )}
        {error && <p className="text-sm text-destructive-text" role="alert">{apiErrorMessage(error, "The limits could not be changed.")}</p>}
        <LiveAnnouncement message={announcement} />
      </CardContent>

      <AlertDialog open={pending !== null} onOpenChange={(open) => { if (!open) setPending(null); }}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>Change this creator's upload limits?</AlertDialogTitle>
            <AlertDialogDescription>
              {pending?.kind === "tier"
                ? `Their trust tier becomes ${pending.tier}. Every limit is multiplied by the tier.`
                : pending?.value === null
                  ? "The override is removed and the tier's value applies again."
                  : `This limit becomes ${pending?.kind === "override" ? pending.value : ""} for this creator, whatever their tier.`}
              {" "}The change is recorded in the audit log.
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>Cancel</AlertDialogCancel>
            <AlertDialogAction onClick={() => void apply()}>Change</AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </Card>
  );
}
