# Run report: border colour utilities apply (D55, PD126)

Prompt: `docs/claude/overnight-prompt-border-colours-2026-12-15.md` (Desktop's D55). Run by Claude Code on 2026-12-15,
fully autonomous. Branch `fix/border-colours-2026-12-15`, from `befd74d` (#78). Decisions: PD126 carried out, D55-C1 to
D55-C4. No STOP; PD65's rerun: not needed.

This report is in the branch's records commit, so it is written before the pull request exists. The PR number, the
checks and the merge commit are in `claude-shared\handoffs\code-instructions-desktop-2026-12-15.md`.

## 1. What was built

| # | Change | Commit |
|---|---|---|
| 1 | `index.css`: the global `* { border-color: var(--color-border); }` moves from unlayered CSS into `@layer base`, after the existing base block (and so after Tailwind's preflight, imported on line 1). Every element keeps `--color-border` by default; a `border-<colour>` class on it now wins. The comment on `--color-rule` says so | `b5c2fed` |
| 2 | §2's follow-up: five rendered controls whose new border colour measured under 3:1 lose the colour class and keep today's `--color-border` (§4) | `84424a9` |
| 3 | Tests: `borderColourLayer.test.ts` (Vitest), `e2e/border-colours.spec.ts` (Playwright, both projects) | `27305f0` |
| Records | Decisions Log (PD126, D55-C1 to C4), `frontend.md` (initials circle; a "Border colours paint" rule), this report and its screenshots, the prompt copy | this commit |

**Pseudo-elements.** The selector stays exactly `*`. Tailwind v4's upgrade guide puts `::before`, `::after`,
`::backdrop` and `::file-selector-button` in this rule too; they were left out (PD126's scope), so pseudo-element borders
keep preflight's `currentColor`, as they always have. The before/after check recorded `::before`/`::after` borders and
none changed.

**No backend change**, no C# change, no package, no new raw palette class, no token value changed.

## 2. The count (`git grep` over `frontend/src` on `befd74d`, variants such as `hover:` stripped, tests included)

| Class | Uses | Note |
|---|---|---|
| `border-input` | 30 (28 outside tests) | same value as `--color-border`: no visible change. Desktop counted 29 |
| `border-destructive` | 21, plus `/30`, `/40` ×5, `/50`, `/60` | |
| `border-primary` | 12, plus `/40` ×2 | |
| `border-transparent` | 6 | |
| `border-border` | 6, plus `/40` ×6, `/50` ×2, `/60`, `/70` | |
| `border-ring` | 3 | all `hover:`; `--color-ring` is 7.36 to 9.82:1 on canvas and surface (index.css) |
| `border-rule` / `divide-rule` | 4 / 2 | not in Desktop's list; decorative, lighter than `--color-border` |
| Raw palette borders | amber-500/20, /30 ×6, /40 ×2, amber-500, amber-400/40, amber-600/30, violet-500, /20, /30, red-500/20, /30, green-200, green-500/20, green-800, blue-500/20, zinc-800 ×2, zinc-700/60 | all on the raw-palette allowlist |

## 3. The before/after check (§3)

A scratch script (session scratchpad, not committed) opened each page on `main` (`befd74d`, checked out) and on the
branch (`84424a9`), against the local app (real API, local seed), in both colour schemes, at 1280×900 and, for public
and sign-in pages, also at 390×844: **100 page states each side**. For every element and `::before`/`::after` with a
border width over 0 it recorded a DOM-path key, the four computed `border-*-color` values and the class list, and, for
each border colour class on the element (or a `divide-<colour>` on its parent), the colour that class gives at that
spot (a probe element with the same expression).

**Result: 234 elements changed, every one explained by its own class (or its parent's `divide-rule`). No element
without a colour class changed.** Four keys differed between the two loads: tooltip spans keyed by React `useId`; matched
by label and classes, their colours are identical (D55-C4).

**Local data for the check** (local dev database only): the demo creator got a draft track "D55 border check" (status
Uploaded, for the upload form), and the three demo accounts' onboarding tours were marked done. The genre `synthwave`
already existed; with no visible tracks it isn't a Genre option, so `?genre=synthwave` sets the filter (the trigger is
active) without a value. `?vocals=Instrumental` was added as a second active-filter state.

**Pages and states** (all rendered): `/`, `/discover` (unfiltered, `?genre=synthwave`, `?vocals=Instrumental`),
`/search?q=a`, `/search?q=check` (results with type tabs), `/track/ef10-check-track`, `/release/ef10-check-release`,
`/artist/cato-demo`, `/charts/top-100`, `/genre/synthwave`, the public header signed in; `/login` empty, submitted
empty, wrong password; `/register` empty, submitted empty, invalid email and short password; `/account`,
`/account/delete` submitted empty and with its confirmation dialog open (never confirmed), `/account/change-email`,
`/account/set-password`; My Tracks, the upload form (the draft track's page), a published track's edit page; admin
Genres, Moderation, a creator's detail page, Plans, New plan; a Sonner toast ("Link copied" from a row's menu) and the
Radix dialog above.

- The upload form can't be "submitted empty": the "New track title" button is disabled while the title is empty.
- `/account/set-password` for an account that has a password shows its explanation page; that is what was captured.
- Charts are empty locally (no plays), so the chart pages show their empty state.

### Changed elements (final state)

Colours are the computed values; `oklab(… / 0.4)` is the token at 40 %. Pages are the scenario names above; "Captures"
counts page × scheme × width.

| Element | Class | Pages (states) | Light: before → after | Dark: before → after | Captures |
|---|---|---|---|---|---|
| a  For creators» | `border-primary` | home, discover, discover-genre, discover-vocals, search, track, release, creator-page, charts, genre, search-results, toast | #80718D → #751FFF | #877A93 → #863BFF | 46 |
| li  EF10 check trackAI-assistedC | `page-md:border-rule, divide-rule (parent divide)` | home | #80718D → #B6ABBF | #877A93 → #514758 | 2 |
| div "cover-placeholder" | `border-rule` | home, discover, creator-page, search-results, home-signed-in, toast | #80718D → #B6ABBF | #877A93 → #514758 | 30 |
| footer "Site footer" HelpPrivacy PolicyTerms of S | `border-border/40` | home, discover, discover-genre, discover-vocals, search, track, release, creator-page, charts, genre, search-results, home-signed-in, toast | #80718D → oklab(0.572 0.029 -0.036 / 0.4) | #877A93 → oklab(0.600 0.025 -0.031 / 0.4) | 50 |
| div "track-list-header" 1 trackSortNewest firstGenre | `border-rule` | discover, home-signed-in, toast | #80718D → #B6ABBF | #877A93 → #514758 | 10 |
| button [combobox] Genre» | `border-primary` | discover-genre | #80718D → #751FFF | #877A93 → #863BFF | 4 |
| button [combobox] VocalsInstrumental (no vocal | `border-primary` | discover-vocals | #80718D → #751FFF | #877A93 → #863BFF | 4 |
| div [img] "Cover of EF10 check release" | `border-rule` | track, release, my-tracks | #80718D → #B6ABBF | #877A93 → #514758 | 10 |
| div "track-list-header" TitleLength» | `border-rule` | release | #80718D → #B6ABBF | #877A93 → #514758 | 4 |
| div "track-list-header" TitleGenreReleasedLength» | `border-rule` | creator-page | #80718D → #B6ABBF | #877A93 → #514758 | 4 |
| a  All» | `border-primary` | search-results | #80718D → #751FFF | #877A93 → #863BFF | 4 |
| a  Tracks» | `border-transparent` | search-results | #80718D → transparent | #877A93 → transparent | 4 |
| a  Releases» | `border-transparent` | search-results | #80718D → transparent | #877A93 → transparent | 4 |
| a  Creators» | `border-transparent` | search-results | #80718D → transparent | #877A93 → transparent | 4 |
| span | `border-border/50` | login-empty, login-submitted-empty, login-wrong-password | #80718D → oklab(0.572 0.029 -0.036 / 0.5) | #877A93 → oklab(0.600 0.025 -0.031 / 0.5) | 12 |
| div [alert] Invalid credentials.» | `border-destructive/50` | login-wrong-password | #80718D → oklab(0.550 0.192 0.104 / 0.5) | (no change) | 2 |
| div  Already have an account? Sig | `border-border/50` | register-empty, register-submitted-empty, register-invalid | #80718D → oklab(0.572 0.029 -0.036 / 0.5) | #877A93 → oklab(0.600 0.025 -0.031 / 0.5) | 12 |
| section  Delete this trackDeleting re | `border-destructive/40` | upload-form, track-edit | #80718D → oklab(0.550 0.192 0.104 / 0.4) | #877A93 → oklab(0.396 0.120 0.058 / 0.4) | 4 |
| p [status] This track has no genre yet. | `border-amber-500/30` | track-edit | #80718D → oklab(0.769 0.064 0.177 / 0.3) | #877A93 → oklab(0.769 0.064 0.177 / 0.3) | 2 |
| button [switch] "Monthly price" | `border-transparent` | admin-plan-new | #80718D → transparent | #877A93 → transparent | 2 |
| button [switch] "Yearly price" | `border-transparent` | admin-plan-new | #80718D → transparent | #877A93 → transparent | 2 |
| button [switch] "Allow branding removal" | `border-transparent` | admin-plan-new | #80718D → transparent | #877A93 → transparent | 2 |
| button [switch] "API access & webhooks" | `border-transparent` | admin-plan-new | #80718D → transparent | #877A93 → transparent | 2 |
| div  Sign inEmailPasswordRemember | `dark:border-zinc-700/60` | login-empty, login-wrong-password | (no change) | #877A93 → oklab(0.37 0.004 -0.013 / 0.6) | 4 |
| div  Sign inEmailEmail is require | `dark:border-zinc-700/60` | login-submitted-empty | (no change) | #877A93 → oklab(0.37 0.004 -0.013 / 0.6) | 2 |
| div [alert] Invalid credentials.» | `dark:border-destructive` | login-wrong-password | (no change) | #877A93 → #7F1D1D | 2 |
| div  Create your accountYour play | `dark:border-zinc-800` | register-empty, register-submitted-empty, register-invalid | (no change) | #877A93 → oklch(0.274 0.006 286.033) | 6 |

**Not changed any more** (the first pass, before the follow-up, changed them; commit 2 restored today's look): invalid
inputs and select triggers, "Delete track", the signed-in initials circle, "Add a new plan".

**Screenshots** (`run-report-border-colours-2026-12-15/`, 15 pairs, full page, `<scheme>-<page>-<width>-before|after.png`):
Discover with Vocals set (light, dark), Discover with the genre set at 390, Home (light), the signed-in public header
(dark), a release (dark), search results with tabs (light), sign-in with a wrong password (light, dark), sign-up invalid
(light, dark), a track's edit page (light, dark), New plan (dark), the upload form (light).

## 4. Contrast (WCAG 1.4.11, 3:1)

`scripts/measure-rendered-contrast.ts` (border mode, D54-C2), on the branch:

| What | Light | Dark |
|---|---|---|
| Discover filter border | 3.99:1 | 4.46:1 |
| Discover filter border, active (`border-primary`, now painting) | 5.49:1 | 3.48:1 |

The same border mode from a scratch copy, for the controls whose class starts to paint (against the local app; "behind"
is the parent's background, as in the script; "inside" the control's own):

| Control (class) | Light | Dark | Outcome |
|---|---|---|---|
| Invalid input, select or textarea (`aria-invalid:border-destructive`) | 5.34:1 | **1.77:1** (1.65:1 on the delete-account card) | class removed (D55-C1) |
| "Delete track" (`border-destructive/60`) | **2.86:1** | **1.33:1** | class removed |
| Signed-in initials circle (`border-primary/40`) | **1.99:1** | **1.52:1** | class removed |
| "Add a new plan" tile (`border-border/40`, `hover:border-border/70`) | **1.62:1** | **1.74:1** | classes removed |
| "For creators" link (`border-primary`) | 5.50:1 | 3.48:1 | kept |
| Plan switch, off: the filled track (`border-transparent`) | 4.43:1 | 4.13:1 | kept (D55-C2) |
| Plan switch, on | 6.08:1 | 3.22:1 | kept |
| Today's boundary (`--color-border`, what the removed ones keep) | 3.99:1 | 4.46:1 | |

The other rendered border colour classes are on decorative lines and containers (footer, list headers, cover
placeholders, the sign-in and sign-up cards, the delete-track section, the alert and status boxes): out of the
follow-up's scope, unchanged in code. The same conditional `border-destructive` on the creator-profile (admin), feedback
and support forms was removed too: same token on the same surfaces as the measured fields. The script's one older
"Fail" row is a disabled button's text (3.31:1, light), unrelated to borders and exempt as disabled.

## 5. Benchmark (§8)

Read on 2026-12-15 (all three loaded):
- https://www.w3.org/WAI/WCAG22/Understanding/error-identification.html (3.3.1): "the item that is in error is
  identified and the error is described to the user in text"; colour is "perfectly acceptable … in addition to the text
  description". Every form here already says the error in text under the field (`role="alert"`).
- https://www.w3.org/WAI/WCAG22/Understanding/use-of-color.html (1.4.1): colour must not be the only means; failure F81
  is "identifying required or error fields using color differences only". With D55-C1 the invalid field keeps its grey
  boundary, its text error and its red focus ring, so colour is not the only cue.
- https://www.w3.org/WAI/WCAG22/Understanding/non-text-contrast.html (1.4.11): the visual information needed to identify
  a component and its states needs 3:1 against adjacent colours; the colour change between two states needn't, but "the
  component must not lose contrast with the adjacent colors". That is why a dark red at 1.77:1 can't replace a 4.46:1
  boundary. (The fetch returned the page truncated after about 40,000 characters; the quotes are from the part read.)

Peer music stores can't be fetched automatically (D54 §2.2); no claim is made from memory.

## 6. Help surfaces

**No Help change.** No behaviour, wording or flow changes. `helpContent.ts` and `public/user-manual/index.html` were
re-read: no sentence describes a border colour ("highlighted" and "a red number" are about fills and badges), and no
tour step points at a border.

## 7. Open for Phi

- **Invalid fields in red?** Light could show a 5.34:1 red border, but dark `--color-destructive` is a fill colour
  (#7F1D1D). A red boundary in dark needs a lighter token for borders (for example the destructive text colour); that is
  a design decision (§9), not made here.
- **Dormant and unused components** keep classes that would fail 3:1 if they rendered (D55-C3): Subscription
  oversight's `border-destructive/40` button, the promo-code forms' `border-destructive`, `FileUploadField`'s
  `border-destructive` (unused). `MarketingCtaRow`'s `border-violet-500` (dormant pricing page) was not measured.
- The sign-in card's dark border (`dark:border-zinc-700/60`) and the sign-up card's (`dark:border-zinc-800`) now paint
  and are much fainter than before: decorative, kept as their classes ask; see the screenshots.

## 8. Suite on the branch

| Suite | `main` (`befd74d`, rerun here) | Branch (`27305f0`) |
|---|---|---|
| Unit | 2414 | 2414 |
| Integration | 672 | 672 |
| Vitest | 1908 | 1911 (+3: `borderColourLayer.test.ts`) |
| Playwright | 338 | 344 (+6: three tests, both projects) |
| `test:csp` | 16 | 16 |
| Lint | 0 / 7, raw-palette ok | 0 / 7, raw-palette ok |
| Entry chunk | 299.7 KB of 325 KB | 299.6 KB of 325 KB |

Build 0 warnings, `dotnet format --verify-no-changes` and `tsc -b` clean. Every suite was green on its first run, one
step after another. Both new tests were also run against `main`'s `index.css`: the Vitest guard fails 2 of 3 and the
Discover e2e test fails, so they catch the old rule (the other two e2e tests guard the default and the field's own
class, and pass either way by design).

## 9. Verify locally

```bash
cd frontend
node node_modules/vitest/vitest.mjs run src/shared/__tests__/borderColourLayer.test.ts src/features/public
PLAYWRIGHT_PORT=5180 node node_modules/@playwright/test/cli.js test e2e/border-colours.spec.ts
node node_modules/vite/bin/vite.js --port 5099 --strictPort      # in another terminal, then:
PLAYWRIGHT_BASE_URL=http://localhost:5099 node scripts/measure-rendered-contrast.ts
```

To see the change: run the app (`.claude/skills/run-synthcrate-app/start.sh`), open `/discover?vocals=Instrumental`
(the Vocals trigger and "For creators" are violet), `/search?q=<a title>` (the current type is underlined) and `/login`
in a dark browser (the card's border is faint).
