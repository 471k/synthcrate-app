# Run report: site-wide palette, `/discover` as music browse, template portfolio/reviews removal — 2026-11-28

**Prompt:** `docs/claude/overnight-prompt-browse-and-template-removal-2026-11-28.md` · **Branch:**
`feat/browse-and-template-removal` (from `main` at `755206a`) · **Decisions:** UX4–UX8 · **Run by:** Claude Code,
unattended, as stage 4 of `overnight-runbook-2026-11-28.md`.

## Before you deploy this branch

> This branch drops the tables for portfolio images, reviews and saved images
> (`RemoveTemplatePortfolioAndReviews`) and stops protecting portfolio objects from the orphaned-object sweep, so
> `OrphanedObjectSweepJob` will delete objects under the portfolio prefix on its next run wherever it is enabled.
> Decision UX5 assumes no deployed environment holds real data in these tables or that prefix. **Before deploying
> to any environment that has ever had users, confirm this; if it is not true, export the three tables and the
> prefix first.** Local and integration databases are unaffected (recreated from migrations).

## Progress

- [x] P1 After Hours on every SPA page (UX7); monogram placeholder (UX6)
- [ ] P2 `/discover` as the music browse page (UX4)
- [ ] P3 Remove portfolio images, reviews and saved images (UX5)
- [ ] P4 Close

## §0.1 Git and gate

`git status --short` was empty (no checkpoint needed). Gate: `PublicCatalogLayout.tsx` and `PublicCreatorPage.tsx` are
on `main` (stage 2 merged locally by the runbook). `main` also contains the AI detection run (stage 3).

## §0.2 Baseline

`main` at `755206a` has exactly the tree of `feat/ai-detection` at `d51cc65` (`git diff --stat` empty), on which the
runbook's stage 3 gate had just run every suite:

| Suite | Result |
|---|---|
| Release build | 0 errors, 0 warnings |
| Unit | 1,876 passed |
| Integration (Docker MySQL) | 345 passed |
| Frontend `tsc -b` | clean |
| Frontend lint | 0 errors, 7 warnings |
| Vitest | 1,465 passed in 139 files |
| Playwright (both colour-scheme projects) | 172 passed |

These differ from the UX1–UX3 run report's final counts (unit 1,805, integration 323, vitest 1,441, e2e 162) by the
AI detection run that landed in between. Local note: port 5173 is another app on this machine; e2e runs use
SynthCrate's Vite on 5199 with `PLAYWRIGHT_BASE_URL=http://localhost:5199`.

## P1: After Hours on every SPA page (UX7); monogram placeholder (UX6) — done

- New `shared/components/AppThemeScope.tsx`: `<div data-theme="after-hours" className="min-h-screen bg-background">`, a
  real box that paints the canvas. `main.tsx` wraps everything inside `<Provider>` in it (banner, router, toaster,
  cookie banner, traffic beacon).
- `data-theme="after-hours"` removed from `AdminLayout`, `ArtistLayout`, `ClientLayout`, `OwnerLayout` and
  `PublicCatalogLayout` (their `bg-background` kept).
- `index.css`: the After Hours comment now describes one wrapper in `main.tsx` covering every SPA page, embeds and the
  crawler shell on the unscoped tokens, `<html>`/`<body>` carrying nothing. Comments only.
- `Wordmark.tsx`: `variant?: "full" | "monogram"`; the monogram is "S" in the same family and weight, `aria-hidden`.
  `wordmarkFont.test.ts` (in `typography.test.tsx`) unchanged and green (still one consumer file).
- `BrandMark`: the pen SVG is gone; `<Wordmark variant="monogram" className="text-lg leading-none min-[400px]:hidden" />`
  plus the full wordmark. **Choice recorded:** the monogram shows **only** where the full wordmark is hidden, so the
  brand never shows twice. The breakpoint is **400 px, not the prompt's 360**: the AI detection run (stage 3, P7) had
  moved the full wordmark's cut to 400 px because the signed-out header overflowed a 360 px screen by 16 px; this run
  follows the live code (prompt: "follow what is actually there"). The link keeps `aria-label="SynthCrate home"`.
- `docs/claude/frontend.md`: new "Theme scope and brand mark" section (one wrapper; layouts must not set `data-theme`;
  the monogram is a placeholder pending a real logo); the "Public catalog layout" paragraph no longer says the layout
  sets the theme.
- Tests: vitest `AppThemeScope.test.tsx` (one scope with `bg-background` and `min-h-screen` wrapping its children; the
  monogram renders "S", `aria-hidden`, the family classes; the full name by default); the four layout tests and the
  `PublicCatalogLayout` test now assert the component sets **no** `data-theme` itself (not deleted); the stage 2/3
  page assertions likewise; `PublicPageHeader.test.tsx`: the brand link has no `<svg>` and contains the monogram.
  Playwright `accessibility.spec.ts`: "public pages outside the four layouts keep the unscoped palette" replaced by
  "every SPA page renders the After Hours palette and passes axe" (`/login`, `/register`, `/creator-register`,
  `/features`, `/faq`, `/privacy`, `/discover`, a 404 URL, and a signed-in creator profile; one scope, the After Hours
  canvas, no `data-theme` on `<html>`, axe clean; both projects). The toast test lost its "out of scope" half (there is
  no unscoped SPA page left) and now expects the toaster **inside** the scope (it mounts inside `AppThemeScope`); the
  unscoped toast tokens stay covered by `toastTheme.test.ts`, unchanged. `hardcodedTextColourContrast`,
  `afterHoursTheme`, `toastTheme` and `overlayAfterHoursScope` stayed green unchanged.

**Help:** no Help change. No article or manual section describes colours or the logo, the manual has no images, and no
tour target changed.
