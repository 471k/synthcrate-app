# Run report: the Pressing theme, run 1 of 4, foundation (D63)

Prompt: `docs/claude/overnight-prompt-theme-foundation-2026-12-23.md` (Desktop). Run by Claude Code on 2026-12-24 (Europe/Paris), fully
autonomous, on `feat/theme-foundation-2026-12-23` from `main` = `51411a5` (D62's merge). Decisions: PD161 to PD163 (Phi) recorded;
Code's own PD169 to PD173. Frontend only: no C#, no migration, no package. The merge outcome is in `claude-shared\handoffs`, since
this report precedes the merge.

## 1. What was built

| Phase | Change | Commit |
|---|---|---|
| A | One dark palette, on `:root`, for every page. The light values, the After Hours scope and every `prefers-color-scheme` rule are gone; `dark:` classes always apply. Browser controls, `theme-color` and the manifest are dark too | `5f29968` |
| B | Bricolage Grotesque 700 for page titles: every `h1`, and `CardTitle` where it is the page's title. 21.6 KB, self-hosted, OFL | `adff10a` |
| C | Raised keys, cut channels and quiet panels in the shared controls. The green key has a still halo, except in the admin area. Pressing moves a key 2 px, not under `prefers-reduced-motion` | `b18acf2` |
| D | Violet and other raw colours outside dormant modules moved to tokens; the palette guard's list went from 198 to 173. App icons and favicon in the new colours | `cf6861e` |
| Records | Decisions Log, `frontend.md`, `ui-reference`, fonts README, this report, its screenshots and the prompt | the docs commit |

## 2. Contrast

Measured three ways: in the unit test (`pressingTheme.test.ts`), by `scripts/check-contrast.ts` (81 pairs) and as rendered
(`scripts/measure-rendered-contrast.ts`). **No pair in the prompt's §2 is under its minimum, and the lowest of each matches Desktop's
number**, except the link: 11.07 on accent here, 11.01 on `primary/15` there. Both pass.

| Colour | Canvas | Card | Popover | Muted | Accent | Well | Minimum |
|---|---|---|---|---|---|---|---|
| foreground | 16.45 | 15.41 | 14.41 | 12.69 | 11.66 | 17.54 | 4.5 |
| muted-foreground | 7.93 | 7.42 | 6.94 | 6.12 | 5.62 | 8.45 | 4.5 |
| link | 15.62 | 14.63 | 13.68 | 12.05 | 11.07 | 16.65 | 4.5 |
| destructive-text | 9.08 | 8.51 | 7.96 | 7.01 | 6.43 | 9.68 | 4.5 |
| success-text | 14.15 | 13.25 | 12.39 | 10.92 | 10.03 | 15.09 | 4.5 |
| warning-text | 11.90 | 11.14 | 10.42 | 9.18 | 8.43 | 12.68 | 4.5 |
| info-text | 10.13 | 9.49 | 8.87 | 7.81 | 7.18 | 10.80 | 4.5 |
| border, input | 4.92 | 4.61 | 4.31 | 3.80 | 3.49 | 5.25 | 3 |
| ring | 16.45 | 15.41 | 14.41 | 12.69 | 11.66 | 17.54 | 3 |
| primary, as a mark | 14.15 | 13.25 | 12.39 | 10.92 | 10.03 | 15.09 | 3 |
| line-ai | 7.56 | 7.08 | 6.63 | 5.83 | 5.36 | 8.06 | 3 |
| line-person | 7.95 | 7.45 | 6.97 | 6.14 | 5.63 | 8.48 | 3 |

| On a coloured surface | Ratio | Minimum |
|---|---|---|
| Dark ink on primary / on hover | 13.14 / 13.63 | 4.5 |
| White on destructive | 6.54 | 4.5 |

**As rendered:** 24 measurements, 5 elements not on the pages it opens, 1 under 4.5: a disabled button at 4.35 (WCAG exempts disabled
controls).

**Not in §2, worth knowing:** the destructive fill against the page is 2.84:1. A destructive button is still recognisable by its label
(6.54) and its raised edge, so nothing fails, but the fill alone wouldn't carry it.

## 3. Sizes

| | Before | After | Limit |
|---|---|---|---|
| Entry chunk (gzip) | 303.6 KB | 303.7 KB | 306 KB |
| Built CSS, all files | 116,746 bytes | 112,511 bytes | 134,257 (15% more) |

## 4. Tests

| Suite | Baseline (`51411a5`) | This branch |
|---|---|---|
| Vitest | 2028 | **2018** |
| Playwright | 394 (197 light, 197 dark) | **208** (dark) |
| test:csp | 18 | **18** |
| ESLint | 0 errors, 7 warnings | 0 errors, 7 warnings |

**Why Playwright went down.** There was one full run per colour scheme. With one palette the light run would repeat the dark one, so it is
gone, as the prompt asked. `e2e/dark-only.spec.ts` replaces it: under a light device setting, `/`, `/discover`, `/login` and a dialog
compute the same colours as under dark. `e2e/pressing-controls.spec.ts` is new too: button heights unchanged, the press, no halo in the
admin area or its dialogs, borders and focus in forced colours, axe on a form with errors.

**Why Vitest went down.** The tests of the two-theme scope went with the scope. No threshold was loosened.

**Linux, before the PR.** D62's first CI run failed on a width that differs between Windows and Linux, so this branch's whole browser suite
was also run in a Linux container, against the built site: 204 of 208. The other four passed there against the dev server, which is what
CI uses. Two of them can only pass on it, one needs the notification endpoint, and the fourth is the first known gap in §8.

Every suite passed in full on the final code, on the first try. Unit and integration (.NET) were not run here, because the branch holds
no C#; CI runs them.

`dotnet format --verify-no-changes`: clean, and the branch holds no C#.

## 5. Deviations

1. **The shadows go through Tailwind's `--tw-shadow`** (PD169). With the prompt's plain `box-shadow`, the raised edge vanished whenever
   the focus ring showed.
2. **A panel keeps a transparent border** (PD170), so no box changes size and forced colours still show an edge.
3. **Two sizes changed, each for a measured reason.** A `secondary` button is 2 px wider, because the prompt gives it a border. The tab
   strip in Moderation is 12 px taller: its tabs are 44 px and stood in a 40 px strip, which nobody saw until the open tab became a
   raised key that stuck out below it.
4. **The favicon changed with the app icons** (PD171); it is documented as the same mark. `og-image.png`, the share image, is still
   violet: it belongs to the public pages' run.
5. **`outline-hidden` instead of `outline-none` in the shared controls** (PD172). In forced colours the focus ring disappears and the old
   class left no focus sign.
6. **An invalid field's focus ring takes the light red (`destructive-text`),** as its border already did. The dark red measured 2.66:1 on a
   panel.
7. **A number card that links somewhere lights its edge on hover** (`KpiCard`). The panel's gradient hides the old background tint. Today
   only the billing dashboard has such cards, and it is dormant; the card itself is shared with Live Traffic.
8. **The visitor map's own light grey is gone.** It showed until the map's tiles arrived.
9. **The three violet buttons on the sign-in and sign-up pages moved from phase D to phase C.** Phase C's new focus test found their violet
   focus ring on the green key.
10. **The prompt's public copy is shortened in two places** (a private link and one note), because this repository is public. The full
    text is in `claude-shared\handoffs`.
11. **The code was drafted while D62 waited for its checks,** then applied to this branch phase by phase, each phase with its own checks.

## 6. Benchmark

- **Dark only.** beatport.com answered HTTP 403 to automated reads, so whether Beatport offers a light mode is **not verified**. Dark only
  is Phi's decision either way (PD162).
- **Raised keys** are a deliberate divergence from Beatport's and Traxsource's flat controls (brand). WCAG 1.4.11 holds on every edge.

## 7. Help surfaces

No Help change in any phase. The Help articles, the manual and the tours name controls by label. None of them mentions "light", "dark",
"theme", "violet", "purple" or "outlined" in a sentence about the site's look. The manual keeps its own colours until run 2.

## 8. Known gaps

- **Already on `main`, not caused or fixed here: on the built site, Back often returns to the wrong place in a list.** After a full page
  load, going back to Discover opened it at 221 px instead of 500 in 8 of 10 tries, on D62's build and on this one alike: the page is
  still short when the position is restored. `scroll-restoration.spec.ts` covers it, but the suite runs against the dev server, where it
  passes. Needs its own fix.
- **Dormant modules still have raw colours** (PD128): `MarketingCtaRow`, `PricingPage`, `PlanManagementPage`, `PlanEditPage`,
  `PromoCodeCard` (its hover tint is hidden by the panel too), `PromoCodeDetailPage`, `PlatformReferralPage`. `MarketingCtaRow` is the one
  place left with white text on violet.
- **Flares** (PD163) are not built; they belong to the public pages.
- **The share image is violet,** and the "S" mark is still a placeholder (UX6).
- **The map's tiles were not seen:** the checks block every outside request.

## 9. Open decisions

- None that blocks. For run 2: the share image's look, and whether the embeds and the crawler pages take the theme.

## 10. Verify locally

```bash
cd frontend && pnpm install --frozen-lockfile
pnpm exec tsc -b && pnpm lint && pnpm test && pnpm build && pnpm check:bundle
node scripts/check-contrast.ts                       # 81 pairs
grep -lE 'prefers-color-scheme|after-hours|data-theme' dist/assets/*.css   # nothing
pnpm exec playwright test && pnpm test:csp
```

Open the site with the device set to light: every page is dark from the first frame. Tab through the sign-in page: the focus ring is light,
with a gap around the green button. Open a dialog in Admin: its green button has no halo.

## 11. Screenshots

Before and after, at 1280 and 390 px, in `docs/claude/run-report-theme-foundation-2026-12-23/`: `before-<screen>-<width>` and
`after-<screen>-<width>` for `home`, `discover`, `chart`, `track`, `sign-in`, `form-errors`, `dialog`, `toast`, `my-tracks` and
`moderation`, plus `sign-in-1280-text-200` (text at 200%) and `discover-1280-forced-colors`.
