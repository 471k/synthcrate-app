# Overnight prompt: let border colour utilities apply (D55, 2026-12-15)

**Requester:** Phi, through the status page's Decisions tab, submitted 2026-12-15 00:57: N32 → **PD126** ("a short run
of its own, merged on green with a before/after check"). Origin: Code's
`claude-shared\handoffs\code-instructions-desktop-2026-12-10.md` §2.1, confirmed by Desktop on `main` `befd74d`
(2026-12-15 01:00, read-only).
**Mode:** fully autonomous, no user present. Never stop to ask; a STOP ends the run with nothing pushed.
**GitHub (PD126):** one branch, one PR, merge commit **on the 7 required checks**, only if every local suite is green,
the before/after check (§3) passes and no STOP was hit. Never push to `main` directly, never force-push, never write a
closing keyword followed by `#<number>`. Nothing else on GitHub: Dependabot PRs (#56, #63, #74, #76 or newer) untouched.
**Deploying: not part of this run.** No production infrastructure; CD stays disabled (`docs/infra/cd.yml.inherited`).

```bash
git status --short          # first. Dirty → `chore: checkpoint before border-colours` commit, never a stash
git checkout main && git pull --ff-only && git checkout -b fix/border-colours-2026-12-15
```

## 0. Live-state check (STOP and report if it differs)
```bash
git fetch --prune origin
git rev-parse --short main            # befd74d   (one ref per call: two refs in one call fails)
git rev-parse --short origin/main     # befd74d
git log --oneline -1 origin/main      # "Merge pull request #78 from 471k/feat/discover-compact-filters-2026-12-10"
gh pr list --state open --json number,author --jq '.[] | "\(.number) \(.author.login)"'
                                      # only Dependabot's (untouched); any PR by another author → STOP
gh api repos/471k/synthcrate-app/code-scanning/alerts --jq '[.[] | select(.state=="open")] | length'   # 0
```
**Baseline** on `befd74d` (D54's final run; rerun it once here, the full suite one step after another): unit 2414,
integration 672, Vitest 1908, Playwright 338, `test:csp` 16, lint 0 errors / 7 warnings (raw-palette ok), entry 299.7 KB
of 325 KB. Known flake: Vitest `TrackGenre.test.tsx:233` (PD65: one full rerun; don't fix it in this run).

## 1. Decisions
**Made (don't reopen):** PD126 (2026-12-15): move the global border-colour rule so utilities can override it; merge on
green after a before/after check. PD122 (compact filters keep a 3:1 boundary). PD65 (one red → one full rerun).
**Open (flag, never guess):** any border that changes and isn't explained by its own utility class (§3) → STOP; list it
for Phi.

## 2. The change

**Today** (`frontend/src/index.css`, `befd74d`):
- `:1` `@import "tailwindcss";` puts Tailwind's preflight and utilities in cascade layers.
- `:387-389`, unlayered:
  ```css
  * {
    border-color: var(--color-border);
  }
  ```
  Unlayered CSS outranks every layer, whatever the specificity, so no `border-<colour>` utility ever paints. The file
  already explains the same trap twice (`:328-330` for `color` on Radix dialogs; the Sonner note after it).
- `:89-90`: "`--color-rule`: Decorative dividers ONLY. Never a control boundary — that is `--color-border`, which the
  global `* { border-color }` rule below puts on every element."

**What starts to paint** (Desktop's count on `main`, `git grep` over `frontend/src`, prefixes such as `hover:` stripped;
recount and record yours): `border-input` 29 (same value as `--color-border`: no visible change expected),
`border-destructive` 21 (+ `/30`, `/40`×5, `/50`, `/60`), `border-primary` 12 (+ `/40`×2), `border-transparent` 6,
`border-border` 6 and its opacity variants (`/40`×6, `/50`×2, `/60`, `/70`), `border-ring` 3, and raw palette
borders (amber, violet, red, green, blue, zinc; all on the raw-palette allowlist). Note what this means: elements with
`border-transparent` lose a grey border they show today, and `border-border/40`-style dividers get lighter.

**Target:**
```css
/* D55 (PD126): in `@layer base`, not unlayered. Unlayered CSS beats every layer, so the old unlayered rule silently
   overrode every border-<colour> utility (border-destructive, border-primary, …) since the extraction. Inside the base
   layer it is still the default for every element, and utilities override it. */
@layer base {
  * {
    border-color: var(--color-border);
  }
}
```
- Keep the selector exactly `*`. Tailwind's v4 upgrade guide puts `::before`, `::after`, `::backdrop` and
  `::file-selector-button` in this rule too; don't add them (pseudo-element borders would change, outside PD126). Record
  this in the run report.
- Place it after the existing `@layer base` block (`:331-337`) so it is later in the base layer than preflight; check
  that an element with no border-colour class still computes `--color-border` (§3 proves it).
- Update the comment at `:89-90` ("which the global `* { border-color }` rule below…") to say the rule is in the base
  layer and utilities can override it.
- **One allowed follow-up, inside this PR:** if a **control** (input, textarea, select trigger, button with a border,
  checkbox, radio, switch) gets a boundary below **3:1** against its surround because its class now applies (for
  example `border-border/40` on an input), restore today's look for that element by removing the opacity or the
  colour class, one commit, and record each one. Measure with `frontend/scripts/measure-rendered-contrast.ts`
  (repaired in D54, D54-C2). Don't touch decorative borders.
- No other style change. Don't edit any `border-*` class except under the follow-up above.
- **Commit:** `fix(ui): let border colour utilities apply`

## 3. The before/after check (required for the merge)

Computed styles first, screenshots second. A scratch script, not committed (keep it in the session scratchpad):
1. With Playwright, open each page below on `main` (before) and on the branch (after), in **both** projects
   (`chromium-light`, `chromium-dark`), at 1280×900, and for the public pages also at 390×844.
2. On each page, for every element (and its `::before` / `::after`) whose computed border width is > 0 on any side,
   record a stable key (role/name/test id, else a DOM path), its four computed `border-*-color` values and its class
   list.
3. Diff before vs after. **Every changed element must carry a border-colour utility that explains the change**
   (e.g. it became `--color-destructive` and carries `border-destructive`). Any change without such a class → STOP,
   push nothing, list it.
4. Elements with no border-colour class must be unchanged. Any change → STOP.
5. Take full-page screenshots before and after for each page and project. Put the pairs in the run report folder
   `docs/claude/run-report-border-colours-2026-12-15/` (PNG, only for pages with a change; ≤ 30 images), and list
   every changed element in the report: page, element, class, colour before → after.

**Pages and states** (sign in as the role a page needs, with the local seed; record any page you can't render and why):
- Public: `/`, `/discover` (unfiltered, and `?genre=<a seeded genre>` for an active filter), `/search?q=a`, a
  track page, a release page, a creator page, `/charts/top-100`, a genre page.
- Auth: `/login` empty, then submitted empty and with a wrong password (invalid fields); the sign-up page the same way.
- Account: `/account`, `/account/delete` (with the confirmation dialog open), `/account/change-email`,
  `/account/set-password`.
- Creator: the upload form (empty, then submitted empty), My Tracks, a track's edit page.
- Admin: the Genres page, one moderation or reports list, one detail page.
- A toast (Sonner) and a Radix dialog, open, on any page.

## 4. Tests
- **Vitest** (new, `frontend/src/shared/__tests__/borderColourLayer.test.ts`, reading `index.css` like
  `hardcodedTextColourContrast.test.ts` does): no unlayered rule sets `border-color` on `*`; the `*` rule sits inside
  `@layer base`.
- **Playwright** (new, in an existing e2e spec for the public pages or a new `e2e/border-colours.spec.ts`), both
  projects:
  - Discover with a genre filter set: the active trigger's computed `border-color` equals `--color-primary`, and an
    inactive trigger's equals `--color-border`;
  - `/login` submitted with empty fields: an invalid input's computed border colour equals `--color-destructive`
    (or whichever token its class names; read the class, don't guess);
  - an element with no colour class (pick one stable one) still computes `--color-border`.
- Full suite as in §0. PD65 for one red test.

## 5. Do not touch
- Never push, merge or open PRs beyond the GitHub line above; never push `chore/extraction` or commit `c2508a9` (public
  repo); never push to `main` directly. Dependabot PRs untouched.
- CD stays disabled; no deploy, no infrastructure.
- Dormant modules (Billing and Subscriptions, PromoCodes, Referrals, payment plumbing) stay off.
- Every other rule in `index.css`: tokens, `@theme`, the After Hours scope, Sonner variables, the Leaflet block.
- Colour tokens' values; the raw-palette allowlist (no new raw palette class); nginx; the CSP.
- `TrackGenre.test.tsx` (the flake stays on the watch list).

## 6. Constraints
No new npm or NuGet packages (Playwright's own APIs are enough for §3). TypeScript strict, no `any`. RTK Query for all
data; no `useEffect` for data fetching (the approved exceptions in `docs/claude/frontend.md` only). No backend change
expected; if one turns out necessary, STOP. No logs touched; never log PII. No secrets in source. Tests ship with the
change; build and test after each step; never stack a step on a red build. 44 px targets unchanged. Visibility
classes last in `cn()`.

## 7. Help
**No Help change:** no behaviour, wording or flow changes; borders the components already ask for start to show. Re-read
`helpContent.ts` and `frontend/public/user-manual/index.html` for any sentence describing a border colour (e.g. "outlined
in red"); if one exists and is now true or false, update it and say so. No tour step points at a border.

## 8. Benchmark
Error identification: WCAG 3.3.1 requires errors identified in text (already the case here); the red border is a
second cue, and 1.4.1 forbids colour as the only one. Record the WCAG pages you used. Peer music stores can't be fetched
automatically (D54 §2.2); no claim from memory.

## 9. Do not build blind
A design pass on which elements should carry coloured borders; adding pseudo-elements to the rule (§2); the
`TrackGenre.test.tsx:233` fix; the Dependabot triage (N33, Desktop).

## 10. Self-check, then finish
Clean build; every suite green (or PD65's one rerun green); `dotnet format --verify-no-changes` (no C# change
expected); lint 0 errors and raw-palette ok; entry chunk ≤ 325 KB; §3 passed; `git diff --stat origin/main` shows
only `index.css`, the new tests, any §2 follow-up and the docs; Help line stated.
Then: Decisions Log rows (PD126 carried out; any D55-Cn); run report `docs/claude/run-report-border-colours-2026-12-15.md`
(the count, §3's changed-element list, contrast measurements, screenshots, the pseudo-element note, local verify
commands); copy this prompt to `docs/claude/overnight-prompt-border-colours-2026-12-15.md`;
commit `docs(ui): D55 records for border colours`. Push, one PR ("Border colour utilities apply (PD126)"), the 7 checks,
merge commit, post-merge CI and CodeQL (full SHA for `gh run list --commit`), `git checkout main && git pull --ff-only
&& git branch -d fix/border-colours-2026-12-15`. A new CodeQL alert on the PR → don't merge; report it.

**End:** `claude-shared\handoffs\code-instructions-desktop-2026-12-15.md` (result, PR, merge commit, checks, the new
baseline, the changed-element summary, Code decisions, questions for Phi, the README row verbatim, facts for the next
§0), one handoff block, `log.md` lines.

**Commits, in order:** `fix(ui): let border colour utilities apply` · (only if needed) `fix(ui): keep control
boundaries at 3:1 where a border class now applies` · `test(ui): border colour utilities paint` · `docs(ui): D55
records for border colours`
