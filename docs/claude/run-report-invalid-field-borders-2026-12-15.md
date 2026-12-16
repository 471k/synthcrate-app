# Run report: invalid fields show a red border (D56, PD127)

Prompt: `docs/claude/overnight-prompt-invalid-field-borders-2026-12-15.md` (Desktop's D56). Run by Claude Code on
2026-12-16 between 01:50 and 04:05 (Europe/Paris), fully autonomous. Branch `fix/invalid-field-borders-2026-12-15`,
from `6bbbc17` (#79). Decisions: PD127 built, PD128 recorded; D56-C1 to D56-C4. **STOP under PD65** (§6): the
branch is built, checked and committed, but not pushed; no pull request.

This report is in the branch's records commit. The run stopped before pushing (§6), so there is no PR number,
check or merge commit; `claude-shared\handoffs\code-instructions-desktop-2026-12-15b.md` has the state and the go-ahead
needed to land it.

## 1. What was built

| # | Change | Commit |
|---|---|---|
| 1 | `input.tsx`, `select.tsx` (SelectTrigger), `textarea.tsx`: `aria-invalid:border-destructive-text` beside the existing `aria-invalid:…ring-destructive`. Textarea's comment rewritten (the text colour, because the fill measured 1.77:1 in dark). `PasswordInput` gets it through `Input` | `6295985` |
| 2 | The three forms D55 had taken `border-destructive` from set no `aria-invalid`, so they now set `aria-invalid={Boolean(errors.x)}`: the creator-profile edit form (`ArtistDetailPage`: first name, last name, email, and slug, D56-C1), `FeedbackDialog` (title, description), `SupportRequestForm` (subject, message) | `d5599bf` |
| 3 | Tests (§5) | `20ddd17` |
| Records | Decisions Log (PD127, PD128, D56-C1 to C4), `architecture.md` "Feature switches" line (PD128), `frontend.md` "Border colours paint", this report and its screenshots, the prompt copy | this commit |

No token value changed. No change to `--color-destructive`, buttons, the `@layer base` rule, the D55-C1 controls or the
dormant modules (PD128). No backend change, no package, no new raw palette class.

## 2. Step 1: the candidate measured first

`--color-destructive-text` as a field border, measured before any code change, with the border mode of
`scripts/measure-rendered-contrast.ts` (same canvas normalisation, compositing and WCAG 2.x formula; run from the check's
capture script against the local app, real API, plain Vite). Every field with `border-input` on 124 page states (62 per
scheme: public pages and sign-in at 1280 and 390, account, creator, admin and dialogs at 1280), the candidate against
(a) the field's own background and (b) the surface behind the field. One row per distinct colour pair:

| Scheme | Scope | Candidate | Field background | Surface behind | vs field | vs surface | Fields seen | Where |
|---|---|---|---|---|---|---|---|---|
| light | After Hours | #A22434 | #F5F1E8 | #F5F1E8 | 6.56:1 | 6.56:1 | 396 | pages on the canvas (Discover, search, track pages, account, creator, admin) |
| light | After Hours | #A22434 | #F5F1E8 | #F6F1E8 | 6.56:1 | 6.58:1 | 10 | public header search |
| light | After Hours | #A22434 | #F5F1E8 | #FFFDF7 | 6.56:1 | 7.27:1 | 149 | fields in cards (sign-in, sign-up, account forms, track forms) |
| light | After Hours, portalled dialog | #A22434 | #F5F1E8 | #F5F1E8 | 6.56:1 | 6.56:1 | 13 | FeedbackDialog, support panel, Genres dialog |
| light | After Hours (disabled) | #A22434 | #F5F1E8 | #FFFDF7 | 6.56:1 | 7.27:1 | 5 | disabled fields (exempt, listed anyway) |
| dark | After Hours | #FFB7BD | #19161D | #19161D | 10.87:1 | 10.87:1 | 396 | pages on the canvas |
| dark | After Hours | #FFB7BD | #19161D | #19161E | 10.87:1 | 10.86:1 | 10 | public header search |
| dark | After Hours | #FFB7BD | #19161D | #211D26 | 10.87:1 | 10.06:1 | 101 | fields in cards |
| dark | After Hours | #FFB7BD | #19161D | #18181B | 10.87:1 | 10.77:1 | 48 | sign-in and sign-up card |
| dark | After Hours, portalled dialog | #FFB7BD | #19161D | #19161D | 10.87:1 | 10.87:1 | 13 | FeedbackDialog, support panel, Genres dialog |
| dark | After Hours (disabled) | #FFB7BD | #19161D | #211D26 | 10.87:1 | 10.06:1 | 5 | disabled fields |

Lowest rendered pair: **6.56:1**. No pair under 3:1, so no STOP.

**Outside the After Hours scope.** Every page with a field renders inside the scope today (portalled dialogs take the
scoped tokens through `body:has([data-theme="after-hours"]) > :not(#root)`), so no rendered field uses the unscoped
values. They were computed from `index.css` instead:

| Scheme | Candidate | Against | Ratio |
|---|---|---|---|
| light | `hsl(0 74% 42%)` #BA1C1C | background, card, popover #FFFFFF | 6.42:1 |
| light | | muted #F4F4F5 | 5.84:1 |
| dark | `hsl(0 90% 65%)` #F65555 | background, card, popover #09090B | 6.02:1 |
| dark | | muted #27272A | 4.50:1 |

`invalidFieldBorder.test.tsx` pins the background, card and popover pairs in all four contexts.

## 3. The aria-invalid inventory (`git grep -n "aria-invalid" -- frontend/src`, 25 files on `6bbbc17`)

**Through the shared components (red by construction):** sign-in (email, password), client sign-up (first name, email,
password, confirm), creator sign-up (its text fields, password, confirm), forgot password (email), reset password (email,
new password, confirm), change password (current, new, confirm), change email (current password, new email; the
passwordless form's new email), set a password (new, confirm), delete account (password), the creator-profile edit form
(bio, and since `d5599bf` first name, last name, email, slug), ReportDialog (details, name, email, work URL), plan edit
(name), the chart inspector (track id), a social connection's handle, the AI-detection hide reason, the Genres dialog
(name), ProvenanceForm (tool name, version, plan, the parts' tool names, disclosure), and since `d5599bf` FeedbackDialog
(title, description) and SupportRequestForm (subject, message).

**Not through them, left as they are (D56-C2):** ProvenanceForm's native `<select>`s (AI generator, where you downloaded
it, the five part origins; `aria-invalid` set, own `SELECT_CLASS`), its attestation checkbox, and ReportDialog's
good-faith checkbox. They keep `--color-border` beside their error text.

## 4. The before/after check (§3)

Scripts (scratch, not committed): `claude-shared\handoffs\d56-border-check\` (`capture.mjs`, `diff.mjs`, `step1.mjs`,
`tokens.mjs`; D55's scripts with an `aria-invalid` field per element, the new states, and the Step 1 measurement).
Computed border colours of every bordered element and pseudo-element, `main` (`6bbbc17`) against the branch, light and
dark, 1280 px (and 390 px for public and sign-in pages): 124 captures per side, 0 errors.

**Result: 90 changed elements, 0 violations.** Every changed element is a field with `aria-invalid="true"` whose four
borders became the computed `--color-destructive-text`; no other element changed. 572 valid fields shown next to an
invalid one were compared: none changed. 9 + 9 keys matched on one side only: tooltips keyed by a React `useId`, same
labels on both sides (D55-C4).

| State (role) | Fields that turned red |
|---|---|
| `/login` submitted empty (anon, 1280 and 390) | email, password |
| `/login` with an email only | password (email stays grey) |
| `/login` wrong password (422) | none: the refusal is an alert and no field is marked (D56-C3) |
| Sign-up submitted empty | first name, email, password, confirm |
| Sign-up with a bad email and short password | email, password, confirm (first name stays grey) |
| Sign-up with an email in use | none: an alert, no field marked (D56-C3) |
| Forgot password submitted empty | email |
| `/account/delete` submitted empty (listener) | password |
| `/account/change-email` submitted empty / bad email | current password, new email / new email |
| `/account/change-email`, passwordless form | new email |
| `/account/set-password` with invalid entries | new password, confirm |
| `/account/change-password` submitted empty | current, new, confirm |
| Creator track page, Version cleared (published track) | version, plan; the native selects don't change (D56-C2) |
| Creator "upload form" (draft track's provenance) with invalid entries | version, plan; native selects as above |
| FeedbackDialog submitted empty (creator) | title, description (`aria-invalid` added); Type stays grey |
| SupportRequestForm submitted empty (creator, admin) | subject, message (`aria-invalid` added) |
| Admin: creator profile with first name, last name and email invalid | all three (`aria-invalid` added); slug and bio stay grey |
| Admin: Genres "Add genre" submitted empty | name |
| Admin: chart inspector with a malformed id | track id |

**How some states were reached.** The set-password form and the passwordless change-email form need an account without
a password: the demo listener's `GET /api/v1/account/me` was answered with `hasPassword: false` by the capture script,
and the page opened with a placeholder `?confirm=` link token (the form validates on the client first, so nothing was
sent). The admin form has no `noValidate`, so the browser's own check stops a malformed email before the app's
validation runs; the check used `creator@localhost`, which the browser accepts and the form refuses (pre-existing, not
changed). Local data: D55's draft track "D55 border check", genre "Synthwave", tours marked done (unchanged).

Screenshot pairs (`-before` / `-after`): `docs/claude/run-report-invalid-field-borders-2026-12-15/`, 10 states, 20 images:
sign-in empty (light 1280, dark 390), sign-up invalid (dark), change email (dark), set a password (light), creator track
page (dark), FeedbackDialog (light), SupportRequestForm (dark), admin creator profile (dark), chart inspector (light).

## 5. Tests

- Vitest `src/shared/components/ui/__tests__/invalidFieldBorder.test.tsx` (17): Input, PasswordInput, Textarea and
  SelectTrigger carry `aria-invalid:border-destructive-text` and no `border-destructive`; the token reaches 3:1 against
  background, card and popover in light, dark, After Hours light and After Hours dark.
- Vitest: FeedbackDialog, SupportRequestForm and ArtistDetailPage mark their invalid fields `aria-invalid` (and a valid
  one not).
- Playwright `e2e/border-colours.spec.ts`, both projects: on `/login` submitted empty, the sign-up page and
  FeedbackDialog, an invalid field's computed border equals the computed `--color-destructive-text`, a valid one's
  equals `--color-border`. D55's `/login` test is replaced (D56-C4).

## 6. Suite

Baseline on `6bbbc17` (this run, 01:50 to 02:30, one step after another): unit 2414, integration 672, Vitest 1911,
Playwright 344, `test:csp` 16, lint 0 errors / 7 warnings, raw-palette ok, entry 299.6 KB. Matches the prompt.

Branch (03:17 to 03:51, final tree):

| Step | Result |
|---|---|
| `dotnet build` / `dotnet format --verify-no-changes` | ok / ok (no C# change) |
| Unit / integration | 2414 / 672, all green |
| `tsc -b` / lint / raw-palette | ok / 0 errors, 7 warnings (the same 7) / ok |
| Vitest | 1931 (1911 + 20 new): **1930 passed, 1 failed**: `TrackGenre.test.tsx:233` |
| Vitest, PD65's one full rerun | **1930 passed, 1 failed: the same test** |
| Vite build / entry | ok / 299.7 KB of 325 KB |
| Playwright | 348 (344 + 4 new), all green |
| `test:csp` | 16, all green |

**STOP (PD65).** `TrackGenre.test.tsx:233` ("says loading, then offers a retry…") is the known flake the prompt names
(D54; loading-text race): it waits for "Loading genres…", which exists only while a mocked 500 is in flight, so a fast
enough failure skips the state it looks for. It failed in the full run and again in PD65's full rerun. The prompt
says not to fix it here, and PD65 continues only after an entirely green rerun, so nothing was pushed.

What it says about the change (run alone afterwards, for the record): on the branch 1 failure in 15 runs, with
`main`'s versions of the six changed source files 0 in 10; on `main` the full baseline run passed. Nothing in the
change touches genre loading (the test renders the creator track page, whose provenance form uses the shared `Input`,
now with one more class). The race is timing; the branch may shift it slightly, it does not cause it.

**To land it:** make the test wait on something deterministic (for example a short `delay()` in the 500 handler so the
loading state is always observable), then run the suite and merge as PD127 describes; or a go-ahead to merge with this
flake red.

## 7. Help

No Help change. `helpContent.ts` and `public/user-manual/index.html` have no sentence about how an invalid field looks;
errors are already stated in text and the border is a second cue. No tour step shows an invalid field.

## 8. Benchmark (WCAG 2.2)

- 1.4.11 Non-text Contrast (https://www.w3.org/WAI/WCAG22/Understanding/non-text-contrast.html): visual information
  needed to identify a component or its state needs 3:1 against adjacent colours; a border is only required when nothing
  else identifies the control, and inactive components are exempt. The red border shows the invalid state, so it was
  measured against both the field's background and the surface behind it (§2); disabled fields are listed, not counted.
- 3.3.1 Error Identification (https://www.w3.org/WAI/WCAG22/Understanding/error-identification.html): "the item that is
  in error is identified and the error is described to the user in text"; colour may be used "in addition to the text
  description". Every form here already states its error in text; `aria-invalid` now also names the item for assistive
  technology on the three forms that lacked it.
- 1.4.1 Use of Color (https://www.w3.org/WAI/WCAG22/Understanding/use-of-color.html): red is not the only cue; the error
  text stays.

## 9. Verify locally

```bash
cd frontend
node node_modules/vitest/vitest.mjs run src/shared/components/ui/__tests__/invalidFieldBorder.test.tsx src/features/feedback src/features/artists
PLAYWRIGHT_PORT=5180 node node_modules/@playwright/test/cli.js test e2e/border-colours.spec.ts
# By hand: /login, press Sign in with both fields empty; both borders turn red (light and dark); fill the email and press
# again: the email border goes back to grey.
```

## 10. Landing (D57, PD129)

Prompt: `docs/claude/overnight-prompt-land-invalid-field-borders-2026-12-16.md` (Desktop's D57). Run by Claude Code on
2026-12-16 from 15:45 (Europe/Paris), fully autonomous. Live state matched (`main` = `origin/main` = `6bbbc17`, branch
`11a9a06`, never pushed, Dependabot PRs only, 0 code-scanning alerts). D56's four commits are unchanged; two commits on
top.

**The fix** (`f51dd91`, test only): in "says loading, then offers a retry…", the `GET /catalog/genres` handler awaits a
promise before answering 500, and the test releases it right after `findByText("Loading genres…")` succeeds. The loading
state now lasts until it has been seen. An instrumented copy of the test (not committed) counted the requests held by
the gate: **one** in 3 of 3 runs, also after a further 300 ms; RTK Query sends no second request before the error. The
rest of the test is unchanged; no retry, timeout, source or config change. No Help change (test only). Testing
Library's async page (https://testing-library.com/docs/dom-testing-library/api-async/): `findBy*` is `getBy` plus
`waitFor`, which "runs your callback immediately before starting the intervals" (50 ms) and re-runs on DOM mutations, so
a state that ends before the first check is missed; holding the mock is the way to make it observable.

**The 30-run loop:** the file alone, 30 times in a row:
```bash
for i in $(seq 1 30); do corepack pnpm exec vitest run src/features/tracks/__tests__/TrackGenre.test.tsx; done
```
30 passed, 0 failed (19 tests each). Before the fix: 1 failure in 15 on this branch.

**Full suite** (15:49 to 16:20, on `f51dd91`; the records commit changes docs only): build and `dotnet format
--verify-no-changes` ok; unit 2414, integration 672; `tsc -b` ok; lint 0 errors / 7 warnings; raw-palette ok; **Vitest
1931 passed of 1931**; Vite build ok, entry 299.7 KB of 325 KB; Playwright 348 passed (both projects, no retries);
`test:csp` 16 passed. Green on the first run, so PD65's rerun was not used.

**The before/after border check was not redone:** no source file changed since D56; results stay in
`claude-shared\handoffs\d56-border-check\`.

**PR and merge:** pushed after this commit, one PR, merged with a merge commit on the 7 required checks. The PR number,
the merge commit and the post-merge CI and CodeQL runs are in `claude-shared\handoffs\code-instructions-desktop-2026-12-16.md`
(this report is part of the merged branch, so it can't name its own merge commit).

No D57 Code decision.
