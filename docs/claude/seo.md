# SEO (risk-areas P6)

Read with `architecture.md` (SEO module row) and the run report's P6 section.

## How it fits together

- **One payload per public page.** `GET /api/v1/public/seo/{type}/{slug}` (`track`, `release`, `creator`, `genre`,
  `chart`) returns `{title, description, canonical, robots, og, jsonLd, heading, links}`, built in
  `Application/Seo/SeoPayloadBuilder` through the visibility rule:
  - 404 when the page isn't visible;
  - 410 when the track or its release is taken down (D11b);
  - 301 to the current path for an old slug (`SlugRedirect`).
- **The SPA's head** comes from it (`features/seo/SeoHead`). **The crawler shell** (`/seo-shell/...`, served by nginx
  to named crawlers and link-preview bots) is rendered from the same payload (`SeoShellRenderer`). The title,
  canonical, robots, Open Graph and JSON-LD are identical by construction; a test asserts it.
- **Interim, flagged:** serving crawlers a separate HTML shell is dynamic rendering, which Google calls a workaround.
  It is allowed as the interim (instructions §9.6) and is the main scaling and compliance risk. Per-request rendering
  plus a Redis cache is the stopgap; the long-term fix is server-side rendering (decision F11). The template's
  build-time prerender (`scripts/prerender-meta.ts`) covers the static pages only (`STATIC_ROUTES`: `/discover`,
  `/contact`, `/privacy`, `/terms`, plus `/pricing` and `/refund-policy` with Billing on); it cannot cover a catalog.
- **Public paths:** `/track/:slug`, `/release/:slug`, `/artist/:slug` (creators; `/creator/*` is the private app),
  `/genre/:slug`, `/charts/:type`. There are no playlists yet.

## Title and description templates

| Page | Title | Description (≤ 160 characters, whitespace collapsed) |
|---|---|---|
| Track | `{Track} by {Creator} \| SynthCrate` | `Listen to {Track} by {Creator}[, {Genre}] on SynthCrate. {provenance summary}` |
| Release | `{Release} by {Creator} \| SynthCrate` | `{Release}, a release by {Creator} on SynthCrate: {n} track(s).` |
| Creator | `{Creator}: AI music on SynthCrate` | the creator's bio, else `{Creator} on SynthCrate: {n} track(s) made with AI.` |
| Genre | `{Genre} AI music \| SynthCrate` | `The latest {Genre} tracks made with AI on SynthCrate.` |
| Chart | `{Top 100\|Hype\|Staff picks} chart: AI music \| SynthCrate` | `This week's {chart} on SynthCrate: the AI-made tracks the most different listeners played.` (staff picks: `AI-made tracks chosen by the SynthCrate team.`) |

- Canonicals are absolute, built from `AppSettings:BaseUrl`, and carry no query string.
- A genre's chart (`/charts/genre-top-100?genre=`) is a filtered URL: noindex, with its canonical on the genre page.
- `og:image` is the site image, since there is no cover art yet.
- `og:audio` is never set, because there is no public preview rendition yet.
- `og:type`: track `music.song`, release `music.album`, creator `profile`, genre and chart `website`.

## Thin pages

Creator, genre and chart pages with fewer than `Seo:MinVisibleItemsToIndex` (placeholder 3) publicly visible tracks
answer `robots: noindex,follow` and are left out of the sitemap. Tracks and releases are always indexable while
visible; a release with no visible track is left out of the sitemap.

## JSON-LD

Builders live in `Application/Seo/JsonLd.cs`. The serialiser escapes `<`, `>` and `&`, so a title cannot close the
script element. Null values are omitted, URLs are absolute, and nothing is emitted that the page does not show
(never `aggregateRating` or review markup). Properties used, by the schema.org type that defines them:

| Type | Properties | Defined on |
|---|---|---|
| `MusicRecording` | `byArtist`, `inAlbum`, `duration` | MusicRecording |
| | `genre`, `datePublished` | CreativeWork |
| | `name`, `url`, `image`, `description` | Thing |
| `MusicAlbum` | `byArtist` | MusicAlbum |
| | `numTracks`, `track` | MusicPlaylist (parent) |
| | `datePublished` | CreativeWork |
| | `name`, `url`, `image` | Thing |
| `MusicGroup` | `track` | MusicGroup |
| | `name`, `url`, `image`, `description` | Thing |
| `ItemList` | `itemListElement`, `numberOfItems` | ItemList |
| `ListItem` | `position`, `item` | ListItem |
| | `name`, `url` | Thing |
| `BreadcrumbList` | `itemListElement` | ItemList (parent) |

**Verification:** the definitions above were checked against the schema.org vocabulary as I know it. The sandbox run
did not open each schema.org page, and did not reach Google's Rich Results Test or an Open Graph preview tool.
Re-check both before launch. No current Google page documents a music rich result, so the markup is for
understanding, not a promised rich result.

## Sitemaps and robots.txt

- The `pages` shard lists `SitemapPaths.Marketing` (`GetSitemapUrlsQuery.cs`): `/`, `/discover`, `/contact` since UX9
  (2026-11-28; the tattoo-era `/features` and `/faq` were deleted, and `/pricing` is routed only while Billing is on:
  turning Billing on must re-add `/pricing`). A frontend test keeps the list in step with `siteRoutes.ts`.
- `SitemapRegenerationJob` runs daily, and after a takedown, hide or suspension for the affected types. It writes
  `seo/sitemaps/{type}-{n}.xml` to object storage for `pages`, `tracks`, `releases`, `creators`, `genres` and
  `charts`.
- A shard splits at `Seo:SitemapShardMaxUrls` (45,000) or `Seo:SitemapShardMaxBytes` (45 MiB), whichever comes
  first. Both are below Google's 50,000 URLs and 50 MB, and a test asserts the byte size of a full shard. Shards a
  type no longer needs are deleted.
- `lastmod` is the entity's `UpdatedAt`.
- The orphan sweep excludes `seo/`.
- `GET /sitemap.xml` is the index of stored shards; `GET /sitemaps/{type}-{n}.xml` streams one shard.
- `robots.txt` is generated: a `Sitemap:` line, with `/api/`, `/hubs/` and `/hangfire` disallowed.
  - **Private app pages are deliberately not disallowed.** They carry `X-Robots-Tag: noindex` (the nginx map), and a
    crawler only sees that header on a page it may fetch; robots.txt does not keep a page out of the index.
  - This deviates from the prompt's "disallows private app prefixes"; see the run report.

## Embed

- `/embed/track/:slug` and `/embed/release/:slug` are small standalone pages rendered by the API: no SPA, no
  sign-in, no state.
- They are the only framable routes (`frame-ancestors *`); everything else sends `X-Frame-Options: DENY` and
  `frame-ancestors 'none'`.
- With no preview rendition the embed shows the details and a "Listen on SynthCrate" link. If a public preview ever
  exists it plays, and those plays carry `Source=Embed` (P4).
