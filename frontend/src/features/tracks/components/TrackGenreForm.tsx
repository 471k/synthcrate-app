import { useEffect, useRef, useState } from "react";
import { Link, useLocation } from "react-router-dom";
import { Button } from "@/shared/components/ui/button";
import { Label } from "@/shared/components/ui/label";
import { LiveAnnouncement } from "@/shared/components/LiveAnnouncement";
import { usePermission } from "@/shared/hooks/usePermission";
import { Role } from "@/shared/types/roles";
import { SUSPENDED_NOTICE_ID, suspendedButtonProps } from "@/features/artists/suspendedCreator";
import { apiErrorMessage, useGetGenreOptionsQuery, useUpdateTrackMutation } from "../tracksApi";
import type { CreatorTrack, GenreOption, SubGenreOption } from "../tracks.types";

/** The genre field's id: My Tracks links to it (`#track-genre`) from its "Choose a genre" reminder (D50 GS8). */
export const TRACK_GENRE_FIELD_ID = "track-genre";
const SUB_GENRE_FIELD_ID = "track-sub-genre";
const NO_LONGER_OFFERED = " (no longer offered)";

const SELECT_CLASS =
  "flex h-11 w-full rounded-md border border-input bg-background px-3 py-2 text-sm focus:outline-none focus:ring-2 focus:ring-ring focus:ring-offset-2 disabled:cursor-not-allowed disabled:opacity-70";

/** What the picker offers: the active entries, and the track's own entry even when it was switched off (GS7). */
function offered<T extends { id: string; isActive: boolean }>(all: readonly T[], currentId: string | null): T[] {
  return all.filter((o) => o.isActive || o.id === currentId);
}

/**
 * A track's genre and sub-genre (D50). The genre is a family from the managed list and is required to publish (GS6);
 * the sub-genre is optional and belongs to the chosen family (GS1). Once the track has been published, its creator can
 * still fill an empty genre or sub-genre but can't change a filled one: that goes through Contact (GS7b). An admin
 * changes either at any time. Every save sends the title with both values, so nothing is cleared by accident (GS7).
 */
export function TrackGenreForm({ track, suspended, locked, lockedNoticeId }: {
  track: CreatorTrack;
  suspended: boolean;
  locked: boolean;
  lockedNoticeId?: string;
}) {
  const options = useGetGenreOptionsQuery();
  const [updateTrack, state] = useUpdateTrackMutation();
  const isAdmin = usePermission(Role.Admin);
  const { hash } = useLocation();
  const genreRef = useRef<HTMLSelectElement>(null);

  const savedGenreId = track.genreId ?? null;
  const savedSubGenreId = track.subGenreId ?? null;
  // The unsaved choice; null while the fields show what the track has.
  const [draft, setDraft] = useState<{ genreId: string | null; subGenreId: string | null } | null>(null);
  const [announcement, setAnnouncement] = useState("");
  const genreId = draft ? draft.genreId : savedGenreId;
  const subGenreId = draft ? draft.subGenreId : savedSubGenreId;

  const loaded = options.data !== undefined;
  // The reminder on My Tracks links here with #track-genre: put the keyboard on the field once it exists.
  useEffect(() => {
    if (loaded && hash === `#${TRACK_GENRE_FIELD_ID}`) genreRef.current?.focus();
  }, [loaded, hash]);

  if (options.isLoading) return <p className="text-sm text-muted-foreground" role="status">Loading genres…</p>;
  if (options.isError || !options.data) {
    return (
      <div role="alert" className="space-y-2 text-sm">
        <p className="text-destructive-text">The genres could not be loaded.</p>
        <Button variant="outline" className="min-h-11" onClick={() => void options.refetch()}>Try again</Button>
      </div>
    );
  }

  // A response without `items` reads as an empty list rather than breaking the page.
  const families: GenreOption[] = offered(options.data.items ?? [], savedGenreId);
  if (families.length === 0) return <p className="text-sm text-muted-foreground">No genres yet: ask an admin.</p>;

  const family = families.find((g) => g.id === genreId) ?? null;
  const subGenres: SubGenreOption[] = family ? offered(family.subGenres, family.id === savedGenreId ? savedSubGenreId : null) : [];

  const published = track.publishedAt != null;
  // GS7b: after the first publish a creator fills what is empty and nothing else.
  const genreFixed = published && !isAdmin && savedGenreId !== null;
  const subGenreFixed = published && !isAdmin && savedSubGenreId !== null;
  const nothingToChange = genreFixed && (subGenreFixed || subGenres.length === 0);
  const fillOnce = published && !isAdmin && !nothingToChange;
  const dirty = genreId !== savedGenreId || subGenreId !== savedSubGenreId;
  // Why a field can't be used at all: the moderation notice, or the suspended-creator notice.
  const blockedBy = locked ? lockedNoticeId : suspended ? SUSPENDED_NOTICE_ID : undefined;
  const ids = (...parts: (string | false | null | undefined)[]) => parts.filter(Boolean).join(" ") || undefined;

  async function onSave(e: React.FormEvent) {
    e.preventDefault();
    setAnnouncement("");
    const result = await updateTrack({ id: track.id, title: track.title, genreId, subGenreId });
    if (!("error" in result)) {
      setDraft(null);
      setAnnouncement("Genre saved.");
    }
  }

  return (
    <form onSubmit={onSave} className="space-y-4" noValidate>
      {published && savedGenreId === null && !locked && (
        <p className="rounded-md border border-amber-500/30 bg-amber-500/10 p-3 text-sm text-warning-text" role="status">
          This track has no genre yet. Choose one so listeners can find it by genre.
        </p>
      )}

      <div className="space-y-1.5">
        <Label htmlFor={TRACK_GENRE_FIELD_ID}>Genre</Label>
        <select
          id={TRACK_GENRE_FIELD_ID}
          ref={genreRef}
          className={SELECT_CLASS}
          value={genreId ?? ""}
          onChange={(e) => setDraft({ genreId: e.target.value || null, subGenreId: null })}
          aria-describedby={ids(blockedBy, "track-genre-hint", genreFixed && "track-genre-fixed")}
          disabled={locked || suspended || genreFixed}
        >
          <option value="">Choose a genre</option>
          {families.map((g) => (
            <option key={g.id} value={g.id}>{g.name}{g.isActive ? "" : NO_LONGER_OFFERED}</option>
          ))}
        </select>
        <p id="track-genre-hint" className="text-xs text-muted-foreground">
          Required to publish. Don't see your genre? Tell us through{" "}
          <Link to="/contact" className="underline underline-offset-2">Contact</Link>.
        </p>
      </div>

      {subGenres.length > 0 && (
        <div className="space-y-1.5">
          <Label htmlFor={SUB_GENRE_FIELD_ID}>Sub-genre</Label>
          <select
            id={SUB_GENRE_FIELD_ID}
            className={SELECT_CLASS}
            value={subGenreId ?? ""}
            onChange={(e) => setDraft({ genreId, subGenreId: e.target.value || null })}
            aria-describedby={ids(blockedBy, "track-sub-genre-hint", subGenreFixed && "track-genre-fixed")}
            disabled={locked || suspended || subGenreFixed}
          >
            <option value="">No sub-genre</option>
            {subGenres.map((s) => (
              <option key={s.id} value={s.id}>{s.name}{s.isActive ? "" : NO_LONGER_OFFERED}</option>
            ))}
          </select>
          <p id="track-sub-genre-hint" className="text-xs text-muted-foreground">Optional.</p>
        </div>
      )}

      {(genreFixed || subGenreFixed) && (
        <p id="track-genre-fixed" className="text-sm text-muted-foreground">
          <Link to="/contact" className="underline underline-offset-2">Contact us</Link> to change the genre of a published track.
        </p>
      )}
      {fillOnce && !locked && (
        <p className="text-sm text-muted-foreground">
          This track is published: once you save a genre or a sub-genre here, changing it means contacting us.
        </p>
      )}

      {state.error && (
        <p className="text-sm text-destructive-text" role="alert">{apiErrorMessage(state.error, "The genre could not be saved.")}</p>
      )}
      {!locked && !nothingToChange && (
        <Button type="submit" variant="outline" className="min-h-11" loading={state.isLoading}
          {...(dirty ? {} : { disabledReason: "Choose a genre or a sub-genre first." })}
          {...suspendedButtonProps(suspended)}>
          Save genre
        </Button>
      )}
      <LiveAnnouncement message={announcement} />
    </form>
  );
}
