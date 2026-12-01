import { Link, useSearchParams } from "react-router-dom";
import { Music, SearchX } from "lucide-react";
import { PublicCatalogLayout } from "./PublicCatalogLayout";
import { useDocumentMeta } from "@/shared/utils/useDocumentMeta";
import { SITE_URL } from "@/shared/constants/legalEntity";
import { ROUTE_META } from "@/shared/seo/siteRoutes";
import { Button } from "@/shared/components/ui/button";
import { Label } from "@/shared/components/ui/label";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/shared/components/ui/select";
import { ResourceEmptyState } from "@/shared/components/ResourceEmptyState";
import { CoverArt } from "@/shared/components/CoverArt";
import { useGetAiGeneratorsQuery, useGetPublicGenreListQuery, useGetPublicTrackListQuery } from "@/features/tracks/tracksApi";
import { VOCALS_LABELS, type VocalsMode } from "@/features/tracks/tracks.types";

/** Tracks per page on `/discover`. */
export const DISCOVER_PAGE_SIZE = 20;
/** Radix Select items cannot have an empty value, so "All" uses this sentinel and maps to "no filter". */
const ALL = "all";
const VOCALS: VocalsMode[] = ["Instrumental", "SyntheticVocals", "HumanVocals", "MixedVocals"];
/** How many page numbers either side of the current page the pagination shows. */
const PAGE_WINDOW = 2;

function errorStatus(error: unknown): number | undefined {
  return typeof error === "object" && error !== null && "status" in error && typeof error.status === "number" ? error.status : undefined;
}

function isVocals(value: string): value is VocalsMode {
  return (VOCALS as string[]).includes(value);
}

function FilterSelect({ id, label, value, onChange, options }: {
  id: string; label: string; value: string; onChange: (value: string) => void; options: [string, string][];
}) {
  return (
    <div className="w-full space-y-1 page-md:w-56">
      <Label htmlFor={id}>{label}</Label>
      <Select value={value || ALL} onValueChange={(v) => onChange(v === ALL ? "" : v)}>
        <SelectTrigger id={id} className="min-h-11">
          <SelectValue />
        </SelectTrigger>
        <SelectContent>
          <SelectItem value={ALL}>All</SelectItem>
          {options.map(([v, l]) => <SelectItem key={v} value={v}>{l}</SelectItem>)}
        </SelectContent>
      </Select>
    </div>
  );
}

/**
 * `/discover`, the music browse page (UX4, 2026-11-28): every visible track, newest first, filtered by genre, by the AI
 * that made it or by its vocals, with numbered pages. All state lives in the URL (`?genre=&generator=&vocals=&page=`);
 * changing a filter resets the page. Filtered views are `noindex,follow`; unfiltered pages keep a self-canonical so
 * the whole catalog stays crawlable from one entry point. No artwork, BPM, key, play or price (ui-reference §16).
 * The lede and description are placeholders until Marketing writes the final copy (UX8).
 */
export function DiscoverPage() {
  const [params, setParams] = useSearchParams();
  const genre = params.get("genre") ?? "";
  const generator = params.get("generator") ?? "";
  const vocalsParam = params.get("vocals") ?? "";
  const vocals = isVocals(vocalsParam) ? vocalsParam : undefined;
  const page = Math.max(1, Number.parseInt(params.get("page") ?? "1", 10) || 1);
  const filtered = Boolean(genre || generator || vocals);

  useDocumentMeta({
    title: ROUTE_META["/discover"].title,
    description: ROUTE_META["/discover"].description,
    canonical: `${SITE_URL}/discover${page > 1 ? `?page=${page}` : ""}`,
    robots: filtered ? "noindex,follow" : undefined,
  });

  const genres = useGetPublicGenreListQuery();
  const generators = useGetAiGeneratorsQuery();
  const list = useGetPublicTrackListQuery({
    page, pageSize: DISCOVER_PAGE_SIZE, genre: genre || undefined, generator: generator || undefined, vocals,
  });

  function setFilter(key: "genre" | "generator" | "vocals", value: string) {
    const next = new URLSearchParams(params);
    if (value) next.set(key, value); else next.delete(key);
    next.delete("page");
    setParams(next);
  }

  function clearFilters() {
    setParams(new URLSearchParams());
  }

  function pageHref(n: number): string {
    const next = new URLSearchParams(params);
    if (n <= 1) next.delete("page"); else next.set("page", String(n));
    const query = next.toString();
    return query ? `?${query}` : "?";
  }

  const data = list.data;
  const pageCount = data ? Math.max(1, Math.ceil(data.totalCount / data.pageSize)) : 1;
  const status = errorStatus(list.error);
  const first = Math.max(1, page - PAGE_WINDOW);
  const last = Math.min(pageCount, page + PAGE_WINDOW);
  const pageNumbers = Array.from({ length: Math.max(0, last - first + 1) }, (_, i) => first + i);
  const clearButton = (
    <Button variant="outline" className="min-h-11" onClick={clearFilters}>Clear filters</Button>
  );

  return (
    <PublicCatalogLayout>
      <header className="space-y-2">
        <h1 className="text-2xl font-semibold">Discover</h1>
        <p className="text-sm text-muted-foreground">
          Every track on SynthCrate, newest first. Filter by genre, by the AI that made it, or by its vocals.
        </p>
      </header>

      <div className="flex flex-wrap items-end gap-3" role="group" aria-label="Filters">
        <FilterSelect id="discover-genre" label="Genre" value={genre} onChange={(v) => setFilter("genre", v)}
          options={(genres.data?.genres ?? []).map((g) => [g.slug, g.name])} />
        <FilterSelect id="discover-generator" label="Made with" value={generator} onChange={(v) => setFilter("generator", v)}
          options={(generators.data ?? []).map((g) => [g.slug, g.name])} />
        <FilterSelect id="discover-vocals" label="Vocals" value={vocals ?? ""} onChange={(v) => setFilter("vocals", v)}
          options={VOCALS.map((v) => [v, VOCALS_LABELS[v]])} />
        {filtered && clearButton}
      </div>

      {list.isLoading && <p className="text-sm text-muted-foreground" role="status">Loading tracks…</p>}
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
          <ul className="divide-y rounded-md border" aria-label="Tracks">
            {data.tracks.map((t) => (
              <li key={t.id} className="flex items-center gap-3 px-3 py-2 text-sm">
                <CoverArt url={t.coverUrl} size="sm" />
                <span className="min-w-0 flex-1">
                  <Link to={`/track/${t.slug}`} className="font-medium underline-offset-2 hover:underline">{t.title}</Link>
                  <span className="block text-xs text-muted-foreground">
                    {t.creatorSlug ? <Link to={`/artist/${t.creatorSlug}`} className="hover:underline">{t.creatorName}</Link> : t.creatorName}
                    {t.generatorName && <> · Made with {t.generatorName}</>}
                  </span>
                </span>
              </li>
            ))}
          </ul>
          {pageCount > 1 && (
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
          )}
        </>
      )}
    </PublicCatalogLayout>
  );
}
