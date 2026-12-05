# Run report: merge the built branches, taken-down edits, idle prefetch, Dependabot triage (D45, 2026-12-05)

Prompt: `docs/claude/overnight-prompt-merge-built-covers-prefetch-deps-2026-12-05.md` (Desktop's D45). Run by Claude Code
on 2026-12-05, autonomously. Go-ahead: PD75–PD78 (a), recorded in `claude-shared\handoffs\desktop-decisions-2026-11-30.md`.

This report sits on Part E's branch. The PR numbers and merge commits of Part E and Part F, which land after it, are in
`claude-shared\handoffs\code-report-merge-built-covers-prefetch-deps-2026-12-05.md`.

| Part | Branch | PR | Status when this report was written |
|---|---|---|---|
| A | `docs/ddex-followups-2026-12-05` | #57 | merged, `a7920de` |
| B | `feat/route-splitting-2026-12-05` | #58 | merged, `062222c`; post-merge CI and CodeQL green |
| C | consultation `docs/todo-reconcile-2026-12-05` | `471k/synthcrate` #11 | merged, `220432d` |
| D | `fix/taken-down-release-edits-2026-12-05` | #60 | merged, `29b5542` (7 checks green) |
| E | `feat/route-prefetch-2026-12-05` | this branch | full suite green, rebased on `29b5542`; PR next |
| F | `chore/deps-safe-2026-12-05` + Dependabot #59 | — | triaged (below); runs after E |

## 0. Live state

Every line of the prompt's §0 matched at the start: app `main` = `origin/main` = `bb169c6`; the built branches at their
recorded commits (`ca1bb87`, `b3cce54`); no remote branches besides `main`; open PRs #55 and #56 from Dependabot;
consultation `main` = `68c6321`, branch at `ffb20d9`.

## Part A. DDEX mapping v1.1 and the D42 records (#57)

Pushed as is; PR `docs(specs): DDEX mapping v1.1 and the D42 records`. All 7 checks passed. Merged as `a7920de`. After the
pull, `git branch -d docs/preview-check-2026-12-05` deleted the merged local branch.

## Part B. Route-level code splitting and a bundle budget (#58)

`git merge main` into the branch hit only the expected conflict, the Decisions Log append. Both were kept, DX1 first,
then PW1–PW4 (CRLF kept, `09d327f`). Full suite on the merge:

| Suite | Result |
|---|---|
| Unit | 2067 |
| Integration | 490 |
| Vitest | 1680 |
| Playwright | 246 |
| `test:csp` | 14 |
| Lint | 0 errors / 7 warnings |
| Entry chunk | 294.2 KB gzip of 325 KB |

Everything matched the expected numbers. The PR body carries the D43 B1/B3 table, PW1–PW4, the new CI step and "no Help
change". The step **"Entry chunk within its budget (PW3)"** ran green in CI run 47532034769 (`check:bundle ok: …
294.2 KB gzip … budget 325.0 KB`), noted in a PR comment. Merged as `062222c`. Post-merge CI and CodeQL green on
`062222c`.

## Part C. Consultation TODO (#11 in `471k/synthcrate`)

What changed:
- **§0 state line:** app `main` `062222c`, last merged PR #58, open PRs #55 and #56. #55 was still open when this was
  written; Dependabot closed it later (Part F).
- **Done:** two lines under "Done 2026-11-29 to 2026-12-05", one each for #57 and #58.
- **Commit:** `2d3fbcb`, `docs(todo): refresh the state line after the 2026-12-05 merges`.

CR bytes = line count, 265 before and 268 after. Merged as `220432d` (the repo has no checks).

Left as it was, because the prompt limits the refresh to the state line's three facts: the same paragraph's sentence that
D43 is "committed on local app branches only, waiting for PD75/PD76" is now stale, and so is line 6 ("Reconciled
2026-12-05 against app `main` `bb169c6`"). Desktop's next reconcile can reword both.

## Part D. Taken-down work is locked for its owner (PD75 a, #60)

**Rule.** While a release is `TakenDown`, its owner gets **409** (`ConflictException`) on every change to it or its
tracks. The message is one constant, `CatalogModerationLock.TakenDownMessage`, placeholder copy for Marketing: "This release
was taken down by moderation, so it can't be changed. You can appeal the decision from Moderation notices." A track that
is itself `TakenDown` on a release that isn't is locked the same way, and its siblings are not. **That reading is
Desktop's**; it is recorded as such in the PD75 row so Phi can object. Admins pass. The lock lifts when the status
changes: an upheld appeal or an admin restore.

**Where.** `Application/Common/Guards/CatalogModerationLock.cs`, next to `CatalogOwnershipGuard`. It is called after the
ownership guard (anyone else still gets 404) and the suspension check, and before any storage call or state change:

| Command | File | Locked when |
|---|---|---|
| `UpdateRelease` | `Catalog/Commands/CreatorCatalogCommands.cs` | release taken down |
| `CreateTrack` | same | the target release taken down |
| `UpdateTrack` | same | track or its release taken down |
| cover start, complete, remove | `Catalog/Covers/ReleaseCoverCommands.cs` (header comment replaced) | release taken down |
| `SaveTrackProvenance`, `PublishTrack` | `Tracks/Commands/ProvenanceCommands.cs` | track or its release taken down |
| audio upload start, complete | `Uploads/UploadCommands.cs` (in front of the existing `Uploaded`/`Failed` rule) | track or its release taken down |

**Not locked:**
- hide (already refused for taken-down work);
- delete (DL2's 409);
- the moderation and appeal handlers, and admin endpoints;
- **`RequestAiReviewHandler`** (`AiDetectionQueries.cs`): the creator contests a detection result, as an appeal contests
  a decision, and detection is on the do-not-touch list.

**Read-only views.** `CreatorTrackResponse.LockedByModeration` (new, last parameter, default `false`) is set from the
track's and its release's status.
- **My Tracks:** a taken-down release shows its cover and tracks with `TakenDownNotice` (`role="status"`, link to
  Moderation notices). It has no cover controls, no "Add track" form, and its rows read "View".
- **A locked track's page:** shows the notice. The provenance fieldset is disabled and described by the notice, with no
  Save button. There is no audio upload card and no publish card.

**Records.**
- Decisions Log row **PD75**.
- The 2026-12-01 row ("The owner of a taken-down release may still change or remove its cover") is marked *Superseded by
  PD75 (2026-12-05).*

**Benchmark.** Distributors lock a release's artwork once it is delivered (CD Baby). B2B moderation tools keep the
decided item unchanged until review. Locking taken-down work until an appeal is decided matches both.

## Part E. Idle prefetch of the public pages (PD77 a)

**What.**
- `app/publicPageLoaders.ts` exports `PUBLIC_PAGE_LOADERS`, the `import()` of each public catalog page: home, Discover,
  charts, track, `PublicCatalogPages` (release and genre share it), creator. The routes in `router.tsx` call them, and so
  does the prefetch, so both ask for the same chunk.
- `app/prefetchPublicPages.ts`, installed from `main.tsx` in production builds only, waits for the window's load event,
  then for `requestIdleCallback` (`setTimeout(…, 2000)` where it doesn't exist).
- It then imports each page once, one at a time, and ignores failures.

**When it skips.**
- `navigator.connection.saveData`;
- `effectiveType` `slow-2g` or `2g`;
- when the first page isn't a public catalog page (`/`, `/discover`, `/charts/…`, `/track/…`, `/release/…`, `/genre/…`,
  `/artist/…`). So admin, creator, account and auth pages never prefetch.

PW2's reload guard is unchanged.

**Measured** with D43's scripts (`pw-nav.mjs`, `pw-perf.mjs`; 4× CPU, 1.6 Mbps / 150 ms RTT, cache off, medians of 3,
the same local API and data). Two builds were served one after the other by D43's `pw-serve.mjs`: PW1 alone (`main` at
`062222c`'s tree) and this branch:

| | D43 `main` (before PW1) | PW1 alone | PW1 + PD77 |
|---|---|---|---|
| Home → Discover (ms) | 1,309 | 1,152 | **834** |
| Home → Charts (ms) | 938 | 742 | **544** |
| Home → track page (ms) | 1,068 | 1,143 | **653** |
| `/` DCL / LCP (ms) | 4,284 / 5,372 | 3,218 / 3,508 | 3,106 / 3,420 |
| track page DCL / LCP (ms) | 4,200 / 4,616 | 2,977 / 3,256 | 2,919 / 3,196 |

Notes on the table:
- **Different days, different machine load.** D43's columns were measured earlier, on a different machine load. The PW1
  and PD77 columns were measured back to back today, so compare those two.
- **First load.** It doesn't get worse; the small gains are within noise. The prefetch starts after the load event, so
  it can't compete with the first page.
- **Bytes prefetched**, as JS gzip fetched after the load event (new script `pw-prefetch.mjs`, not committed, same
  throttling):
  - from `/`: about **18 KB in 12 extra files** (36,292 bytes against 18,492 without the prefetch);
  - from a track page: about 23 KB (36,292 against 13,540);
  - from `/creator/tracks`: nothing extra (21 files either way).
- **Entry chunk:** 294.6 KB gzip of the unchanged 325 KB PW3 budget. The prefetch module adds about 0.4 KB.

**Records.** Decisions Log row **PD77**. No Help change: pages look and behave the same; only when their code downloads
changes.

## Part F. Dependabot (PD78 a)

**#55 was replaced by Dependabot itself.** Merging #58 moved `main`, and Dependabot then closed #55 at 14:58 with "Looks
like these dependencies are updatable in another way, so this is no longer needed." It opened **#59** for the same npm
group, with 10 updates instead of 7. Nothing was closed or commented by this run. #59 is triaged in #55's place.

**#59 (npm): no major, no breaking note, nothing users see. To be brought up to date and merged.**

| Package | From → to | Kind | Summary |
|---|---|---|---|
| `@hookform/resolvers` | 7.0.9 → 7.0.10 | patch | standard-schema: awaits cross-realm validation promises |
| `@reduxjs/toolkit` | 2.15.0 → 2.16.0 | minor | Immer 11.2.14 perf; new RTK Query options (`removeQueryData`, guarded `undo`, `prefetch` returns a promise); fixes two 2.15 regressions; nothing removed |
| `lucide-react` | 1.82.0 → 1.86.0 | minor | new icons; redrawn `app-window`, `app-window-minus`, `list-clock`, `party-popper` (none used here); `aria-hidden` now kept on icons that only have children (no icon here has children); redundant closing path commands removed (round joins, so no visible change) |
| `tailwind-merge` | 3.7.1 → 3.7.3 | patch | merge fixes for `auto-cols`, `mask-*`, `translate-none`, rare length units (none used here) |
| `@playwright/test` | 1.65.1 → 1.65.2 | patch | dependency bumps for advisories |
| `@testing-library/user-event` | 14.6.13 → 14.6.14 | patch | doesn't implicitly submit month and week inputs |
| `@vitejs/plugin-react` | 6.3.0 → 6.3.1 | patch | dev-only: HMR works again with `server.fs.strict: 'extended'` |
| `eslint` | 10.15.0 → 10.16.0 | minor | new rule suggestions, bug fixes |
| `globals` | 17.14.0 → 17.15.0 | minor | updated global lists |
| `vite` | 8.4.0 → 8.4.1 | patch | CSS module sizes declared to Rolldown, dependency and config-merge fixes; CI's PW3 step guards the budget |

**#56 (NuGet): a breaking note, so #56 isn't merged.** It stays open and untouched. `chore/deps-safe-2026-12-05` carries
the safe updates.

| Package | From → to | Kind | Summary | Decision |
|---|---|---|---|---|
| `Twilio` | 8.2.0 → 8.3.0 | minor | new TwiML attributes; the "Breaking changes" note is in the Audiences **preview** API only (`ListAudiences`, `FetchAudienceSnapshot`) | **safe**: the app uses only `Twilio.Rest.Api.V2010.Account` (SMS) |
| `xunit.runner.visualstudio` | 4.0.1 → 4.0.2 | patch | test runner fixes | **safe** (tests only) |
| `StackExchange.Redis` | 3.4.35 → 3.5.0 | minor | Redis 8.12 APIs, re-auth, sentinel rework, connection changes (READONLY re-read, LOADING replicas skipped, subscribe retries from the heartbeat); upgrade notes list a source break (`HashSlot` ambiguity on C# ≤ 12) and new interface members | **held**: a source-break note, plus connection-behaviour changes in what holds rate limits, locks and chart state. The app doesn't call `HashSlot` or implement the interfaces, so it is likely fine, but it deserves its own PR with a Redis smoke run |
| `AWSSDK.S3` | 4.1.3 → 4.1.4 | patch | 4.1.4: "S3 is now generated from its Smithy model" (the whole client regenerated); 4.1.3.1: `DeleteBucket` signing-region fix | **held**: a regenerated client for R2, whose compatibility (presigned URLs, checksum headers) no CI test covers; check it against R2 first |

## Deviations

- **#55 → #59.** The npm PR the prompt names was superseded by Dependabot during the run (above).
- **Prefetch start.** It runs after the window's load event, which comes after the first render. The prompt says "after
  the first page has rendered". Waiting for the load event also keeps the prefetch off the first page's images.
- **Tour.** Part D also updated the creator tour's "Your tracks" step (covers, audio, provenance and publishing), as the
  prompt asks for any such step. This came as a later commit on #60, `cf53cd9`, after the full suite; the Help Vitest
  suite (70) passed and no e2e test reads that text.
- **E2E fix on Part E's branch (outside the part's files).** `e2e/route-splitting.spec.ts` (PW1) signs in through `/login`,
  which loads Google Identity Services. With no client id, Google's live endpoint has answered 403 since about 15:07 and
  logged a console error, so the admin deep-link test failed on Dependabot's #59 and twice on #61 (one rerun). The
  prefetch plays no part: e2e runs on the Vite dev server, where it is off. Fixed in `d3d3505` with the no-op stub
  `google-sign-in-loading.spec.ts` already uses, so the test needs no network.
- **D's records commit title** is `docs(claude): record PD75 …` (the prompt says "records").

## Help surfaces

**Part D.** `helpContent.ts`:
- `creator-release-cover`: a warning, plus the related id `creator-moderation-notices-and-appeals`;
- `creator-moderation-notices-and-appeals`: a tip;
- `creator-ai-provenance` (provenance and publishing): a tip;
- `creator-upload-track` (track editing and audio): a tip.

Also the user manual's matching callouts and related link, and the creator tour's "Your tracks" and "Moderation notices"
steps.

**Parts B and E:** no Help change.

## Tests

**Part D, on `062222c`:**

| Suite | Result |
|---|---|
| Unit | 2067 |
| Integration | 497 (+7, `TakenDownEditLockEndpointTests`) |
| Vitest | 1684 (+4, `TakenDownWork.test.tsx`) |
| Playwright | 246 |
| `test:csp` | 14 |
| Lint | 0 errors / 7 warnings |
| Entry chunk | 294.4 KB |

**Part E, on `062222c`:**

| Suite | Result |
|---|---|
| Unit | 2067 |
| Integration | 490 |
| Vitest | 1703 (+23, `prefetchPublicPages.test.ts`) |
| Playwright | 246 |
| `test:csp` | 14 |
| Lint | 0 errors / 7 warnings |
| Entry chunk | 294.6 KB |

**Part E, rebased on `29b5542` (#60 merged):** the rebase conflicted only on the Decisions Log append (PD75 kept first,
then PD77, CRLF, no lone LF). tsc is clean and Vitest passes 1707 (1684 + 23). CI runs the rest on the PR.

No test failed outside the changes in this run, so PD65 wasn't needed.

## Known gaps

- **Admins see read-only creator pages.** An admin opening a creator's own pages for a taken-down release also sees
  them read-only, because `LockedByModeration` reflects the work's state. Admins edit through the admin tools; the API
  lets them through.
- **AI review request.** It stays open on taken-down work (above); a later decision can lock it too.
- **Prefetch scope.** It covers only the public catalog pages. Legal pages, auth pages and the listener app are loaded on
  demand as before.
- **Held updates.** `StackExchange.Redis` 3.5.0 and `AWSSDK.S3` 4.1.4 wait on #56 for a decision (Part F).
- **Stale TODO wording.** The TODO §0 paragraph's sentence about D43 being local-only (Part C).

## Local verify

```bash
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build --filter "FullyQualifiedName~TakenDownEditLock"
cd frontend
node node_modules/vitest/vitest.mjs run src/features/tracks/__tests__/TakenDownWork.test.tsx src/app/__tests__/prefetchPublicPages.test.ts
node node_modules/vite/bin/vite.js build && node scripts/prerender-meta.ts && node scripts/check-bundle-size.mjs
# Measurements (not committed): node ../.claude/skills/run-synthcrate-app/.run/pw-serve.mjs dist 4182, then
# pw-nav.mjs, pw-perf.mjs and pw-prefetch.mjs against http://localhost:4182 (API from start.sh)
```
