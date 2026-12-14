# Run report: catalog search (D53 Part C, 2026-12-09)

> **Landed in D54** (2026-12-14) on this same branch, with the slow axe test split (PD120) and nginx's logs without
> IPs or queries (PD121, PD124, PD125): `run-report-land-search-2026-12-10.md`. The STOP and the nginx question below
> are the state on 2026-12-09.

Prompt: `docs/claude/overnight-prompt-remaining-audit-work-2026-12-09.md` (Desktop's D53), Part C. Run by Claude Code,
autonomously, on 2026-12-09 from about 15:40 (Europe/Paris). Decisions: PD85 carried out, DS1–DS8 (Desktop spec),
D53-C9 to D53-C14 (Code). GitHub: PD119.

This report is in the branch's records commit, so it is written before the pull request exists. The PR number, the
checks and the merge commit are in `claude-shared\handoffs\code-instructions-desktop-2026-12-09.md`.

**STOP (PD65), not pushed.** DS1–DS8 are built as written and every suite is green except one Playwright test outside
this part: `account-actions.spec.ts:300` ("the Account page and the action pages pass axe at 1280 and 360"), the
flake recorded in Part A's report. It failed in the full run on `e20eb04` (with `:134` in light, which passed on the
rerun) and again, dark only, in PD65's one full Playwright rerun (325 passed, 1 failed). Alone it took 29–31 s against
its 30 s timeout on this branch and 23–30 s on `main` (`bc7adbe`), where it also timed out twice in light: the test is
too close to its timeout on this machine this evening, not broken by this part. PD65 allows one rerun, so Part C stops:
the branch stays local and unpushed, finished, for Phi to land (see §5). DS1–DS8 are built as written. One migration (`AddCatalogSearchIndexes`, FULLTEXT DDL only, SQL below), no
new package, no CSP or nginx change. One new anonymous endpoint with its AllowAnonymous Exceptions row in the same
commit.

## 0. Baseline

Branch `feat/catalog-search-2026-12-09`. It was started on top of Part B's branch (the search page uses Part B's
`placeholderKey`) while Part B's checks ran, and rebased onto `bc7adbe` (Part B's merge commit) before anything was
pushed. Baseline: Part B's numbers, 2385 / 649 / 1885 / 320 / 15, lint 0 / 7, entry 299.1 KB of 325 KB.

## 1. What was built

| # | Change | Commit |
|---|---|---|
| C1 + C2 | `CatalogSearchTerms` (operators stripped, `+word*` for words of 3+ characters that aren't InnoDB stopwords, at most 8; escaped prefix LIKE otherwise), `ICatalogTextMatch` (Application) and `CatalogTextMatch` (Infrastructure, `EF.Functions.Match` in boolean mode), `SearchCatalogQuery` with its handler and validator, contract `CatalogSearchResponse`, endpoint `GET /api/v1/search` (anonymous, `public-read`), migration `AddCatalogSearchIndexes`, the AllowAnonymous Exceptions row | `10ff93c` |
| C3 | `/search` (`SearchPage.tsx`), RTK Query `searchCatalog`, the header's search box from page-lg and 44 px link below it (`data-tour="public-search"`), the route (lazy) and its SEO classification | `034bf7e` |
| Help | Article `catalog-search`, manual `#catalog-search`, listener tour step | `e96a69a` |
| DS6 | Tracks in three tiers: title, then creator name, then genre / sub-genre / generator name (per word); the `public-read` 429 test; `backend.md` "Catalog search" | `96d2bb0` |
| DS8 | The header box labelled "Search", focus on the empty page, "View all", Help's ranking sentence, `test:csp` visits `/search` | `170aae1` |
| Header fit | D53-C14: the public header stays inline at 320 px and inside 390 px at 200 % text with the search link; the leakage test covers taken-down tracks, soft-deleted releases and creators, and slug-less creators | `e20eb04` |

The prompt named three commits; this part has six. The fourth and fifth close gaps found against the spec on a final
read (DS6's creator tier, DS8's labels); the sixth fixes the header fit the first full suite caught (six
`public-page-breakpoints` failures, three tests in both themes, all caused by the new link). The records commit follows.

### Migration SQL (reviewed: three FULLTEXT indexes, nothing else)

```sql
CREATE FULLTEXT INDEX `ftx_tracks_title` ON `tracks` (`Title`);
CREATE FULLTEXT INDEX `ftx_releases_title` ON `releases` (`Title`);
CREATE FULLTEXT INDEX `ftx_artists_name` ON `artists` (`FirstName`, `LastName`);
```

`Down` drops the three. The first FULLTEXT index on an InnoDB table adds the hidden `FTS_DOC_ID` column and rebuilds
the table; with today's row counts that is seconds, but it takes a lock on a large table (known gaps).

### Measurements (Playwright, mocked API, both themes, 2026-12-09)

| What | Result |
|---|---|
| Header at 1100 and 1280 with the search box | 57 px, not folded, box 44 px tall, no sideways scroll |
| Header at 320, 390, 800 and 1099 | the magnifying-glass link 44 × 44 px, the box hidden, no sideways scroll |
| Header at 320 and 360, signed out, 100 % text | inline as D26 DP15 requires (the link first folded the row at 320: about 40 px short); fits after D53-C14. At 320, as before this run, "Sign in", "Sign up" and "For creators" wrap onto two lines inside their 44 px |
| Header at 420 after a resize from 390 | folded, no overflow (before the no-wrap rule: unfolded with a 1 px overflow) |
| Header at 390 with 200 % text | signed out folded; signed in not folded and inside the edge (the account menu was 1.9 px past it before D53-C14) |
| `/search` at 1100, 1280 and 390 | no sideways scroll; axe (WCAG 2.1 AA) clean, empty and with results, page 2 of one type |
| Discover density guards | unchanged (10 / 9 at 1280 × 900) |

## 2. Tests

| Item | Tests |
|---|---|
| C1 | Unit `CatalogSearchTermsTests` (29): operators, quotes and `@` stripped; stopwords and short words left out; LIKE escaping of `%`, `_` and `\`; 8 words at most; the words list for genre and generator names. Integration `CatalogSearchEndpointTests` (22): all three groups by title and name, five a group, prefix and case; operator- and quote-shaped texts (`+x - +`, `-x+`, `"x"`, `(x)~*@<>`, `the x`) find the same as the word, and a text of operators only is an empty result, not an error; short words use the escaped prefix LIKE; title, then creator, then generator and genre matches, a genre matching on any word; **leakage** — hidden, taken-down and soft-deleted tracks, draft and soft-deleted releases, suspended, soft-deleted and slug-less creators and creators with no visible track are neither listed nor counted, in All and in each type; the email is never searched; one type pages by 20 up to page 10 with `HasMore`, counts capped at 50 with `CountCapped`; 422s (no `q`, empty, one character, one character with spaces, an unknown type, page 0 and 11, 101 characters; the 101-character answer does not repeat the text); a log capture with the request log never holds the text; the endpoint's metadata (anonymous, `public-read`). `PublicReadRateLimitingTests`: 429 past the `public-read` limit |
| C3 | Vitest `SearchPage.test.tsx` (8): the two-character state sends nothing and focuses the box; `noindex,follow` and the canonical; All's three groups, "50+", "View all" only when there is more; tabs and `aria-current`; one type's pager (Previous, Next, none past page 10); no results with Discover; loading then error with Try again; a new search from the page's box keeps the type. `PublicPageHeader.test.tsx`: the box from page-lg and the 44 px link below it in one tour anchor; Enter opens `/search?q=` with the trimmed text, or the empty search page under two characters; on `/search` the box shows the text and the link is the current page; the link lists start with Search. `listenerTour.test.ts` and `seoRouteCoverage.test.ts` updated. Playwright `catalog-search.spec.ts` (3 × 2 themes): the measurements above. `test:csp`: `/search` runs under the enforced policy |

## 3. Help surfaces

- `helpContent.ts`: new article `catalog-search` (what is searched: track and release titles, creator names, genre and
  AI-tool names; prefix matching; two characters at least; the ranking); `discover-browse` and `catalog-home` list it as
  related.
- `frontend/public/user-manual/index.html`: the nav entry, the `#catalog-search` section, `discover-browse`'s Related.
- Listener tour: a step after Discover on `[data-tour="public-search"]`.

## 4. Suite on the branch

| Suite | Before (Part B) | After |
|---|---|---|
| Unit | 2385 | 2414 (+29) |
| Integration | 649 | 672 (+23) |
| Vitest | 1885 | 1897 (+12, 174 files) |
| Playwright | 320 | 326 (+6): 323 passed, 3 failed (`account-actions.spec.ts:300` light and dark, `:134` light); PD65 rerun 325 passed, 1 failed (`:300` dark) |
| `test:csp` | 15 | 16 (+1, `/search`) |
| Lint | 0 / 7 | 0 / 7, raw-palette ok |
| Entry chunk | 299.1 KB | 299.7 KB of 325 KB |

The first full run on `170aae1` caught six `public-page-breakpoints` failures (three tests, both themes), all caused by
the search link; fixed in `e20eb04` (D53-C14). The numbers above are the second full run, on `e20eb04`.

## 5. Open items

- **To land this part (needs Phi):** the branch `feat/catalog-search-2026-12-09` is local only, at the records commit,
  rebased on `bc7adbe`. Either a go-ahead to push and merge it on the 7 checks as it is (CI has run
  `account-actions.spec.ts:300` green on every PR so far), or first a change to that test: one 30 s test runs axe 16 times (the Account page, three action pages before and after the link, and the
  delete dialog, at 1280 and 360); splitting it per width or giving it `test.setTimeout(60_000)` would take it off the
  edge.

- **Question for Phi (DS7):** nginx's default access log records the query string, so `/api/v1/search?q=…` reaches
  nginx's log with the search text. The app's own logs never hold it (tested). Dropping it means a `log_format` without
  `$args` for that location in `nginx.conf`, which this run was not allowed to touch. Recommendation: a later run
  changes the format before production traffic.
- The CSP and nginx are unchanged: `/search`'s `noindex,follow` comes from the page's own meta (D53-C13).

## 6. Known gaps

- Words under three characters and InnoDB stopwords can't be found through the index; a text made only of them uses a
  prefix LIKE on the whole text (D53-C10).
- Each group runs a bounded count query (at most 51 rows) besides its page: two queries a group, three tiers for tracks.
  Fine at today's size; a search engine would replace it (PD85's "swappable later").
- The genre and generator names are read into memory on each track search (two small tables, D53-C12).
- The first FULLTEXT index on a table rebuilds it (see the migration).
- The search page has no typeahead; results open on Enter (as Beatport's results page does).

## 7. Verify locally

```bash
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.UnitTests -c Release --no-build --filter "FullyQualifiedName~CatalogSearch"
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build --filter "FullyQualifiedName~CatalogSearch|FullyQualifiedName~PublicReadRateLimiting"   # Docker running
dotnet ef migrations script AddGenreIsActiveSubGenreAndSeed AddCatalogSearchIndexes --project SynthCrate.Infrastructure --startup-project SynthCrate.API
cd frontend
node node_modules/vitest/vitest.mjs run src/features/public src/features/help
PLAYWRIGHT_PORT=5098 node node_modules/@playwright/test/cli.js test e2e/catalog-search.spec.ts
node node_modules/@playwright/test/cli.js test --config playwright.csp.config.ts
```
