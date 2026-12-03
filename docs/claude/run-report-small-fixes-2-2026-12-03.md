# Run report: small fixes batch 2 (D29, 2026-12-03)

Prompt: `docs/claude/overnight-prompt-small-fixes-2-2026-12-03.md` (Desktop's D29; decisions SF1–SF8, recorded as
**D29-SF1…D29-SF8** because SF1–SF3 of 2026-11-29 are other decisions). Run by Claude Code on 2026-12-03 from about
14:00 (Europe/Paris), first of D29 → D30 → D21. GitHub per **PD46** (form `2026-12-03b`): push, one PR, merge on the 7
required checks.

## 0. Live state and baseline

- `main` = `origin/main` = `ff49793`, tree clean, no open PRs. Branch `fix/small-fixes-2-2026-12-03` from `main`.
- Baseline green: build, unit 1992, integration 440, format, `tsc -b`, lint (0 errors, 7 existing warnings), Vitest 1574
  (one flake on the first run, clean rerun; it turned out to be the `devAutoSignIn` expiry race fixed below), Playwright
  220 (both projects, `PLAYWRIGHT_PORT=5098`).

## Checklist

| Phase | What | Commit | State |
|---|---|---|---|
| P1 | Run skill MySQL port 13306 (D29-SF1) | `fd93d86` | done |
| P2 | My Tracks row action "Upload audio" / "Manage" (D29-SF2) | `032bce5` | done, Help updated |
| P3 | Suspended creator read-only state (D29-SF3, SF4) | `c1598e7` | done, Help updated; one test deviation |
| P4 | Batched delete-block check (D29-SF5) | `4980915` | done |
| P5 | Shared image-upload hook (D29-SF6) | `117db82` | done; both editors' specs unchanged |
| P6 | Scroll restoration on fresh loads (D29-SF7) | `93e28c0` | done |
| P7 | Cookie banner never covers content (D29-SF8) | `55ab260` | done; one addition (see Deviations) |
| extra | `devAutoSignIn` test expiry race | `37c2f0d` | fixed (test only) |
| Close | Decisions Log, frontend.md, prompt copy, this report | (docs commit) | done |

Commits went P1, P4, P2, P3, P5, P6, P7: P4 is backend-only and ran while the Playwright baseline held the Vite server.

## What was built

- **P1.** `start.sh` writes `MYSQL_HOST_PORT=13306` into a fresh `.env`; `SKILL.md` lines 33, 89, 112 say 13306 and a
  bullet beside the 5174–5273 note records the 2026-12-02 exclusion. Line 74's "not the 3307 container" also became
  13306 (the prompt called the line unrelated; its container port reference was stale). Phi's `.env` untouched.
- **P2.** `CreatorCatalogPage` rows: title link (flex-1, truncates) · status · outline button-link (`min-h-11`). Vitest
  for both labels, hrefs and accessible names; Playwright at 360 px (visible, ≥ 44 px, inside the viewport, no
  horizontal overflow). The critical-path flow now enters the track through "Upload audio for Night Drive"; one existing
  selector got `exact: true` because "Manage Glass Rain" also contains "Glass Rain".
- **P3.** Backend: `ArtistResponse.IsSuspended` (`bool? = null`, last); only `GetMyArtistHandler` sets it. Frontend:
  `useCreatorSuspended()` (`features/artists/hooks/`), `SuspendedCreatorBanner` (`role="status"`,
  `#creator-suspended-notice`, link to `/creator/moderation`), helpers `suspendedButtonProps` / `suspendedFieldProps`
  (`features/artists/suspendedCreator.ts`). Locked when suspended: My Tracks "Create release" and its title field, per
  release "Add track" and its field, "Upload cover", "Remove" cover, "Delete release"; track page audio file input, the
  whole provenance form (one disabled `<fieldset>`) and "Save provenance", "Publish track", "Delete track", "Ask for a
  review"; profile "Edit", "Upload photo", "Upload header", "Remove". Locked buttons don't open their dialogs. The row
  action links stay usable (reading is allowed). Admins on someone's profile are never locked.
- **P4.** `CatalogDeleteRules.BlockedReleaseIdsAsync`: one `UNION ALL` query for taken-down tracks and releases, one for
  open/triaged reports, one for open flags; `GetMyReleasesHandler` calls it once (admins skip it as before).
- **P5.** `shared/hooks/useCroppedImageUpload.ts`. `ProfileImageEditor` 285 → 196 lines, `ReleaseCoverEditor` 238 → 150.
  Each editor keeps its own `busy` rule (the cover editor counts an open crop dialog as busy, the profile editor only
  disables its upload button then), exactly as before.
- **P6.** `ScrollRestoration getKey`, with a comment. The D16 `addInitScript` workaround is gone. New
  `e2e/scroll-restoration.spec.ts`.
- **P7.** Banner publishes `--cookie-banner-h` from a `useLayoutEffect` + `ResizeObserver`, removed on accept and unmount;
  `body { padding-bottom }`, `html { scroll-padding-bottom }`; "Got it" `min-h-11`. Text unchanged.

## Deviations (flagged)

1. **P3 no-leak test.** The prompt asked for "`GET /artists/{id}` as a listener returns `isSuspended: null`". That read
   is owner/admin only (CP6, D16): a listener gets 404. The test instead proves a listener still gets 404 (no
   `isSuspended` in the body) and that the owner and an admin get `isSuspended: null` from that read.
2. **P3 buttons use `disabledReason`, not native `disabled`.** frontend.md "Component states" forbids a plain disabled
   button (it can't be focused, so it can't explain itself). Buttons get `disabledReason` (aria-disabled, focusable,
   short reason "Not available while your account is suspended.") plus `aria-describedby` on the banner; native fields
   and file inputs get `disabled` + `aria-describedby`. The provenance form is a disabled `<fieldset>` described by the
   banner rather than nine separately described fields.
3. **P7 addition.** With the body padded, every `min-h-screen` shell and the sticky sidebar
   (`h-[calc(100vh-3.5rem)]`) grew the document by the banner's height on short pages: the existing phantom-scrollbar
   e2e guard failed by 69 px. `index.css` now redefines `min-h-screen` as `calc(100vh - var(--cookie-banner-h, 0px))`
   (`@utility`), and the sidebar subtracts the same variable. The phantom-scrollbar test now gives consent first (it is
   about the layout shell; AdminLayout's real content plus the banner legitimately exceeds 1000 px).
4. **P7 workarounds removed:** `accessibility.spec.ts` (Save Changes toast flow) and `risk-areas-flows.spec.ts`
   (`acknowledgeCookies`, three flows incl. 360 px). Other `cookie-consent` init scripts are about axe scans or
   unrelated flows and stay.
5. **P6 test.** Reverting SF7 makes the spec fail at the back-navigation assertion (/discover reopens at 0, because the
   creator page's 0 overwrote the shared "default" key). The "new page starts at the top" assertion did not fail on the
   old key in this setup (the creator page's content arrives after ScrollRestoration's restore, which clamps to 0), so
   the regression is caught by the second assertion.
6. **Extra fix:** `devAutoSignIn.test.ts` computed the JWT expiry on every call; the expected and fetched tokens differed
   when the calls straddled a second (failed once in the full run, passed alone). One expiry per file.

## Help surfaces

- P2: new article `creator-upload-track` (helpContent + manual section and nav entry), `creator-ai-provenance` step 2
  (both), creator tour "Your tracks" step.
- P3: `creator-moderation-notices-and-appeals` tip (both).
- P1, P4–P7: no Help change.

## Not in this run (flagged, as the prompt says)

The taken-down release cover rule (moderation; Desktop to spec), entry bundle size and route splitting, the GSI script
on every page (D21 P1), the local "EF10 check" release (Phi deletes it in the UI).

## Tests (self-check on `37c2f0d`)

- Build 0 warnings; unit 1992; integration **446** (+6: three `CatalogDeleteBlockBatchTests`, three
  `ArtistProfileAuthorizationTests` cases); `dotnet format --verify-no-changes` clean.
- `tsc -b` clean; lint 0 errors (7 existing warnings); Vitest **1594** (+20: P2 1, P3 8, P5 8, P7 3).
- Playwright **226** passed, both projects (+6: P2 360 px test, P6 scroll spec, P7 720 px test, each in light and dark).

## Open items

- None blocking. Possible follow-up: other `100vh` users (none found besides the sidebar) should subtract
  `--cookie-banner-h` (frontend.md now says so).

## Local verify

```bash
git checkout fix/small-fixes-2-2026-12-03   # or main after the merge
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build --filter "FullyQualifiedName~CatalogDeleteBlockBatchTests|FullyQualifiedName~ArtistProfileAuthorizationTests"
cd frontend && corepack pnpm install --frozen-lockfile
node node_modules/vitest/vitest.mjs run src/features/artists src/features/tracks src/shared
PLAYWRIGHT_PORT=5098 node node_modules/@playwright/test/cli.js test e2e/catalog-delete.spec.ts e2e/scroll-restoration.spec.ts e2e/artist-profile-page.spec.ts
```
