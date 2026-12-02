import { Link, useSearchParams } from "react-router-dom";
import { Music, SearchX, SlidersHorizontal, X } from "lucide-react";
import { PublicCatalogLayout } from "./PublicCatalogLayout";
import { useDocumentMeta } from "@/shared/utils/useDocumentMeta";
import { SITE_URL } from "@/shared/constants/legalEntity";
import { ROUTE_META } from "@/shared/seo/siteRoutes";
import { Button } from "@/shared/components/ui/button";
import { Label } from "@/shared/components/ui/label";
import { FieldHint } from "@/shared/components/ui/field-hint";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/shared/components/ui/select";
import { Sheet, SheetClose, SheetContent, SheetHeader, SheetTitle, SheetTrigger } from "@/shared/components/ui/sheet";
import { ResourceEmptyState } from "@/shared/components/ResourceEmptyState";
import { LiveAnnouncement } from "@/shared/components/LiveAnnouncement";
import { useResultCountAnnouncement } from "@/shared/hooks/useResultCountAnnouncement";
import { cn } from "@/shared/utils/cn";
import { useGetAiGeneratorsQuery, useGetPublicGenreListQuery, useGetPublicTrackListQuery } from "@/features/tracks/tracksApi";
import { VOCALS_LABELS, type PublicTrackSort, type VocalsMode } from "@/features/tracks/tracks.types";
import { TrackList } from "@/features/tracks/components/catalog/TrackList";
import { TrackRow } from "@/features/tracks/components/catalog/TrackRow";
import { TrackRowSkeleton } from "@/features/tracks/components/catalog/TrackRowSkeleton";

/** Tracks per page on `/discover` by default; `?perPage=50` shows more. */
export const DISCOVER_PAGE_SIZE = 20;
const PER_PAGE_OPTIONS = [20, 50] as const;
/** Radix Select items cannot have an empty value, so "All" uses this sentinel and maps to "no filter". */
const ALL = "all";
const NEWEST = "newest";
const VOCALS: VocalsMode[] = ["Instrumental", "SyntheticVocals", "HumanVocals", "MixedVocals"];
const SORTS: [string, string][] = [[NEWEST, "Newest first"], ["oldest", "Oldest first"], ["title", "Title A–Z"]];
/** How many page numbers either side of the current page the pagination shows. */
const PAGE_WINDOW = 2;
const COUNT = new Intl.NumberFormat("en-GB");

function errorStatus(error: unknown): number | undefined {
  return typeof error === "object" && error !== null && "status" in error && typeof error.status === "number" ? error.status : undefined;
}

function isVocals(value: string): value is VocalsMode {
  return (VOCALS as string[]).includes(value);
}

function isSort(value: string): value is PublicTrackSort {
  return value === "oldest" || value === "title";
}

type OptionsState = { isLoading: boolean; isError: boolean; refetch: () => unknown };

function FilterSelect({ id, label, value, onChange, options, allLabel = "All", state, hint }: {
  id: string;
  label: string;
  value: string;
  onChange: (value: string) => void;
  options: [string, string][];
  /** Null for a select with no "All" choice (Sort). */
  allLabel?: string | null;
  /** The read behind the options; a failed read disables the select and offers a retry. */
  state?: OptionsState & { errorText: string };
  hint?: string;
}) {
  const unavailable = state?.isLoading || state?.isError;
  const hintId = hint ? `${id}-hint` : undefined;
  const errorId = state?.isError ? `${id}-error` : undefined;
  const active = allLabel !== null && Boolean(value);
  return (
    <div className="w-full min-w-0 space-y-1">
      <Label htmlFor={id} className="leading-5">{label}</Label>
      <Select value={unavailable ? "" : (value || (allLabel === null ? NEWEST : ALL))} disabled={unavailable}
        onValueChange={(v) => onChange(v === ALL || v === NEWEST ? "" : v)}>
        <SelectTrigger id={id} data-active={active ? "true" : undefined}
          aria-describedby={[hintId, errorId].filter(Boolean).join(" ") || undefined}
          className={cn("min-h-11", active && "border-primary font-medium")}>
          <SelectValue placeholder={state?.isError ? "Unavailable" : "Loading…"} />
        </SelectTrigger>
        <SelectContent>
          {allLabel !== null && <SelectItem value={ALL}>{allLabel}</SelectItem>}
          {options.map(([v, l]) => <SelectItem key={v} value={v}>{l}</SelectItem>)}
        </SelectContent>
      </Select>
      {hint && <FieldHint id={hintId}>{hint}</FieldHint>}
      {state?.isError && (
        <p id={errorId} className="flex flex-wrap items-center gap-x-2 text-xs text-destructive-text">
          {state.errorText}
          <Button variant="link" className="h-auto min-h-11 p-0 text-xs" onClick={() => void state.refetch()}>Try again</Button>
        </p>
      )}
    </div>
  );
}

/**
 * `/discover`, the music browse page (UX4, 2026-11-28; widened and sortable in D24): every visible track, filtered by
 * genre, by the AI that made it or by its vocals, sorted newest first (default), oldest first or by title, with
 * numbered pages of 20 or 50. All state lives in the URL (`?genre=&generator=&vocals=&sort=&perPage=&page=`); changing
 * a filter, the sort or the page size resets the page. Filtered, re-sorted or resized views are `noindex,follow`;
 * the canonical keeps only the page, so the whole catalog stays crawlable from one entry point.
 * Rows show the release cover, length, release date and genre (D18, D24). No BPM, key, play or price yet (ui-reference §16).
 * The lede and description are placeholders until Marketing writes the final copy (UX8).
 */
export function DiscoverPage() {
  const [params, setParams] = useSearchParams();
  const genre = params.get("genre") ?? "";
  const generator = params.get("generator") ?? "";
  const vocalsParam = params.get("vocals") ?? "";
  const vocals = isVocals(vocalsParam) ? vocalsParam : undefined;
  const sortParam = params.get("sort") ?? "";
  const sort = isSort(sortParam) ? sortParam : undefined;
  const perPage = params.get("perPage") === "50" ? 50 : DISCOVER_PAGE_SIZE;
  const page = Math.max(1, Number.parseInt(params.get("page") ?? "1", 10) || 1);
  const filtered = Boolean(genre || generator || vocals);

  useDocumentMeta({
    title: ROUTE_META["/discover"].title,
    description: ROUTE_META["/discover"].description,
    canonical: `${SITE_URL}/discover${page > 1 ? `?page=${page}` : ""}`,
    robots: filtered || sort || perPage !== DISCOVER_PAGE_SIZE ? "noindex,follow" : undefined,
  });

  const genres = useGetPublicGenreListQuery();
  const generators = useGetAiGeneratorsQuery();
  const list = useGetPublicTrackListQuery({
    page, pageSize: perPage, genre: genre || undefined, generator: generator || undefined, vocals, sort,
  });

  const genreOptions: [string, string][] = (genres.data?.genres ?? []).map((g) => [g.slug, g.name]);
  const generatorOptions: [string, string][] = (generators.data ?? []).map((g) => [g.slug, g.name]);

  function update(changes: Record<string, string>) {
    const next = new URLSearchParams(params);
    for (const [key, value] of Object.entries(changes)) {
      if (value) next.set(key, value); else next.delete(key);
    }
    next.delete("page");
    setParams(next);
  }

  function clearFilters() {
    update({ genre: "", generator: "", vocals: "" });
  }

  function pageHref(n: number): string {
    const next = new URLSearchParams(params);
    if (n <= 1) next.delete("page"); else next.set("page", String(n));
    const query = next.toString();
    return query ? `?${query}` : "?";
  }

  const data = list.data;
  const total = data?.totalCount ?? 0;
  const pageCount = data ? Math.max(1, Math.ceil(data.totalCount / data.pageSize)) : 1;
  const status = errorStatus(list.error);
  const first = Math.max(1, page - PAGE_WINDOW);
  const last = Math.min(pageCount, page + PAGE_WINDOW);
  const pageNumbers = Array.from({ length: Math.max(0, last - first + 1) }, (_, i) => first + i);
  const clearButton = (
    <Button variant="outline" className="min-h-11" onClick={clearFilters}>Clear filters</Button>
  );

  const chips: { key: "genre" | "generator" | "vocals"; label: string }[] = [
    ...(genre ? [{ key: "genre" as const, label: `Genre: ${genreOptions.find(([s]) => s === genre)?.[1] ?? genre}` }] : []),
    ...(generator ? [{ key: "generator" as const, label: `Made with: ${generatorOptions.find(([s]) => s === generator)?.[1] ?? generator}` }] : []),
    ...(vocals ? [{ key: "vocals" as const, label: `Vocals: ${VOCALS_LABELS[vocals]}` }] : []),
  ];
  const countText = total === 1 ? (filtered ? "1 track matches" : "1 track") : `${COUNT.format(total)} tracks${filtered ? " match" : ""}`;
  // Only a change the visitor made (filters, sort, page size) is announced; the first load is not (frontend.md).
  const announcement = useResultCountAnnouncement({
    queryKey: [genre, generator, vocals ?? "", sort ?? "", perPage].join("|"),
    count: total,
    settled: list.isSuccess && !list.isFetching,
    noun: { one: "track", many: "tracks" },
  });

  const selects = (prefix: string) => (
    <>
      <FilterSelect id={`${prefix}-genre`} label="Genre" value={genre} onChange={(v) => update({ genre: v })}
        options={genreOptions} state={{ ...genres, errorText: "Couldn't load genres." }} />
      <FilterSelect id={`${prefix}-generator`} label="Made with" value={generator} onChange={(v) => update({ generator: v })}
        options={generatorOptions} state={{ ...generators, errorText: "Couldn't load generators." }}
        hint="The AI tool the creator used." />
      <FilterSelect id={`${prefix}-vocals`} label="Vocals" value={vocals ?? ""} onChange={(v) => update({ vocals: v })}
        options={VOCALS.map((v) => [v, VOCALS_LABELS[v]])} />
      <FilterSelect id={`${prefix}-sort`} label="Sort" value={sort ?? ""} onChange={(v) => update({ sort: v })}
        options={SORTS} allLabel={null} />
    </>
  );

  return (
    <PublicCatalogLayout width="wide" density="compact">
      <div>
        <header className="space-y-1">
          <h1 className="text-2xl font-semibold">Discover</h1>
          <p className="text-sm text-muted-foreground">
            Every track on SynthCrate, newest first. Filter by genre, by the AI that made it, or by its vocals.
          </p>
        </header>

        {/* From page-md: one row of four, spanning the content width so its right edge meets the list's. */}
        <div role="group" aria-label="Filters"
          className="mt-3 hidden items-start gap-3 page-md:grid page-md:grid-cols-[repeat(3,minmax(0,1fr))_minmax(10rem,auto)]">
          {selects("discover")}
        </div>

        {/* Below page-md: the selects move into a bottom sheet. */}
        <div className="mt-4 page-md:hidden">
          <Sheet>
            <SheetTrigger asChild>
              <Button variant="outline" className="min-h-11">
                <SlidersHorizontal className="mr-2 h-4 w-4" aria-hidden="true" />
                {chips.length > 0 ? `Filters (${chips.length})` : "Filters"}
              </Button>
            </SheetTrigger>
            <SheetContent side="bottom" aria-describedby={undefined} className="max-h-[85vh] overflow-y-auto">
              <SheetHeader>
                <SheetTitle>Filter tracks</SheetTitle>
              </SheetHeader>
              <div role="group" aria-label="Filters" className="mt-4 space-y-4">{selects("discover-sheet")}</div>
              <SheetClose asChild>
                <Button className="mt-6 min-h-11 w-full">{!data ? "Show tracks" : total === 1 ? "Show 1 track" : `Show ${COUNT.format(total)} tracks`}</Button>
              </SheetClose>
            </SheetContent>
          </Sheet>
        </div>

        {/* Unfiltered, from page-lg the count sits in the list's header row instead (D26 DP13); visibility class last. */}
        <div className={cn("mt-6 flex flex-wrap items-center gap-2", chips.length > 0 && "min-h-11", !filtered && data && data.tracks.length > 0 && "page-lg:hidden")}>
          {data && <p className="text-sm text-muted-foreground">{countText}</p>}
          {chips.map((chip) => (
            <Button key={chip.key} variant="outline" className="min-h-11 rounded-full px-3 text-sm font-normal"
              aria-label={`Remove filter ${chip.label}`} onClick={() => update({ [chip.key]: "" })}>
              {chip.label}
              <X className="ml-1.5 h-3.5 w-3.5" aria-hidden="true" />
            </Button>
          ))}
          {chips.length >= 2 && (
            <Button variant="ghost" className="min-h-11 px-3 text-sm" onClick={clearFilters}>Clear all</Button>
          )}
        </div>
        <LiveAnnouncement message={announcement} />

        <div className="mt-2 space-y-4">
          {list.isLoading && <TrackRowSkeleton rows={8} />}
          {list.isError && status === 404 && (
            <div role="alert" className="space-y-2 text-sm">
              <p className="font-medium">That filter doesn&apos;t exist</p>
              {clearButton}
            </div>
          )}
          {list.isError && status !== 404 && (
            <div role="alert" className="space-y-2 text-sm">
              <p className="text-destructive-text">The tracks could not be loaded.</p>
              <Button variant="outline" className="min-h-11" onClick={() => void list.refetch()}>Try again</Button>
            </div>
          )}
          {data && data.tracks.length === 0 && (filtered ? (
            <ResourceEmptyState icon={<SearchX className="h-10 w-10" />} heading="No tracks match these filters"
              body="Try another genre, generator or vocals." action={clearButton} />
          ) : (
            <ResourceEmptyState icon={<Music className="h-10 w-10" />} heading="No tracks yet" body="New tracks appear here as creators publish them." />
          ))}
          {data && data.tracks.length > 0 && (
            <>
              <TrackList label="Tracks" variant="table"
                headerStart={filtered ? undefined : <p className="text-xs font-medium text-foreground">{countText}</p>}>
                {data.tracks.map((t) => <TrackRow key={t.id} track={t} />)}
              </TrackList>
              <div className="flex flex-wrap items-end justify-between gap-3">
                {pageCount > 1 ? (
                  <nav aria-label="Pagination" className="flex flex-wrap items-center gap-1 text-sm">
                    {page > 1 && (
                      <>
                        <Link to={pageHref(1)} className="inline-flex min-h-11 min-w-11 items-center justify-center rounded-md border px-3 hover:bg-accent">First</Link>
                        <Link to={pageHref(page - 1)} className="inline-flex min-h-11 min-w-11 items-center justify-center rounded-md border px-3 hover:bg-accent">Previous</Link>
                      </>
                    )}
                    {pageNumbers.map((n) => (
                      <Link key={n} to={pageHref(n)} aria-current={n === page ? "page" : undefined}
                        aria-label={`Page ${n}`}
                        className={`inline-flex min-h-11 min-w-11 items-center justify-center rounded-md border px-3 ${n === page ? "bg-muted font-semibold" : "hover:bg-accent"}`}>
                        {n}
                      </Link>
                    ))}
                    {page < pageCount && (
                      <>
                        <Link to={pageHref(page + 1)} className="inline-flex min-h-11 min-w-11 items-center justify-center rounded-md border px-3 hover:bg-accent">Next</Link>
                        <Link to={pageHref(pageCount)} className="inline-flex min-h-11 min-w-11 items-center justify-center rounded-md border px-3 hover:bg-accent">Last</Link>
                      </>
                    )}
                  </nav>
                ) : <span />}
                {(total > DISCOVER_PAGE_SIZE || perPage !== DISCOVER_PAGE_SIZE) && (
                  <div className="w-32 space-y-1">
                    <Label htmlFor="discover-per-page" className="leading-5">Per page</Label>
                    <Select value={String(perPage)} onValueChange={(v) => update({ perPage: v === "50" ? "50" : "" })}>
                      <SelectTrigger id="discover-per-page" className="min-h-11"><SelectValue /></SelectTrigger>
                      <SelectContent>
                        {PER_PAGE_OPTIONS.map((n) => <SelectItem key={n} value={String(n)}>{n}</SelectItem>)}
                      </SelectContent>
                    </Select>
                  </div>
                )}
              </div>
            </>
          )}
        </div>
      </div>
    </PublicCatalogLayout>
  );
}
