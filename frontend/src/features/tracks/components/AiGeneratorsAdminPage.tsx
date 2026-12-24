import { useEffect, useRef, useState } from "react";
import { Loader2, Sparkles } from "lucide-react";
import { Button } from "@/shared/components/ui/button";
import { Input } from "@/shared/components/ui/input";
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
import { ResourceEmptyState } from "@/shared/components/ResourceEmptyState";
import { LiveAnnouncement } from "@/shared/components/LiveAnnouncement";
import {
  apiErrorMessage,
  useCreateAiGeneratorMutation,
  useCreateAttestationWordingMutation,
  useGetAdminAiGeneratorsQuery,
  useGetAttestationWordingsQuery,
  useUpdateAiGeneratorMutation,
} from "../tracksApi";
import type { AdminAiGenerator } from "../tracks.types";

/**
 * These dialogs open from a row button or a form submit, not an AlertDialogTrigger, so Radix has no trigger to return
 * focus to on close (WCAG 2.4.3). Focus goes back to the opener, or to the fallback when the opener is gone or disabled
 * (e.g. while the save runs).
 */
function returnFocus(opener: HTMLElement | null, fallback: HTMLElement | null) {
  if (opener?.isConnected && !(opener as HTMLButtonElement).disabled) opener.focus();
  else fallback?.focus();
}

/**
 * Admin: the AI generator list creators choose from, and the attestation wording versions (risk-areas P2.4).
 * Removing a generator from the list and publishing new wording both ask for confirmation.
 */
export function AiGeneratorsAdminPage() {
  return (
    <div className="mx-auto max-w-3xl space-y-6 px-4 py-8">
      <h1 className="font-display text-xl font-bold tracking-tight">AI provenance</h1>
      <GeneratorList />
      <WordingEditor />
    </div>
  );
}

function GeneratorList() {
  const { data, isLoading, isError, refetch } = useGetAdminAiGeneratorsQuery();
  const [create, createState] = useCreateAiGeneratorMutation();
  const [update, updateState] = useUpdateAiGeneratorMutation();
  const [name, setName] = useState("");
  const [pending, setPending] = useState<AdminAiGenerator | null>(null);
  const [announcement, setAnnouncement] = useState("");
  const openerRef = useRef<HTMLElement | null>(null);
  const focusAfterSaveRef = useRef(false);

  // The row button is disabled while the save runs, so the dialog's close handler may not have been able to focus
  // it. Retry once the save has finished AND the re-render has re-enabled the button: checking right after the
  // awaited mutation ran before that re-render, so the button was still disabled and focus stayed on the page.
  useEffect(() => {
    if (updateState.isLoading || !focusAfterSaveRef.current) return;
    focusAfterSaveRef.current = false;
    if (document.activeElement === document.body || document.activeElement === null) returnFocus(openerRef.current, null);
  }, [updateState.isLoading]);

  function askToRemove(g: AdminAiGenerator, opener: HTMLElement) {
    openerRef.current = opener;
    setPending(g);
  }

  async function confirmRemove(g: AdminAiGenerator) {
    setPending(null);
    focusAfterSaveRef.current = true;
    await setActive(g, false);
  }

  async function onAdd(e: React.FormEvent) {
    e.preventDefault();
    if (!name.trim()) return;
    setAnnouncement("");
    const nextOrder = Math.min(9999, Math.max(0, ...(data ?? []).filter((g) => !g.isOther).map((g) => g.sortOrder)) + 10);
    const result = await create({ name: name.trim(), sortOrder: nextOrder });
    if (!("error" in result)) {
      setName("");
      setAnnouncement("Generator added.");
    }
  }

  async function setActive(g: AdminAiGenerator, isActive: boolean) {
    setAnnouncement("");
    const result = await update({ id: g.id, name: g.name, isActive, sortOrder: g.sortOrder });
    if (!("error" in result)) setAnnouncement(isActive ? `${g.name} is back on the list.` : `${g.name} was removed from the list.`);
  }

  return (
    <Card data-tour="admin-ai-generators">
      <CardHeader><CardTitle className="text-base">Generators</CardTitle></CardHeader>
      <CardContent className="space-y-4">
        {isLoading && <p className="text-sm text-muted-foreground" role="status">Loading generators…</p>}
        {isError && (
          <div role="alert" className="space-y-2 text-sm">
            <p className="text-destructive-text">The generator list could not be loaded.</p>
            <Button variant="outline" className="min-h-11" onClick={() => void refetch()}>Try again</Button>
          </div>
        )}
        {data && data.length === 0 && (
          <ResourceEmptyState icon={<Sparkles className="h-10 w-10" />} heading="No generators" body="Add the first one below." />
        )}
        {data && data.length > 0 && (
          <ul className="divide-y">
            {data.map((g) => (
              <li key={g.id} className="flex items-center justify-between gap-2 py-2">
                <span className="text-sm">
                  {g.name} {!g.isActive && <span className="text-xs text-muted-foreground">(not on the list)</span>}
                </span>
                {g.isOther ? (
                  <span className="text-xs text-muted-foreground">Always on the list</span>
                ) : g.isActive ? (
                  <Button variant="outline" className="min-h-11" onClick={(e) => askToRemove(g, e.currentTarget)} disabled={updateState.isLoading}>
                    Remove from list
                  </Button>
                ) : (
                  <Button variant="outline" className="min-h-11" onClick={() => void setActive(g, true)} disabled={updateState.isLoading}>
                    Put back
                  </Button>
                )}
              </li>
            ))}
          </ul>
        )}
        {updateState.error && (
          <p className="text-sm text-destructive-text" role="alert">{apiErrorMessage(updateState.error, "The generator could not be updated.")}</p>
        )}
        <form onSubmit={onAdd} className="flex flex-col gap-2 sm:flex-row sm:items-end" noValidate>
          <div className="flex-1 space-y-1.5">
            <Label htmlFor="new-generator">Add a generator</Label>
            <Input id="new-generator" value={name} maxLength={100} onChange={(e) => setName(e.target.value)} />
          </div>
          <Button type="submit" className="min-h-11" disabled={createState.isLoading || !name.trim()}>Add</Button>
        </form>
        {createState.error && (
          <p className="text-sm text-destructive-text" role="alert">{apiErrorMessage(createState.error, "The generator could not be added.")}</p>
        )}
        <LiveAnnouncement message={announcement} />
      </CardContent>

      <AlertDialog open={pending !== null} onOpenChange={(open) => { if (!open) setPending(null); }}>
        <AlertDialogContent onCloseAutoFocus={(e) => { e.preventDefault(); returnFocus(openerRef.current, null); }}>
          <AlertDialogHeader>
            <AlertDialogTitle>Remove {pending?.name} from the list?</AlertDialogTitle>
            <AlertDialogDescription>
              Creators can no longer choose it. Tracks that already name it keep it. You can put it back later.
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>Keep it</AlertDialogCancel>
            <AlertDialogAction onClick={() => { if (pending) void confirmRemove(pending); else setPending(null); }}>
              Remove
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </Card>
  );
}

function WordingEditor() {
  const { data, isLoading, isError, refetch } = useGetAttestationWordingsQuery();
  const [create, state] = useCreateAttestationWordingMutation();
  const [text, setText] = useState("");
  const [confirmOpen, setConfirmOpen] = useState(false);
  const [announcement, setAnnouncement] = useState("");
  const current = data?.[0];
  const submitRef = useRef<HTMLButtonElement | null>(null);
  const textRef = useRef<HTMLTextAreaElement | null>(null);

  async function onConfirm() {
    setConfirmOpen(false);
    setAnnouncement("");
    const result = await create({ text: text.trim() });
    if (!("error" in result)) {
      setText("");
      setAnnouncement("New attestation wording published.");
    }
  }

  return (
    <Card>
      <CardHeader><CardTitle className="text-base">Attestation wording</CardTitle></CardHeader>
      <CardContent className="space-y-4">
        {isLoading && <p className="text-sm text-muted-foreground" role="status">Loading the wording…</p>}
        {isError && (
          <div role="alert" className="space-y-2 text-sm">
            <p className="text-destructive-text">The wording could not be loaded.</p>
            <Button variant="outline" className="min-h-11" onClick={() => void refetch()}>Try again</Button>
          </div>
        )}
        {data && data.length === 0 && <p className="text-sm text-muted-foreground">No wording on record.</p>}
        {current && (
          <div className="space-y-1 rounded-md border p-3 text-sm">
            <p className="text-xs text-muted-foreground">
              Current: version {current.version}{current.isPlaceholder && " (placeholder, Legal wording pending)"}
            </p>
            <p>{current.text}</p>
          </div>
        )}
        <form onSubmit={(e) => { e.preventDefault(); if (text.trim()) setConfirmOpen(true); }} className="space-y-2" noValidate>
          <Label htmlFor="new-wording">New wording</Label>
          <Textarea ref={textRef} id="new-wording" rows={4} maxLength={4000} value={text} onChange={(e) => setText(e.target.value)} />
          <Button ref={submitRef} type="submit" className="min-h-11" disabled={state.isLoading || !text.trim()}>
            {state.isLoading && <Loader2 className="mr-2 h-4 w-4 animate-spin motion-reduce:animate-none" aria-hidden="true" />}
            Publish new version
          </Button>
        </form>
        {state.error && <p className="text-sm text-destructive-text" role="alert">{apiErrorMessage(state.error, "The wording could not be saved.")}</p>}
        <LiveAnnouncement message={announcement} />
      </CardContent>

      <AlertDialog open={confirmOpen} onOpenChange={setConfirmOpen}>
        {/* After a publish the button is disabled (saving, then an empty field), so focus lands in the field. */}
        <AlertDialogContent onCloseAutoFocus={(e) => { e.preventDefault(); returnFocus(submitRef.current, textRef.current); }}>
          <AlertDialogHeader>
            <AlertDialogTitle>Publish new attestation wording?</AlertDialogTitle>
            <AlertDialogDescription>
              It becomes current at once. Creators must accept it on their next provenance save. Published tracks keep
              the version they accepted. Versions can't be edited afterwards.
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>Cancel</AlertDialogCancel>
            <AlertDialogAction onClick={() => void onConfirm()}>Publish</AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </Card>
  );
}
