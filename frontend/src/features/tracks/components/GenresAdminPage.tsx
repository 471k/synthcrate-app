import { useEffect, useId, useRef, useState } from "react";
import { Tags } from "lucide-react";
import { Button } from "@/shared/components/ui/button";
import { Input } from "@/shared/components/ui/input";
import { Label } from "@/shared/components/ui/label";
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
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/shared/components/ui/dialog";
import { ResourceEmptyState } from "@/shared/components/ResourceEmptyState";
import { LiveAnnouncement } from "@/shared/components/LiveAnnouncement";
import { apiErrorMessage, useCreateGenreMutation, useGetAdminGenresQuery, useUpdateGenreMutation } from "../tracksApi";
import { GENRE_NAME_MAX_LENGTH, genreNameError, genreSlugPreview } from "../genreSlug";
import type { AdminGenre } from "../tracks.types";

/** What the name dialog is doing: adding a genre, adding a sub-genre to a genre, or renaming either. */
type Editing =
  | { mode: "add-genre" }
  | { mode: "add-sub-genre"; family: AdminGenre }
  | { mode: "rename"; genre: AdminGenre };

/**
 * The dialogs open from row buttons, not a DialogTrigger, so Radix has no trigger to return focus to on close
 * (WCAG 2.4.3). Focus goes back to the opener, or to the page's "Add genre" button when the opener is gone or disabled.
 */
function returnFocus(opener: HTMLElement | null, fallback: HTMLElement | null) {
  if (opener?.isConnected && !(opener as HTMLButtonElement).disabled) opener.focus();
  else fallback?.focus();
}

const byName = (a: AdminGenre, b: AdminGenre) => a.name.localeCompare(b.name, "en", { sensitivity: "base" });

/**
 * Admin: the genre list creators choose from (D50). A genre is a family ("House") or one of its sub-genres ("Deep
 * House"); one level only (GS1). Genres are added, renamed and switched off here, never deleted: a track keeps a genre
 * that was switched off, and a slug is made once and never changes (GS3, GS4). Deactivating asks for confirmation.
 */
export function GenresAdminPage() {
  const { data, isLoading, isError, refetch } = useGetAdminGenresQuery();
  const [update, updateState] = useUpdateGenreMutation();
  const [editing, setEditing] = useState<Editing | null>(null);
  const [pending, setPending] = useState<AdminGenre | null>(null);
  const [announcement, setAnnouncement] = useState("");
  const openerRef = useRef<HTMLElement | null>(null);
  const addRef = useRef<HTMLButtonElement | null>(null);
  const focusAfterSaveRef = useRef(false);

  // The row's button is disabled while the save runs, so the confirmation's close handler may not have been able to
  // focus it. Retry once the save has finished and the re-render has enabled the button again.
  useEffect(() => {
    if (updateState.isLoading || !focusAfterSaveRef.current) return;
    focusAfterSaveRef.current = false;
    if (document.activeElement === document.body || document.activeElement === null) returnFocus(openerRef.current, addRef.current);
  }, [updateState.isLoading]);

  const all = data ?? [];
  const families = all.filter((g) => g.parentGenreId === null).sort(byName);
  const subGenresOf = (family: AdminGenre) => all.filter((g) => g.parentGenreId === family.id).sort(byName);

  function open(next: Editing, opener: HTMLElement) {
    openerRef.current = opener;
    setEditing(next);
  }

  async function setActive(genre: AdminGenre, isActive: boolean) {
    setAnnouncement("");
    const result = await update({ id: genre.id, name: genre.name, isActive });
    if (!("error" in result)) setAnnouncement(isActive ? `${genre.name} is offered again.` : `${genre.name} is no longer offered.`);
  }

  async function confirmDeactivate(genre: AdminGenre) {
    setPending(null);
    focusAfterSaveRef.current = true;
    await setActive(genre, false);
  }

  function row(genre: AdminGenre, family: AdminGenre | null) {
    return (
      <tr key={genre.id} className="border-b last:border-b-0">
        <th scope="row" className={`px-3 py-2 text-left align-middle ${family ? "pl-8 font-normal" : "font-medium"}`}>
          {family && <><span className="sr-only">Sub-genre of {family.name}:</span>{" "}</>}
          {genre.name}
        </th>
        <td className="px-3 py-2 align-middle"><code className="text-xs">{genre.slug}</code></td>
        <td className="px-3 py-2 align-middle">{genre.isActive ? "Active" : "Inactive"}</td>
        <td className="px-3 py-2 text-right align-middle tabular-nums">{genre.trackCount}</td>
        <td className="px-3 py-2 text-right align-middle tabular-nums">{genre.visibleTrackCount}</td>
        <td className="px-3 py-2 align-middle">
          <div className="flex flex-wrap justify-end gap-2">
            {!family && (
              <Button variant="outline" className="min-h-11" aria-label={`Add sub-genre to ${genre.name}`}
                onClick={(e) => open({ mode: "add-sub-genre", family: genre }, e.currentTarget)}>
                Add sub-genre
              </Button>
            )}
            <Button variant="outline" className="min-h-11" aria-label={`Rename ${genre.name}`}
              onClick={(e) => open({ mode: "rename", genre }, e.currentTarget)}>
              Rename
            </Button>
            {genre.isActive ? (
              <Button variant="outline" className="min-h-11" aria-label={`Deactivate ${genre.name}`} disabled={updateState.isLoading}
                onClick={(e) => { openerRef.current = e.currentTarget; setPending(genre); }}>
                Deactivate
              </Button>
            ) : (
              <Button variant="outline" className="min-h-11" aria-label={`Reactivate ${genre.name}`} disabled={updateState.isLoading}
                onClick={() => void setActive(genre, true)}>
                Reactivate
              </Button>
            )}
          </div>
        </td>
      </tr>
    );
  }

  return (
    <div className="mx-auto max-w-5xl space-y-6 px-4 py-8" data-tour="admin-genres">
      <header className="flex flex-wrap items-center justify-between gap-3">
        <h1 className="font-display text-xl font-bold tracking-tight">Genres</h1>
        <Button ref={addRef} className="min-h-11" onClick={(e) => open({ mode: "add-genre" }, e.currentTarget)}>Add genre</Button>
      </header>
      <p className="text-sm text-muted-foreground">
        Creators choose one genre for a track and, if they like, one of its sub-genres. A genre that is deactivated is no
        longer offered; tracks that have it keep it. A slug is made when the genre is added and never changes.
      </p>

      {isLoading && <p className="text-sm text-muted-foreground" role="status">Loading genres…</p>}
      {isError && (
        <div role="alert" className="space-y-2 text-sm">
          <p className="text-destructive-text">The genres could not be loaded.</p>
          <Button variant="outline" className="min-h-11" onClick={() => void refetch()}>Try again</Button>
        </div>
      )}
      {data && families.length === 0 && (
        <ResourceEmptyState icon={<Tags className="h-10 w-10" />} heading="No genres" body={"Add the first one with \"Add genre\"."} />
      )}
      {data && families.length > 0 && (
        <div className="overflow-x-auto rounded-md border">
          <table className="w-full min-w-[44rem] text-sm">
            <caption className="sr-only">Genres, each followed by its sub-genres</caption>
            <thead>
              <tr className="border-b bg-muted/40 text-left text-muted-foreground">
                <th scope="col" className="px-3 py-2 font-medium">Name</th>
                <th scope="col" className="px-3 py-2 font-medium">Slug</th>
                <th scope="col" className="px-3 py-2 font-medium">Status</th>
                <th scope="col" className="px-3 py-2 text-right font-medium">Tracks</th>
                <th scope="col" className="px-3 py-2 text-right font-medium">Visible tracks</th>
                <th scope="col" className="px-3 py-2 text-right font-medium">Actions</th>
              </tr>
            </thead>
            <tbody>
              {families.flatMap((family) => [row(family, null), ...subGenresOf(family).map((sub) => row(sub, family))])}
            </tbody>
          </table>
        </div>
      )}
      {updateState.error && (
        <p className="text-sm text-destructive-text" role="alert">{apiErrorMessage(updateState.error, "The genre could not be updated.")}</p>
      )}
      <LiveAnnouncement message={announcement} />

      {editing && (
        <GenreNameDialog
          editing={editing}
          all={all}
          onClose={() => setEditing(null)}
          onSaved={(message) => setAnnouncement(message)}
          onCloseAutoFocus={() => returnFocus(openerRef.current, addRef.current)}
        />
      )}

      <AlertDialog open={pending !== null} onOpenChange={(isOpen) => { if (!isOpen) setPending(null); }}>
        {/* While the confirmed save runs the row's button is disabled: leave focus to the effect above, which puts it
            on that button (now "Reactivate") once the save is done. */}
        <AlertDialogContent onCloseAutoFocus={(e) => { e.preventDefault(); returnFocus(openerRef.current, focusAfterSaveRef.current ? null : addRef.current); }}>
          <AlertDialogHeader>
            <AlertDialogTitle>Deactivate {pending?.name}?</AlertDialogTitle>
            <AlertDialogDescription>
              {pending?.parentGenreId === null
                ? "Creators can no longer choose it, or its sub-genres, for a track. Tracks that already have it keep it, and its page stays. You can reactivate it later."
                : "Creators can no longer choose it for a track. Tracks that already have it keep it. You can reactivate it later."}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>Keep it</AlertDialogCancel>
            <AlertDialogAction onClick={() => { if (pending) void confirmDeactivate(pending); else setPending(null); }}>
              Deactivate
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </div>
  );
}

/** The one dialog for a genre's name: add a genre, add a sub-genre, rename. Mounted only while open, so it starts clean. */
function GenreNameDialog({ editing, all, onClose, onSaved, onCloseAutoFocus }: {
  editing: Editing;
  all: readonly AdminGenre[];
  onClose: () => void;
  onSaved: (announcement: string) => void;
  onCloseAutoFocus: () => void;
}) {
  const [create, createState] = useCreateGenreMutation();
  const [update, updateState] = useUpdateGenreMutation();
  const [name, setName] = useState(editing.mode === "rename" ? editing.genre.name : "");
  const [clientError, setClientError] = useState<string | null>(null);
  const errorId = useId();
  const slugId = useId();

  const saving = createState.isLoading || updateState.isLoading;
  const serverError = createState.error ?? updateState.error;
  const error = clientError ?? (serverError ? apiErrorMessage(serverError, "The genre could not be saved.") : null);

  const title = editing.mode === "add-genre" ? "Add genre"
    : editing.mode === "add-sub-genre" ? `Add sub-genre to ${editing.family.name}`
    : `Rename ${editing.genre.name}`;
  const taken = new Set(all.map((g) => g.slug));
  const preview = editing.mode === "rename" ? null
    : genreSlugPreview(name, editing.mode === "add-sub-genre" ? editing.family.slug : null, taken);

  async function onSubmit(e: React.FormEvent) {
    e.preventDefault();
    const trimmed = name.trim();
    const problem = genreNameError(trimmed);
    setClientError(problem);
    if (problem) return;
    if (editing.mode === "rename") {
      const result = await update({ id: editing.genre.id, name: trimmed, isActive: editing.genre.isActive });
      if ("error" in result) return;
      onSaved(`${editing.genre.name} is now called ${trimmed}.`);
    } else {
      const family = editing.mode === "add-sub-genre" ? editing.family : null;
      const result = await create({ name: trimmed, parentGenreId: family?.id ?? null });
      if ("error" in result) return;
      onSaved(family ? `${trimmed} added to ${family.name}.` : `${trimmed} added.`);
    }
    onClose();
  }

  return (
    <Dialog open onOpenChange={(isOpen) => { if (!isOpen) onClose(); }}>
      <DialogContent onCloseAutoFocus={(e) => { e.preventDefault(); onCloseAutoFocus(); }}>
        <form onSubmit={onSubmit} className="space-y-4" noValidate>
          <DialogHeader>
            <DialogTitle>{title}</DialogTitle>
            <DialogDescription>
              {editing.mode === "rename"
                ? "Only the name changes. Tracks that have it show the new name."
                : editing.mode === "add-sub-genre"
                  ? `Creators who choose ${editing.family.name} can then choose it as the sub-genre.`
                  : "Creators can choose it for their tracks at once. Add its sub-genres afterwards."}
            </DialogDescription>
          </DialogHeader>
          <div className="space-y-1.5">
            <Label htmlFor="genre-name">Name</Label>
            <Input id="genre-name" value={name} maxLength={GENRE_NAME_MAX_LENGTH} autoComplete="off"
              onChange={(e) => { setName(e.target.value); setClientError(null); }}
              aria-invalid={error ? true : undefined}
              aria-describedby={[error ? errorId : null, slugId].filter(Boolean).join(" ")} />
            {error && <p id={errorId} className="text-sm text-destructive-text" role="alert">{error}</p>}
            <p id={slugId} className="text-xs text-muted-foreground">
              {editing.mode === "rename" ? (
                <>The slug stays <code>{editing.genre.slug}</code>, so links to it keep working.</>
              ) : preview ? (
                <>Slug: <code>{preview}</code>. It can't be changed later.</>
              ) : (
                <>The slug is made from the name and can't be changed later.</>
              )}
            </p>
          </div>
          <DialogFooter>
            <Button type="button" variant="outline" className="min-h-11" onClick={onClose}>Cancel</Button>
            <Button type="submit" className="min-h-11" loading={saving}>{editing.mode === "rename" ? "Save name" : "Add"}</Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
