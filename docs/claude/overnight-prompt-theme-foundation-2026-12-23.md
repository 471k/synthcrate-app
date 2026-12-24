# Overnight prompt: the Pressing theme, run 1 of 4: foundation (D63, 2026-12-23)

**Requester:** Phi, chat, 2026-12-23 20:41: "i approve. continue with everything else", after judging six screens.
**Origin:** design canvas "SynthCrate home front", page "New theme: Pressing"
(private; link left out of this public copy). Code does not need it: every value is in this file.
Facts read by Desktop from `main` `56f69fb` on 2026-12-23.
**Mode:** fully autonomous, no user present. Never stop to ask; a STOP ends the run with nothing pushed.
**Order:** after D62 (`desktop-prompt-discover-audit-2026-12-23.md`) has merged.
**Scope:** frontend only: tokens, one font, shared controls, and raw colours that would clash. No page changes its layout.
**GitHub:** one branch, one PR; Code merges it itself under PD145 when §9 is clean, the 7 required checks are green on the PR
head, there is no conflict and no STOP. Never push to `main`, never force-push, no closing keyword followed by `#<number>`.
**Deploying:** not part of this run. CD stays disabled, so no visitor sees the site between the four runs.

```bash
git status --short          # first. Dirty: commit `chore: checkpoint before theme-foundation`, never a stash
git checkout main && git pull --ff-only && git checkout -b feat/theme-foundation-2026-12-23
git config core.hooksPath .githooks
```
Leave the untracked `.claude/settings.local.json` out of every commit.

## 0. Live-state check (report and STOP if it differs)

```bash
git fetch --prune origin
git log --oneline -1 origin/main      # D62's merge commit ("... feat/discover-audit-2026-12-23")
git log --oneline 56f69fb..origin/main --first-parent    # only D62's merge
gh pr list --state open --json number,author --jq '.[] | "\(.number) \(.author.login)"'   # Dependabot only
gh api repos/471k/synthcrate-app/code-scanning/alerts --jq '[.[] | select(.state=="open")] | length'   # 0
```
**Baseline:** the counts in D62's run report, rerun once. If D62 stopped or is not merged: STOP.

## 1. Decisions

Record in the `architecture.md` Decisions Log:
- **PD161 The Pressing theme replaces After Hours on every page** (ends UX7's palette and PD130's "no full reskin"): neutral
  charcoal, record grooves, raised keys and cut channels, one glowing green accent. Blue and orange stay reserved for the
  five lines (PD133, unchanged). Built in four runs: foundation; public pages; sign-in, account and creator; admin.
- **PD162 Dark only.** The site no longer follows `prefers-color-scheme` (ends UX1's and UX7's "not forced dark").
- **PD163 Motion and glow.** Flares move only while a track is playing; button halos are still; nothing moves under
  `prefers-reduced-motion`; on slow phones the flares may stay still; no glow in the admin area.

PD158 to PD160 (home page, featured track, Charts menu) belong to run 2 (D64). Code's own decisions continue after D62's.

**Open, flag only:** the logo and app icon art (UX6 placeholder); final copy (Marketing).
**The look:** Pressing is SynthCrate's own design. Don't take colours, CSS values, layouts, wording or images from any other site, and
don't "correct" these values toward one. (Shortened in this public copy; the full text is in `claude-shared\handoffs`.)

## 2. The values

Ratios are Desktop's calculations (WCAG 2.1 formula). **Measure them again**, first in the unit test, then rendered
(`scripts/measure-rendered-contrast.ts`).

| Token | Value | Lowest ratio Desktop found |
|---|---|---|
| `--color-background` | `#131314` | |
| `--color-card` | `#1A1A1B` | |
| `--color-popover` | `#202022` | |
| `--color-secondary`, `--color-muted` | `#2A2A2C` | |
| `--color-accent` (hover surface, not the brand accent) | `#303033` | |
| `--color-foreground`, `card-`, `popover-`, `secondary-`, `accent-foreground` | `#F1F1F2` | 11.66 on accent |
| `--color-muted-foreground` | `#A9A9AD` | 5.62 on accent |
| `--color-primary` | `#6CFF3A` | 10.03 as a mark on accent |
| `--color-primary-foreground` | `#0E1F07` | 13.14 on primary; 8.63 on primary at 80% over canvas |
| `--color-primary-hover` | `#8CFF62` | 13.63 with the dark ink |
| `--color-link` | `#B4FF93` | 11.01 on `primary/15` |
| `--color-ring` | `#F1F1F2` | 11.66 |
| `--color-border`, `--color-input` | `#838388` | 3.29 on a key's top (`#343437`); 3.49 on accent |
| `--color-rule` (decorative only) | `#363638` | |
| `--color-destructive` / `-foreground` | `#B3261E` / `#FFFFFF` | 6.54 |
| `--color-destructive-text` | `#FF9A8F` | 6.43 |
| `--color-success-text` | `#6CFF3A` | 10.03 |
| `--color-warning-text` | `#EBCB8C` | 8.43 |
| `--color-info-text` | `#8CC4FF` | 7.18 |
| `--color-line-ai` / `--color-line-person` | `#5AA9FF` / `#FF8A4D` (today's dark values) | 5.36 / 5.63 |
| `--color-cover-1..8-from/to` | today's dark pairs | decorative |
| `--color-well` (new: cut channels, fields) | `#0A0A0A` | |

White text on the green is 1.31:1. **Every `text-white` on the brand colour must become `text-primary-foreground`.**

Radius: `--radius` 8px, `sm` 6px, `md` 10px, `lg` 12px, `xl` 16px; `xs` stays 2px.
Headline face: `--font-display: "Bricolage Grotesque", var(--font-sans)`, weight 700.

## 3. The change

### Phase A. One dark palette

**Today** (`frontend/src/index.css`): light values in `@theme`; two `@media (prefers-color-scheme: dark)` `:root` blocks; the
`[data-theme="after-hours"]` block with a second selector for portals and a third for the toaster; the same in dark; and a
`@layer base` block that sets `color` on those selectors.

**Target:** the §2 values once, in `@theme`. Delete both dark `:root` blocks, both scoped blocks and the scoped `color` block:
with the palette on `:root`, body, portals, toasts and the pre-React page get it by inheritance, so the scope has no job left
and there is no white flash before the app mounts.
- `AppThemeScope` stays as the painting box (`min-h-screen bg-background`) without `data-theme`; correct its comment.
  Grep `after-hours` and `data-theme` in `src`, `e2e`, `e2e-csp`, `scripts`: nothing may read them afterwards.
- `:root { color-scheme: dark; }`, so native controls and scrollbars are dark. `index.html`: `<meta name="color-scheme"
  content="dark">`, `theme-color` `#131314`. `public/manifest.json`: `background_color` and `theme_color` `#131314`.
- **`dark:` variants** (101 uses, 28 files) follow the media query by default, so a visitor in light mode would get light
  leftovers. Declare `@custom-variant dark (&:where(*));`, which always applies, and prove it on the **built** CSS: no
  `prefers-color-scheme` left in `dist/assets/*.css`. If this form doesn't compile that way in the installed Tailwind, find one
  that does and record it; don't edit 28 files by hand.
- The Leaflet dark rules leave their media query and always apply. The Sonner variables stay; check them against §2.
- Keep the D55 `@layer base` border rule and every comment that still explains something. Remove comments about light mode.

**Tests.** `afterHoursTheme.test.ts` becomes `pressingTheme.test.ts`: one palette; no `prefers-color-scheme` in `index.css`; every
pair in §2 at 4.5:1 for text and 3:1 for boundaries and lines, on canvas, card, popover, muted, accent and well; the ink on
primary, on hover and at 80% and 90% opacity; `--color-rule` differs from `--color-border`. Update `toastTheme`,
`invalidFieldBorder`, `overlayAfterHoursScope` (now: an overlay needs no scope), `sonner`, `AppThemeScope`, `typography`,
`hardcodedTextColourContrast`, `chartColorTokens` and the four layout tests. Never loosen a threshold to pass.
**Playwright:** the two projects differ only by colour scheme (`playwright.config.ts` lines 36 to 54). Keep `chromium-dark` for
the full suite and replace the light one with one spec: under `colorScheme: "light"`, `/`, `/discover`, `/login` and a dialog
compute the same colours as under dark. The total falls to about half; explain the new number in the report.

**Benchmark.** ui-reference §0.3 records following the device as our divergence from Beatport's dark site; this ends it. Desktop's
search on 2026-12-23 found no current source on whether Beatport offers a light mode, so treat that as **not verified**: check
beatport.com and cite what you see, or say it couldn't be checked. Dark only is Phi's decision either way. **Help:** search the Help articles and the manual for "light", "dark", "theme" and "violet";
correct what is no longer true, else state "no Help change".

Commit: `feat(theme): one dark Pressing palette`.

### Phase B. Headline face

- Add `public/fonts/bricolage-grotesque-700.woff2`: weight 700, normal width, Latin plus ë Ë ç Ç €, under 40 KB, with
  `Bricolage-Grotesque-OFL.txt` beside it. Source: the designer's repository,
  https://github.com/ateliertriay/bricolage, which states the SIL Open Font License 1.1 (checked by Desktop 2026-12-23). It is a
  variable font: ship one static 700 instance, subset once, as the fonts README describes for the others. Confirm the licence
  in the file itself; if it differs, or the source isn't reachable: skip this phase, let `--font-display` resolve to
  DM Sans 600, and report. A font file is not a package, but record it as a new asset. Never load it from a font service.
- `@font-face` as the others, `font-display: swap`. No preload.
- Use it through a `font-display` utility on page titles only: every `h1`, plus `CardTitle` where it is a page's main title.
  `font-display` with `font-bold tracking-tight`. Body, controls, tables and small headings stay DM Sans.
- Bodoni stays the wordmark's alone.

**Tests:** `typography.test.tsx`: the allowed face list gains exactly this one, licence present, no third-party origin.
Check `font-src` in `nginx.conf.template` and run `test:csp`. **Benchmark:** none needed (brand choice). **Help:** no Help change.

Commit: `feat(theme): headline face`.

### Phase C. Shared controls

Add to `index.css` as `@utility`, then use them in the primitives. Shadows are values, not new colours:
```css
@utility surface-plate { /* raised panel */
  background-image: linear-gradient(180deg, #242426, var(--color-card) 260px);
  box-shadow: inset 0 1px 0 rgb(255 255 255 / .09), inset 0 -2px 0 rgb(0 0 0 / .32), 0 2px 0 #060606, 0 28px 48px -22px rgb(0 0 0 / .85); }
@utility surface-quiet { /* the default Card: flatter, for dense pages */
  background-image: linear-gradient(180deg, #202022, var(--color-card) 120px);
  box-shadow: inset 0 1px 0 rgb(255 255 255 / .09), 0 1px 0 #060606, 0 14px 24px -18px #000; }
@utility surface-well { /* cut into the page */
  background-color: var(--color-well);
  box-shadow: inset 0 3px 7px rgb(0 0 0 / .9), 0 1px 0 rgb(255 255 255 / .13); }
@utility key-raised {
  background-image: linear-gradient(180deg, #343437, #222224);
  box-shadow: inset 0 1px 0 rgb(255 255 255 / .28), 0 3px 0 #060606, 0 10px 14px -8px rgb(0 0 0 / .8); }
@utility key-lit {
  background-image: linear-gradient(180deg, #B4FF93, var(--color-primary));
  box-shadow: inset 0 1px 0 rgb(255 255 255 / .6), 0 3px 0 #1D6310, var(--glow-key); }
```
`:root { --glow-key: 0 0 12px 2px rgb(108 255 58 / .45), 0 0 40px 8px rgb(108 255 58 / .24); }`

| Primitive (`shared/components/ui/`) | Change |
|---|---|
| `button.tsx` | `default`: `key-lit text-primary-foreground`. `outline`, `secondary`: `key-raised border border-input text-foreground`. `ghost`, `link`: as today with the new tokens. `destructive`: solid, raised edge, no glow. Pressed: `active:translate-y-0.5` and a shorter bottom edge, in place of `active:brightness-95`. Hover: slightly lighter. All 8 states stay |
| `card.tsx` | `surface-quiet`, `rounded-xl`, border removed where the panel edge does the job |
| `input.tsx`, `textarea.tsx`, `password-input.tsx`, `money-input.tsx`, `SelectTrigger` | `surface-well border border-input`; `aria-invalid` border and ring as today (PD127) |
| `tabs.tsx`, `toggle-switch.tsx` | list or track is `surface-well`; the active part is `key-raised` |
| `badge.tsx`, `skeleton.tsx`, `table.tsx`, `dialog`, `sheet`, `dropdown-menu`, `alert` | tokens only; check edges are visible on charcoal |

Rules:
- **Sizes, paddings and layout stay as they are**, so no page moves. Exceptions need a measured reason in the report.
- The offset ring colour (`ring-offset-background`) must still show a clear gap on `key-lit`. Focus is the light ring, never
  only the glow.
- **No movement** in this run beyond the 80 ms press. The press is off under `prefers-reduced-motion`.
- **No glow in admin (PD163):** `AdminLayout` marks its root `data-area="admin"`; `body:has([data-area="admin"]) { --glow-key: 0 0
  0 transparent; }`, so its dialogs lose the glow too.
- Forced colours: a key with no background image still needs its border. Test it.

**Tests:** `buttonStates.test.tsx`, `invalidFieldBorder.test.tsx` and the `ui/__tests__` files updated; `border-colours.spec.ts` green;
a new e2e check that a button's box height is unchanged from the baseline; the admin glow is off, including in a dialog;
axe on `/`, `/discover`, a track, `/login`, a form with errors, a creator page and an admin table.
**Benchmark.** Beatport and Traxsource use flat controls. Raised keys are a deliberate divergence (brand). WCAG 1.4.11
applies to every control edge. **Help:** Help text names controls by label, not look: check for "outlined", "violet" and
"purple"; otherwise no Help change.

Commit: `feat(ui): raised keys, cut channels and quiet panels`.

### Phase D. Colours that would clash

1. Move to tokens in `src/features/auth/components/{LoginPage,ClientRegisterPage,CreatorRegisterPage}.tsx`: `bg-violet-600
   hover:bg-violet-700 text-white border-0 focus-visible:ring-violet-500` (use `Button`'s default), `accent-violet-600`
   (`accent-primary`), `text-violet-*` links (`text-link`), the `dark:bg-zinc-900/80 dark:border-zinc-*` card overrides (delete).
   Layout of these pages is run 3's.
2. Every other violet, purple or indigo class outside dormant modules: to tokens. Status tints (amber, red, emerald, blue):
   measure on the new surfaces and change only those that fail.
3. Remove migrated entries from `scripts/raw-palette-allowlist.json`; the guard's list only shrinks.
4. Dormant modules (Billing, PromoCodes, Referrals, the pricing page): leave them (PD128), and list them in the report.
5. `scripts/generate-app-icons.mjs`: `CANVAS` `#131314`, `PRIMARY` `#6CFF3A`; regenerate the two PNGs. The "S" stays a placeholder.
6. Charts and maps (`LineAreaChart`, Live Traffic): check that series still differ and reach 3:1.

**Tests:** `pnpm lint:palette`; `hardcodedTextColourContrast.test.ts`; login and register axe scans.
**Benchmark:** not applicable (clean-up). **Help:** no Help change.

Commit: `refactor(theme): raw colours to tokens`.

## 4. Do not touch

- `chore/extraction`, commit `c2508a9`: never pushed (public repo). CD disabled.
- Any page's layout, the home page, the header, the footer, the player bar's structure: runs 2 to 4.
- `provenanceLinePaths.ts` (weights and shapes, PD135) and the meaning of blue and orange.
- The API, migrations, `k8s/`, `docker/`; the API-rendered embeds and crawler shell (they don't use `index.css`; restyling them is
  run 2's question).
- `public/user-manual/index.html`'s own palette: run 2. Only wrong sentences change here.
- Dormant modules. Dependabot PRs.

## 5. Do not build blind

- **Run 2 (D64), public pages:** the home page with a featured track (PD158, PD159), the Charts menu (PD160), the grouped footer,
  the record artwork, grooves and flares (PD163), crates for Staff picks and New tracks, Discover, charts, track, release,
  creator page, search, the player bar, the manual's colours, embeds.
- **Run 3 (D65):** sign-in, account and creator pages. **Run 4 (D66):** admin pages.
- A light theme or a theme switch. A real logo.
- `desktop-prompt-home-front-2026-12-23.md` (D61) is **superseded**: never run it.

## 6. Constraints

- No new npm or NuGet package. RTK Query for all data; no `useEffect` for fetching (approved exceptions: `conventions.md`).
- TypeScript strict, no `any`. No C# in this run; if any seems needed, STOP. (Standing rules, not triggered here: explicit
  types; MediatR and FluentValidation with a validator per endpoint; `.RequireAuthorization("<Policy>")` everywhere, or an
  AllowAnonymous row; `OwnershipGuard` and a 404 integration test on owned writes and non-public reads.)
- Tailwind classes and `index.css` only: the enforced CSP refuses `style=""`. No raw palette classes.
- No PII or IPs in logs, no secrets, no `console.log`; structured logs only.
- Entry chunk at most 306 KB. Built CSS at most 15% larger than before; report both.

## 7. After each phase

```bash
cd frontend && pnpm exec tsc -b && pnpm lint && pnpm test && pnpm build && pnpm check:bundle
pnpm exec playwright test e2e/accessibility.spec.ts e2e/border-colours.spec.ts e2e/public-page-breakpoints.spec.ts e2e/mobile-header.spec.ts
```
Phase A changes many tests at once: commit it only when all are green. Never start a phase on a red build. PD65 applies.

**STOP if** a §2 pair measures under its minimum when rendered. Report the numbers; don't pick another colour.

## 8. Docs in the same change

`frontend.md`: "Typography, radius and breakpoints" (radius scale, headline face), "Theme scope and brand mark", "Accent" (the
violet table becomes the green one, dark ink on green), a new "Surfaces and keys" section. `ui-reference-2026-11-28.md` §0.2
and §0.3. `public/fonts/README.md`. `architecture.md` Decisions Log. Leave dated reports and old decision rows as they are.

## 9. Final self-check

1. Clean build; full Vitest and Playwright; `test:csp`; lint 0 errors; sizes within §6. `dotnet format SynthCrate.slnx
   --verify-no-changes` clean, no C# diff.
2. No `prefers-color-scheme`, `after-hours` or `data-theme` in `src/` or `dist/assets/*.css`.
3. `text-white` appears on no brand-coloured surface.
4. `git diff --stat main`: only `frontend/` and `docs/claude/`; nothing from §4; no page component changed beyond classes.
5. Screenshots in the report, before and after, at 1280 and 390: `/`, Discover, a chart, a track, sign-in, a form with errors, a
   dialog, a toast, My tracks, Moderation; plus one at 200% text and one in forced colours.
6. Help checked per phase, each result stated.

## 10. Deliverables

- Commits as named, plus `docs(claude): D63 decisions, theme notes and run report`.
- `docs/claude/overnight-prompt-theme-foundation-2026-12-23.md` (this file, moved by Code) and
  `docs/claude/run-report-theme-foundation-2026-12-23.md`: built, measured contrast table, deviations, open decisions, test
  counts with the Playwright change explained, Help surfaces, known gaps, local verify commands.
- `claude-shared\handoffs\code-instructions-desktop-<date>.md`, a refresh at the top of the newest handoff, `log.md` lines.
