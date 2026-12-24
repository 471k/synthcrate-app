import { Link, useParams, useSearchParams } from "react-router-dom";
import { Disc3, Music } from "lucide-react";
import { PublicCatalogLayout } from "@/features/public/components/PublicCatalogLayout";
import { ResourceEmptyState } from "@/shared/components/ResourceEmptyState";
import { Button } from "@/shared/components/ui/button";
import { Label } from "@/shared/components/ui/label";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/shared/components/ui/select";
import { cn } from "@/shared/utils/cn";
import { SeoHead } from "@/features/seo/SeoHead";
import { useAppSelector } from "@/app/hooks";
import { selectTrackStatus } from "@/features/player/playerSlice";
import { RecordArt } from "@/shared/components/RecordArt";
import { TrackList } from "./catalog/TrackList";
import { TrackRow } from "./catalog/TrackRow";
import { apiErrorMessage, useGetPublicGenreQuery, useGetPublicReleaseQuery } from "../tracksApi";
import type { PublicRelease } from "../tracks.types";

/** Radix Select items cannot have an empty value, so "All" uses this sentinel and maps to "no sub-genre". */
const ALL_SUB_GENRES = "__all__";

function errorStatus(error: unknown): number | undefined {
  return typeof error === "object" && error !== null && "status" in error && typeof error.status === "number" ? error.status : undefined;
}

/** The release's cover as a record (D64), whose rings turn while any of its tracks plays. */
function ReleaseRecord({ release }: { release: PublicRelease }) {
  const playing = useAppSelector((s) => release.tracks.some((t) => selectTrackStatus(s, t.id) === "playing"));
  return (
    <RecordArt coverUrl={release.coverUrl} releaseTitle={release.title} placeholderKey={release.slug} playing={playing} priority
      className="mx-auto max-w-80 shrink-0 page-md:mx-0 page-md:w-80" />
  );
}

/** A public release page (risk-areas P6): its tracks, with the SEO head from the shared payload. */
export function PublicReleasePage() {
  const { slug = "" } = useParams<{ slug: string }>();
  const { data, isLoading, isError, error, refetch } = useGetPublicReleaseQuery(slug);
  const status = errorStatus(error);
  // D19 DL5: a 410 is either a moderation takedown or the creator's own delete; the server's message says which.
  const deletedByCreator = status === 410 && apiErrorMessage(error, "").includes("deleted by its creator");

  return (
    <PublicCatalogLayout>
      <SeoHead type="release" slug={slug} />
      {isLoading && <p className="text-sm text-muted-foreground" role="status">Loading the release…</p>}
      {isError && (
        <div role="alert" className="space-y-2">
          <h1 className="font-display text-xl font-bold tracking-tight">{deletedByCreator ? "This release was deleted" : status === 410 ? "This release was removed" : status === 404 ? "Release not found" : "Something went wrong"}</h1>
          <p className="text-sm text-muted-foreground">
            {deletedByCreator ? "Its creator deleted it, so it's no longer available." : status === 410 ? "It was taken down and is no longer available." : status === 404 ? "It may have been unpublished, or the link is wrong." : "The release could not be loaded."}
          </p>
          {status !== 404 && status !== 410 && <Button variant="outline" className="min-h-11" onClick={() => void refetch()}>Try again</Button>}
          <p><Link to="/charts/top-100" className="text-sm underline">Browse the charts</Link></p>
        </div>
      )}
      {data && (
        <article className="space-y-4">
          {/* D18: the cover above the title on small screens, beside it from the md breakpoint. */}
          <header className="flex flex-col gap-6 pb-2 page-md:flex-row page-md:items-center">
            <ReleaseRecord release={data} />
            <div className="min-w-0 space-y-1">
              <h1 className="font-display break-words text-4xl font-bold tracking-tight">{data.title}</h1>
              <p className="text-sm text-muted-foreground">
                by {data.creatorSlug ? <Link to={`/artist/${data.creatorSlug}`} className="underline">{data.creatorName}</Link> : data.creatorName}
                {data.publishedAt && <> · {new Date(data.publishedAt).getFullYear()}</>}
              </p>
            </div>
          </header>
          {data.tracks.length === 0 ? (
            <ResourceEmptyState icon={<Disc3 className="h-10 w-10" />} heading="No tracks available" body="None of this release's tracks are public right now." />
          ) : (
            // The release's tracks have no cover, creator, date or genre of their own: number, title, the row tag
            // ("Fully AI" / "AI-assisted", PD100: the payload carries `aiClassification` since D49) and length.
            <TrackList label="Tracks" variant="table" columns={["parts", "length"]} ordered tracks={data.tracks}
              queueExtra={{ creatorName: data.creatorName, creatorSlug: data.creatorSlug, coverUrl: data.coverUrl }}>
              {data.tracks.map((t, i) => (
                <TrackRow key={t.id} track={t} showCover={false} showCreator={false}
                  leading={<span className="w-6 shrink-0 text-right text-sm tabular-nums text-muted-foreground">{i + 1}</span>} />
              ))}
            </TrackList>
          )}
        </article>
      )}
    </PublicCatalogLayout>
  );
}

/** A public genre page (risk-areas P6): the genre's latest tracks and a link to its chart. */
export function GenrePage() {
  const { slug = "" } = useParams<{ slug: string }>();
  const [params, setParams] = useSearchParams();
  // D50 GS5: `?sub=<slug>` narrows the list to one of the genre's sub-genres. The chart stays the genre's.
  const sub = params.get("sub") ?? "";
  const { data, isLoading, isError, error, refetch } = useGetPublicGenreQuery({ slug, sub: sub || undefined });
  const status = errorStatus(error);
  // 422: the sub-genre in the address isn't one of this genre's.
  const wrongSubGenre = status === 422 && sub !== "";

  // Offered: the sub-genres that have visible tracks, and the one in the address so the select can show it.
  const subGenres = (data?.subGenres ?? []).filter((s) => s.visibleTrackCount > 0 || s.slug === sub);
  const current = subGenres.find((s) => s.slug === sub) ?? null;

  function setSub(value: string) {
    const next = new URLSearchParams(params);
    if (value) next.set("sub", value);
    else next.delete("sub");
    setParams(next);
  }

  return (
    <PublicCatalogLayout>
      {/* A narrowed view is a filtered view of the genre page: followed, not indexed (as Discover's filtered views). */}
      <SeoHead type="genre" slug={slug} robots={sub ? "noindex,follow" : undefined} />
      {isLoading && <p className="text-sm text-muted-foreground" role="status">Loading the genre…</p>}
      {isError && (
        <div role="alert" className="space-y-2">
          <h1 className="font-display text-xl font-bold tracking-tight">{status === 404 ? "Genre not found" : wrongSubGenre ? "Sub-genre not found" : "Something went wrong"}</h1>
          {wrongSubGenre && <p className="text-sm text-muted-foreground">{apiErrorMessage(error, "That sub-genre isn't part of this genre.")}</p>}
          {wrongSubGenre && <p><Link to={`/genre/${encodeURIComponent(slug)}`} className="text-sm underline">Show the whole genre</Link></p>}
          {status !== 404 && !wrongSubGenre && <Button variant="outline" className="min-h-11" onClick={() => void refetch()}>Try again</Button>}
          <p><Link to="/charts/top-100" className="text-sm underline">Browse the charts</Link></p>
        </div>
      )}
      {data && !isError && (
        <section className="space-y-4" aria-labelledby="genre-heading">
          <header className="space-y-1">
            <h1 id="genre-heading" className="font-display break-words text-4xl font-bold tracking-tight">{data.name}</h1>
            <p className="text-sm">
              <Link to={`/charts/genre-top-100?genre=${encodeURIComponent(data.slug)}`} className="underline">This week&apos;s {data.name} Top 100</Link>
            </p>
          </header>
          {subGenres.length > 0 && (
            <div className="w-full max-w-xs space-y-1">
              <Label htmlFor="genre-sub-genre" className="leading-5">Sub-genre</Label>
              <Select value={current ? current.slug : ALL_SUB_GENRES} onValueChange={(v) => setSub(v === ALL_SUB_GENRES ? "" : v)}>
                <SelectTrigger id="genre-sub-genre" data-active={current ? "true" : undefined}
                  className={cn("min-h-11", current && "border-primary font-medium")}>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value={ALL_SUB_GENRES}>All</SelectItem>
                  {subGenres.map((s) => <SelectItem key={s.slug} value={s.slug}>{s.name}</SelectItem>)}
                </SelectContent>
              </Select>
            </div>
          )}
          {data.tracks.length === 0 ? (
            <ResourceEmptyState icon={<Music className="h-10 w-10" />} heading="No tracks yet"
              body={`Nothing has been published in ${current ? current.name : data.name} yet.`}
              action={current
                ? <Button variant="outline" className="min-h-11" onClick={() => setSub("")}>Show all {data.name} tracks</Button>
                : undefined} />
          ) : (
            // Every row is in this genre, so there is no genre column (D24, Code).
            <TrackList label={`Latest ${current ? current.name : data.name} tracks`} variant="table" columns={["parts", "released", "length"]} tracks={data.tracks}>
              {data.tracks.map((t) => <TrackRow key={t.id} track={t} />)}
            </TrackList>
          )}
        </section>
      )}
    </PublicCatalogLayout>
  );
}
