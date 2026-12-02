# Run report: D22, push and merge D18 → D19 → D20 (2026-12-01)

Prompt: `claude-shared\handoffs\desktop-prompt-merge-d18-d20-2026-12-01.md` (decision PD36). Fully autonomous run.
GitHub go-ahead (PD36): push, PR and merge on green for `feat/release-covers-cropper`, `feat/catalog-delete` and
`feat/csp-report-only` only. Merges, no rebase, no force-push, no `--admin`, nothing pushed to `main` directly.

## What was built

| Step | Branch | PR | Merge commit |
|---|---|---|---|
| D18 release covers + crop dialog | `feat/release-covers-cropper` (6 commits, unchanged) | #39 | `2f88619` |
| D19 delete flow + D18 merge + cover purge | `feat/catalog-delete` (5 + merge + 2 commits) | #40 | `12acbb0` |
| D20 report-only CSP + main merge + records | `feat/csp-report-only` (3 + merge + records) | #41, **open, not merged (STOP)** | none |

### D19 ↔ D18 merge (16 conflicted files)

- **Cache invalidation:** D19's `CatalogChangeEffects` is the single helper. D18's cover set and remove call the new
  `CatalogChangeEffects.InvalidateReleaseCoverAsync`, which removes the same keys (release, its tracks, creator, genres,
  charts) with no chart rebuild and no sitemap regeneration, as D18 did. `CatalogCacheInvalidation` is deleted;
  `ModerationPropagation` stays D19's thin subclass. The two cover integration-test hosts register `CatalogChangeEffects`.
- Endpoints, audit metadata, `Release`, contracts, queries, SEO and provenance usings, frontend types, API and pages:
  both sides kept. `StoredObjectReferenceReader` keeps D18's `Release.CoverObjectKey` source.
- `architecture.md`: the Module Map row has both sides' entries; the approved-usages table keeps every row; the
  `IgnoreQueryFilters()` count is recomputed (39 → 51 after both → 52 with the cover purge). The Decisions Log has
  D18's rows, then D19's; CV7 and DL6 say where the helper went. backend.md, Help and the user manual keep both sides.
- **Two semantic conflicts the compiler didn't catch** (`87f51b0`):
  - `CreatorReleaseResponse` got two new optional parameters in the same slot, `DeleteBlockedReason` (D19) and
    `CoverUrl` (D18). D18's mapper passed the URL positionally, so the owner's release had no cover and showed its URL
    as the delete-blocked reason. It's a named argument now; two `ReleaseCoverEndpointTests` caught it.
  - A D19 Vitest fixture lacked D18's required `coverUrl`.

### Cover purge (DL3b, `93af9dc`)

`DeletedCatalogPurgeJob` also selects releases deleted more than `CatalogDelete:RestoreDays` ago that still have a
cover:
- it deletes the object through `IR2Service`, only under the release's own prefix (CV3, via
  `PublicImageUpload.DeleteIfUnderPrefixAsync`); a missing object counts as deleted;
- `Release.PurgeCover` then clears the key, saved per release;
- a failure logs a Warning (release id only) and the run continues; the summary line counts covers;
- a restored release whose cover was purged comes back without one, with no 409.

Help: the admin "Restore a deleted track or release" note now says the cover is purged too (helpContent and manual).

### D20: STOP, PR #41 not merged

CI's Backend job failed on #41 with two D20 unit tests that pass on Windows:
`CspReportReducerTests.DocumentPath_DropsHostQueryAndFragment("/creator/tracks?x=1")` and
`ControlCharactersAndLongValues_AreCleaned`. The cause is in D20's own code, not the merge. On Linux,
`Uri.TryCreate("/creator/tracks?x=1", UriKind.Absolute, ...)` succeeds as a `file://` URI, and `AbsolutePath` then
percent-escapes `?` and CR/LF (`/creator/tracks%3Fx=1`, `/a%0D%0Ab`), so `CspReportReducer.DocumentPath` keeps the query
and the escaped control characters. Production runs on Linux. Real reports are less affected, because browsers send
absolute `https://` document URLs, but the reduction rule (CSP5) isn't met for a relative or odd value. The likely
one-line fix: accept the parsed URI only when its scheme is `http` or `https`
(`... && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)`). D22's prompt allows no application
change beyond the D19 conflict resolution and the cover purge, and a red check is a STOP, so the fix wasn't pushed and
#41 stays open for Phi's decision. Everything else on #41 is green (7 of 8 checks).

**Update (D23, 2026-12-02):** Phi decided PD37 (guard both `DocumentPath` and `BlockedOrigin`). D23 applied the fix and
merges #41 on green; see `run-report-d20-reducer-fix-2026-12-02.md`.

### D20 ↔ main merge

Only `architecture.md` conflicted: D20's Security row is kept next to the merged Catalog row, and the Decisions Log has
D18 and D19 rows, then D20's. `RateLimitingExtensions.cs` and `Program.cs` merged cleanly. The run reports for D16,
D18, D19 and D20 now point to their merged PRs.

## Deviations

- The D19 resolution was done first on a local temp branch merged with `feat/release-covers-cropper` (while #39's CI
  ran), with `git rerere` on. After #39 merged, `feat/catalog-delete` ran the real `git merge main`, took the identical
  validated tree and cherry-picked the purge commit. The D20 resolution was recorded the same way in a temp worktree.
  The temp branches were never pushed and were deleted at the end. The worktree's throwaway commit skipped the
  pre-commit hook; every pushed commit ran it.
- The two semantic fixes are a separate commit after the merge, not part of the merge commit.

## Tests

| Suite | D19 merged tree (final `main`, `12acbb0`) | D20 merged tree (local, Windows) |
|---|---|---|
| Unit | 1955 | 1980 |
| Integration | 427 | 434 |
| Vitest | 1499 | 1507 (one HelpMenu tour test failed once under CPU load, then passed 3/3 alone and in a full idle rerun) |
| Playwright (both projects) | 188 | 188 |

Build 0 warnings; `dotnet format --verify-no-changes`, `tsc -b` clean; lint 0 errors (the same 7 warnings). CI: 8/8
required checks green on #39 and #40; on #41 the Backend job is red (above), the other 7 are green.

## Open decisions / known gaps

- D18's findings stand: duplicate image editors, suspended creators see write controls, bundle size.
- D20's findings feed D21 (CSP enforcement): sonner/GSI inline styles, Zod eval, Reporting API delivery, image domain.
- `DeletedCatalogPurgeJob` keeps D19's loop pattern: if a `SaveChangesAsync` fails, the modified entity stays tracked
  and the next save in the same run retries it. That's harmless here (the change is idempotent), but noted.

## Verify locally

```bash
git log --oneline -5 main
git log --oneline main | grep -E "Merge pull request #(39|40)"
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build --filter "FullyQualifiedName~DeletedCatalogPurgeJobTests|FullyQualifiedName~ReleaseCoverEndpointTests"
```
