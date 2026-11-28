# Long-term public-site rendering (F11)

**Owner:** Phi · **Status:** interim in place (risk-areas P6, 2026-11-28)

## Question
How should public catalogue pages (tracks, releases, creators, genres, charts) be rendered for search engines and link
previews at catalogue scale?

## Today (interim)
- The SPA renders every page in the browser.
- nginx sends named crawlers and link-preview bots on `/track|release|artist|genre|charts/:slug` to an API-rendered
  HTML shell. The shell is built from the **same SEO payload** the SPA's head uses (`docs/claude/seo.md`), so
  title, canonical, robots, Open Graph and JSON-LD are identical by construction and tested.
- Payloads are cached in Redis for 10 minutes; takedowns clear them.

## The risk
Google calls dynamic rendering (detecting crawlers and serving them a separate version) **a workaround, not a
recommended solution**, and warns that serving different content to crawlers and users can be cloaking
([Google](https://developers.google.com/search/docs/guides/dynamic-rendering)).
- The shell carries the head and a short body (heading, description, links), not the full page.
- The equivalence holds for the head, not the body.
- Bot detection by user-agent misses crawlers not on the list.
- Every crawler hit renders per request once the cache is cold.

## Options
| Option | SEO | Cost |
|---|---|---|
| Keep the interim | Works; flagged risk; thin bodies for crawlers | None now; grows with catalogue and crawl rate |
| Server-side rendering of the public routes (a React SSR framework for `/track`, `/release`, `/artist`, `/genre`, `/charts`), SPA kept for the app | Full HTML for everyone; no crawler detection | A second build target; the public pages move to the SSR framework; RTK Query data-loading reshaped for the server; hosting change (Node runtime) |
| Static generation plus incremental revalidation for public pages | Full HTML, cheap to serve | Rebuild pipeline driven by catalogue events (publish, takedown, P5.4 propagation hooks already exist) |
| Separate server-rendered public site (like Beatport and Bandcamp) | Best control | Two front ends to maintain |

## Recommendation
SSR (or static generation with on-demand revalidation) for the five public route families only, behind the same API
and the same SEO payload, keeping the SPA for signed-in surfaces. The P6 payload and the `CatalogCacheKeys`
invalidation already give the data and the purge hooks this needs. Decide before the catalogue passes the point where
crawl budget and cache misses matter (track count and crawl rate to be watched in Search Console).
