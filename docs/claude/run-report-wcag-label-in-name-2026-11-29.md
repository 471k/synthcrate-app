# Run report: WCAG 2.5.3 "Label in Name" fixes (D5, 2026-11-29)

Branch `fix/wcag-label-in-name-2026-11-29`, **stacked on `chore/small-fixes-2026-11-29` (`a696816`)** on purpose:
that branch carries the Playwright config fix (SF3, `c581e87`) the local e2e run needs. This branch touches none of
the small-fixes files, so it merges cleanly after it. Prompt: `docs/claude/overnight-prompt-wcag-label-in-name-2026-11-29.md`
(Desktop's D5, run autonomously on 2026-11-30 at Phi's request, before D6 msw 3 and D8 apply-decisions).
Nothing pushed, merged or opened as a PR; PR #2 untouched.

## Progress

- [x] 0 Live state matched: `main` `8b5d0de`, 30 ahead of `origin/main`, 0 behind; `chore/small-fixes-2026-11-29`
      `a696816`; `docs/dependabot-triage-2026-11-29` `3339864`; tree clean
- [x] P1 The three fixes, the test-name updates and three WCAG 2.5.3 assertions (`0307de1`)
- [x] P2 Proven against `@axe-core/playwright` 4.14.1 on a throwaway branch (not committed, branch deleted)
- [x] Close: this report, the prompt filed

## Baseline (on `a696816`, before any change)

| Check | Result |
|---|---|
| `pnpm install --frozen-lockfile` | up to date |
| `tsc -b` | clean |
| Lint | 0 errors, 7 warnings (existing) |
| Vitest | 1427 passed (140 files) |
| Playwright, both projects (`PLAYWRIGHT_PORT=5098`, Vite without `VITE_DEV_AUTO_SIGNIN`) | 172 passed |

## P1. The fixes

| Control | Before | After |
|---|---|---|
| `UserMenu.tsx` menu button | `aria-label="User menu"` hid the chip's visible name and role | aria-label removed; `<span className="sr-only">User menu</span>` after `<UserChip>`. Name = visible text + "User menu" (compact/phone: the initial + "User menu"). `aria-expanded`/`aria-haspopup` kept |
| `UserChip.tsx` comment | "the button's aria-label still names the menu" | "the button's hidden "User menu" text still names the menu" |
| `ConnectionRow.tsx:149` | `Get ${label} verification code` | `Get verification code for ${label}` (starts with the visible text) |
| `PublicCreatorPage.tsx` social link | `aria-label={`${data.name} on ${label}`}` | aria-label removed; name is the visible content (platform label, `@handle`, badge) |

Visible text of all three controls is unchanged (the diff touches only `aria-label` attributes and one `sr-only` span).

**Test names updated:** `UserMenu.test.tsx` (2 × `"User menu"` → `/user menu/i`), `ConnectionRow.test.tsx:73`,
`PublicCreatorPage.test.tsx` (`/YouTube.*@anakola/`), `e2e/artist-social-tab.spec.ts:79`.
`HeaderActions.test.tsx` (its own stub button) and `mobile-header.spec.ts:85,122` (substring match) left alone and
green, as the prompt expected. The layout tests (`AdminLayout`, `ArtistLayout`, `ClientLayout`, `OwnerLayout`)
already used `/user menu/i`.

**Tests added (3):** one WCAG 2.5.3 assertion per component: the user menu's name contains "Gabriel" and ends with
"User menu" (no aria-label); the verification button's name starts with "Get verification code"; the social link's
name contains "YouTube" and "@anakola" (no aria-label).

**After P1:** `tsc -b` clean, lint 0 errors / 7 warnings, Vitest **1430** (140 files), `pnpm build` OK,
Playwright **172/172**.

**Help sync:** no Help change. Greps for `user menu|verification code|on YouTube` (case-insensitive):
`helpContent.ts` one hit, line 801, the FAQ "Can I remove the verification code from my bio?" (unrelated);
`public/user-manual/index.html` no hit; `features/help/tours/` no hit (tours use `data-tour` selectors).

## P2. axe-core 4.14 proof (throwaway)

`tmp/wcag-axe414` from `0307de1`, `corepack pnpm add -D @axe-core/playwright@^4.14.1` (4.13.0 → 4.14.1), Playwright
both projects: **172 passed, 0 failed, 0 `label-content-name-mismatch`** in the output. No other axe 4.14 rule
failed. Then `git checkout -- .`, back to the branch, `git branch -D tmp/wcag-axe414`, `pnpm install
--frozen-lockfile` (node_modules back on 4.13.0). Nothing committed from this phase.

## Deviations

None. No wording choice beyond the prompt's targets, so no Decisions Log row.

## Open decisions

- Merging Dependabot #2 itself (Phi). With this branch in `main`, #2 should go green on the axe specs.

## Suggestions (not built)

- Hidden "(opens in a new tab)" text on the external social links (WCAG technique G201).

## Known gaps

- jsdom applies no CSS, so the unit test sees the chip's name at every width; the phone-width name (initial +
  "User menu") is covered only by the e2e `mobile-header.spec.ts` substring match.

## Verify locally

```bash
git checkout fix/wcag-label-in-name-2026-11-29
cd frontend && corepack pnpm install --frozen-lockfile && corepack pnpm exec tsc -b && corepack pnpm lint && corepack pnpm test
PLAYWRIGHT_PORT=5098 corepack pnpm exec playwright test
git diff chore/small-fixes-2026-11-29 --stat
```
