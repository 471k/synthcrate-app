# Overnight prompt: small fixes batch 2 (D29, 2026-12-03)

**Requester:** Phi ("give instructions for code", 2026-12-03 02:09; picked "Small fixes batch" in the Desktop chat).
**Origin:** leftovers recorded by Code: the run skill's MySQL default and the hidden track link on My Tracks
(`code-report-discover-audit-2026-12-02.md` §1, §3), D18–D20 findings (`desktop-queue-2026-11-29.md`, "Findings from
D18–D20"), D16 findings 4–5 (`docs/claude/run-report-creator-profile-editor-2026-12-01.md`, Findings). Facts read by
Desktop from `main` at `ff49793`, 2026-12-03 ~02:15. · **Mode:** fully autonomous, no user present. Never stop to ask.
A STOP skips that phase and anything depending on it: record why and continue.
**Run order:** D29 → D30 (`desktop-prompt-pd38-docs-2026-12-03.md`) → D21 (`desktop-prompt-csp-enforcement-prep-2026-12-03.md`).
**GitHub (README rule 10):** commit locally; push/PR/merge **only if** Phi's form answer PD46 (sheet `2026-12-03b`)
gives the go-ahead for tonight's branches; read the newest submission of the form before pushing (Desktop records it in
`handoffs\desktop-decisions-2026-11-30.md`; if no answer is recorded there, don't push). One PR per branch, merged only
when the **7** required checks are green, merge commit, no `--admin`, no force-push, no empty commits to pass a check.
Never write a closing keyword followed by `#<number>`.

---

## 0. Before anything
```bash
git status --short                                    # empty
git fetch --prune origin
git rev-parse --short main; git rev-parse --short origin/main   # ff49793 twice
gh pr list --state open --json number                 # []
```
Differs → STOP and report. Dirty tree → `chore: checkpoint before small-fixes-2` (never a stash).
`git checkout main && git pull --ff-only && git checkout -b fix/small-fixes-2-2026-12-03`.
Baseline: build, unit, integration, `dotnet format --verify-no-changes`, `corepack pnpm install --frozen-lockfile`,
`tsc -b`, lint, Vitest, Playwright both projects (`PLAYWRIGHT_PORT=5098`). Last green (D27): unit 1992, integration 440,
Vitest 1574, Playwright 220. Red → STOP the run.
Run report: `docs/claude/run-report-small-fixes-2-2026-12-03.md`, checklist P1–P7 + Close.

## 1. Facts (from `ff49793`; re-read before editing)

| # | Fact | Where |
|---|---|---|
| F1 | A fresh `.env` gets `"MYSQL_HOST_PORT": "3307"`; `SKILL.md` says 3307 at lines 33, 89 (port rationale) and 112 (troubleshooting). Line 74 (integration tests use native MySQL on 3306) is unrelated. Windows/WinNAT excluded 3307–3406 on 2026-12-02; Phi's `.env` already uses 13306. Compose maps `"${MYSQL_HOST_PORT:-3306}:3306"`. | `.claude/skills/run-synthcrate-app/start.sh:25`, `SKILL.md`, `docker-compose.yml:14` |
| F2 | My Tracks: each track row is a title `Link` to `/creator/tracks/{id}` (`min-h-11 … underline-offset-4 hover:underline`) plus a status text. No visible action; Phi couldn't find where to upload. Help has no article that says how to upload a track: `creator-ai-provenance` step 2 says "Open the track and upload its audio file"; the creator tour step "Your tracks" says "Open a track to upload its audio". | `features/tracks/components/CreatorCatalogPage.tsx:108-117`; `features/help/helpContent.ts:405-427`; `tours/creatorTour.ts:12-16` |
| F3 | A suspended creator's writes return 403 (`CatalogOwnershipGuard.EnsureNotSuspended`: profile update, profile images, catalog writes, AI review request), but the creator UI never knows: `GET /api/v1/artists/me` (`GetMyArtistHandler` → `ArtistMapping.Map`) returns `ArtistResponse` without suspension. `ArtistMapping.Map` is also used by `GET /api/v1/artists/{id}` (`ListenerAndAbove`). `Artist.IsSuspended` exists. | `Application/Artists/Queries/GetMyArtistQuery.cs`; `Application/Artists/ArtistMapping.cs:8-10`; `Contracts/Responses/ArtistResponse.cs`; `Domain/Entities/Artist.cs:40-61` |
| F4 | Write controls a suspended creator sees: My Tracks "Create release", per release "Add track", `ReleaseDeleteButton`, `ReleaseCoverEditor`; track page `TrackAudioUpload`, `ProvenanceForm`, "Publish track", `TrackDeleteSection`, the AI review request (`CreatorAiDetectionPanel`); profile editor (`ArtistDetailPage` with `ProfileImageEditor`, bio form). | `CreatorCatalogPage.tsx`, `CreatorTrackPage.tsx`, `CreatorAiDetectionPanel.tsx`, `features/artists/components/ArtistDetailPage.tsx` |
| F5 | `GetMyReleasesHandler` runs `CatalogDeleteRules.IsUnderModerationAsync` once per release on the page (up to 100 releases × up to 4 queries each). | `Application/Catalog/Queries/CreatorCatalogQueries.cs:39-48`; `Application/Catalog/Delete/CatalogDeleteCommands.cs:40-70` |
| F6 | `ProfileImageEditor` (285 lines) and `ReleaseCoverEditor` (238 lines) duplicate the pick → validate → crop → presign → PUT → complete → remove flow (D18 report). | `features/artists/components/ProfileImageEditor.tsx`, `features/tracks/components/ReleaseCoverEditor.tsx` |
| F7 | `<ScrollRestoration />` has no `getKey`: every full document load has location key `"default"`, so a hard navigation in a tab where another page was scrolled can open the new page scrolled down. The D16 e2e spec works around it by clearing `react-router-scroll-positions` in `addInitScript`. | `app/router.tsx:287-299`; D16 run report Findings 4 |
| F8 | `CookieConsentBanner` is `fixed bottom-0 inset-x-0 z-50` until consent and covers the bottom of tall pages (hid the profile form's "Save Changes" at 720 px; WCAG 2.4.11 focus not obscured). Its "Got it" button is `size="sm"` (below the 44 px project target). The banner text is policy-adjacent: don't change it. | `shared/components/CookieConsentBanner.tsx:25-60` |

## 2. Decisions (Desktop spec, D29; record each in the Decisions Log)

| ID | Decision | Phase |
|---|---|---|
| SF1 | Run skill default `MYSQL_HOST_PORT=13306`, with the WinNAT note (3307–3406 excluded, 2026-12-02) next to the 5174–5273 one. No compose change. | P1 |
| SF2 | My Tracks rows get a visible action: an outline button-link, 44 px, labelled by the next step: "Upload audio" when the track has no audio yet (status `Uploaded`), otherwise "Manage". `aria-label` "Upload audio for {title}" / "Manage {title}". The title stays a link. | P2 |
| SF3 | `ArtistResponse` gains `bool? IsSuspended = null` (last, optional). Only `GetMyArtistHandler` sets it (`with { IsSuspended = artist.IsSuspended }`); every other read leaves it null, so listeners never learn a creator's suspension. | P3 |
| SF4 | A suspended creator sees a banner on My Tracks, the track page and the profile editor: "Your creator account is suspended, so you can't create, upload, publish, edit or delete anything right now. You can still read your moderation notices and appeal." with a link "Moderation notices" (`/creator/moderation`). Write controls stay visible but **disabled**, each with `aria-describedby` pointing at the banner (the disabled-with-explanation state, frontend.md "Component states"). Server enforcement is unchanged. | P3 |
| SF5 | One batched DL2 check: `CatalogDeleteRules.BlockedReleaseIdsAsync(db, IReadOnlyDictionary<Guid, IReadOnlyCollection<Guid>> trackIdsByRelease, ct)` → `IReadOnlySet<Guid>`, three queries for the page (taken down, open/triaged reports, open flags), same rule as `IsUnderModerationAsync`. | P4 |
| SF6 | Shared image-upload hook, behaviour unchanged: tests, copy, test ids and props of both editors stay identical. | P5 |
| SF7 | `ScrollRestoration getKey={(location) => location.key === "default" ? location.pathname : location.key}`. | P6 |
| SF8 | While the cookie banner shows, it publishes its height as `--cookie-banner-h` on `<html>` (ResizeObserver); `index.css` adds `body { padding-bottom: var(--cookie-banner-h, 0px) }` and `html { scroll-padding-bottom: var(--cookie-banner-h, 0px) }`; cleared on accept/unmount. "Got it" gets `min-h-11`. | P7 |

**Not in this run (flag, don't build):** the taken-down release cover rule (owner can still change a taken-down
release's cover; `UpdateRelease` has no taken-down refusal) is a moderation rule: Desktop specs it with open questions.
Entry bundle size (1.5 MB) and route splitting: later. Google sign-in script on every page: D21. The demo creator's
"EF10 check" test release: local data, Phi deletes it with the UI.

## 3. Do not touch
Cookie banner text; moderation rules and messages; suspension server logic; `docker-compose.yml`; Discover and the
public header (just merged); nginx/CSP (D21); `main` directly; `chore/extraction`, `c2508a9`; CD; dormant modules;
PD38 specs (D30).

## 4. Constraints (restated)
No new npm/NuGet packages. RTK Query; no `useEffect` for data fetching (approved here: the banner's ResizeObserver, a
DOM measurement). TypeScript strict, no `any`. Explicit C# types. MediatR + FluentValidation; no logic in endpoints; no
new endpoint (SF3 extends an existing `CreatorAndAbove` read). `OwnershipGuard`/404 rules untouched; the existing 404
tests stay green. Never log PII; no secrets; Serilog only; no `console.log`. Tests with every change; build and test
after each phase. 44/46 px are project targets, never called WCAG. CRLF docs: edits must keep `\r\n`. Visibility classes
last in `cn()`.

---

## P1. Run skill MySQL port (SF1)
`start.sh:25` → `"MYSQL_HOST_PORT": "13306"`. `SKILL.md`: line 33 → 13306; line 89 → "Hence MySQL on 13306, Redis on
6380 and Vite on 5099"; add a bullet beside the 5174–5273 note: "3307–3406 joined the excluded range on 2026-12-02
(MySQL on 3307 lost its host port); hence 13306."; line 112 → `MYSQL_HOST_PORT=13306`. Don't touch Phi's `.env`.
Check: `bash -n start.sh`. **Help:** no Help change (dev tooling). Commit body `[skip-help-sync]`.
**Commit:** `chore(run-skill): default local MySQL to port 13306`.

## P2. My Tracks row action (SF2)
In `ReleaseCard`, after the status text: `<Button asChild variant="outline" className="min-h-11"><Link …>` with SF2's
label and `aria-label`. Row layout: title link (flex-1, truncate) · status · action; wraps cleanly at 320 px.
**Tests:** Vitest: "Upload audio" for an `Uploaded` track, "Manage" for others, both link to `/creator/tracks/{id}`,
accessible names as SF2. Playwright (existing creator spec): at 360 px the action is visible and ≥ 44 px.
**Help:** new article in `helpContent.ts` after `creator-ai-provenance`:
```ts
{ id: "creator-upload-track", roles: CREATORS, title: "Add a track and upload its audio", route: "/creator/tracks",
  keywords: ["upload", "audio", "add track", "new track", "wav", "flac", "aiff", "mp3", "my tracks", "where do i upload"],
  summary: "Create a release on My Tracks, add a track to it, then choose \"Upload audio\" on the track's row.",
  steps: [
    "Open \"My Tracks\" in the menu. Create a release (a single is a release with one track).",
    "Under the release, type the track's title in \"New track title\" and choose \"Add track\".",
    "Choose \"Upload audio\" on the track's row, then pick the file (WAV, FLAC, AIFF or MP3, within your upload limits).",
    "When the upload finishes, declare how the track was made and publish it. See \"Declaring how your track was made\".",
  ],
  tips: ["After the audio is in, the row's button says \"Manage\": it opens the same page."],
  relatedArticleIds: ["creator-ai-provenance", "creator-upload-limits", "creator-release-cover"] }
```
`creator-ai-provenance` step 2 → "Choose \"Upload audio\" on the track's row and upload its audio file (WAV, FLAC,
AIFF or MP3; see the upload limits)." Manual: new `#creator-upload-track` section (and its nav entry) plus the step-2
change in `#creator-ai-provenance`. Tour `creatorTour.ts` "Your tracks": "Open a track to upload its audio" → "Choose
\"Upload audio\" on a track's row to upload its audio".
**Benchmark:** creator dashboards (SoundCloud's track manager, Bandcamp's edit page) give each item a visible action,
not only a title link.
**Commit:** `feat(tracks): visible Upload audio / Manage action on My Tracks rows`.

## P3. Suspended creator: read-only state (SF3, SF4)
Backend: SF3 field; `GetMyArtistHandler` sets it. Frontend: `ArtistResponse` type gains `isSuspended?: boolean | null`;
a small `useCreatorSuspended()` hook reading `useGetMyArtistQuery()` (`data?.isSuspended === true`); `SuspendedBanner`
component (`role="status"`, id `creator-suspended-notice`) used by My Tracks, the track page and the profile editor;
every control in F4 gets `disabled` + `aria-describedby="creator-suspended-notice"` when suspended (file inputs and
drop zones too; destructive dialogs can't open).
**Tests:** integration: `GET /artists/me` returns `isSuspended: true` for a suspended creator and `false` otherwise;
`GET /artists/{id}` as a listener returns `isSuspended: null` for a suspended creator (no leak). Vitest: banner and
disabled controls on each of the three pages when suspended; none when not; describedby wiring. Existing 403 tests
unchanged.
**Help:** `creator-moderation-notices-and-appeals` tips: replace "A suspended account can still read its notices and
appeal." with "While your account is suspended, My Tracks and your profile are read-only: a notice at the top says so.
You can still read your notices and appeal." Same in the manual. Tours: none.
**Commit:** `feat(creators): show suspended creators a read-only state instead of failing writes`.

## P4. Batched delete-block check (SF5)
Add `BlockedReleaseIdsAsync`; `GetMyReleasesHandler` calls it once. Keep `IsUnderModerationAsync` and
`TrackBlockedReasonAsync` (single-item callers). **Tests:** unit/integration parity: for a page mixing taken-down
releases, taken-down tracks, open and triaged reports on tracks and releases, open flags, resolved items and clean
releases, the batched set equals the per-release results; admins still get no blocks; existing D19 tests green.
**Help:** no Help change. **Commit:** `perf(catalog): check delete blocks for the whole My Tracks page at once`.

## P5. Shared image-upload hook (SF6)
`frontend/src/shared/hooks/useCroppedImageUpload.ts`: the shared state machine and mutations wiring, parameterised by
the editor's endpoints, aspect ratio, limits and messages. Both editors keep their props, rendered markup, copy and
test ids. **Tests:** both editors' existing Vitest and Playwright specs pass **unchanged** (imports only); add hook
unit tests for the shared states (validation error, crop cancel, presign failure, PUT failure, success, remove).
If the existing tests can't stay unchanged, STOP this phase and record why (no behaviour drift in a refactor).
**Help:** no Help change. **Commit:** `refactor(images): share the crop-and-upload flow between the image editors`.

## P6. Scroll restoration on fresh loads (SF7)
Apply SF7 with a comment. Remove the D16 `addInitScript` workaround from that spec. **Tests:** Playwright: scroll
`/discover` down, then `page.goto` a creator page → `scrollY` is 0; browser back to `/discover` restores its position;
the D16 spec passes without the workaround. **Help:** no Help change.
**Commit:** `fix(app): start freshly loaded pages at the top`.

## P7. Cookie banner never covers content (SF8)
Apply SF8; the banner's text and behaviour otherwise unchanged. **Tests:** Vitest: the variable is set while visible
and removed after "Got it"; button height class. Playwright: at 720 px tall, the profile form's "Save Changes" can be
scrolled fully above the banner and, focused by keyboard, isn't covered; remove any test workaround that accepted
cookies only to avoid the overlap (keep acceptance where the test is about something else).
**Help:** no Help change. **Commit:** `fix(app): keep page content clear of the cookie banner`.

## Close
- Decisions Log SF1–SF8. `frontend.md`: suspended state pattern (SF4), the shared image hook (SF6), cookie banner
  variable (SF8). Copy this prompt to `docs/claude/overnight-prompt-small-fixes-2-2026-12-03.md`.
- Self-check: clean build, all suites green, format, `tsc -b`, lint; Help updated (P2, P3); no drift into §3.
- Push only per PD46 (see header). Then `claude-shared\handoffs\code-report-small-fixes-2-2026-12-03.md` (README row
  verbatim), log lines. Leave the handoff refresh to the end of the session (after D21).
