import { Link, useParams } from "react-router-dom";
import { Music, UserRound } from "lucide-react";
import { CrateSleeve } from "./CrateSleeve";
import { PublicCatalogLayout } from "./PublicCatalogLayout";
import { SeoHead } from "@/features/seo/SeoHead";
import { useGetPublicCreatorQuery } from "@/features/tracks/tracksApi";
import { ImageWithFallback } from "@/shared/components/ImageWithFallback";
import { TrackList } from "@/features/tracks/components/catalog/TrackList";
import { COLUMNS_WITHOUT_PARTS } from "@/features/tracks/components/catalog/trackListContext";
import { TrackRow } from "@/features/tracks/components/catalog/TrackRow";
import { ShowMoreText } from "@/shared/components/ShowMoreText";
import { ResourceEmptyState } from "@/shared/components/ResourceEmptyState";
import { VerifiedSocialBadge } from "@/shared/components/VerifiedSocialBadge";
import { Button } from "@/shared/components/ui/button";
import { SOCIAL_LINK_ICON, SOCIAL_PLATFORM_LABEL } from "@/shared/utils/socialPlatforms";

function errorStatus(error: unknown): number | undefined {
  return typeof error === "object" && error !== null && "status" in error && typeof error.status === "number" ? error.status : undefined;
}

/**
 * The public music creator page at `/artist/:slug` (UX3, 2026-11-28; header image since D16): photo, name, bio, linked social accounts, the
 * creator's visible tracks (newest first) and releases. No view counting, reviews, portfolio or profile nudges: those
 * belonged to the template's portfolio page, whose backend stays in place unused by this page.
 */
export function PublicCreatorPage() {
  const { slug = "" } = useParams<{ slug: string }>();
  const { data, isLoading, isError, error, refetch } = useGetPublicCreatorQuery(slug, { skip: !slug });
  const status = errorStatus(error);

  return (
    <PublicCatalogLayout>
      <SeoHead type="creator" slug={slug} />
      {isLoading && <p className="text-sm text-muted-foreground" role="status">Loading the creator…</p>}
      {isError && (
        <div role="alert" className="space-y-2">
          <h1 className="font-display text-xl font-bold tracking-tight">{status === 404 ? "Creator not found" : "Something went wrong"}</h1>
          <p className="text-sm text-muted-foreground">
            {status === 404 ? "The page may have moved, or the creator's profile isn't public." : "The creator's page could not be loaded."}
          </p>
          {status !== 404 && <Button variant="outline" className="min-h-11" onClick={() => void refetch()}>Try again</Button>}
          <p><Link to="/charts/top-100" className="text-sm underline">Browse the charts</Link></p>
        </div>
      )}
      {data && (
        <article className="space-y-8">
          {/* D16 P5: the creator's header image, decorative. A broken image collapses (no broken icon, no empty box). */}
          {data.headerImageUrl && (
            <ImageWithFallback
              src={data.headerImageUrl}
              alt=""
              loading="eager"
              data-testid="creator-header-image"
              className="aspect-[4/1] w-full rounded-lg object-cover"
              fallbackClassName="hidden"
            />
          )}
          <header className="surface-plate flex flex-col gap-4 rounded-xl border border-transparent bg-card p-4 page-md:flex-row page-md:items-start page-md:p-5">
            {data.profileImageUrl ? (
              <ImageWithFallback
                src={data.profileImageUrl}
                alt={data.name}
                className="h-24 w-24 shrink-0 rounded-full object-cover"
                fallbackClassName="h-24 w-24 shrink-0 rounded-full"
              />
            ) : (
              <div className="flex h-24 w-24 shrink-0 items-center justify-center rounded-full bg-muted text-muted-foreground" aria-hidden="true">
                <UserRound className="h-10 w-10" />
              </div>
            )}
            <div className="min-w-0 space-y-3">
              <h1 className="font-display break-words text-4xl font-bold tracking-tight">{data.name}</h1>
              {data.bio && <ShowMoreText text={data.bio} className="text-sm text-muted-foreground" />}
              {data.socialLinks.length > 0 && (
                <ul className="flex flex-wrap gap-x-4" aria-label="Social accounts">
                  {data.socialLinks.map((link) => {
                    const Icon = SOCIAL_LINK_ICON;
                    const label = SOCIAL_PLATFORM_LABEL[link.platform] ?? link.platform;
                    return (
                      <li key={link.platform}>
                        <a
                          href={link.profileUrl}
                          target="_blank"
                          rel="noopener noreferrer"
                          className="flex min-h-11 flex-wrap items-center gap-x-2 text-sm text-muted-foreground transition-colors hover:text-foreground"
                        >
                          <Icon className="h-4 w-4 shrink-0" aria-hidden="true" />
                          <span className="font-medium">{label}</span>
                          @{link.handle}
                          {link.isVerified && <VerifiedSocialBadge platform={label} />}
                        </a>
                      </li>
                    );
                  })}
                </ul>
              )}
            </div>
          </header>

          <section aria-labelledby="creator-tracks" className="space-y-3">
            <h2 id="creator-tracks" className="font-display text-2xl font-bold tracking-tight">Tracks</h2>
            {data.tracks.length === 0 ? (
              <ResourceEmptyState icon={<Music className="h-10 w-10" />} heading="No tracks yet" body={`${data.name} hasn't published any tracks yet.`} />
            ) : (
              <TrackList label={`Tracks by ${data.name}`} variant="table" columns={COLUMNS_WITHOUT_PARTS} tracks={data.tracks}>
                {data.tracks.map((t) => <TrackRow key={t.id} track={t} showCreator={false} />)}
              </TrackList>
            )}
          </section>

          {data.releases.length > 0 && (
            <section aria-labelledby="creator-releases" className="space-y-3">
              <h2 id="creator-releases" className="font-display text-2xl font-bold tracking-tight">Releases</h2>
              {/* D64: a crate of sleeves, standing still: every release is on the page, nothing scrolls sideways. */}
              <ul className="surface-well grid grid-cols-2 gap-x-4 gap-y-6 rounded-xl p-4 page-sm:grid-cols-3 page-md:grid-cols-4" aria-label={`Releases by ${data.name}`}>
                {data.releases.map((r) => (
                  <li key={r.id} className="relative min-w-0 rounded-md focus-within:ring-2 focus-within:ring-ring">
                    <CrateSleeve coverUrl={r.coverUrl} placeholderKey={r.slug} />
                    <Link to={`/release/${r.slug}`}
                      className="mt-2 block truncate text-sm font-semibold leading-5 underline-offset-2 after:absolute after:inset-0 after:content-[''] hover:underline focus-visible:outline-hidden">
                      {r.title}
                    </Link>
                    <span className="block text-xs leading-6 tabular-nums text-muted-foreground">
                      {r.publishedAt && <>{new Date(r.publishedAt).getFullYear()} · </>}
                      {r.trackCount === 1 ? "1 track" : `${r.trackCount} tracks`}
                    </span>
                  </li>
                ))}
              </ul>
            </section>
          )}
        </article>
      )}
    </PublicCatalogLayout>
  );
}
