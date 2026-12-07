import { Link, useParams } from "react-router-dom";
import { Disc3, Music } from "lucide-react";
import { PublicCatalogLayout } from "@/features/public/components/PublicCatalogLayout";
import { ResourceEmptyState } from "@/shared/components/ResourceEmptyState";
import { Button } from "@/shared/components/ui/button";
import { SeoHead } from "@/features/seo/SeoHead";
import { CoverArt } from "@/shared/components/CoverArt";
import { TrackList } from "./catalog/TrackList";
import { TrackRow } from "./catalog/TrackRow";
import { apiErrorMessage, useGetPublicGenreQuery, useGetPublicReleaseQuery } from "../tracksApi";

function errorStatus(error: unknown): number | undefined {
  return typeof error === "object" && error !== null && "status" in error && typeof error.status === "number" ? error.status : undefined;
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
          <h1 className="text-xl font-semibold">{deletedByCreator ? "This release was deleted" : status === 410 ? "This release was removed" : status === 404 ? "Release not found" : "Something went wrong"}</h1>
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
          <header className="flex flex-col gap-4 page-md:flex-row page-md:items-end">
            <CoverArt url={data.coverUrl} size="lg" releaseTitle={data.title} loading="eager" className="page-md:w-64" />
            <div className="min-w-0 space-y-1">
              <h1 className="break-words text-2xl font-semibold">{data.title}</h1>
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
            <TrackList label="Tracks" variant="table" columns={["length"]} ordered>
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
  const { data, isLoading, isError, error, refetch } = useGetPublicGenreQuery(slug);
  const status = errorStatus(error);

  return (
    <PublicCatalogLayout>
      <SeoHead type="genre" slug={slug} />
      {isLoading && <p className="text-sm text-muted-foreground" role="status">Loading the genre…</p>}
      {isError && (
        <div role="alert" className="space-y-2">
          <h1 className="text-xl font-semibold">{status === 404 ? "Genre not found" : "Something went wrong"}</h1>
          {status !== 404 && <Button variant="outline" className="min-h-11" onClick={() => void refetch()}>Try again</Button>}
          <p><Link to="/charts/top-100" className="text-sm underline">Browse the charts</Link></p>
        </div>
      )}
      {data && (
        <section className="space-y-4" aria-labelledby="genre-heading">
          <header className="space-y-1">
            <h1 id="genre-heading" className="text-2xl font-semibold">{data.name}</h1>
            <p className="text-sm">
              <Link to={`/charts/genre-top-100?genre=${encodeURIComponent(data.slug)}`} className="underline">This week&apos;s {data.name} Top 100</Link>
            </p>
          </header>
          {data.tracks.length === 0 ? (
            <ResourceEmptyState icon={<Music className="h-10 w-10" />} heading="No tracks yet" body={`Nothing has been published in ${data.name} yet.`} />
          ) : (
            // Every row is in this genre, so there is no genre column (D24, Code).
            <TrackList label={`Latest ${data.name} tracks`} variant="table" columns={["released", "length"]}>
              {data.tracks.map((t) => <TrackRow key={t.id} track={t} />)}
            </TrackList>
          )}
        </section>
      )}
    </PublicCatalogLayout>
  );
}
