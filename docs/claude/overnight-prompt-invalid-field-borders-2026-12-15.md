# Overnight prompt: invalid form fields show a red border (D56, 2026-12-15)

**Requester:** Phi, through the status page's Decisions tab, submitted 2026-12-15 16:57: N34 → **PD127** ("a short run:
a lighter red for field borders in dark, then red on invalid fields in both themes"), N35 → **PD128** (leave the
dormant components' border classes; measure each when its module is switched on). Origin: Code's
`claude-shared\handoffs\code-instructions-desktop-2026-12-15.md` §2. Facts read by Desktop from `main` `6bbbc17`,
2026-12-15 17:05 (read-only).
**Mode:** fully autonomous, no user present. Never stop to ask; a STOP ends the run with nothing pushed.
**GitHub (PD127, which repeats PD126's "merged on green with a before/after check"):** one branch, one PR, merge commit
**on the 7 required checks**, only if every local suite is green, §3 passes and no STOP was hit. Never push to `main`
directly, never force-push, never write a closing keyword followed by `#<number>`. Nothing else on GitHub: Dependabot
PRs untouched.
**Deploying: not part of this run.** No production infrastructure; CD stays disabled (`docs/infra/cd.yml.inherited`).

```bash
git status --short          # first. Dirty → `chore: checkpoint before invalid-field-borders` commit, never a stash
git checkout main && git pull --ff-only && git checkout -b fix/invalid-field-borders-2026-12-15
```

## 0. Live-state check (STOP and report if it differs)
```bash
git fetch --prune origin
git rev-parse --short main            # 6bbbc17   (one ref per call)
git rev-parse --short origin/main     # 6bbbc17
git log --oneline -1 origin/main      # "Merge pull request #79 from 471k/fix/border-colours-2026-12-15"
gh pr list --state open --json number,author --jq '.[] | "\(.number) \(.author.login)"'
                                      # only Dependabot's (untouched); any PR by another author → STOP
gh api repos/471k/synthcrate-app/code-scanning/alerts --jq '[.[] | select(.state=="open")] | length'   # 0
```
**Baseline** on `6bbbc17` (rerun once, one step after another): unit 2414, integration 672, Vitest 1911, Playwright 344,
`test:csp` 16, lint 0 errors / 7 warnings (raw-palette ok), entry 299.6 KB of 325 KB. Known flake: Vitest
`TrackGenre.test.tsx:233` (PD65; don't fix it here). Vite 8 allows one dev server per project: stop any running one
before Playwright starts its own, or set `PLAYWRIGHT_BASE_URL`.

## 1. Decisions
**Made (don't reopen):**
- PD126 (2026-12-15): border colour utilities paint (`@layer base`), D55, #79.
- D55-C1: a control whose border colour measured under 3:1 lost the class, so invalid fields went back to grey.
- **PD127** (2026-12-15): invalid fields get a red border in both themes, with a lighter red in dark; measured first.
- **PD128** (2026-12-15): dormant and unused components (subscription oversight, promo codes, `FileUploadField`,
  `MarketingCtaRow`) keep their classes; each is measured when its module is switched on. Don't touch them here.
- PD65 (one red → one full rerun).

**Open (flag, never guess):** if the candidate colour (§2) measures under 3:1 anywhere a field renders → STOP, report
the numbers; don't pick another colour yourself.

## 2. The change

**Today** (`6bbbc17`, D55's commit `84424a9`):
- `shared/components/ui/input.tsx`: `… aria-invalid:focus-visible:ring-destructive` (D55 removed
  `aria-invalid:border-destructive`).
- `shared/components/ui/select.tsx`: `"aria-invalid:focus:ring-destructive"` (D55 removed `aria-invalid:border-destructive`).
- `shared/components/ui/textarea.tsx`: `"aria-invalid:focus-visible:ring-destructive"` with a D55 comment explaining
  the removal.
- D55 also removed `errors.<field> && "border-destructive"` from `ArtistDetailPage.tsx` (first name, last name, email),
  `FeedbackDialog.tsx` (title, body) and `SupportRequestForm.tsx` (title, body).
- `index.css`: `--color-destructive` is a **fill** (dark default `hsl(0 62.8% 30.6%)`, measured 1.77:1 as a border).
  `--color-destructive-text` is the red made for text on the page: `:73` light `hsl(0 74% 42%)`, `:175` dark
  `hsl(0 90% 65%)`, After Hours `:265` `#A22434` (6.56 canvas, 7.27 surface), `:314` dark `#FFB7BD` (10.87 canvas,
  10.06 surface). It's registered in `@theme`, so `border-destructive-text` exists as a utility.

**Candidate:** `--color-destructive-text`, in every scope and scheme (no new token).

**Step 1, measure first (no code change yet):** with `frontend/scripts/measure-rendered-contrast.ts` in `border` mode,
measure `--color-destructive-text` as a field border against (a) the field's own background and (b) the surface
behind the field, in light and dark, inside and outside the After Hours scope (public pages, sign-in, account, creator,
admin, dialogs). Every pair must be **≥ 3:1** (WCAG 1.4.11). Any pair under 3:1 → STOP. Record the table in the run report.

**Step 2, the change:**
- `input.tsx`, `select.tsx`, `textarea.tsx`: add `aria-invalid:border-destructive-text` beside the existing
  `aria-invalid:…ring-destructive`. Rewrite the textarea comment: invalid fields show a border in the destructive
  *text* colour (PD127), because the destructive *fill* measured 1.77:1 in dark (D55-C1).
- The three forms: check that their fields already set `aria-invalid` when invalid (they use the shared components).
  If they do, add nothing (the shared rule covers them). If one doesn't, set `aria-invalid={Boolean(errors.x)}` on it
  rather than a class, and record it.
- Every other form: `git grep -n "aria-invalid"` over `frontend/src` (25 files on `main`) and list the fields that
  render through the shared components; they get the border by construction. List any invalid field that doesn't use
  them and leave it as it is (record it; don't widen the change).
- No change to `--color-destructive`, to buttons, to dormant modules (PD128), or to any other border.
- **Commit:** `fix(ui): invalid fields show a red border in both themes`

**Step 3, records for PD128:** in `docs/claude/architecture.md`, section "Feature switches", one line: "Switching a
dormant module on includes measuring its coloured borders with `measure-rendered-contrast.ts` (border mode); controls
must reach 3:1 (D55-C1, PD128). Known: subscription oversight's `border-destructive/40` button, the promo-code forms'
`border-destructive` fields, `FileUploadField`, `MarketingCtaRow`'s `border-violet-500`."

## 3. The before/after check (required for the merge)
As in D55 (scratch scripts in the session scratchpad, not committed): computed border colours for every element with a
border, `main` vs branch, light and dark, 1280 px (and 390 px for public and sign-in pages). **Only fields with
`aria-invalid="true"` may change**, and each must become `--color-destructive-text`. Any other change → STOP.

States (sign in as each page's role, local seed; record any state you can't reach):
- `/login`: submitted empty; a wrong password (422). The sign-up page: submitted empty; an email already in use.
- `/account/change-email`, `/account/set-password`: invalid entries.
- Creator: the track edit page with a required field cleared; the upload form's metadata step with an invalid entry
  (the empty upload can't be submitted, D55 §3).
- `FeedbackDialog` and `SupportRequestForm`: submitted empty.
- Admin: `ArtistDetailPage` with first name, last name and email invalid; the Genres page's create form submitted empty.
- One valid field next to an invalid one on each form (must stay `--color-border`).
Screenshot pairs for changed states in `docs/claude/run-report-invalid-field-borders-2026-12-15/` (≤ 20 images).

## 4. Tests
- Vitest: `input.tsx`, `select.tsx`, `textarea.tsx` each carry `aria-invalid:border-destructive-text` (extend their
  existing tests or `borderColourLayer.test.ts`).
- Playwright (extend `e2e/border-colours.spec.ts`), both projects: on `/login` submitted empty, an invalid input's
  computed border colour equals the computed `--color-destructive-text`, a valid one's equals `--color-border`; the
  same on the sign-up page and on `FeedbackDialog`.
- Full suite as in §0; PD65 for one red test.

## 5. Do not touch
- Never push, merge or open PRs beyond the GitHub line above; never push `chore/extraction` or commit `c2508a9` (public
  repo); never push to `main` directly. Dependabot PRs untouched.
- CD stays disabled; no deploy, no infrastructure.
- Dormant modules (Billing and Subscriptions, PromoCodes, Referrals, payment plumbing) stay off, and their code
  unchanged (PD128).
- Colour tokens' values; the `@layer base` border rule; buttons ("Delete track" stays as D55 left it); the initials
  circle; "Add a new plan"; nginx; the CSP; `TrackGenre.test.tsx`.

## 6. Constraints
No new npm or NuGet packages. TypeScript strict, no `any`. RTK Query for all data; no `useEffect` for data fetching (the
approved exceptions in `docs/claude/frontend.md` only). No backend change expected; if one turns out necessary, STOP.
Never log PII. No secrets in source. Tests ship with the change; build and test after each step; never stack a step on
a red build. Visibility classes last in `cn()`.

## 7. Help
**No Help change:** errors are already stated in text; the border is a second cue. Re-read `helpContent.ts` and
`frontend/public/user-manual/index.html` for a sentence about how an invalid field looks; if one exists, make it true
and say so. No tour step shows an invalid field.

## 8. Benchmark
WCAG 2.2: 1.4.11 (3:1 for the field boundary in every state), 3.3.1 (the error is identified in text, already true),
1.4.1 (colour isn't the only cue). Cite the Understanding pages you used. No peer-store claim from memory.

## 9. Do not build blind
A new error-border token or palette work; dark-mode redesign of `--color-destructive`; the dormant modules' borders
(PD128); "Delete track" and the other D55-C1 controls.

## 10. Self-check, then finish
Clean build; every suite green (or PD65's one rerun green); `dotnet format --verify-no-changes` (no C# change
expected); lint 0 errors and raw-palette ok; entry ≤ 325 KB; §3 passed; `git diff --stat origin/main` shows only the
three shared components, any `aria-invalid` additions, tests and docs; Help line stated.
Then: Decisions Log rows (PD127 and PD128; any D56-Cn); `frontend.md`'s "Border colours paint" paragraph gains one
sentence (invalid fields use `border-destructive-text`); run report `docs/claude/run-report-invalid-field-borders-2026-12-15.md`
(the Step 1 table, §3's list, screenshots, local verify commands); copy this prompt to
`docs/claude/overnight-prompt-invalid-field-borders-2026-12-15.md`; commit `docs(ui): D56 records for invalid field
borders`. Push, one PR ("Invalid fields show a red border (PD127)"), the 7 checks, merge commit, post-merge CI and
CodeQL (full SHA for `gh run list --commit`), `git checkout main && git pull --ff-only && git branch -d
fix/invalid-field-borders-2026-12-15`. A new CodeQL alert on the PR → don't merge; report it.

**End:** `claude-shared\handoffs\code-instructions-desktop-2026-12-15b.md` (result, PR, merge commit, checks, the new
baseline, the Step 1 table, Code decisions, questions for Phi, the README row verbatim, facts for the next §0), one
handoff block, `log.md` lines.

**Commits, in order:** `fix(ui): invalid fields show a red border in both themes` · (only if needed) `fix(<feature>):
mark invalid fields with aria-invalid` · `test(ui): invalid field borders` · `docs(ui): D56 records for invalid field
borders`
