# Overnight master prompt: WCAG 2.5.3 "Label in Name" fixes (2026-11-29)

**Requester:** Phi · **Origin:** the Dependabot triage (D2), PR #2 finding: axe-core 4.14 reports
`label-content-name-mismatch` (serious, WCAG 2.5.3) on three existing controls (`docs/claude/dependabot-triage-2026-11-29.md`
§4 #2 and §3.4, and the throwaway diff in `docs/claude/run-report-dependabot-triage-2026-11-29.md` "Throwaway fix tried",
both on branch `docs/dependabot-triage-2026-11-29`). Facts below re-read by Desktop from `main` `8b5d0de` at 23:50.
**Mode:** fully autonomous, no user present. Never stop to ask. STOP only where a rule says so.
**Assumed (decided, don't reopen):** global catalog + ownership guards (Decisions Log 2026-11-24). Not touched here.

---

## 0. Before anything

### 0.1 Live-state check (STOP the run and report if any line differs)
```bash
git rev-parse --short main                                   # 8b5d0de
git rev-list --count origin/main..main                       # 30
git rev-parse --short chore/small-fixes-2026-11-29           # a696816
git rev-parse --short docs/dependabot-triage-2026-11-29      # 3339864
git status --short                                           # empty
```
From the handoff refreshed 23:20. If a later run (e.g. the msw 3 prompt) already exists as a branch, that's fine;
it's independent.

### 0.2 Git: stacked on the small-fixes branch, on purpose
```bash
git status --short          # non-empty and only docs/ → "chore: checkpoint before WCAG label-in-name fixes" (never stash)
git checkout chore/small-fixes-2026-11-29
git branch --list fix/wcag-label-in-name-2026-11-29 | grep -q . && git checkout fix/wcag-label-in-name-2026-11-29 \
  || git checkout -b fix/wcag-label-in-name-2026-11-29
```
**Why not `main`:** `chore/small-fixes-2026-11-29` carries the Playwright config fix (SF3, `c581e87`); on `main` the
e2e suite reuses a foreign server on 5173. This branch changes none of the small-fixes files, so it merges after it
cleanly. Record the stacking in the run report. Never push, merge, open a PR or deploy.

### 0.3 Baseline (record; if red, record and STOP the run)
`dotnet build` is not needed (frontend only). In `frontend/`:
`corepack pnpm install --frozen-lockfile && corepack pnpm exec tsc -b && corepack pnpm lint && corepack pnpm test`,
then Playwright both projects against a Vite started **without** `VITE_DEV_AUTO_SIGNIN`
(`PLAYWRIGHT_PORT=5098 corepack pnpm exec playwright test`, per SF3). Expected from D3: Vitest 1427, e2e 172/172.

### 0.4 Run report
`docs/claude/run-report-wcag-label-in-name-2026-11-29.md`: checklist P1–P2 + Close, baseline, a section per phase.

---

## 1. Decisions
- **Already made:** fix these as accessibility bugs independent of PR #2 (Phi, chat 2026-11-29 23:45). No package
  change: `@axe-core/playwright` stays at the repo's version; 4.14 is used only on a throwaway branch to prove the
  fix (P2).
- **Taken by this run:** none expected. If the run has to choose wording beyond what's below, record it in the run
  report and add a Decisions Log row "Claude Code (WCAG fixes, design choice)".
- **Open (not this run's):** merging Dependabot #2 itself (Phi).

## 2. Do not touch
| What | Why |
|---|---|
| Any PR (#2 included): merge, approve, comment, close | Phi decides. |
| `git push`, merges into `main`, deploys | Phi reviews first. |
| `chore/extraction`, commit `c2508a9` | Public repo. Never push or reference them. |
| CD | Stays disabled. |
| Dormant modules (Billing and Subscriptions, PromoCodes, Referrals, payment plumbing) | Dormant by decision. The Social tab's `SubscriptionGatedButton` wrapper stays as is; only its `aria-label` changes. |
| `package.json`, lockfiles, `.csproj` | No package change on this branch. |
| Visible text of the three controls | Only accessible names change. |

## 3. Constraints (restated)
No new npm/NuGet packages. RTK Query for all data; no `useEffect` for data fetching (no approved exceptions needed).
TypeScript strict, no `any`. No role checks in render logic (use `usePermission`). No backend change (MediatR +
FluentValidation, `.RequireAuthorization`, `OwnershipGuard` + 404 tests: untouched). Never log PII; no secrets; no
`console.log`. Tests ship with every change; run the relevant tests after each phase; never stack a phase on red.

---

## P1. The three fixes and the four test-name updates

**Current code (`main` `8b5d0de`, unchanged on `a696816`):**
1. `frontend/src/shared/components/UserMenu.tsx`, the menu button (aria-label at ~line 24):
   ```tsx
   <button
     onClick={() => setOpen((v) => !v)}
     aria-label="User menu"
     aria-expanded={open}
     aria-haspopup="true"
     ...
   >
     <UserChip compact={compact} />
     <ChevronDown className="h-3 w-3 text-muted-foreground/70" />
   </button>
   ```
   `UserChip` shows the avatar initial and, at `sm`+ when not compact, the name and role. The aria-label hides that
   visible text from the accessible name.
2. `frontend/src/features/social/components/ConnectionRow.tsx:149`: `aria-label={\`Get ${label} verification code\`}`
   on a button whose visible text is `Get verification code`.
3. `frontend/src/features/public/components/PublicCreatorPage.tsx:71`: `aria-label={\`${data.name} on ${label}\`}` on a
   social link whose visible content is the platform label, `@handle` and, if verified, the badge.

**Target (the D2 throwaway fix, which left no axe violation):**
1. Remove `aria-label="User menu"`; add `<span className="sr-only">User menu</span>` after `<UserChip … />`. The name
   becomes the visible text plus "User menu" (in compact mode: the initial plus "User menu"). Keep `aria-expanded` and
   `aria-haspopup`. Update the comment in `UserChip.tsx` ("the button's aria-label still names the menu") to say the
   button's hidden "User menu" text names it.
2. `aria-label={\`Get verification code for ${label}\`}` (starts with the visible text, still says which platform).
3. Remove the link's `aria-label`; its name is then its visible content. Don't add hidden text.

**Test-name updates (the 4 files D2 found):**
- `frontend/src/shared/components/__tests__/UserMenu.test.tsx:43,47`: `{ name: "User menu" }` → `{ name: /user menu/i }`
  (Testing Library matches names exactly by default).
- `frontend/src/features/social/__tests__/ConnectionRow.test.tsx:73`: `"Get TikTok verification code"` →
  `"Get verification code for TikTok"`.
- `frontend/src/features/public/__tests__/PublicCreatorPage.test.tsx:82`: `"Ana Kola on YouTube"` → the visible name
  (assert with a regex on `YouTube` and `@anakola`, whatever the fixture's handle is).
- `frontend/e2e/artist-social-tab.spec.ts:79`: `"Get Facebook verification code"` → `"Get verification code for Facebook"`.
- Leave `HeaderActions.test.tsx:29,40,53` (its own stub button) and `mobile-header.spec.ts:85,122` (Playwright matches
  names by substring, so "User menu" still matches) unless they fail; if they do, update them the same way and list
  them.
Re-run `git grep -n -E "User menu|verification code|on YouTube" frontend/src frontend/e2e` and check every hit.

**Tests to add:** in each of the three unit test files, one assertion that the accessible name **contains the visible
text** (the WCAG 2.5.3 rule): user menu name contains the user's display name at desktop width; the verification
button's name starts with "Get verification code"; the social link's name contains the platform label.

**Help sync (exact):** `helpContent.ts`: no change. Desktop checked at `8b5d0de`: no article names "User menu",
"Get verification code" or the creator social links by their accessible names (the only "verification code" hit is the
FAQ "Can I remove the verification code from my bio?", unrelated). `user-manual/index.html`: no change (same check).
Tours: none target these by name (tours use `data-tour` selectors). Re-run those greps and record the result; if any
hit describes the old names, update it in this phase.
**Benchmark:** WCAG 2.1 SC 2.5.3 Label in Name (Level A): the accessible name of a control with visible text contains
that text. Speech-input users say what they see.
**Commit:** `fix(a11y): accessible names contain the visible text on the user menu, verification and social link controls`

## P2. Prove it against axe-core 4.14 (throwaway, not committed)
```bash
git checkout -b tmp/wcag-axe414 fix/wcag-label-in-name-2026-11-29
cd frontend && corepack pnpm add -D @axe-core/playwright@^4.14.1      # PR #2's version of this one package
PLAYWRIGHT_PORT=5098 corepack pnpm exec playwright test                # both projects
```
Record: total, failures, and whether any `label-content-name-mismatch` remains (expected: 172/172, none). Then
`git checkout -- . && git checkout fix/wcag-label-in-name-2026-11-29 && git branch -D tmp/wcag-axe414`. Nothing from
this phase is committed. If other axe 4.14 rules fail, list them as findings, unfixed.
**Help:** no Help change. **Benchmark:** same as P1.

---

## 4. Do not build blind
- Adding "(opens in a new tab)" hidden text to external social links: a reasonable follow-up (WCAG G201), not this
  run. List it in the report as a suggestion.

## 5. Close
### 5.1 Self-check
- [ ] `tsc -b`, lint (0 errors), Vitest, `pnpm build`, Playwright both projects green on the branch.
- [ ] `git diff chore/small-fixes-2026-11-29 --stat`: 3 source files, `UserChip.tsx` comment, the test files, the run
      report, and the prompt copy. No `package.json` or lockfile.
- [ ] No `tmp/*` branch left; visible text unchanged (screenshots not needed; the diff shows it).
- [ ] Help: "no Help change", with the grep results recorded.
### 5.2 Deliverables
1. Branch `fix/wcag-label-in-name-2026-11-29` (from `a696816`): the P1 commit, then
   `docs(a11y): WCAG label-in-name run report`, with this prompt moved to
   `docs/claude/overnight-prompt-wcag-label-in-name-2026-11-29.md` (same content).
2. Decisions Log: none unless P1 needed a wording choice beyond §P1's targets.
3. Run report `docs/claude/run-report-wcag-label-in-name-2026-11-29.md`.
4. Refresh `claude-shared\handoffs\handoff-2026-11-29.md` (or a new dated handoff if the date has changed) and append
   `claude-shared\log.md` lines with the real time. If the msw 3 prompt runs in the same session, refresh once for both.
