import { useEffect, useRef, useState, type FormEvent } from "react";
import { Link, useNavigate, useSearchParams } from "react-router-dom";
import { Search, SearchX, UserRound } from "lucide-react";
import { PublicCatalogLayout } from "./PublicCatalogLayout";
import { useDocumentMeta } from "@/shared/utils/useDocumentMeta";
import { SITE_URL } from "@/shared/constants/legalEntity";
import { Button } from "@/shared/components/ui/button";
import { Input } from "@/shared/components/ui/input";
import { CoverArt } from "@/shared/components/CoverArt";
import { ResourceEmptyState } from "@/shared/components/ResourceEmptyState";
import { LiveAnnouncement } from "@/shared/components/LiveAnnouncement";
import { cn } from "@/shared/utils/cn";
import { useSearchCatalogQuery } from "@/features/tracks/tracksApi";
import {
  SEARCH_MAX_LENGTH, SEARCH_MAX_PAGE, SEARCH_MIN_LENGTH, SEARCH_TYPES,
  type CatalogSearchCreatorItem, type CatalogSearchGroup, type CatalogSearchReleaseItem, type CatalogSearchType,
} from "@/features/tracks/tracks.types";
import { TrackList } from "@/features/tracks/components/catalog/TrackList";
import { TrackRow } from "@/features/tracks/components/catalog/TrackRow";
import { TrackRowSkeleton } from "@/features/tracks/components/catalog/TrackRowSkeleton";

const TYPE_LABELS: Record<CatalogSearchType, string> = { all: "All", tracks: "Tracks", releases: "Releases", creators: "Creators" };
const GROUP_NOUNS = { tracks: ["track", "tracks"], releases: ["release", "releases"], creators: ["creator", "creators"] } as const;

function isType(value: string | null): value is CatalogSearchType {
  return value !== null && (SEARCH_TYPES as readonly string[]).includes(value);
}

/** "50+" when the server capped the count (DS4), else the number. */
function groupCount(group: Pick<CatalogSearchGroup<unknown>, "count" | "countCapped">): string {
  return group.countCapped ? `${group.count}+` : String(group.count);
}

function countLabel(kind: keyof typeof GROUP_NOUNS, group: CatalogSearchGroup<unknown>): string {
  return `${groupCount(group)} ${GROUP_NOUNS[kind][group.count === 1 && !group.countCapped ? 0 : 1]}`;
}

/**
 * D53 (PD85, DS6): catalog search, `/search?q=&type=&page=`. Tracks by title, releases by title, creators by name;
 * "All" shows five of each with their counts ("50+" past 50), one type pages by 20 (pages 1–10). The page is
 * `noindex,follow`: a search page is never a landing page, its results are. The text stays in the URL only.
 */
export function SearchPage() {
  const [params] = useSearchParams();
  const navigate = useNavigate();
  const q = (params.get("q") ?? "").trim();
  const typeParam = params.get("type");
  const type: CatalogSearchType = isType(typeParam) ? typeParam : "all";
  const page = Math.min(SEARCH_MAX_PAGE, Math.max(1, Number.parseInt(params.get("page") ?? "1", 10) || 1));
  const ready = q.length >= SEARCH_MIN_LENGTH;
  const [draft, setDraft] = useState(q);
  const [draftFor, setDraftFor] = useState(q);
  const box = useRef<HTMLInputElement>(null);
  // DS8: with no search yet (under two characters), the box has the focus. Approved useEffect: focus, not data fetching. Only on arrival,
  // so a search typed later keeps the focus where the person put it.
  const arrivedEmpty = useRef(q.length < SEARCH_MIN_LENGTH);
  useEffect(() => {
    if (arrivedEmpty.current) box.current?.focus();
  }, []);
  // A new search from the header replaces what is typed here (render-time sync, not an effect).
  if (draftFor !== q) {
    setDraftFor(q);
    setDraft(q);
  }

  useDocumentMeta({
    title: q ? `“${q}” — Search — SynthCrate` : "Search — SynthCrate",
    description: "Search SynthCrate's catalog for tracks, releases and creators.",
    canonical: `${SITE_URL}/search`,
    robots: "noindex,follow",
  });

  const result = useSearchCatalogQuery({ q, type, page: type === "all" ? 1 : page }, { skip: !ready });
  const data = ready ? result.data : undefined;

  function href(next: { type?: CatalogSearchType; page?: number }): string {
    const sp = new URLSearchParams({ q });
    const t = next.type ?? type;
    if (t !== "all") sp.set("type", t);
    if (next.page && next.page > 1) sp.set("page", String(next.page));
    return `/search?${sp.toString()}`;
  }

  function submit(e: FormEvent) {
    e.preventDefault();
    const text = draft.trim();
    if (text.length < SEARCH_MIN_LENGTH) return;
    const sp = new URLSearchParams({ q: text });
    if (type !== "all") sp.set("type", type);
    navigate(`/search?${sp.toString()}`);
  }

  const total = data ? [data.tracks, data.releases, data.creators].reduce((n, g) => n + (g?.count ?? 0), 0) : 0;
  const announcement = !ready || result.isFetching || !data
    ? ""
    : total === 0 ? `No results for ${q}` : `Results for ${q} are ready`;

  return (
    <PublicCatalogLayout width="wide">
      <div className="space-y-6">
        <header className="space-y-3">
          <h1 className="font-display text-2xl font-bold tracking-tight">Search</h1>
          <form role="search" aria-label="Search the catalog" onSubmit={submit} className="flex max-w-2xl gap-2">
            <Input type="search" name="q" value={draft} onChange={(e) => setDraft(e.target.value)} maxLength={SEARCH_MAX_LENGTH}
              aria-label="Search tracks, releases and creators" placeholder="Search tracks, releases and creators"
              className="min-h-11" autoComplete="off" ref={box} />
            <Button type="submit" className="min-h-11 shrink-0" disabled={draft.trim().length < SEARCH_MIN_LENGTH}>
              <Search className="mr-2 h-4 w-4" aria-hidden="true" />
              Search
            </Button>
          </form>
        </header>

        {ready && (
          <nav aria-label="Result types" className="flex flex-wrap gap-1 border-b">
            {SEARCH_TYPES.map((t) => (
              <Link key={t} to={href({ type: t })} aria-current={t === type ? "page" : undefined}
                className={cn(
                  "-mb-px inline-flex min-h-11 items-center border-b-2 px-3 text-sm transition-colors",
                  "focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring",
                  t === type ? "border-primary font-medium text-foreground" : "border-transparent text-muted-foreground hover:text-foreground",
                )}>
                {TYPE_LABELS[t]}
              </Link>
            ))}
          </nav>
        )}
        <LiveAnnouncement message={announcement} />

        {!ready && (
          <ResourceEmptyState icon={<Search className="h-10 w-10" />} heading="Search the catalog"
            body={`Type at least ${SEARCH_MIN_LENGTH} characters: a track or release title, or a creator's name. Genre and AI tool names work too.`} />
        )}
        {ready && result.isLoading && <TrackRowSkeleton rows={5} />}
        {ready && result.isError && (
          <div role="alert" className="space-y-2 text-sm">
            <p className="text-destructive-text">The search could not be completed.</p>
            <Button variant="outline" className="min-h-11" onClick={() => void result.refetch()}>Try again</Button>
          </div>
        )}
        {data && total === 0 && (
          <ResourceEmptyState icon={<SearchX className="h-10 w-10" />} heading={`No results for “${q}”`}
            body="Check the spelling, try fewer words, or browse everything on Discover."
            action={<Button asChild variant="outline" className="min-h-11"><Link to="/discover">Go to Discover</Link></Button>} />
        )}

        {data && total > 0 && type === "all" && (
          <div className="space-y-8">
            {data.tracks && data.tracks.items.length > 0 && (
              <section aria-labelledby="search-tracks" className="space-y-2">
                <GroupHeading id="search-tracks" title="Tracks" count={countLabel("tracks", data.tracks)}
                  more={data.tracks.hasMore ? { to: href({ type: "tracks" }), label: `View all tracks for ${q}` } : undefined} />
                <TrackList label="Tracks" variant="compact" tracks={data.tracks.items}>
                  {data.tracks.items.map((t) => <TrackRow key={t.id} track={t} />)}
                </TrackList>
              </section>
            )}
            {data.releases && data.releases.items.length > 0 && (
              <section aria-labelledby="search-releases" className="space-y-2">
                <GroupHeading id="search-releases" title="Releases" count={countLabel("releases", data.releases)}
                  more={data.releases.hasMore ? { to: href({ type: "releases" }), label: `View all releases for ${q}` } : undefined} />
                <ReleaseGrid group={data.releases} />
              </section>
            )}
            {data.creators && data.creators.items.length > 0 && (
              <section aria-labelledby="search-creators" className="space-y-2">
                <GroupHeading id="search-creators" title="Creators" count={countLabel("creators", data.creators)}
                  more={data.creators.hasMore ? { to: href({ type: "creators" }), label: `View all creators for ${q}` } : undefined} />
                <CreatorList group={data.creators} />
              </section>
            )}
          </div>
        )}

        {data && total > 0 && type !== "all" && (
          <div className="space-y-4">
            {type === "tracks" && data.tracks && (
              <TrackList label="Tracks" variant="table" tracks={data.tracks.items}>
                {data.tracks.items.map((t) => <TrackRow key={t.id} track={t} />)}
              </TrackList>
            )}
            {type === "releases" && data.releases && <ReleaseGrid group={data.releases} />}
            {type === "creators" && data.creators && <CreatorList group={data.creators} />}
            <Pager page={page} hasMore={Boolean((data.tracks ?? data.releases ?? data.creators)?.hasMore) && page < SEARCH_MAX_PAGE}
              href={(p) => href({ page: p })} />
          </div>
        )}
        {/* A single type with nothing on this page, but results elsewhere (a hand-edited page number). */}
        {data && total > 0 && type !== "all" && (data.tracks ?? data.releases ?? data.creators)?.items.length === 0 && (
          <p className="text-sm text-muted-foreground">
            Nothing on this page. <Link to={href({ page: 1 })} className="text-link underline-offset-4 hover:underline">Back to the first page</Link>
          </p>
        )}
      </div>
    </PublicCatalogLayout>
  );
}

function GroupHeading({ id, title, count, more }: { id: string; title: string; count: string; more?: { to: string; label: string } }) {
  return (
    <div className="flex flex-wrap items-baseline justify-between gap-2">
      <h2 id={id} className="text-lg font-semibold">
        {title} <span className="text-sm font-normal text-muted-foreground">{count}</span>
      </h2>
      {more && (
        <Link to={more.to} aria-label={more.label}
          className="inline-flex min-h-11 items-center text-sm text-link underline-offset-4 hover:underline">
          View all
        </Link>
      )}
    </div>
  );
}

function ReleaseGrid({ group }: { group: CatalogSearchGroup<CatalogSearchReleaseItem> }) {
  return (
    <ul className="grid grid-cols-2 gap-4 page-sm:grid-cols-3 page-lg:grid-cols-5">
      {group.items.map((r) => (
        <li key={r.id} className="min-w-0">
          <Link to={`/release/${encodeURIComponent(r.slug)}`}
            className="group block space-y-2 rounded-md focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring">
            {/* Decorative here: the title beside it names the link. */}
            <CoverArt url={r.coverUrl} size="md" placeholderKey={r.slug} className="w-full" />
            <span className="block truncate text-sm font-medium group-hover:underline">{r.title}</span>
          </Link>
          {r.creatorSlug ? (
            <Link to={`/artist/${encodeURIComponent(r.creatorSlug)}`}
              className="inline-flex min-h-11 max-w-full items-center truncate text-xs text-muted-foreground hover:text-foreground hover:underline">
              {r.creatorName}
            </Link>
          ) : (
            <span className="block truncate text-xs text-muted-foreground">{r.creatorName}</span>
          )}
        </li>
      ))}
    </ul>
  );
}

function CreatorList({ group }: { group: CatalogSearchGroup<CatalogSearchCreatorItem> }) {
  return (
    <ul className="grid gap-1 page-md:grid-cols-2">
      {group.items.map((c) => (
        <li key={c.id}>
          <Link to={`/artist/${encodeURIComponent(c.slug)}`}
            className="flex min-h-11 items-center gap-3 rounded-md px-2 py-1.5 hover:bg-muted/40 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring">
            {c.imageUrl ? (
              <img src={c.imageUrl} alt="" width={40} height={40} loading="lazy" className="h-10 w-10 shrink-0 rounded-full object-cover" />
            ) : (
              <span aria-hidden="true" className="flex h-10 w-10 shrink-0 items-center justify-center rounded-full border border-rule bg-muted">
                <UserRound className="h-5 w-5 text-muted-foreground" />
              </span>
            )}
            <span className="truncate text-sm font-medium">{c.name}</span>
          </Link>
        </li>
      ))}
    </ul>
  );
}

function Pager({ page, hasMore, href }: { page: number; hasMore: boolean; href: (page: number) => string }) {
  if (page <= 1 && !hasMore) return null;
  const cls = "inline-flex min-h-11 min-w-11 items-center justify-center rounded-md border px-3 hover:bg-accent";
  return (
    <nav aria-label="Pagination" className="flex flex-wrap items-center gap-2 text-sm">
      {page > 1 && <Link to={href(page - 1)} className={cls}>Previous</Link>}
      <span aria-current="page" className="px-2 text-muted-foreground">Page {page}</span>
      {hasMore && <Link to={href(page + 1)} className={cls}>Next</Link>}
    </nav>
  );
}
