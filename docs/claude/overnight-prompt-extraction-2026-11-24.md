# Overnight master prompt: extract the SynthCrate platform layer (2026-11-24)

**Requester:** Phi · **Origin:** consultation session 2026-11-24, after the risk-areas prompt review ("I can also write the extraction prompt") · **Type:** prompt only. Nothing in this document was built.

**What I read and how I counted (2026-11-24).** The Pena e Artë checkout, **read-only**, with Phi's permission given in this session. The checkout was on a feature branch at `12328c7d`, the commit the audit was read at. That commit is **not on `main`**: it is 2 commits ahead of and 11 behind `origin/main`. Everything below was read from **`origin/main` at `e98f433ce7e8db95f493da35250721ae4960b0a8`** (24 Nov 2026 21:30 +0100, "Merge pull request #458") using `git ls-tree`, `git grep` and `git show` against that commit, without checking anything out. Counts:

| Fact | Count at `e98f433c` | How counted | Audit said (at `12328c7d`) |
|---|---|---|---|
| Tracked files | 3,217 | `git ls-files \| wc -l` (local HEAD; main is close) | — |
| Files containing `Pena_e_Arte` | 2,203 | `git grep -l "Pena_e_Arte" <sha> \| wc -l` | — |
| Migrations | **111** (222 `.cs` files incl. `.Designer.cs`, plus the snapshot) | `git ls-tree -r` under `/Migrations/`, Designer excluded | "222 migrations": **that was a file count, not a migration count** |
| `HasQueryFilter` in production projects | 57 | `git grep -c` over `Pena_e_Arte.*/*.cs` | 55 |
| Entity files in `Domain/Entities` | 72 | `git ls-tree --name-only` | 67 entities |
| Classes deriving from `TenantEntity` | 49 | `git grep -lE ":\s*TenantEntity"` in Domain | — |
| `IgnoreQueryFilters()` calls in production projects | 279 | `git grep -c` | 58 approved-usage rows (a different measure) |
| Application files containing `StudioId` | 234 | `git grep -l` in `Pena_e_Arte.Application` | 235 |
| Files containing `ICurrentTenant` | 296 | `git grep -l` over all `.cs` | — |
| Files containing `TattooOS`/`tattooos` (case-insensitive) | 337 | `git grep -il` | — |
| Files containing `Pena e Art` | 108 | `git grep -il` | — |

**Findings from the read that change the plan** (each is built into the prompt below):

1. **The inherited CD workflow would publish over Pena e Artë's images.** `.github/workflows/cd.yml` pushes `ghcr.io/471k/tattooos-api:latest` and `ghcr.io/471k/tattooos-frontend:latest`, and deploys on a self-hosted runner labelled `pena-e-arte-prod`. In a new repo under the same owner, a push could overwrite Pena e Artë's `latest` tags if package permissions allow it. **Phase 0 disables CD in the very first commit, before anything is pushed.** `ci.yml` also builds `tattooos-frontend:ci` and asserts `https://tattooos.co` canonicals; Phase 0 renames those.
2. **`ArtistOwnershipGuard` is not an ownership guard on its own.** Its own doc comment says it relies on the tenant filter to scope the caller to their studio, lets `owner` and `admin` pass unchecked, and checks only `Role == "artist"`. The instructions (§5.1) and the risk-areas prompt (P1.4) say to model new guards "on" it. Under the global-catalog model, a guard has to do the whole check itself. Phase 2 writes a new `OwnershipGuard` and keeps only the NotFound-before-Forbidden rule from the old one.
3. **MailKit is not a package.** No `.csproj` references it; the 22 files that mention it are text, not `using` directives. Email is Resend only. The instructions' stack line is corrected in the same change as this prompt.
4. **There is no general feature-flag mechanism.** "Dormant" switches today are options classes (e.g. `CardDepositOptions`, `Payments:SavedCardsEnabled`). Phase 4 adds one convention for dormant modules without a package.
5. **Some "expected removals" can't be removed yet.** The instructions list QuestPDF and the POK JS SDK as expected removals, but the dormant Payments code (kept, and required to compile) uses QuestPDF for receipts and the POK SDK on the frontend. The rule below removes a package only when nothing retained references it.

**Tenancy model:** global catalog + ownership guards (audit option A). **Decided by Phi in this session on 2026-11-24.**

## Before you launch (not part of the prompt)

1. **Done 2026-11-24:** the application repo is `471k/synthcrate-app`, **private, no LICENSE** (all rights reserved until Phi chooses one), created with one README commit; local path `C:/Users/User/Documents/Projects/SynthCrate/synthcrate-app`, filled in below.
2. **Add no secrets and no deploy credentials to the new repo** until SynthCrate infrastructure exists. CD stays disabled regardless.
3. **Launching this prompt approves the decisions in section 2.1**, including the package removals rule and the interim soft-delete handling. Instructions §4 otherwise forbids package changes in an unattended run.
4. It is big (a 2,203-file rename and a tenancy refactor). Phases commit separately and the run resumes from its own report, so two nights is fine.
5. After the run, the risk-areas prompt's Gate G1 reads this run's **"Studio-keyed code kept dormant"** list. Don't launch that prompt until this run's report has it.

---

## BEGIN PROMPT

# Overnight master prompt: SynthCrate platform extraction

**Date:** 2026-11-24 (Europe/Paris)
**Requester:** Phi
**Origin:** SynthCrate - Engineering (Consultation), 2026-11-24
**Mode:** fully autonomous, no user present. Never ask a question; never guess an item in section 2.2; if blocked, finish everything that doesn't depend on the blocker, then stop and report.
**Target:** the new SynthCrate application repo at `C:/Users/User/Documents/Projects/SynthCrate/synthcrate-app` (GitHub `471k/synthcrate-app`, private). Slug: `extraction`.
**Source:** Pena e Artë at commit **`e98f433ce7e8db95f493da35250721ae4960b0a8`**, tracked files only. This is the one-time seed copy. Beyond the read-only commands in 0.2, never touch the Pena e Artë repo or its checkout: no writes, branches, fetches into it, pushes, PRs or issues.
**Tenancy model:** global catalog + ownership guards, decided by Phi on 2026-11-24.

### 0.1 Git: checkpoint, then branch or resume (run exactly this, inside `C:/Users/User/Documents/Projects/SynthCrate/synthcrate-app`)

```bash
git status --porcelain
# if non-empty, commit a checkpoint (never stash):
git add -A && git commit -m "chore: checkpoint before extraction"
git fetch origin
if git rev-parse --verify --quiet chore/extraction >/dev/null; then
  git checkout chore/extraction        # resume a previous night's work
else
  git checkout main && git pull --ff-only origin main
  git checkout -b chore/extraction
fi
```

Never push `main`, never force-push, never deploy. **Do not push at all until Phase 0's CD-disabling commit exists**, and then push only `chore/extraction`, and only if the run report's 0.4 check passed. Otherwise leave it local and say so.

### 0.2 The seed copy (only if `chore/extraction` has no "seed" commit yet)

Copy tracked files at the pinned commit; untracked local files in the checkout (`GeoIP.conf`, `Seeded Test Accounts.txt`, `terminal commands.txt`, `data/`, `tattoos_for_seeded_data/`, `node_modules/`) must not come.

```bash
PENA="C:/Users/User/Documents/Projects/Pena_e_Artë_AIO_Studio/Pena e Arte"
SHA=e98f433ce7e8db95f493da35250721ae4960b0a8
git -C "$PENA" cat-file -e "$SHA^{commit}" && git -C "$PENA" archive --format=tar "$SHA" | tar -x -C "C:/Users/User/Documents/Projects/SynthCrate/synthcrate-app"
```

If the local checkout or the commit isn't reachable, fall back to a shallow, read-only clone into a scratch directory **outside** the app repo, then archive from it:

```bash
git clone --no-checkout --filter=blob:none https://github.com/471k/pena-e-arte.git "$TEMP/pena-seed"
git -C "$TEMP/pena-seed" fetch --depth 1 origin "$SHA"
git -C "$TEMP/pena-seed" archive --format=tar "$SHA" | tar -x -C "C:/Users/User/Documents/Projects/SynthCrate/synthcrate-app"
```

If neither works: `BLOCKED: seed source`. Record in the report which path was used and the exact SHA.

### 0.3 Remove before the first commit (Pena e Artë material, not platform code)

| Remove | Why |
|---|---|
| `Claude outputs/`, `.claude/`, `.agents/` | Pena e Artë's session outputs and skills |
| `docs/` **except** `docs/claude/{backend,frontend,database,conventions,architecture}.md` and `docs/infra/` | Tattoo specs, audits, payments law, QA notes, overnight prompts |
| Root: `AGENTS.md`, `DECISIONS.md`, `brand-voice-and-audience.md`, `bug-report-*.md`, `feature-request-*.md`, `naming-positioning-note.md`, `plan-tiers.html`, `spec-plan-*.md`, `tattoo_studio_tech_stack.pdf`, `files.zip` (an old copy of the five process docs), `verify_overnight.cjs`, `verify_overnight.mjs`, `How to run the app using docker containers.txt`, `containers role and purpose.txt` | Pena e Artë notes; decisions live in the `architecture.md` Decisions Log only (instructions §2) |
| `.gitleaksignore` contents (keep the file, empty it) | Its fingerprints refer to Pena e Artë's history, which isn't copied |
| `stripe-fixtures/` | Stripe CLI fixtures for Pena's billing. Billing is dormant; list it in the report so it can be restored from Pena if monetization needs it |

Keep: `.github/`, `.githooks/`, `docker/`, `docker-compose.yml`, `k8s/`, `load-tests/`, `tools/`, `tests/`, `frontend/`, the five project folders, `Pena e Arte.slnx`, `global.json`, `.editorconfig`, `.gitattributes`, `.gitignore`, `.dockerignore`, `.env.example`, `CONTRIBUTING.md`, `CLAUDE.md` (rewritten in Phase 0).

Also copy in, from the SynthCrate Engineering Consultation repo (`471k/synthcrate`, `main`): `template-reuse-audit-2026-11-24.md` and `overnight-prompt-risk-areas-2026-11-24.md` into `docs/claude/`, and this file as `docs/claude/overnight-prompt-extraction-2026-11-24.md`. If that repo isn't reachable, note it and continue.

### 0.4 Secret check before the first commit

Run the repo's own pre-commit secret scan (`.githooks/pre-commit`; open it first to see what it runs). If its tool isn't installed, grep the tree for `-----BEGIN`, `sk_live_`, `sk_test_`, `rk_live_`, `AKIA`, `xox[bp]-`, `ghp_`, `password\s*=` outside `*.md` and tests, and for `.env` files other than `.env.example`. Any real secret: stop, `BLOCKED: secret in seed`, and name the file (not the value). The source repo is public, so the expected result is clean; the check is there because a new history makes old scans irrelevant.

Commit: `chore: seed from Pena e Artë e98f433c (tracked files only)`. **Do not push yet.**

---

## 1. What this run builds

The audit's §8 phases 0–5, plus one phase for docs. Every phase ends with a green build and green tests.

| Phase | Outcome |
|---|---|
| P0 | Seed (0.2–0.4), disable CD, rename everything `Pena_e_Arte`/TattooOS → SynthCrate, rename roles and policies, new root `CLAUDE.md` |
| P1 | Delete every ❌ module from the audit, backend, frontend, tests, seed data; remove packages nothing references |
| P2 | Tenancy: remove `TenantEntity`, tenant filters, `ICurrentTenant`, the tenant claim; add `OwnershipGuard` and ownership tests |
| P3 | Fresh baseline migration |
| P4 | Dormant modules behind off-by-default switches; Plans active with one free plan |
| P5 | Help rewritten for the shell that remains |
| P6 | Docs, the "Studio-keyed code kept dormant" list, run report, self-check |

**Out of scope:** every music feature (catalog, player, audio pipeline, plays, charts, moderation, SEO). Those are the risk-areas prompt and later prompts.

---

## 2. Decisions

### 2.1 Already made (follow exactly)

1. **Tenancy:** global catalog + ownership guards (Phi, 2026-11-24). Record it in the Decisions Log.
2. **Names:** solution `SynthCrate.slnx`; projects and root namespace `SynthCrate.{Domain,Application,Infrastructure,API,Contracts}`; tests `SynthCrate.{UnitTests,IntegrationTests}`; frontend package `synthcrate-frontend`; container images `synthcrate-api` / `synthcrate-frontend`; database name `synthcrate` (tests `synthcrate_test`).
3. **Roles and policies** (instructions §3): `client → listener`, `artist → creator`, `owner → label_manager`, `admin` unchanged. Policies `ClientOnly → ListenerOnly`, `ClientAndAbove → ListenerAndAbove`, `ArtistAndAbove → CreatorAndAbove`, `OwnerOnly → LabelManagerOnly`; `AdminOnly` and `ExternalApiAccess` unchanged. Role strings appear outside the policy file (e.g. `ConductReport.cs`, `FeedbackReport.cs`, `ICurrentUser` comments); rename them all and grep to prove none remain.
4. **CD disabled** until SynthCrate infrastructure exists (§0 finding 1). Move `.github/workflows/cd.yml` to `docs/infra/cd.yml.inherited` (Actions doesn't run files there) with a header comment saying what must change before it's restored: registry, image names, runner label, secrets, k8s namespace and hosts.
5. **Package removals:** remove a NuGet or npm package **only if nothing retained references it after Phase 1** (build proves it). Candidates: `Twilio`, `QRCoder`, `QuestPDF`, `leaflet`, `react-leaflet`, `@nebula-ltd/pok-payments-js`, `libphonenumber-js`. Expected outcome: QuestPDF and the POK SDK **stay** because dormant Payments uses them; Twilio stays if `NotificationService` keeps an SMS channel. Each removal or retention is one Decisions Log line with its reason. Add no package.
6. **Soft delete, interim:** in each global filter, remove the tenant half and **keep the `DeletedAt` half** as a non-tenant filter. This changes no behaviour and leaves the final choice open (2.2 E5). While any filter exists, the `IgnoreQueryFilters()` rule applies (instructions §5.1). Keep every existing `IgnoreQueryFilters()` call in retained code; don't clean them up in this run. Record the count before and after.
7. **Dormant code keeps its studio keys.** Dormant modules (instructions §14: PlanPrice, Billing, Subscriptions, Payments, SavedPaymentMethods, GiftCards, PromoCodes, Referrals, Messaging) stay studio-keyed until monetization rekeys them. When `TenantEntity` goes, a dormant entity that derived from it gets its own `StudioId` property and no filter. If dormant code needs the `Studio` entity, keep `Studio` and its configuration with **no endpoints**. Every `.cs` file still containing `StudioId` goes in the report's "Studio-keyed code kept dormant" list.
8. **Fresh history and a fresh baseline migration.** The 111 Pena e Artë migrations are deleted, not squashed.

### 2.2 Open decisions (never guess; each gets a line in the report)

| # | Decision | Owner | What this run does instead |
|---|---|---|---|
| E1 | Production domain and `SITE_URL` | Phi / Marketing | Every `tattooos.co` URL becomes config read from `Site:BaseUrl`, default `http://localhost:5173` in development; production value unset; CI canonical assertions use the CI value. Flag. |
| E2 | Brand tokens: colours, typography, wordmark | Marketing | Inherited tokens kept, renamed neutrally (no "tattoo"/"studio" in token names); the wordmark text becomes "SynthCrate" in the existing font. Flag. |
| E3 | Hosting: cluster, registry, Vault paths, k8s namespace and hosts | Phi | `k8s/` kept; namespace `tattooos` → `synthcrate`; hosts become `<app-host>`/`<staging-host>` placeholders with a header comment; nothing is applied. Vault paths renamed `synthcrate/...` in config only. Flag. |
| E4 | Contact and support email addresses | Phi | Config keys, unset; `support@tattooos.co` removed everywhere. Flag. |
| E5 | Final soft-delete method (explicit in the visibility rule vs a kept `DeletedAt` filter) | Phi | Interim per 2.1 item 6. The risk-areas prompt's Gate G2 needs the final answer before it runs. |
| E6 | What replaces the tattoo `Clients`, `Artists` and owner `dashboard` modules | Phi | Default below in P1; record what was kept and why. |
| E7 | Whether the SMS channel survives | Product | Kept if `NotificationService` still compiles with it and nothing else changes; listed in the report. |

---

## 3. Do not touch

| Path / area | Reason |
|---|---|
| The Pena e Artë repo and checkout | Separate project; only the read-only commands in 0.2 |
| Dormant modules' behaviour (list in 2.1 item 7) | Keep compiling; only the mechanical rename, the `TenantEntity` replacement and the Phase 4 switch |
| Auth flows' security logic (JWT, OAuth validation, password rules, lockout) | Security-sensitive; only renames, role strings and removing studio-join/invite flows (audit §4.1) |
| `docs/infra/cd.yml.inherited` after Phase 0 | It's the restore source, not a live workflow |
| Anything requiring secrets or a live environment | No deploys, no cloud resources, no DNS |

---

## 4. Constraints

- **Build and run tests after every phase.** Never stack a phase on a red build. Tests are deleted **only** when their subject was deleted; count them per phase (before, deleted with their module, after). Never delete or skip a failing test whose subject still exists.
- C# style per instructions §7.3; TypeScript strict, no `any`; no new endpoints except where a phase says so; every retained endpoint keeps `.RequireAuthorization` with its renamed policy.
- **Never log PII**; renames must not change any log template's fields except `tenant_id`, which is removed under the new model.
- Mechanical renames by script, reviewed: after each rename step, `git grep -n -i "<old>"` and record the residual count. Residuals allowed only in: the report, the Decisions Log, `docs/claude/template-reuse-audit-2026-11-24.md`, this prompt's copy, and the dormant-code list.
- Pena e Artë's docs describe Pena e Artë. When a retained doc (`backend.md`, `frontend.md`, `database.md`, `conventions.md`, `architecture.md`, `docs/infra/*`) states a tattoo-specific or tenant rule, rewrite or delete that line; don't leave rules the code no longer follows.

---

## P0. Rename and make safe

1. Seed (0.2), remove (0.3), secret check (0.4), seed commit.
2. **Disable CD** (2.1 item 4). In `ci.yml`, rename `tattooos-frontend:ci`, `pena_e_arte_test`, `support@tattooos.co` and the `https://tattooos.co` canonical assertion to their SynthCrate/config equivalents (E1, E4). Commit `ci: disable inherited CD and rename CI images` **as the second commit**. From here on, pushing `chore/extraction` is allowed.
3. **Rename** (2.1 item 2): folders, `.csproj` names and references, namespaces (`Pena_e_Arte` → `SynthCrate`), `.slnx`, Dockerfiles, `docker-compose.yml` service and database names, `k8s` namespace (E3), frontend package name, page titles, manifest and `sw.js` names, the served manual's title, email templates' product name, user-visible "Pena e Artë"/"TattooOS" strings. Domain-specific words inside code that P1 will delete can wait for P1.
4. **Roles and policies** (2.1 item 3), including the role seed in `DataSeeder.cs` and any frontend role unions and route guards. Demo accounts in the seeder: rename to listener/creator/admin demo users; keep the inherited public demo password; drop owner/artist studio demos with P1.
5. **Root `CLAUDE.md`:** replace Pena e Artë's with a SynthCrate one: what the repo is (one paragraph), the read-this table from instructions §2, the seven non-negotiable rules from instructions §5 (tenancy wording per the decided model), the branch/commit rules from §6, and a pointer to `docs/claude/`. Keep it under 120 lines.
6. Build, test. Commit: `chore: rename to SynthCrate, rename roles and policies`.

**Done:** residual-grep counts for `Pena_e_Arte`, `Pena e Art`, `TattooOS`, `tattooos`, `"client"`, `"artist"`, `"owner"` recorded; build and tests green. **Help:** no Help change yet (P5 rewrites it).

## P1. Delete the tattoo domain

1. **Backend modules to delete** (audit §4.2, checked against `Pena_e_Arte.Application/` at `e98f433c`): `Appointments`, `BoothRent`, `ConsentForms`, `DepositRules`, `Designs`, `IntakeForms`, `Packages`, `PayModel`, `Reminders`, `Services`, `Instagram`, `Reports` (industry reports), `Contact`; with their entities, configurations, endpoints, validators, jobs, Infrastructure services (e.g. consent PDFs, geocoding, slot locking) and tests. Also the tattoo parts of `Studios` (hours, closures, geocoding, map) and `Artists` (schedules, time off, styles, specializations).
2. **E6 default (record it):** `Clients` is deleted (a listener is an Identity user with no per-studio profile). `Artists` is reduced to nothing tattoo-specific; if anything retained still needs an artist-like profile, keep the entity under its old name, list it, and leave `CreatorProfile` to the risk-areas prompt's P1. The owner `dashboard` feature is deleted; the admin dashboard stays.
3. **Adapt, don't delete** (audit §4.1): `ConductReports`, `Reviews`, `Saved`, `Social`, `Waitlists`, `Campaigns`, `Public`, `Platform`. In this run, only strip their tattoo-specific parts so they compile; their music adaptation is later work.
4. **Frontend features to delete** (audit §4.3, checked against `frontend/src/features/`): `appointments`, `booking`, `booth-rent`, `deposit-rules`, `designs`, `forms`, `session-packages`, `today`, `map`, `clients`, `services`, `studios`, `reminders`, `reports`, `dashboard` (owner). Shared components named in audit §4.3 as studio-specific: `StudioContextLabel`, `StudioDateTimeNote`, `SoloStudioPublishBanner`, `ArtistModeSwitcher`, `SpecializationsField`, `moneyStudioContext`.
5. **Rule for everything else:** a file whose only consumers were deleted is deleted; a file used by retained code stays and is listed if it still has tattoo wording.
6. Seed data: remove tattoo seed content and any reference to `tattoos_for_seeded_data/`. Validators such as `TattooStyleValidationExtensions` go with their modules.
7. Packages (2.1 item 5).
8. Build, test, then `git grep -i -c "tattoo"` and record the residual count with the remaining files listed. Commit: `refactor: remove tattoo-studio domain`.

**Help:** no Help change in this phase (P5 rewrites Help for what remains).

## P2. Tenancy: global catalog + ownership guards

1. Remove `TenantEntity` (`Domain/Entities/TenantEntity.cs`). Retained entities that derived from it get `Id`, `CreatedAt`, `UpdatedAt`, `DeletedAt` directly (or from a new `AuditedEntity` base without `StudioId`); dormant ones per 2.1 item 7.
2. Global filters: remove the tenant half of every `HasQueryFilter`, keep the `DeletedAt` half (2.1 item 6). Record the filter count before and after.
3. `TenantMiddleware`: remove tenant resolution and the `tenant_id` claim; keep the impersonation gate and the subscription gate as their own middleware (audit §4.1). Remove `ICurrentTenant` and replace each use in retained code with `ICurrentUser` or nothing. The 78 references inside generic modules (audit §2: Auth, Notifications, Help, Feedback, Support, Traffic) each get a recorded verdict: user-scoped, global, or deleted.
4. **`OwnershipGuard`** in `Application/Common/Guards/`: a generic helper that loads an owned row by id and owner user id, throws `NotFoundException` when the row doesn't exist **or** belongs to someone else (404, never 403, so ids can't be probed), and lets `admin` through. It must not depend on any query filter. Keep the old `ArtistOwnershipGuard` only if retained code still calls it; otherwise delete it. Record finding 2 (it relied on the tenant filter) in the Decisions Log.
5. **Ownership tests:** for every retained write command on a user-owned row (e.g. feedback, saved items, social links, notification preferences), and every retained read of a non-public row, add an integration test proving another user gets 404. List them.
6. Rename `tenant_id` out of logging enrichment (instructions §5.3).
7. Build, test. Commit: `refactor(tenancy): global catalog with ownership guards`.

**Done:** `git grep -l "TenantEntity"` returns nothing; `git grep -l "StudioId" -- '*.cs'` returns only files on the dormant-code list; `ICurrentTenant` count 0. **Help:** no Help change (no user surface).

## P3. Fresh baseline migration

1. Delete `Infrastructure/Migrations/` (111 migrations, their designers and the snapshot).
2. `dotnet ef migrations add InitialBaseline --project SynthCrate.Infrastructure --startup-project SynthCrate.API`.
3. Review the generated SQL (`dotnet ef migrations script`): no tenant columns on retained global tables, `StudioId` only on dormant tables, an index on every FK, unique indexes kept. Put a summary (table count, dormant tables) in the report.
4. Integration tests apply it against MySQL through the existing Testcontainers fixture. Use the single MySQL version constant if it exists (open the fixture); don't introduce another literal.
5. Commit: `chore(db): fresh baseline migration`.

**Help:** no Help change.

## P4. Dormant modules and Plans

1. **One switch convention, no package:** `Features:<Module>:Enabled` (bool, default `false`) per dormant module, bound with the options pattern. When off, the module's endpoint group is **not mapped** and its recurring jobs are **not registered**; the code still compiles and its unit tests still run. Record the convention in `architecture.md`.
2. Existing payment switches (e.g. `Payments:SavedCardsEnabled`) stay as they are, under the module switch.
3. **Plans is active** (instructions §9.5, §14): keep one free plan in the seed. Rekeying `IPlanLimitService` from studio to user is the risk-areas prompt's P3; here, only make sure it compiles and the free plan exists. If it can't compile without a studio, leave it studio-keyed, list it, and flag it.
4. Frontend: hide dormant features' routes and nav entries behind the same switches exposed through the existing config endpoint (open it; don't add one if none exists, flag instead).
5. Build, test (including a test that each dormant group is unmapped when its switch is off). Commit: `chore: park dormant modules behind off-by-default switches`.

**Help:** articles for dormant features are removed in P5.

## P5. Help for the shell that remains

1. `frontend/src/features/help/helpContent.ts`: delete every tattoo article; rewrite the remaining ones (sign-in, account, notifications, feedback, support, admin back office) for SynthCrate and the renamed roles. No article describes a feature that doesn't exist.
2. `frontend/public/user-manual/index.html`: same set, same anchors as the article ids.
3. Tours: `clientTour.ts → listenerTour.ts`, `artistTour.ts → creatorTour.ts`, `ownerTour.ts → labelManagerTour.ts` **as a stub** (dormant role), `adminTour.ts` kept; each step points only at elements that still exist. `headerFold.ts`: keep if still used.
4. Tests for the tours and Help search still pass; update their fixtures.
5. Commit: `docs(help): rewrite Help, manual and tours for the extracted shell`.

## P6. Docs, report, self-check

1. `docs/claude/architecture.md`: Feature Module Map pruned to what exists; Decisions Log entries for every 2.1 item and every removal/retention; the AllowAnonymous table pruned to endpoints that still exist; the `IgnoreQueryFilters()` approved-usages table pruned the same way; SignalR event table pruned; the switch convention (P4).
2. The other retained docs: tattoo and tenant rules rewritten or removed (section 4).
3. **Run report** `docs/claude/run-report-extraction-2026-11-24.md`: per phase what was done; seed source and SHA; deviations from this prompt; E1–E7 with the stub used; test counts per phase (before / deleted with subject / after); residual grep counts; package removals and retentions; the IQF count before and after; Help surfaces changed; known gaps; exact local verify commands; and, under its own heading, **"Studio-keyed code kept dormant"**: every `.cs` file still containing `StudioId`, one per line, with its module.
4. **Self-check (all true, or recorded as a gap):**
   - [ ] CD is not a live workflow; no image name, host, runner label or email from Pena e Artë remains outside the allowed residual places.
   - [ ] Build clean, zero new warnings, all tests green.
   - [ ] `TenantEntity` and `ICurrentTenant` gone; `StudioId` only on the dormant list.
   - [ ] Every retained endpoint has its renamed policy; no role string `client`/`artist`/`owner` remains.
   - [ ] Ownership tests exist for every retained owned write and non-public read.
   - [ ] No package added; every removal has a Decisions Log line.
   - [ ] Fresh baseline migration applies in the integration fixture.
   - [ ] Help, manual and tours describe only what exists.
   - [ ] No secret in the tree (0.4 re-run on the final tree).
5. Commit: `docs(extraction): decisions log, module map and run report`.

## END PROMPT

---

## Help-sync verdict for this document

This document changes nothing user-visible in SynthCrate or Pena e Artë. The prompt it contains rewrites SynthCrate's Help in P5.
