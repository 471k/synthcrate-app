import { useState } from "react";
import { Loader2, RotateCcw, Trash2 } from "lucide-react";
import { toast } from "sonner";
import { Button } from "@/shared/components/ui/button";
import { Card, CardContent } from "@/shared/components/ui/card";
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
import { apiErrorMessage, useGetDeletedCatalogQuery, useRestoreDeletedReleaseMutation, useRestoreDeletedTrackMutation } from "../tracksApi";
import type { DeletedCatalogItem } from "../tracks.types";

const PAGE_SIZE = 25;

function formatDate(iso: string): string {
  return new Date(iso).toLocaleDateString(undefined, { year: "numeric", month: "short", day: "numeric" });
}

/**
 * Admin: tracks and releases creators deleted within the restore window (D19 P3, DL7), newest first, with Restore. A
 * track deleted with its release is restored with it, so it isn't listed on its own. Once the audio is purged (after
 * the window) the item can't be restored.
 */
export function RecentlyDeletedPage() {
  const [page, setPage] = useState(1);
  const { data, isLoading, isError, refetch } = useGetDeletedCatalogQuery({ page, pageSize: PAGE_SIZE });
  const [restoreTrack, trackState] = useRestoreDeletedTrackMutation();
  const [restoreRelease, releaseState] = useRestoreDeletedReleaseMutation();
  const [pending, setPending] = useState<DeletedCatalogItem | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [announcement, setAnnouncement] = useState("");
  const busy = trackState.isLoading || releaseState.isLoading;
  const pageCount = data ? Math.max(1, Math.ceil(data.totalCount / data.pageSize)) : 1;

  async function onRestore(item: DeletedCatalogItem) {
    setPending(null);
    setError(null);
    setAnnouncement("");
    const result = item.type === "Release" ? await restoreRelease(item.id) : await restoreTrack(item.id);
    if ("error" in result) {
      setError(apiErrorMessage(result.error, "It couldn't be restored. Try again."));
      return;
    }
    const message = `"${item.title}" restored.`;
    setAnnouncement(message);
    toast.success(message);
  }

  return (
    <div className="mx-auto max-w-4xl space-y-6 px-4 py-8">
      <div className="space-y-1">
        <h1 className="font-display text-xl font-bold tracking-tight">Recently deleted</h1>
        <p className="text-sm text-muted-foreground">
          Tracks and releases creators deleted in the last {data?.restoreDays ?? 30} days. After that, their audio is removed
          and they can no longer be restored.
        </p>
      </div>

      {isLoading && <p className="text-sm text-muted-foreground" role="status">Loading deleted items…</p>}
      {isError && (
        <div role="alert" className="space-y-2 text-sm">
          <p className="text-destructive-text">The list could not be loaded.</p>
          <Button variant="outline" className="min-h-11" onClick={() => void refetch()}>Try again</Button>
        </div>
      )}
      {error && <p className="text-sm text-destructive-text" role="alert">{error}</p>}
      {data && data.items.length === 0 && (
        <ResourceEmptyState
          icon={<Trash2 className="h-10 w-10" />}
          heading="Nothing to restore"
          body={`Nothing was deleted in the last ${data.restoreDays} days.`}
        />
      )}
      {data && data.items.length > 0 && (
        <Card>
          <CardContent className="overflow-x-auto p-0">
            <table className="w-full text-left text-sm">
              <caption className="sr-only">Deleted tracks and releases, newest first</caption>
              <thead className="border-b">
                <tr>
                  <th scope="col" className="px-4 py-2 font-medium">Title</th>
                  <th scope="col" className="px-4 py-2 font-medium">Creator</th>
                  <th scope="col" className="px-4 py-2 font-medium">Type</th>
                  <th scope="col" className="px-4 py-2 font-medium">Deleted</th>
                  <th scope="col" className="px-4 py-2 font-medium">Days left</th>
                  <th scope="col" className="px-4 py-2"><span className="sr-only">Actions</span></th>
                </tr>
              </thead>
              <tbody className="divide-y">
                {data.items.map((item) => (
                  <tr key={`${item.type}-${item.id}`}>
                    <td className="px-4 py-2 font-medium">{item.title}</td>
                    <td className="px-4 py-2">{item.creatorName}</td>
                    <td className="px-4 py-2">
                      {item.type === "Release" ? `Release (${item.trackCount === 1 ? "1 track" : `${item.trackCount} tracks`})` : "Track"}
                    </td>
                    <td className="px-4 py-2 tabular-nums">{formatDate(item.deletedAt)}</td>
                    <td className="px-4 py-2 tabular-nums">{item.storagePurged ? "Audio removed" : item.daysLeft}</td>
                    <td className="px-4 py-2 text-right">
                      <Button
                        type="button"
                        variant="outline"
                        size="sm"
                        className="min-h-11 gap-1.5"
                        disabled={busy || item.storagePurged}
                        aria-label={`Restore ${item.title}`}
                        onClick={() => setPending(item)}
                      >
                        {busy ? <Loader2 className="h-4 w-4 animate-spin motion-reduce:animate-none" aria-hidden="true" /> : <RotateCcw className="h-4 w-4" aria-hidden="true" />}
                        Restore
                      </Button>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </CardContent>
        </Card>
      )}
      {data && pageCount > 1 && (
        <nav aria-label="Pagination" className="flex items-center gap-2 text-sm">
          <Button variant="outline" size="sm" className="min-h-11" disabled={page <= 1} onClick={() => setPage(page - 1)}>Previous</Button>
          <span>Page {page} of {pageCount}</span>
          <Button variant="outline" size="sm" className="min-h-11" disabled={page >= pageCount} onClick={() => setPage(page + 1)}>Next</Button>
        </nav>
      )}
      <LiveAnnouncement message={announcement} />

      <AlertDialog open={pending !== null} onOpenChange={(open) => { if (!open) setPending(null); }}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>Restore &quot;{pending?.title}&quot;?</AlertDialogTitle>
            <AlertDialogDescription>
              {pending?.type === "Release"
                ? "The release and the tracks deleted with it return to the creator's catalog, with the status they had. Published ones are public again."
                : "The track returns to the creator's catalog with the status it had. If it was published, it is public again."}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>Cancel</AlertDialogCancel>
            <AlertDialogAction onClick={() => { if (pending) void onRestore(pending); }}>Restore</AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </div>
  );
}
