# Overnight master prompt: the seven always-on risk areas (2026-11-24)

**Requester:** Phi · **Origin:** consultation chat 2026-11-24, "generate a highly detailed prompt to implement all of them" (the seven always-on risk areas named in that chat; `implementation-project-instructions-2026-11-24.md` has no section by that name, and the seven map onto its §5, §7.7, §9.2–9.6 and §11) · **Type:** prompt only. Nothing in this document was built.

**Revised 2026-11-24 (Claude Code, review pass).** Nine fixes, listed in "Revision notes" at the end: the G1 gate no longer fails on studio-keyed code kept dormant on purpose; section 0.1 resumes an existing branch instead of failing on night two; `ModerationFlag` moved to P1 because P3 writes it; P3 added to P1's dependants; the four design choices numbered D11a–d; replayed play tokens can't cause a 500; a Legal flag (F19) for the device cookie; the audio test shortcut is kept out of staging; and citations corrected. The Beatport claim was re-checked by search; the other benchmark claims were not.

**Repo status (updated 2026-11-27).** The SynthCrate application repo exists: the extraction is merged into `main` (branch head `686d527`, squash-merged as PR #1), and the pre-run cleanup is done on `chore/pre-run-cleanup` (`docs/claude/run-report-pre-run-cleanup-2026-11-27.md`); this run starts from that branch.

**Assumed tenancy model:** global catalog + ownership guards (option A of the audit §3). Confirmed by Phi in the consultation session on 2026-11-24. Gate G2 still requires it in the Decisions Log before anything is built (recorded there 2026-11-24).

## Before you launch (not part of the prompt)

1. **Run the extraction first** (audit §8 phases 0–5). This prompt needs a SynthCrate repo with the platform layer extracted. The extraction prompt is `overnight-prompt-extraction-2026-11-24.md`; run it before this one. It must leave two things this prompt's gates read: the Decisions Log lines in step 2, and a list in its run report headed **"Studio-keyed code kept dormant"**, naming every `.cs` file that still contains `StudioId` on purpose (the dormant payment and billing modules, `AuditLogEntry`'s nullable `StudioId`). Gate G1 reads that list.
2. **Record two lines in `docs/claude/architecture.md` Decisions Log**, because Phase 0 stops without them:
   - `Tenancy: global catalog + ownership guards (decided by Phi, 2026-11-24).`
   - `Soft delete: <method>.` **Recorded 2026-11-27 (Phi, decisions form): keep a non-tenant `DeletedAt` global query filter** (Decisions Log, 2026-11-27). Original note follows. **Recommended (revised 2026-11-24): keep a non-tenant `DeletedAt` global query filter**, the interim the extraction already leaves in place. Removing it ("explicit filtering inside the visibility rule", the earlier suggestion) would make every retained read remember to skip deleted rows itself, which is the forgettable check a filter exists to prevent. The cost is that reading a soft-deleted row always needs an approved `IgnoreQueryFilters()` with an admin check, which admin, takedown and appeal views want anyway. The visibility rule then checks status and suspension; `DeletedAt` is enforced by the filter. Either choice changes only P1.3. It is still yours to record; Gate G2 does not accept it from this line.
3. Copy this file to `docs/claude/overnight-prompt-risk-areas-2026-11-24.md` in the SynthCrate repo and paste the text between the BEGIN/END markers as the session prompt.
4. It is big. Each phase is committed separately and Phase 0 resumes from an existing run report, so you can run Phases 0–4 one night and 5–9 the next.

**Findings from benchmarking that change engineering decisions** (details in each phase's benchmark note):

- Beatport now refuses fully or majority AI-generated tracks and tags AI-assisted ones at ingestion (stance announced January 2025; enforced with Beatdapp's detection from August 2026; re-checked by search on 2026-11-24). Traxsource, Bandcamp and Tidal have similar rules. SynthCrate is the opposite bet, so mandatory, public provenance is the product, not a compliance add-on.
- Google documents dynamic rendering (crawler-only HTML via user-agent sniffing) as a workaround, not a recommended solution. That is exactly the inherited nginx crawler-shell mechanism. The prompt extends it as the instructions allow, but flags it as the main SEO scaling risk.
- Cloudflare R2 egress is free but operations are billed, so the audio cost model has to count requests, not just gigabytes.

---

## BEGIN PROMPT

# Overnight master prompt: SynthCrate risk-areas hardening

**Date:** 2026-11-24 (Europe/Paris)
**Requester:** Phi
**Origin:** SynthCrate - Engineering (Consultation) chat, 2026-11-24
**Mode:** fully autonomous, no user present. Never ask a question; never guess an item in sections 2 or 6; if blocked, finish everything that doesn't depend on the blocker, then stop and report.
**Target:** SynthCrate repo (`SynthCrate - Engineering (Implementation)` session). Slug: `risk-areas`.
**Tenancy model assumed:** **global catalog + ownership guards**. Decided by Phi on 2026-11-24. Phase 0 verifies it is recorded in the `architecture.md` Decisions Log. Do not build on any other model.

### 0.1 Git: checkpoint commit, then branch or resume (run exactly this)

```bash
git status --porcelain
# if the output is non-empty, commit a checkpoint (never stash):
git add -A && git commit -m "chore: checkpoint before risk-areas hardening"
git fetch origin
if git rev-parse --verify --quiet feat/risk-areas-hardening >/dev/null; then
  # resume: a previous night's work lives on this branch (it may never have been pushed)
  git checkout feat/risk-areas-hardening
else
  git checkout main && git pull --ff-only origin main
  git checkout -b feat/risk-areas-hardening
fi
```

On resume, do **not** rebase or reset the branch. If `main` has moved, note it in the report and carry on; merging `main` in is the user's call.

One branch, commits per phase (Conventional Commits, scope = feature folder). Never push to `main`, never force-push, never deploy, never run destructive operations on shared data. Pushing the feature branch is allowed only if the repo's `CLAUDE.md` says so; otherwise leave it local and say so in the report.

### 0.2 Task list

Create the task list first (TaskCreate): one task per phase (P0–P9), plus one per spec in section 6. Mark each complete only when its definition of done is met.

---

## 1. What this run builds

Seven risk areas from the project instructions, each as a phase. All are *engineering mechanics*; policy text and numbers that are Legal's, Finance's or Product's are placeholders flagged in section 2.

| Phase | Risk area | Outcome |
|---|---|---|
| P0 | Gates | Verify the repo, tenancy record, baseline, inherited names. No code. |
| P1 | Foundations | Single catalog visibility rule, track/release/creator state machines with restorable status, ownership guards, shared reason codes, the AllowAnonymous table. |
| P2 | **AI provenance** | Required, versioned provenance and attestation on every track; publish gate; public display. |
| P3 | **Upload abuse** | Server-built storage keys, content sniffing, size caps, SHA-256 duplicate detection, quotas, trust tiers, rate limits. |
| P4 | **Play-count and chart fraud** | Signed two-step play ingestion, asynchronous fraud sweep with reason codes, aggregation, retention purge, versioned chart snapshots. |
| P5 | **Impersonation and rights claims** | Report intake, moderation queue, decisions with statement of reasons, appeals, repeat-offender signals, protected-name flags, takedown propagation. |
| P6 | **Catalog-scale SEO** | Slugs and redirects, per-page SEO payloads and JSON-LD, sitemap index, robots, noindex rules, embed shell. |
| P7 | **Audio cost** | Metering, a parameterised cost model, admin estimator, budget gauge. Estimates only. |
| P8 | **Accessibility, states, confirmations** | Audit of every new view, test coverage, end-to-end flows. |
| P9 | Close | Help sync check, docs, run report, final self-check. |

**Out of scope for this run** (separate prompts): the full catalog (search, follows, playlists, genre depth, listener UI beyond what the phases need), the persistent player, the audio transcoding worker, creator-made charts, label management, monetization, DMs.

**Dependencies:** P1 blocks P2, P3, P4, P5, P6 (P3 needs P1's `Track`, `TrackOwnershipGuard` and `ModerationFlag`). P3 blocks P7's per-creator metering. P2 feeds P6 (JSON-LD). If a phase is blocked, continue with phases that don't depend on it and report.

---

## 2. Decisions already made, and decisions to flag

### 2.1 Already made (follow exactly; do not re-decide)

1. Tenancy: global catalog + ownership guards (above).
2. Roles and policies: `listener`, `creator`, `label_manager` (dormant), `admin`; policies `ListenerOnly`, `ListenerAndAbove`, `CreatorAndAbove`, `LabelManagerOnly`, `AdminOnly`, `ExternalApiAccess`.
3. AI provenance is required on every track; the creator's no-impersonation attestation is a required, versioned field (instructions §9.2).
4. Plays are ingested as events and aggregated asynchronously; charts are computed by jobs into versioned snapshots; never synchronously, never at request time (§9.3).
5. Until Legal and Product decide, anonymous plays and embed plays are ingested with their source marked and **kept out of charts** (§9.3).
6. IPs and device identifiers are stored hashed or truncated, never in clear (§5.3).
7. One catalog visibility rule, defined once (§9.4).
8. Interim SEO rendering = extend the inherited prerender + nginx crawler-shell mechanism, and flag its scaling limit (§9.6).
9. Plans is active with one free plan; upload quotas run on `IPlanLimitService` (§9.5, §14).
10. Dormant modules stay dormant (§14).
12. **Account deletion keeps the work** (Phi, 2026-11-25; instructions §7.4). Deleting an account never deletes or hides another person's view of that account's published work. The creator profile and its tracks and releases stay visible, detached from the account (P1.7).
11. **Design choices made by this prompt** (record each in the Decisions Log as part of P9, under its id):
    - **D11a** two-step signed play ingestion (P4.1);
    - **D11b** `410 Gone` for taken-down public pages and `404` for everything else not visible (P5.4, P6.4);
    - **D11c** `staging → sniff → copy` upload flow (P3.1);
    - **D11d** no AI detection and no `AiClassification` computation in this run (P2).

### 2.2 Open decisions to flag (never guess; each gets a spec stub in section 6 and a line in the run report)

| # | Decision | Owner | What this run does instead |
|---|---|---|---|
| F1 | Retention period for play events, reports and rows holding hashed IPs/device ids | Legal | Config key `Retention:PlayEventDays` left **unset**; the purge job logs "retention not configured" and deletes nothing; a health warning is emitted. |
| F2 | Uploader terms, rights warranty, takedown/appeal policy text, DMCA/DSA wording | Legal | Build mechanics only. Text fields hold a visibly marked placeholder (`[PLACEHOLDER: Legal wording pending]`). |
| F3 | Wording of the creator no-impersonation attestation | Legal | Versioned table seeded with v0 placeholder; UI shows the placeholder marker. |
| F4 | "In the style of <named artist>" metadata | Legal + Product | **Do not add** any style field, filter or detector. The free-text disclosure is not scanned. |
| F5 | Free-tier quota values, upload size and duration caps | Product/Finance | Config with placeholder values (table in P3) so tests run. Flag every one. |
| F6 | CDN/storage/egress budget | Finance | Cost model with parameters and a budget gauge; the budget value is unset by default. |
| F7 | Whether anonymous and embed plays count toward charts | Product | Config flags `Charts:CountAnonymousPlays=false`, `Charts:CountEmbedPlays=false`. |
| F8 | Chart ranking formula and what "Hype/emerging" means | Product | Documented engineering default (P4), behind config, flagged. |
| F9 | Acoustic-fingerprint library or vendor | Phi | SHA-256 only. Spec stub. No package added. |
| F10 | AI-detection vendor at ingestion | Phi | Not built. Spec stub. |
| F11 | Long-term public-site rendering approach | Phi | Interim extension only. Spec stub. |
| F12 | Audio worker shape, rendition format, BPM/key tool, audio inspection (duration, bitrate) | Phi | Ports and no-op implementations only (P3). Spec stub. |
| F13 | CAPTCHA or bot-challenge provider for anonymous writes | Phi | Honeypot field and rate limits only. Spec stub. |
| F14 | Auto-suspension thresholds and repeat-offender policy | Legal | Signals and admin-queue items only; `AutoSuspend=false`. Spec stub. |
| F15 | The rule deriving "fully AI" vs "AI-assisted" from provenance fields | Phi/Legal | Column exists, nullable, never computed. Spec stub. |
| F16 | Evidence attachments on reports and appeals | Phi/Legal | Text and URLs only. Spec stub. |
| F17 | Whether 320 kbps MP3 minimum fits what AI generators export (not checked) | Product | Not enforced (needs audio inspection, F12). Mention in report. |
| F18 | Whether the new-creator trust tier gates anything beyond upload quotas | Product | Quotas only. |
| F19 | Whether a first-party cookie id may be used in the play-event device identifier, and whether it needs consent | Legal | Config `Plays:UseDeviceCookie=false`; the device id is built from the truncated IP prefix and UA class only (P4.2). No cookie is set or read for plays. |
| F20 | What a detached creator profile shows after its account is deleted (the display name as published, or a neutral credit), and how a legal erasure request for the work itself is handled | Legal (L10) | Keep the display name as published; no erasure path for the work. Flag. |

If you hit a need for any of these beyond the stated stub, write a line in the report and stop that task.

---

## 3. Do not touch (with reasons)

| Path / area | Reason |
|---|---|
| Pena e Artë repo or checkout, in any way (read, write, branch, PR) | Separate project. Its only contact was the one-time seed copy. |
| Dormant modules: `PlanPrice`, Billing, Subscriptions, Payments / `IPaymentProvider`, `SavedPaymentMethod`, GiftCards, PromoCodes, Referrals, Messaging | Dormant by decision (§14). **Exception:** the Plans free plan and `IPlanLimitService` are active; add limit keys there. |
| Merged migrations | Never edit one. Add new migrations only. |
| Auth, Identity, JWT, OAuth code | Not in scope; changes here are security-sensitive. |
| Observability stack, k8s, Docker, CI workflows | A new worker container is decision F12. Not here. |
| `.csproj`, `package.json`, lockfiles | No package additions or removals without flagging (see 4.1). |
| `LabelManagerLayout`, `labelManagerTour.ts` | Stubs while the role is dormant. |
| Anything under `.env`, Vault config, secrets | Never read values or write them anywhere. |

---

## 4. Constraints (restated every time)

### 4.1 Backend
- **No new NuGet or npm packages.** If a task seems to need one, stop that task, write the reason in the run report ("package flag: name, why the stack can't do it"), and do not add it. Every package in this prompt's design is already in the inherited stack. Hashing uses `System.Security.Cryptography`; XML uses `System.Xml`; no fingerprint, CAPTCHA, A11y or AI-detection library.
- Explicit C# types (`var` only when obvious on the same line); nullable reference types on; no `!` without a comment; `CancellationToken ct` threaded to EF and HTTP.
- **MediatR + FluentValidation**: every command and query an endpoint exposes has a validator. **No business logic in endpoints**; endpoints call `ISender.Send` and map the result.
- Entities have private setters and intent-revealing methods; domain rule violations throw domain exceptions; never return raw exception text.
- **Every endpoint `.RequireAuthorization("<Policy>")`**, except `/auth`, `/health` and rows in the AllowAnonymous table (§4.5). Each new anonymous endpoint adds a row with its mitigation in the same change.
- **Ownership enforcement** per the recorded tenancy decision (global catalog + guards): every write to an owned row goes through an ownership guard; every read of a non-public row goes through the same guard; each gets an integration test proving another user gets 403/404.
- `IgnoreQueryFilters()` only with an explicit `admin` check or an approved-usages row in `architecture.md`, and only if any global filter exists.
- EF: configuration per entity, no data annotations; indexes for every FK and every filter/sort column; unique index on every slug; `AsNoTracking()` for reads; project to DTOs; paginate every list (cursor for feeds and charts, offset only for admin tables).
- Migrations: one per change, descriptive name, review the SQL, backward-compatible (add, backfill, drop later).
- Jobs: typed classes in `Infrastructure/Jobs`, scheduled via `IJobScheduler`, idempotent, **exactly one Information log line per run** (`"{Job} checked {N} ...: {M} changed, {F} failed"` or `"{Job} {EntityId}: {Outcome}"`).
- Realtime only from Infrastructure via `IRealtimeNotifier`; PascalCase past-tense event names, each recorded in `architecture.md`.
- Redis, not memory, for rate limits, locks, dedupe, token replay and chart state.
- **Never log PII**: logs carry `user_id` and `request_id`. No emails, names, IPs, user agents, payment data or tokens. Serilog message templates only; no `Console.WriteLine`.
- **No secrets in source, tests, fixtures or docs.** Hash peppers and HMAC keys come from env/Vault.

### 4.2 Frontend
- TypeScript strict; **no `any`**, no `as unknown as`; API types from Contracts.
- **No `useEffect` for data fetching.** RTK Query only. The approved exceptions are exactly those listed in `docs/claude/frontend.md`; open it and do not invent any. If you need a new one, stop and flag.
- react-hook-form + zod, with schemas mirroring the backend validators.
- Reuse `shared/components` (`DataTable`, `ResourceEmptyState`, `ErrorBoundary`, `FileUploadField`, `UnsavedChangesGuard`, `LiveAnnouncement`, `FormErrorSummary`, `ui/*`) before writing new ones; Radix for interactive primitives; Tailwind with `cva`.
- **Every data view has loading, error and empty states; every destructive action has a confirmation or undo.**
- WCAG 2.1 AA, 360 px width, 44 px touch targets, `prefers-reduced-motion`, visible focus.

### 4.3 Tests ship with every change
Unit, integration, frontend states, plus the end-to-end flows in P8. Never delete or skip a failing test to get green.

### 4.4 Build discipline
Build and run the relevant tests after each phase. Never stack a phase on a red build. If the prompt is wrong about the live code, adapt to the code, keep the intent, record the deviation in the report. Do not widen scope; note adjacent problems in the report.

### 4.5 The AllowAnonymous table (`architecture.md`)
Rows this run adds (each with its mitigation). Anything else anonymous is a violation.

| Endpoint (proposed route; match live routing conventions) | Kind | Mitigation |
|---|---|---|
| Public catalog reads: tracks, releases, creators, genres, charts, SEO payload, sitemaps, robots, AI-generator list, embed data | read | Visibility rule on every query; HTTP/Redis cache; per-IP read limit |
| `POST /api/plays/start` | named write | Per-IP/device limit; **no DB write**; returns an HMAC token |
| `POST /api/plays/complete` | named write | Single-use token (Redis), wall-clock plausibility, per-IP/device limit; writes one row |
| `POST /api/reports` | named write | Per-IP/device limit, honeypot, field length caps; writes one row; no other effect |

---

## 5. Verify first (Phase 0 does this; paste the verbatim current signature or snippet into the run report before editing each item)

The audit names these from the Pena e Artë checkout. Confirm each exists in the SynthCrate repo, and if it differs, adapt and record the deviation.

| Item | Source | Why it matters |
|---|---|---|
| `OwnershipGuard` (added by the extraction's P2) | extraction prompt | Base for the ownership guards (P1). The inherited `ArtistOwnershipGuard` relied on the tenant filter and is not the pattern |
| `PlanLimitBehavior`, `IPlanLimitService` (keyed by studio before extraction) | audit §4.1, instructions §9.5 | Upload quotas (P3); must be rekeyed to creator |
| `ConductReports` module | audit §4.1 | Becomes `ContentReport` (P5); adapt in place |
| `AuditLogBehavior`, `IAuditableCommand`, `AuditLogEntry` | audit §4.1 | All moderation decisions (P5) |
| `R2Service`, `StoredObjectReferenceReader`, the orphaned-object sweep, and **the presign route** | audit §4.1; instructions §7.7, appendix #14 | Pena e Artë's notes say the presign route accepted a caller-chosen folder name. **Not verified in code.** Check the live route and rewrite it (P3). |
| `IJobScheduler`, Hangfire job-logging convention | audit §4.1 | All jobs |
| `RateLimiting` extension, `RedisFixedWindowRateLimiter` | audit §4.1 | Rate-limit policies |
| `TrafficEvent` | audit §4.1 | **Do not reuse for plays.** Page analytics only. |
| `NotificationService`, `NotificationLog`, `RealtimeNotifier` | audit §4.1 | Moderation emails and events |
| `frontend/nginx.conf.template`, `frontend/src/shared/seo/*` (`siteRoutes`, `renderRouteHtml`), the `Public` module's sitemap code, `EmbedPage` | audit §4.1, §4.3, §5.5 | The inherited crawler-shell mechanism (P6) |
| `docs/claude/frontend.md` approved `useEffect` exceptions | instructions §8 | Constraint 4.2 |
| Existing a11y test tooling in `package.json` (e.g. an axe integration) | unknown | P8 uses only what is already there |
| Existing accessibility/contrast audit docs in `docs/claude/` | audit §4.3 | Reuse the checklist (P8) |
| `helpContent.ts` article ids, `user-manual/index.html`, `tours/{listener,creator,admin}Tour.ts` | instructions §13 | Help sync (every phase) |

For reference, pre-extraction tenancy wiring (from the audit; it should **no longer exist** after the extraction, and Gate G1 greps for it):

```csharp
// Pena_e_Arte.Domain/Entities/TenantEntity.cs  (audit §2, HEAD 12328c7d)
public abstract class TenantEntity
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid StudioId { get; set; }
    ...
}
```

---

## P0. Gates (no code)

1. Read, in order: repo `CLAUDE.md`, `docs/claude/{backend,frontend,database,conventions,architecture}.md`, `docs/claude/template-reuse-audit-2026-11-24.md`, and any `docs/claude/overnight-prompt-*.md`, `*-audit-*.md`, `run-report-*.md`.
2. **Resume check:** if `docs/claude/run-report-risk-areas-*.md` exists, read it and skip every phase it marks done (verify with `git log --oneline` and by running its tests).
3. Gates; any failure writes `docs/claude/run-report-risk-areas-2026-11-24.md` with status `BLOCKED: <gate>` and stops. Do not create code.
   - **G1** the SynthCrate solution exists and the extraction's tenancy phase is complete:
     - `grep -rIl "TenantEntity" --include=*.cs . | wc -l` is `0` (the base class is gone).
     - `grep -rIl "StudioId" --include=*.cs . | sort` lists only files named in the extraction run report's **"Studio-keyed code kept dormant"** list (dormant payment/billing modules, `AuditLogEntry`). Dormant code keeps its studio keys until monetization rekeys them (instructions §14), so those hits are expected. Any file **not** on that list fails G1, and so does a missing list.
     - Record both outputs in the run report.
     - *Status 2026-11-27 (pre-run cleanup dry run):* passes. `TenantEntity`: 0 files. `StudioId`: every hit is on the list except the migration files, which the list's own header excludes ("migrations excluded"); the regenerated baseline's files are `20261127170553_InitialBaseline*.cs`, `20261127170616_HangfireSchema.Designer.cs` and `AppDbContextModelSnapshot.cs`.
   - **G2** the Decisions Log records **both** the tenancy model (global catalog + ownership guards) **and** the soft-delete filtering method. Do not add either yourself.
     - *Status 2026-11-27:* passes. Tenancy: Decisions Log 2026-11-24; soft delete (non-tenant `DeletedAt` filter): Decisions Log 2026-11-27.
   - **G3** backend and frontend build with zero errors; the full test suite is green. Record the baseline counts (tests passed, warnings).
4. Record a "Verified facts" section in the run report from section 5 (verbatim snippets, file paths, the live route conventions you will match, the live policy names).
5. Inventory the catalog: do `Track`, `Release`, `CreatorProfile`, `Genre` exist, and in what shape? P1 task 1.1 adapts or creates them.
6. Record the package-manifest baseline: `git diff --stat main -- '*.csproj' 'package.json' 'pnpm-lock.yaml'` must still be empty at the end of the run.

**Definition of done:** gates passed, "Verified facts" written. **Help:** no Help change (zero-user-surface).

---

## P1. Foundations

**Benchmark note.** Beatport and Traxsource keep AI-labelled or flagged content out of charts (Traxsource: fully-AI loses chart eligibility), so "visible" and "chart-eligible" must be separate, centrally defined predicates. Deezer likewise keeps AI-tagged tracks out of recommendations while leaving them streamable.

**1.1 Catalog skeleton (adapt if present, create the minimum if absent).** Document the result in the Module Map. Minimum fields only:

- `CreatorProfile`: `Id`, `UserId?` (null once the account is deleted, P1.7), `AccountDeletedAt?`, `DisplayName`, `Slug` (unique), `SuspendedAt?`, `SuspensionReason?`, `UploadTrustTier` (`New|Standard|Trusted`, default `New`), `CreatedAt`, `UpdatedAt`, `DeletedAt?`.
- `Release`: `Id`, `CreatorProfileId`, `Title`, `Slug` (unique), `Status` (`Draft|Published|Hidden|TakenDown`), `PreviousStatus?`, `PublishedAt?`, `CoverObjectKey?`, audit columns, `DeletedAt?`. A single is a release with one track.
- `Track`: `Id`, `ReleaseId`, `CreatorProfileId`, `Title`, `Slug` (unique), `Status` (below), `PreviousStatus?`, `GenreId?`, `DurationMs?`, `OriginalObjectKey?`, `OriginalContentType?`, `OriginalBytes?`, `OriginalSha256?`, `PublishedAt?`, audit columns, `DeletedAt?`.
- `Genre`: `Id`, `Name`, `Slug` (unique), `ParentGenreId?`.

**1.2 State machines (entity methods only; no setters).**

- `Track`: `Uploaded → Processing → Processed → Published`, plus `Failed`, `Hidden`, `TakenDown` (§9.1). Methods: `BeginProcessing()`, `MarkProcessed()`, `MarkFailed(reason)`, `Publish()`, `Hide(reason)`, `TakeDown(decisionId)`, `Restore()`. `Hide` and `TakeDown` store the status they replaced in `PreviousStatus`; `Restore()` returns exactly that status. Invalid transitions throw a domain exception.
- `Release`: `Draft → Published`, `Hide`, `TakeDown`, `Restore` with the same rule.
- `CreatorProfile`: `Suspend(reason)`, `Unsuspend()`.
- **Test seam for the audio worker (decision F12 is open):** add the port `IAudioProcessingGateway` with `NotConfiguredAudioProcessingGateway` (the default everywhere: leaves the track in `Uploaded` and logs once) and `DevAudioProcessingGateway`, which moves a track straight to `Processed` with no transcoding. Register the dev gateway **only in `Development` and the test environment** (read the live environment names in P0; use an allow-list such as `IsDevelopment() || IsEnvironment("<test env name>")`, never `!IsProduction()`), so staging never marks tracks `Processed` without renditions. The end-to-end tests in P8 use it. State this seam plainly in the run report.

**1.3 The single visibility rule.** `Application/Catalog/CatalogVisibility.cs`: one place defining *publicly visible* as: track `Published` AND its release `Published` AND its creator not suspended AND `DeletedAt` null on all three. **It never reads the account:** a detached profile (`UserId` null, P1.7) is as visible as any other (2.1 item 12). Expose it as `IQueryable<T>` extension methods (`WherePubliclyVisible()`), so every public query composes it; **no public query writes its own version**. Soft-delete filtering follows the method recorded in the Decisions Log (Gate G2): if "explicit via the visibility rule", add no global filter; if "keep a non-tenant `DeletedAt` filter", configure it and apply the `IgnoreQueryFilters()` rule from 4.1.

Also define `ChartEligibility` separately (visible + not excluded by fraud logic + source allowed by F7 config), in `Application/Charts/`.

**1.4 Ownership guards.** `Application/Common/Guards/TrackOwnershipGuard`, `ReleaseOwnershipGuard`, `PlaylistOwnershipGuard` if playlists exist, built on the extraction's `OwnershipGuard` (not on `ArtistOwnershipGuard`, which relied on the tenant filter). A guard returns 404 (not 403) for non-owners on non-public rows unless the live convention differs.

**1.5 Shared vocabulary.** `Domain/Moderation/ReasonCodes` and `Domain/Plays/PlayExclusionReason` enums (defined in P4/P5, created here so both reference one place). Add `ModerationAction` and `ReportReason` (`Impersonation|RightsClaim|HatefulContent|Spam|Other`).

Also create the **`ModerationFlag`** entity here (fields in P5.1), with its configuration and migration, because P3's duplicate-file rule writes it before P5 runs. P5 adds the admin queue and resolve endpoint on top of it; it does not redefine it.

**1.6 Docs.** Add the AllowAnonymous rows (4.5) to `architecture.md`, now as "planned by this run", and update the Module Map.

**1.7 Account deletion (2.1 item 12).** `DeleteMyAccountCommand` (listener and above, audited, re-confirms the password or a fresh OAuth sign-in) deletes the Identity user and the account's private rows (likes, follows, playlists, notification preferences, onboarding state), and on the account's `CreatorProfile`, if any, sets `UserId = null` and `AccountDeletedAt` without touching `DeletedAt`, `SuspendedAt` or any track or release status. Rows that record *what someone else did* (reports, moderation decisions, appeals, the audit log) keep their ids and drop only fields that name the deleted person, per L1/F1. A detached profile can be edited only by an admin. The display name stays as published (F20). **Help:** one Account article saying what is deleted and what stays.

**Tests.**
- Unit: every `Track`/`Release`/`CreatorProfile` transition including invalid ones; `Restore()` returns exactly the replaced status after `Hide`, after `TakeDown`, and after a second `Hide`.
- Integration: visibility rule against a real database, with one row per hiding level (track hidden, release hidden, creator suspended, soft-deleted) each excluded; guards return 404 for another user and succeed for the owner.
- Integration (suspension, required by the Decisions Log 2026-11-27): **a suspended creator cannot create or edit tracks or releases or upload** (each write returns the refusal the live convention uses and changes nothing; needs `CreatorProfile.SuspendedAt` from P1.2). The subscription/suspension gate was removed in the extraction and is not restored; this test pins the suspension half.
- Integration (P1.7): a creator deletes their account; they can no longer sign in, their likes and playlists are gone, and every one of their published tracks and releases is still returned by the public queries, attributed to the same profile. A second test: a listener's deletion leaves no row with their user id except the ones 1.7 keeps.

**Definition of done.** Build green, tests green (including the suspended-creator integration test), no public query outside the rule (`grep` for `.Where(t => t.Status ==` style duplicates in `Application/` public handlers; list findings). **Help:** no Help change (zero-user-surface). Commit: `feat(catalog): add visibility rule, state machines and ownership guards`.

---

## P2. AI provenance (required on every track)

**Benchmark note.** Spotify adopted DDEX AI disclosures in credits, specifying whether AI was used for vocals, instrumentation or post-production, rather than a binary AI/not-AI flag ([Spotify](https://newsroom.spotify.com/tag/music-spam/), [TechCrunch](https://techcrunch.com/2025/09/25/spotify-updates-ai-policy-to-label-tracks-cut-down-on-spam/)). Deezer tags AI tracks; Traxsource labels AI-assisted vs human-made from 1 July 2026; Beatport tags AI-assisted at ingestion ([Beatportal](https://www.beatportal.com/articles/1571333-beatport-expands-beatdapp-partnership-to-detect-ai-generated-music)). **Deliberate divergence:** peers detect and label; SynthCrate has the creator declare, makes it mandatory and public, and has no detector in this run (F10). The per-role fields below are kept additive so a DDEX export can be built later (spec only).

**2.1 Entities (one migration).**
- `AiGenerator`: `Id`, `Name`, `Slug` (unique), `IsActive`, `SortOrder`. Seed a maintained list; the seed list is data, so seed only names verified at run time by a web search for "AI music generators" (record the sources in the report), plus an `Other` entry. Admin can edit.
- `TrackProvenance` (1:1 with `Track`, same lifecycle): `TrackId` (PK/FK), `GeneratorId`, `GeneratorVersion` (≤64), `OtherGeneratorName?` (required when generator is `Other`), `VocalsMode` (`Instrumental|SyntheticVocals|HumanVocals|MixedVocals`), `HumanEditing` (flags: `None=0|Edited=1|Arranged=2`), `DisclosureText?` (≤1000), `AttestationVersion` (FK), `AttestedAt`, `AttestedByUserId`, `AiClassification?` (nullable enum; **never computed in this run, F15**), audit columns.
- `AttestationWording`: `Version` (PK), `Text`, `IsPlaceholder`, `EffectiveFrom`. Seed `Version=0`, `IsPlaceholder=true`, text `[PLACEHOLDER: Legal wording pending] I confirm this track does not impersonate a real artist.`.
- Do **not** add any "style of artist" field, filter or text scan (F4).

**2.2 Domain rules.**
- `Track.Publish()` requires complete provenance and an attestation at a known version. Missing → domain exception with a plain-language message.
- `TrackProvenance.Attest(version, userId, now)` records which wording version was accepted and when. Re-attesting after a wording change is allowed; the history is not overwritten (append `TrackProvenanceHistory` rows, or keep audit via `AuditLogEntry`, whichever matches the live convention).
- Editing provenance of a `Published` track writes an audit entry and is allowed only for the owner (guard) or `admin`.

**2.3 Endpoints (proposed routes; match live conventions).**
- `GET /api/ai-generators`: public read. Row in the anonymous table.
- `GET/PUT /api/creator/tracks/{id}/provenance`: `CreatorAndAbove` + `TrackOwnershipGuard`. Validators: generator exists and active, `Other` name present when needed, lengths, `HumanEditing` valid flags, attestation version equals the current `AttestationWording`.
- `GET /api/tracks/{slug}`: public read; includes provenance **through the visibility rule**.
- Admin CRUD for generators and attestation wordings: `AdminOnly`, audit-logged (`IAuditableCommand`).

**2.4 Frontend.**
- `features/tracks/ProvenanceForm` in the creator editor (RHF + zod mirroring the validators; `FormErrorSummary`; the attestation checkbox shows the wording and, when `IsPlaceholder`, a visible marker).
- `ProvenanceBadge` on track cards and page; `ProvenancePanel` with the per-role details.
- Admin: generator list and wording editor with confirmation on change.
- Loading, error and empty states for each; labelled controls; `LiveAnnouncement` on save.

**2.5 Structured data.** Provenance goes into visible page text and into the JSON-LD built in P6 as plain-language `description` text. Use only properties that exist on `https://schema.org/MusicRecording` or its parents. Open the schema.org page for any property you use and record that you did. Do not invent properties.

**Tests.**
- Unit: publish blocked without provenance, without attestation, with an unknown wording version; `Other` requires a name; history kept.
- Integration: another creator gets 404 on provenance read/write; anonymous read of a hidden track's provenance is 404; admin can edit; generator list is public and excludes inactive.
- Frontend: form loading/error/validation/success states; attestation checkbox is keyboard-operable; placeholder marker visible; empty generator list state.

**Help sync (exact).**
1. `frontend/src/features/help/helpContent.ts`: new article `creator-ai-provenance` ("Declaring how your track was made") and edit the publishing article's steps to add the provenance requirement (Phase 0 maps this to the live publishing article id; record the mapping). Listener article `listener-ai-labels` ("What the AI label on a track means").
2. `frontend/public/user-manual/index.html`: matching sections with anchors `#creator-ai-provenance`, `#listener-ai-labels`.
3. `tours/creatorTour.ts`: add a step after "Upload a track" pointing at the provenance form. `tours/listenerTour.ts`: add a step on the provenance badge. `adminTour.ts`: add a step on the generator list.

Commit: `feat(tracks): require AI provenance and versioned attestation before publish`.

---

## P3. Upload abuse

**Benchmark note.** Deezer reported about 60,000 fully AI tracks delivered per day in January 2026, roughly 39% of daily deliveries ([TechRepublic](https://www.techrepublic.com/article/news-deezer-ai-music/)); by its figures the flood is mostly gaming, not demand. Spotify removed over 75 million spammy tracks in a year and added a spam filter and mismatch handling ([Spotify](https://newsroom.spotify.com/2025-09-25/spotify-strengthens-ai-protections/)). A launch with no friction would be flooded the same way. **Divergence:** SynthCrate cannot use acoustic fingerprinting yet (F9), so identical-file hashing, quotas, trust tiers and rate limits carry the load.

**3.1 Upload flow (server builds keys; the client never names a folder).**

```
creator -> POST /api/creator/tracks/{trackId}/original-upload   (CreatorAndAbove + TrackOwnershipGuard)
        <- presigned PUT to  audio/incoming/{trackId}/{uuid}     (server-built key, no user text)
creator -> PUT to R2
creator -> POST /api/creator/tracks/{trackId}/original-upload/complete
server  -> HEAD object (size), ranged GET first bytes (sniff), reject + delete on failure
server  -> CopyObject to audio/original/{trackId}/{uuid}.{ext}, delete incoming object
server  -> set Track.OriginalObjectKey/ContentType/Bytes, enqueue HashOriginalJob
```

- **Rewrite the inherited presign route** (see section 5: unverified caller-chosen folder). The request body names only the purpose and the track id; the server checks ownership and builds the key. No user-supplied names or folder names in any key.
- **Content sniffing by magic bytes**, no package: WAV (`RIFF....WAVE`), FLAC (`fLaC`), AIFF (`FORM....AIFF`/`AIFC`), MP3 (`ID3` tag or an MPEG frame sync). The extension comes from the sniffed type, not the filename. Reject everything else with a plain-language error.
- **Size cap** enforced at completion (HEAD the object; over the cap → delete and reject). Sign `Content-Type`/`Content-Length` in the presign where AWSSDK supports it, and **do not assume R2 enforces them**: add an integration test against the storage fake for the completion check, and write in the report whether R2's presign behaviour could be verified.
- **Duration and bitrate caps** need audio inspection, which is F12. Add the port `IAudioInspector` and `NotConfiguredAudioInspector` (returns `Unavailable`; the track is marked `InspectionPending`). Do not write a decoder.
- `audio/incoming/` objects older than 24 hours are removed by the existing orphan sweep (extend it; one log line per run).

**3.2 Identical-file detection.** `HashOriginalJob` streams the stored original through `SHA256` (no full-file load), stores `Track.OriginalSha256`. Index it (non-unique). Rules:
- Same creator uploads identical bytes: reject the new upload with a message naming the existing track.
- Different creator, identical bytes: governed by config `Upload:DuplicateAcrossCreatorsAction` = `Allow|FlagForReview|BlockPublish`, **default `FlagForReview`** (creates a `ModerationFlag` of type `DuplicateAudio`; the entity exists from P1.5). Flagged as open (F5/F14).
- Near-duplicates (re-encodes, trimmed copies) are **not** detected; this is the gap F9 closes. Say so in the report.

**3.3 Quotas (rekey `IPlanLimitService` to the creator; do not touch billing).** New limit keys on the free plan, with placeholder values in config (flag every one, F5):

| Key | Placeholder | Meaning |
|---|---|---|
| `uploads_per_day` | 5 | Uploads started per creator per rolling 24 h |
| `tracks_total` | 50 | Non-deleted tracks per creator |
| `storage_bytes_total` | 5 GiB | Sum of `OriginalBytes` |
| `pending_uploads` | 3 | Tracks not yet `Processed` or `Failed` |
| `Upload:MaxBytes` | 300 MiB | Per file |
| `Upload:MaxDurationSeconds` | 900 | Per file, enforced once F12 exists |

Trust tiers multiply limits via config: `Upload:TierMultipliers` (`New=1`, `Standard=2`, `Trusted=4`, placeholders). Admin can set a creator's tier and a per-creator override (`CreatorLimitOverride`), both audit-logged. Breaching a quota returns 429/403 with a plain-language message and `Retry-After` where time-based.

**3.4 Rate limits (Redis-backed, never in memory).** Policies: `upload-presign` (per user and per IP/device), `upload-complete`, `track-create`. Values in config as placeholders, flagged. Return 429 with `Retry-After`.

**3.5 Frontend.** Upload UI uses `FileUploadField`: progress, cancel, plain-language errors for each rejection above, quota-usage display ("3 of 5 uploads today") with loading, error and empty states; `UnsavedChangesGuard` while uploading; keyboard operable. Admin: creator quota view and tier/override editor with confirmation.

**Tests.**
- Unit: each sniffer on valid and invalid headers (including a `.mp3` that is a WAV); quota arithmetic; tier multipliers; duplicate-action config.
- Integration: presign rejects another creator's track id; keys never contain user input (fuzz a hostile title and filename); over-cap file is rejected and its object deleted; unknown type rejected and deleted; identical re-upload by the same creator rejected; cross-creator duplicate flagged; each quota enforced with the right status code; rate limits return 429 + `Retry-After`; `HashOriginalJob` idempotent and logs one line.
- Frontend: each error state, quota display states, cancel flow.

**Help sync (exact).**
1. `helpContent.ts`: new article `creator-upload-limits` ("File types, size and daily limits"); edit the upload article to link to it.
2. `user-manual/index.html`: section `#creator-upload-limits`.
3. `creatorTour.ts`: update the upload step to mention limits. No admin or listener tour change (the admin quota editor is covered by the existing admin tour's "users" step; record this reasoning).

Commit: `feat(uploads): server-built keys, sniffing, quotas, trust tiers and duplicate-file detection`.

---

## P4. Play-count and chart fraud

**Benchmark note.** Deezer says up to 85% of streams on fully AI tracks in 2025 were fraudulent (depending on the month), against about 8% across its whole catalogue, although AI tracks were only 1–3% of streams ([TechRepublic](https://www.techrepublic.com/article/news-deezer-ai-music/)); it demonetises detected fraud and removes AI tracks from recommendations. Beatport expanded a partnership with fraud-detection specialist Beatdapp ([Beatportal](https://www.beatportal.com/articles/1571333-beatport-expands-beatdapp-partnership-to-detect-ai-generated-music)). Beatport's chart structure (overall and genre Top 100, Hype, DJ charts, staff picks) is the structural benchmark. **Divergences:** no third-party fraud vendor in this run; Beatport's chart formula is not public, so ours is an engineering default behind config (F8).

**4.1 Two-step ingestion (design choice D11a; record it).**

- `POST /api/plays/start` (anonymous named write): validates the track id exists **and is publicly visible** (else 404, nothing recorded), returns `playToken`. **No database write.** The token is an HMAC-SHA256 over `{trackId, issuedAtUtc, deviceHash, tokenId}` with an expiry, key from env/Vault (`Plays:TokenKey`), never in source. The device identifier is derived server-side (see 4.2).
- `POST /api/plays/complete` (anonymous named write): body `{playToken, listenedMs, clientEventId}`. Validator checks lengths and ranges. Handler: verify HMAC and expiry; **single-use** via Redis `SET NX` on `tokenId` with TTL. A replay always returns 202: if a row with the same `(ClientEventId, TrackId)` already exists it writes nothing, otherwise it writes one row with `ExclusionReason = TokenReplay`. The insert treats a unique-key violation on `(ClientEventId, TrackId)` as "already recorded" and returns 202, **never a 500** (covered by a test); **wall-clock plausibility**: `now - issuedAt` must be at least `listenedMs` minus a tolerance, else the row is written with `ImplausibleTiming`; `listenedMs` at least `Plays:MinListenSeconds` else `BelowThreshold`; the track must still be visible else 404. It writes exactly one `PlayEvent` row and returns 202 with no body. **No counter is incremented in the request path.**
- Feature flag `Plays:IngestionEnabled`, **default false**. Instructions §11 requires a load test before opening the anonymous endpoint, and an unattended run cannot run one against a shared environment. Write `load-tests/play-ingestion.js` (k6, matching the style of the existing `load-tests/staging-baseline.js`; open it first) but **do not run it** against anything shared; note in the report that Phi runs it on staging before flipping the flag.

**4.2 Identifiers and privacy (non-negotiable).**
- IP: truncate IPv4 to /24 and IPv6 to /48 **before** hashing; HMAC-SHA256 with a server-side pepper (`Plays:HashPepper`, env/Vault, versioned in a `PepperVersion` column). Device id: HMAC of (truncated IP prefix hash + UA class). A first-party cookie id is added **only when `Plays:UseDeviceCookie=true`**, which stays `false` until Legal answers F19; with it off, no cookie is set or read for plays, and the report says device dedupe is weaker as a result.
- Store the **user-agent class** (`Browser|KnownBot|Headless|Unknown`), not the raw user agent.
- Never log any of these. Logs carry `request_id` and, when signed in, `user_id`.
- Aggregates keep no identifiers.

**4.3 `PlayEvent` (one migration).** `Id`, `TrackId`, `ListenerUserId?`, `DeviceHash`, `IpPrefixHash`, `PepperVersion`, `UaClass`, `Source` (`Web|Embed|Api`), `IsAuthenticated`, `ListenedMs`, `TrackDurationMsAtPlay?`, `IssuedAt`, `ReceivedAt` (server clock), `ClientEventId`, `ExclusionReason?` (`PlayExclusionReason`, set at ingestion or by the sweep), `ProcessedAt?`. Indexes: `(TrackId, ReceivedAt)`, `(DeviceHash, ReceivedAt)`, `(IpPrefixHash, ReceivedAt)`, `(ListenerUserId, ReceivedAt)`, `(ProcessedAt)`; unique `(ClientEventId, TrackId)`.

**4.4 Exclusion reason codes (every exclusion is recorded, so a dispute can be answered).** `BelowThreshold`, `ImplausibleTiming`, `TokenReplay`, `BotUserAgent`, `HeadlessClient`, `DuplicateWithinWindow`, `VelocityAccount`, `VelocityIpRange`, `VelocityDevice`, `SelfPlay`, `TrackNotVisible`, `AnonymousNotCounted`, `EmbedNotCounted`.

**4.5 Jobs (all idempotent; one log line per run).**
- `PlayFraudSweepJob` (frequent, config schedule): processes unprocessed rows in batches. Rules, all thresholds from config (placeholders in the table below, flagged F8): exclude known/headless agents; dedupe per (track, listener-or-device) within `Plays:DedupeWindowMinutes`; velocity caps per account, IP-prefix and device per hour; cap on counted plays of one track per device per day; **self-play** = listener user is the track's creator; anonymous and embed sources get `AnonymousNotCounted`/`EmbedNotCounted` as *chart* exclusions unless the F7 flags are on (they still count toward plain play counts).
- `PlayAggregationJob`: `TrackPlayDailyAggregate(TrackId, Date, QualifiedPlays, ChartEligiblePlays, DistinctChartEligibleListeners)` and `PlayExclusionDailyAggregate(TrackId, Date, Reason, Count)`. No identifiers.
- `PlayEventRetentionPurgeJob`: deletes rows older than `Retention:PlayEventDays` **only if configured**; otherwise logs `"... retention not configured: 0 deleted"` and raises a health warning (F1).

| Config key | Placeholder (flag all) |
|---|---|
| `Plays:MinListenSeconds` | 30 |
| `Plays:DedupeWindowMinutes` | 30 |
| `Plays:Velocity:PerAccountPerHour` | 60 |
| `Plays:Velocity:PerDevicePerHour` | 60 |
| `Plays:Velocity:PerIpPrefixPerHour` | 300 |
| `Plays:MaxCountedPerTrackPerDevicePerDay` | 5 |
| `Plays:TokenTtlSeconds` | 7200 |

**4.6 Charts (computed by jobs into snapshots, versioned by period).**
- `ChartSnapshot`: `Id`, `ChartType` (`OverallTop100|GenreTop100|Hype|StaffPicks`), `GenreId?`, `PeriodType` (`Weekly`), `PeriodStart`, `PeriodEnd`, `Version`, `IsCurrent`, `ComputedAt`. `ChartSnapshotEntry`: `SnapshotId`, `Rank`, `TrackId`, `Score`, `ChartEligiblePlays`, `PreviousRank?`.
- **Default score (F8, flagged):** primary = distinct chart-eligible listeners, tie-break = chart-eligible plays. Reason: one account cannot inflate rank by replaying. `Hype` = tracks from creators whose tier is `New` or whose total chart-eligible plays are under `Charts:Hype:MaxCreatorPlays` (placeholder), flagged. `StaffPicks` = admin-curated entries (`AdminOnly`, audit-logged), not computed.
- Recomputing a period creates version n+1 and flips `IsCurrent`. `ChartComputeJob` per type and period; it applies `ChartEligibility`.
- **Takedown propagation:** on hide, takedown or suspension, enqueue `ChartSnapshotRebuildJob` for current snapshots containing the track; the public chart read **also** filters through the visibility rule as a safety net (no request-time computation, only filtering).
- Public reads: `GET /api/charts/{type}` (and genre) — anonymous read, cursor-paginated, cached, invalidated on rebuild.
- Creator-made charts are out of scope for this run.

**4.7 Creator and admin views.**
- Creator: `GET /api/creator/tracks/{id}/stats` (`CreatorAndAbove` + guard): qualified plays, chart-eligible plays, and excluded counts in **coarse categories** ("filtered as automated", "duplicate", "own plays", "below threshold"). Do not reveal exact thresholds.
- Admin: `GET /api/admin/tracks/{id}/play-exclusions` (`AdminOnly`): counts per exact reason code, for answering disputes.
- Frontend: creator stats page, admin inspector, public chart page; all with loading, error and empty states.

**Tests (fraud logic gets its own suite).**
- Unit: HMAC token verify/expiry/tamper; replay with the same `clientEventId` writes nothing and returns 202, replay with a new one writes one `TokenReplay` row; device id ignores the cookie when `Plays:UseDeviceCookie=false`; truncation then hashing (an IPv4 address in the same /24 hashes identically; /23 differently); every exclusion reason with a minimal fixture proving the **right reason code** (duplicate, too-fast, self, bot UA, headless, token replay, each velocity cap, below threshold, anonymous/embed not counted).
- Integration: `start` for a hidden track is 404 and writes nothing; `complete` writes exactly one row and does not touch aggregates; replay of a token is not double counted; the endpoint is rate-limited with 429 + `Retry-After`; sweep is idempotent; aggregation matches a hand-computed fixture; purge no-ops when unset and deletes only old rows when set; chart snapshot versioning; hidden track disappears from the current chart after rebuild and is filtered on read before rebuild; creator A cannot read creator B's stats; flag off means 404 or 503 as the live convention.
- Load-test script exists, is not run.
- Frontend: stats and chart states.

**Help sync (exact).**
1. `helpContent.ts`: new articles `creator-play-counts-and-filtering` ("How plays are counted") and `listener-charts` ("How the charts work"); the second states plainly that anonymous and embed plays do not count toward charts yet **only if the F7 flags are still false at the end of the run**.
2. `user-manual/index.html`: `#creator-play-counts-and-filtering`, `#listener-charts`.
3. `creatorTour.ts` (stats step), `listenerTour.ts` (charts step); `adminTour.ts` (play-exclusion inspector step).

Commit: `feat(plays): signed play ingestion, fraud sweep with reason codes and versioned charts`.

---

## P5. Impersonation, rights claims, takedowns

**Benchmark note.** Spotify's impersonation policy allows vocal impersonation only when the impersonated artist authorised it, and it works with distributors against uploads delivered to another artist's profile ([Spotify](https://newsroom.spotify.com/2025-09-25/spotify-strengthens-ai-protections/)). Tidal blocks fraud-linked tracks and removes impersonation ([TNW](https://thenextweb.com/news/tidal-ai-music-demonetization-badge-impersonation-removal)). Bandcamp relies on user reports and internal review, with no documented appeals process; Traxsource offers a review process in which production session files can be evidence ([Mastering the Mix](https://www.masteringthemix.com/blogs/learn/beatport-ai-ban-platform-policies), a secondary source). **DSA reference (Legal decides applicability):** hosting providers need a notice-and-action mechanism (Art. 16: explanation, exact URL, notifier's contact, good-faith statement) ([Crowell](https://www.crowell.com/en/insights/client-alerts/notice-and-action-mechanisms-in-the-dsa-balancing-the-removal-of-illegal-content-and-the-freedom-of-expression)); a statement of reasons whenever content is removed or restricted (Art. 17) ([European Commission](https://digital-strategy.ec.europa.eu/en/faqs/dsa-transparency-database-questions-and-answers)); suspension of users who frequently provide manifestly illegal content and of those who frequently submit manifestly unfounded notices (Art. 23) ([Conventus](https://conventuslaw.com/?p=113214)); micro and small enterprises are exempt from some online-platform duties (Art. 19). **Divergence:** SynthCrate builds the mechanics now and keeps the policy text as placeholders (F2, F14). It also offers appeals from day one, which Bandcamp does not document.

**5.1 Entities (adapt the verified `ConductReports` in place, renaming to `ContentReport`; one migration).**
- `ContentReport`: `Id`, `TargetType` (`Track|Release|CreatorProfile|Comment|Playlist`), `TargetId`, `Reason` (`ReportReason`), `ReporterUserId?`, `ReporterName?`, `ReporterEmail?` (required for `RightsClaim` and `Impersonation`; stored in the row only, never logged), `GoodFaithConfirmed` (required for those two reasons), `ExplanationText` (≤2000), `ClaimedWorkUrl?`, `ImpersonatedPartyName?`, `Status` (`Open|Triaged|Actioned|Dismissed`), `Priority`, `AssignedAdminId?`, `SourceIpHash`, `DeviceHash`, `CreatedAt`, `ReporterNotifiedAt?`. Free-text and URL fields: store only; never fetch a reported URL server-side.
- `ModerationDecision`: `Id`, `ReportId?` (null for admin-initiated), `TargetType`, `TargetId`, `Action` (`Dismiss|Hide|TakeDown|Warn|Suspend`), `GroundCode`, `FactsAndCircumstances`, `BasedOnNotice` (bool), `AutomatedMeans` (bool), `TerritorialScope` (default `global`), `StatementOfReasonsSnapshot` (JSON, frozen at decision time so wording cannot drift), `RedressInfoText` (placeholder, F2), `PreviousStatus?` (what the target was before), `CountsAsStrike`, `DecidedByAdminId`, `DecidedAt`, `CreatorNotifiedAt?`.
- `ModerationAppeal`: `Id`, `DecisionId`, `AppealText` (≤2000), `AppealedByUserId`, `AppealedAt`, `Status` (`Pending|Upheld|Rejected`), `DecidedByAdminId?`, `DecidedAt?`, `OutcomeNote?`. Text and URLs only (F16).
- `ModerationNote`: `Id`, `ReportId`, `AdminId`, `Text`, `CreatedAt` (internal only).
- `ModerationFlag` (**already created in P1.5**; do not redefine it here): `Id`, `Type` (`DuplicateAudio|ProtectedNameMatch|RepeatOffenderThreshold|ReporterAbuse`), `TargetType`, `TargetId`, `Detail`, `Status`, `CreatedAt` (the system raises these; they appear in the admin queue, they never auto-act).
- `ProtectedName`: `Id`, `NormalizedName` (unique), `DisplayName`, `AddedByAdminId`, `AddedAt`. **Starts empty.** On creator-profile create/rename and on track artist-credit changes, normalise the text (case-fold, strip diacritics and punctuation) and, on an exact normalised match, raise a `ProtectedNameMatch` flag. It does not block. What counts as impersonation is Legal's call (F2).

**5.2 Domain behaviour.**
- A decision calls the target's state method (P1): `Hide`/`TakeDown` store `PreviousStatus`; an **upheld appeal calls `Restore()` and the target returns to exactly what it was**. A rejected appeal changes nothing.
- `CountsAsStrike` decisions feed repeat-offender signals: when a creator's strikes in `Moderation:RepeatOffender:WindowDays` reach `Moderation:RepeatOffender:ThresholdStrikes`, raise a `RepeatOffenderThreshold` flag. Both config values are **unset by default** (F14); unset means the signal is off. `Moderation:AutoSuspend` is `false` and the code path for automatic suspension is **not built**.
- Reporter-abuse signal: when a signed-in reporter or a device hash accumulates `Moderation:ReporterAbuse:ThresholdDismissed` dismissed reports in the window (unset by default), raise a `ReporterAbuse` flag. No automatic block.

**5.3 Endpoints (proposed routes; match live conventions).**
- `POST /api/reports`: anonymous named write (4.5). Honeypot field (a hidden input that must be empty; if filled, return 202 and store nothing), rate limit `report-create` per user and per IP/device, validators, length caps. No CAPTCHA (F13).
- Admin (`AdminOnly`, all decisions via `IAuditableCommand`): `GET /api/admin/reports` (offset-paginated, filters: status, reason, assignee, target type), `GET /api/admin/reports/{id}`, `POST .../assign`, `POST .../notes`, `POST .../decisions`, `GET /api/admin/flags`, `POST /api/admin/flags/{id}/resolve`, `GET/POST/DELETE /api/admin/protected-names`, `POST /api/admin/appeals/{id}/decide`, `POST /api/admin/creators/{id}/suspend` and `/unsuspend`.
- Creator (`CreatorAndAbove`): `GET /api/creator/moderation` (decisions affecting their own content, through the guard), `POST /api/creator/moderation/{decisionId}/appeal` (only for a decision on their own content; one appeal per decision; within `Moderation:AppealWindowDays`, placeholder 30, flagged).
- Notifications through the existing `NotificationService` (email, in-app): the creator receives the statement-of-reasons snapshot and the appeal path; the reporter receives the outcome. Per-recipient outcomes live in `NotificationLog`; no addresses in log lines. SignalR events `ModerationDecisionIssued`, `ModerationAppealDecided`, `ReportResolved` (record all three in `architecture.md`).

**5.4 Takedown propagation (one handler per hide/takedown/suspension).** On a decision that changes visibility:
1. Invalidate the Redis/HTTP cache keys for the affected catalog pages and the SEO payload.
2. Enqueue the chart rebuild (P4) and the sitemap shard regeneration (P6).
3. Public page behaviour: a `TakenDown` target answers **`410 Gone`** with no content; any other not-visible target answers `404` (design choice D11b; flag it).
4. Write the audit entry (`IAuditableCommand`) with ids and the action vocabulary only.

**5.5 Frontend (`features/moderation`).**
- Public `ReportDialog` (anonymous): Radix dialog, focus trap, reason select, conditional fields for rights/impersonation, honeypot hidden from assistive tech with `aria-hidden` and `tabindex=-1`, success and error states.
- Admin queue: `DataTable` with filters, row detail drawer, notes, assignment, a decision form with a **confirmation step for `TakeDown` and `Suspend`**, flags tab, protected-names list, appeals tab. Loading, error and empty states everywhere.
- Creator "Moderation notices" page with the frozen statement of reasons and the appeal form (empty state: "No notices").
- Listener: report entry points on track and release pages.

**Tests.**
- Unit: decision → state transition for each action; `Restore()` after upheld appeal returns the exact prior status for a track that was `Hidden`, then `TakenDown`; strike counting; unset thresholds raise nothing; name normalisation.
- Integration: anonymous report writes one row and has no other effect; honeypot stores nothing; rate-limited; every admin endpoint 401 anonymous, 403 for listener/creator, 200 for admin; a creator sees only their own decisions and cannot appeal another's; one appeal per decision; the statement-of-reasons snapshot does not change after later edits; **a taken-down track is excluded from every public surface that exists** (catalog read, chart read, SEO payload, sitemap shard, embed data, public API, search if present) at each hiding level, using the single visibility rule; cache invalidation happens; notification rows created with no PII in logs (assert on captured log output).
- Frontend: queue states, confirmation dialogs (cancel and confirm), appeal form states, report dialog keyboard and screen-reader behaviour.

**Help sync (exact).**
1. `helpContent.ts`: new articles `listener-report-content`, `creator-moderation-notices-and-appeals`, `admin-moderation-queue`; edit the admin users article for suspension.
2. `user-manual/index.html`: `#listener-report-content`, `#creator-moderation-notices-and-appeals`, `#admin-moderation-queue`.
3. Tours: `listenerTour.ts` (report button), `creatorTour.ts` (notices page), `adminTour.ts` (queue). Policy wording shown in Help is the placeholder and marked as such.

Commit: `feat(moderation): reports, decisions with statement of reasons, appeals and takedown propagation`.

---

## P6. Catalog-scale SEO (the main traffic lever)

**Benchmark note.** Google caps a sitemap at 50,000 URLs or 50 MB uncompressed and expects a sitemap index above that ([Google Search Central: build a sitemap](https://developers.google.com/search/docs/crawling-indexing/sitemaps/build-sitemap)); an index may reference up to 50,000 sitemaps ([Google Search Central: large sitemaps](https://developers.google.com/search/docs/crawling-indexing/sitemaps/large-sitemaps)). **Google calls dynamic rendering (crawler-detection with a separate rendered version) a workaround, not a recommended solution, and warns that serving different content to crawlers and users can be cloaking** ([Google](https://developers.google.com/search/docs/guides/dynamic-rendering)); it recommends server-side or static rendering. The inherited nginx crawler-shell is this pattern. Allowed as the interim by instructions §9.6, but **flag it as the main scaling and compliance risk**, and keep the crawler HTML equivalent to what the SPA renders. Music markup: `MusicRecording`, `MusicAlbum` and `MusicGroup` are valid schema.org types; Google announced music rich snippets in 2011 ([Google](https://developers.google.com/search/blog/2011/08/new-rich-snippets-format-for-music)), but **I found no current Google Search page documenting a music rich result**, so markup is for understanding, not a promised rich result; verify in the Rich Results Test and say what you saw. Open Graph defines `music.song`, `music.album`, `music.playlist` and `og:audio` ([ogp.me](https://ogp.me/)). **Divergence:** Beatport and Bandcamp are server-rendered; SynthCrate starts on the interim approach and the long-term choice is F11.

**6.1 Slugs.** `Application/Seo/SlugGenerator` (no package): Unicode normalisation to FormD, strip diacritics, lowercase, ASCII-only, hyphens, max 80; collisions append `-{shortId}`. Unique indexes on every slug (P1). `SlugRedirect(Id, TargetType, OldSlug, TargetId, CreatedAt)`: when a slug changes, the old one 301-redirects; add a unique index on `(TargetType, OldSlug)`. Slugs are not regenerated on title edits unless the owner explicitly asks.

**6.2 SEO payload (single source of truth).** `GET /api/public/seo/{type}/{slug}` (anonymous read) returns `{title, description, canonical, robots, og:{...}, jsonLd}` for `track|release|creator|genre|chart|playlist`, built in `Application/Seo/` **through the visibility rule**. The SPA `<head>` and the crawler shell both consume it, which keeps the two equivalent. Rules:
- Unique `title` and `description` per page from templates (record the templates in `docs/claude/seo.md`, new).
- `canonical` absolute, query strings stripped; paginated lists self-canonical.
- **Thin-page guard:** genre, chart and creator pages with fewer than `Seo:MinVisibleItemsToIndex` visible items (placeholder 3, flagged) return `robots: noindex,follow` and are excluded from the sitemap. Faceted or filtered URLs are `noindex`.
- `og:type` = `music.song` / `music.album` / `profile` / `music.playlist`; `og:image` = cover; `og:audio` **only when a public preview URL exists** (no preview rendition is built in this run, so it will normally be absent; do not fabricate one).

**6.3 JSON-LD builders** (`Application/Seo/JsonLd/`): `MusicRecording` (name, url, `byArtist`, `inAlbum`, `duration` ISO 8601, `genre`, `datePublished`, `image`, plus the provenance sentence in `description`, P2), `MusicAlbum` (`byArtist`, `numTracks`, track `ItemList`), `MusicGroup` or `Person` for creators, `MusicPlaylist` if playlists exist, `BreadcrumbList`. Use only properties that exist on the schema.org type or its parents (open each property's schema.org page and record that you did). Serialise safely: escape `<`, `>` and `&` so `</script>` cannot break out; absolute URLs; omit nulls. Never emit `aggregateRating`, review markup or anything not shown on the page.

**6.4 Extend the inherited crawler-shell mechanism** (open `nginx.conf.template`, `shared/seo/*`, and the `Public` module's sitemap code; adapt to the live mechanism):
- Add routes `/track/:slug`, `/release/:slug`, `/creator/:slug`, `/genre/:slug`, `/charts/:type`, `/playlist/:slug` to the crawler routing, with the crawler HTML rendered per request from the SEO payload and cached in Redis (the inherited build-time prerender cannot cover a catalog; say so in the report).
- A not-visible target returns 404; `TakenDown` returns 410 (P5). 301 for `SlugRedirect`.
- `X-Robots-Tag: noindex` header and `<meta name="robots" content="noindex">` on private app prefixes (verify the real route prefixes from the router; do not guess).
- Record the scaling limit: per-request rendering plus Redis cache is the stopgap, and the long-term fix is F11.

**6.5 Sitemap index.** `SitemapRegenerationJob`: shards by type (`tracks`, `releases`, `creators`, `genres`, `charts`, `playlists`), each at most `Seo:SitemapShardMaxUrls` (placeholder **45,000**, below Google's 50,000 and with margin for the 50 MB cap; **assert the byte size in a test and split on whichever limit is hit first**), XML written to object storage under `seo/sitemaps/{type}-{n}.xml`, `lastmod` from the entity's `UpdatedAt`, only visible and indexable items. `GET /sitemap.xml` returns the index; `GET /sitemaps/{type}-{n}.xml` streams the shard with cache headers (anonymous reads). A hide, takedown or suspension enqueues a regeneration of the affected shard. `robots.txt` (generated) lists `Sitemap:` and disallows private app prefixes.

**6.6 Embed shell (small).** `GET /embed/track/:slug` and `/embed/release/:slug`: anonymous, read-only, no auth, no Redux, a canonical link back, data through the visibility rule. Only `/embed/*` may be framed (CSP `frame-ancestors`; all other routes deny framing). With no preview rendition built, the embed shows track details and a "Listen on SynthCrate" link; it plays audio only if a public preview URL exists. Play events from the embed carry `Source=Embed` (P4). Add the row to the anonymous table.

**Tests.**
- Unit: slug generation (diacritics, emoji, collisions, length), JSON-LD builders (valid JSON, absolute URLs, no nulls, `</script>` injection attempt neutralised, only allowed properties), thin-page rule, shard splitting at the URL and byte limits.
- Integration: SEO payload and embed return 404 for hidden levels and 410 for taken down; sitemap contains only visible, indexable items; a takedown removes the URL from the regenerated shard; old slug 301s; private prefixes carry noindex; `robots.txt` content; framing blocked off `/embed/*` and allowed on it.
- Crawler-vs-user equivalence test: the shell's title, canonical and JSON-LD equal the SPA's `<head>` for the same slug.
- Frontend: head tags set from the payload; loading, error and empty states for creator, genre and chart pages.
- Write down the result of the Rich Results Test and the OG preview check if the sandbox can reach them; if not, say so.

**Help sync (exact).**
1. `helpContent.ts`: new article `creator-your-public-pages` ("How your track and profile appear on the web and in search"), and `admin-seo-and-sitemaps` (what is indexed, the thin-page rule).
2. `user-manual/index.html`: `#creator-your-public-pages`, `#admin-seo-and-sitemaps`.
3. `creatorTour.ts`: add a step on the public page link. No listener or admin tour change needed (the SEO output has no listener control; the admin article is reference-only; record the reasoning).

Commit: `feat(seo): slugs, SEO payloads, JSON-LD, sitemap index and embed shell`.

---

## P7. Audio cost (estimates only; Finance decides)

**Benchmark note (verified 2026-11-24).** Cloudflare R2 Standard storage is $0.015 per GB-month, Infrequent Access $0.01 per GB-month with a $0.01 per GB retrieval fee, Class A operations $4.50 per million, Class B $0.36 per million, egress free, with a free tier of 10 GB-month, 1 million Class A and 10 million Class B per month ([Cloudflare R2 pricing](https://developers.cloudflare.com/r2/pricing)). Infrequent Access has a 30-day minimum storage duration ([Cloudflare](https://developers.cloudflare.com/r2/platform/pricing/)). **Engineering consequence:** egress is free, but every segment or range read is a billed Class B operation unless a CDN cache absorbs it, so the model counts requests as well as gigabytes. **Divergence:** peers' costs are not public; the model's inputs are parameters, not claims.

**7.1 Rates as config.** `AudioCost:Rates` with `StorageUsdPerGbMonth=0.015`, `InfrequentAccessUsdPerGbMonth=0.01`, `ClassAUsdPerMillion=4.50`, `ClassBUsdPerMillion=0.36`, `EgressUsdPerGb=0.00`, `FreeStorageGbMonth=10`, `FreeClassA=1000000`, `FreeClassB=10000000`, plus `RatesVerifiedOn=2026-11-24` and `RatesSource=https://developers.cloudflare.com/r2/pricing`. A different CDN changes `EgressUsdPerGb`; nothing is hard-coded.

**7.2 `AudioCostEstimator`** (pure Application service, unit-tested). Inputs: track count, average original MB, rendition set (bitrate × duration → MB), monthly plays, average listen fraction, assumed CDN cache-hit ratio, segment seconds if segmented delivery is modelled, share of originals moved to Infrequent Access. Outputs: monthly storage cost, Class A operations (uploads, rendition writes), Class B operations (reads, multiplied by segments per play × (1 − cache-hit)), egress cost (zero on R2, parametric otherwise), transcoding minutes **as a pure assumption** (the real-time factor is unmeasured; mark it "measure in staging"), and a total with the free tier subtracted. Every output carries the inputs it used.

**7.3 Metering from real rows.** Add nullable `RenditionBytes`, `PreviewBytes` to `Track` (null until the worker exists, F12). Admin query: total stored bytes, bytes per creator, top creators by storage, estimated bytes served = qualified plays × configured average rendition bytes × listen fraction (labelled **estimate**).

**7.4 Admin estimator and guardrail.**
- `GET /api/admin/audio-cost/estimate` (`AdminOnly`): scenario in, estimate out. Page `features/platform/AudioCostPage` with Low/Medium/High presets (presets are illustrative inputs, labelled as such), a results table, and the rate card with its `RatesVerifiedOn` date.
- `AudioCostBudgetJob` (daily): month-to-date estimate vs `AudioCost:MonthlyBudgetUsd` (**unset by default, F6**); exposes a Prometheus gauge `synthcrate_audio_cost_estimate_usd`; one log line per run; when a budget is set and `AudioCost:AlertThresholdPercent` is crossed, show an admin banner. **It never pauses uploads or plays on its own.**
- Write `docs/specs/audio-cost-model.md`: the formulas, the parameters, the verified R2 numbers, an Infrequent-Access note (saves $0.005 per GB-month against a $0.01 per GB retrieval fee and a 30-day minimum, so it suits originals that are rarely re-read), and the questions for Finance.

**Tests.** Unit: estimator against hand-computed fixtures (including free-tier subtraction, cache-hit 0 and 1, zero plays); config rates are read, not hard-coded. Integration: admin-only access (403 for creator); metering query matches seeded rows; budget job logs one line and sets the gauge, and with no budget set raises nothing. Frontend: estimator page loading, error, empty and result states; keyboard-operable inputs; the "estimate" label is present.

**Help sync (exact).** 1. `helpContent.ts`: new article `admin-audio-cost-model`. 2. `user-manual/index.html`: `#admin-audio-cost-model`. 3. `adminTour.ts`: add a step on the cost page. No creator or listener Help change (admin-only surface; stated explicitly).

Commit: `feat(audio-cost): metering, parameterised cost model and budget gauge`.

---

## P8. Accessibility, states, confirmations, end-to-end

**Benchmark note.** The category standard here is the same as the B2B back-office standard for the admin surfaces (queue, audit trail, confirmations) and WCAG 2.1 AA for everything public. Beatport and Bandcamp are the reference for public catalog UX; none of the competitors documents accessibility, so SynthCrate meets the instructions' bar rather than a peer bar.

1. **Audit every view added in P2–P7** against this checklist and record pass/fail with evidence in the run report: loading, error and empty states exist; every destructive action (take down, suspend, delete protected name, delete track, remove from staff picks, dismiss) has a confirmation or undo; keyboard path works end to end; visible focus; labelled controls; `aria-live` or `LiveAnnouncement` on async results; AA contrast using the existing tokens; works at 360 px; touch targets at least 44 px; `prefers-reduced-motion` honoured for progress and waveform-like animation; focus returns sensibly after dialogs close; the skip link still works.
2. Use only the a11y test tooling already present (section 5). If there is none, rely on Testing Library role queries plus explicit keyboard tests, and put "consider adding an axe integration" in the report as a **package flag**, not an addition.
3. **Playwright end-to-end flows** (use the `DevAudioProcessingGateway` seam, P1):
   - Creator: sign in → create track → upload (valid and invalid file) → fill provenance → attest → publish → public page visible → anonymous play (flag on in the test environment only) → play is counted → chart eligibility per the F7 flags.
   - Moderation: anonymous report → admin queue → decision `TakeDown` → public page 410 → gone from catalog, chart, SEO payload, sitemap shard, embed and public API → creator sees the notice → creator appeals → admin upholds → content restored to its exact prior status.
   - Quota: exceed the daily upload limit and see the plain-language message.
   - Run the same flows at a 360 px viewport.
4. Fix defects found in new code within this phase; record defects in inherited code in the report without fixing them.

**Help sync (exact).** If the audit changes visible behaviour, update the corresponding article under its existing `id` (listed in P2–P7) and the manual anchor; otherwise "no Help change (tests and fixes to existing surfaces; articles already describe the intended behaviour)". State which in the report.

Commit: `test(a11y): audit new views and add end-to-end flows for upload, moderation and quotas` (and `fix(<feature>): ...` per defect).

---

## P9. Close

1. **Specs** (section 6) written under `docs/specs/`.
2. **`architecture.md`:** update the Feature Module Map; add Decisions Log entries for each design choice in 2.1 item 11 and for the config placeholders; add the AllowAnonymous rows (final form); add the SignalR events; add any approved `IgnoreQueryFilters()` usage; record any package flag (expected: none).
3. **Help sync check:** list every article id added or edited, every manual anchor, every tour step, and every "no Help change" with its reason; confirm each exists in the files.
4. **Run report:** `docs/claude/run-report-risk-areas-2026-11-24.md` with: what was built per phase; deviations from the prompt and why; every flagged decision left open (F1–F19, with the stub used); tests added and results (counts against the Gate G3 baseline); Help surfaces updated; known gaps (including: near-duplicate audio, no AI detection, no real audio inspection, interim crawler-shell risk, load test not run, placeholder values list); benchmark checks with source links and any category gap shipped below standard; the exact commands to verify locally.
5. **Final self-check (all must be true; if one is false, fix it or record it as a gap):**
   - [ ] Backend and frontend build clean; zero new warnings; all tests green.
   - [ ] `git diff --stat main -- '*.csproj' 'package.json' 'pnpm-lock.yaml'` is empty (no package drift).
   - [ ] No file in section 3 changed (`git diff --name-only main` reviewed against the list).
   - [ ] Every new endpoint has `.RequireAuthorization` with the right policy and a validator, or an anonymous-table row.
   - [ ] Ownership enforced with a passing test on every owned write and non-public read.
   - [ ] Every public surface uses `CatalogVisibility`; the visibility test covers each hiding level.
   - [ ] **No PII in logs:** run the integration suite with log capture on and assert no IP, email, name or user agent appears; no IP or device id stored in clear (inspect the migration SQL).
   - [ ] No secrets, tokens, keys or peppers in the diff (`git diff main | grep -iE "pepper|secret|apikey|token.?key"` reviewed).
   - [ ] Migrations backward-compatible, SQL reviewed.
   - [ ] Every new view has loading, error and empty states and works at 360 px.
   - [ ] **Help updated** in all three places per phase, or an explicit "no Help change" with a reason.
   - [ ] No item in sections 2.2 or 6 was built beyond its stub.
   - [ ] Run report written.

---

## 6. "Do not build blind": full spec, explicitly not built

For each, write `docs/specs/<name>.md` with: the question, the options with trade-offs, a recommendation, what this run stubbed, and the owner. Keep each to one page. **Do not add the library, vendor or code.**

| Spec file | Covers | Notes to include |
|---|---|---|
| `ai-fingerprint-duplicate-detection.md` | F9 | Chromaprint is designed for identifying near-identical audio and duplicate files, trading precision and robustness for speed ([README](https://github.com/acoustid/chromaprint)). Its license depends on the FFT backend (using FFTW3 makes the binary GPL), and the AcoustID web service is free for non-commercial use only, so check both before choosing. It will not catch two different generations from the same prompt. |
| `ai-detection-vendor.md` | F10 | Peers use vendors: Beatdapp (Beatport), SH Labs and SoundPatrol (Traxsource); Deezer plans to commercialise its own detector ([TechRepublic](https://www.techrepublic.com/article/news-deezer-ai-music/)). Include what SynthCrate would use detection *for* (verifying creator declarations, not banning). |
| `public-site-rendering.md` | F11 | Dynamic rendering is a workaround (Google); options are a separate server-rendered public site, or SSR/static generation for public routes; migration cost from the SPA + crawler shell. |
| `audio-inspection-and-worker.md` | F12, F17 | Duration and bitrate checks, loudness, waveform, BPM/key, rendition format, worker container vs in-process; the ports and test seam already in the code. |
| `captcha-for-anonymous-writes.md` | F13 | Honeypot + limits are in; options for a bot challenge on report and play endpoints; privacy and accessibility cost of each. |
| `repeat-offender-and-auto-suspension.md` | F14 | Signals are built; the thresholds, warnings before suspension and the DSA Art. 23 interplay are Legal's. |
| `ai-classification-rule.md` | F15 | How `AiClassification` (fully AI vs AI-assisted) would be derived; comparison with Beatport's "majority human-made" test and Traxsource's labels; DDEX AI-credit export. |
| `report-evidence-attachments.md` | F16 | Upload-abuse surface, storage and retention; text and URL evidence only for now. |

Also record, in the report only, the unresolved policy items F1–F8, F18 and F19 with the placeholder used.

---

## 7. Final deliverable

**Files to write or update** (paths follow the instructions' layout; adapt to the live tree and list any deviation):

- Backend: `Application/Catalog/`, `Application/Tracks/`, `Application/Plays/`, `Application/Charts/`, `Application/Moderation/`, `Application/Seo/` (+ `Seo/JsonLd/`), `Application/Uploads/`, `Application/AudioCost/`; `Domain/` entities, enums and state machines; `Infrastructure/Persistence/Configurations/` and migrations; `Infrastructure/Jobs/` (`HashOriginalJob`, `PlayFraudSweepJob`, `PlayAggregationJob`, `PlayEventRetentionPurgeJob`, `ChartComputeJob`, `ChartSnapshotRebuildJob`, `SitemapRegenerationJob`, `AudioCostBudgetJob`); the API endpoint groups for each area.
- Frontend: `features/{tracks,releases,genres,charts,moderation,platform,help}` (public catalog pages use the public layout, no player in this run); `shared/seo`; `frontend/nginx.conf.template`; `frontend/src/features/help/helpContent.ts`; `frontend/public/user-manual/index.html`; `frontend/src/features/help/tours/{listener,creator,admin}Tour.ts`.
- Tests under `tests/` and `frontend` test folders; Playwright specs; `load-tests/play-ingestion.js` (not run).
- Docs: `docs/claude/architecture.md`, `docs/claude/seo.md` (new), `docs/specs/*.md`, `docs/claude/run-report-risk-areas-2026-11-24.md`.

**Commit messages, in order** (Conventional Commits; the last one covers the docs and the report):

```
feat(catalog): add visibility rule, state machines and ownership guards
feat(tracks): require AI provenance and versioned attestation before publish
feat(uploads): server-built keys, sniffing, quotas, trust tiers and duplicate-file detection
feat(plays): signed play ingestion, fraud sweep with reason codes and versioned charts
feat(moderation): reports, decisions with statement of reasons, appeals and takedown propagation
feat(seo): slugs, SEO payloads, JSON-LD, sitemap index and embed shell
feat(audio-cost): metering, parameterised cost model and budget gauge
test(a11y): audit new views and add end-to-end flows for upload, moderation and quotas
docs(risk-areas): specs, decisions log, module map and run report
```

## END PROMPT

---

## Sources (searched 2026-11-24)

- Deezer fraud and AI tagging: [TechRepublic, Jan 2026](https://www.techrepublic.com/article/news-deezer-ai-music/); [Music In Africa](https://www.musicinafrica.net/node/382341)
- Beatport policy and Beatdapp: [Beatport support](https://support.beatport.com/hc/en-us/articles/52381231418004/); [Beatportal](https://www.beatportal.com/articles/1571333-beatport-expands-beatdapp-partnership-to-detect-ai-generated-music); [Magnetic](https://magneticmag.com/2026/08/beatport-draws-a-line-on-ai-music/)
- Cross-platform comparison (secondary source, treat Bandcamp/Traxsource/Spotify "AI Persona" rows as unverified by primary source): [Mastering the Mix](https://www.masteringthemix.com/blogs/learn/beatport-ai-ban-platform-policies); Traxsource: [MusicTech](https://musictech.com/news/music/traxsource-labels-identify-human-made-and-ai-assisted-music/)
- Spotify AI credits, impersonation, spam: [Spotify newsroom](https://newsroom.spotify.com/2025-09-25/spotify-strengthens-ai-protections/); [TechCrunch](https://techcrunch.com/2025/09/25/spotify-updates-ai-policy-to-label-tracks-cut-down-on-spam/)
- Sitemaps: [Google Search Central: build a sitemap](https://developers.google.com/search/docs/crawling-indexing/sitemaps/build-sitemap); [large sitemaps / sitemap index](https://developers.google.com/search/docs/crawling-indexing/sitemaps/large-sitemaps)
- Beatport, re-checked 2026-11-24: [DJ Mag](https://djmag.com/news/beatport-banning-fully-ai-generated-tracks); [NME](https://www.nme.com/news/music/beatport-is-now-banning-fully-ai-generated-songs-3963207)
- Dynamic rendering: [Google Search Central](https://developers.google.com/search/docs/guides/dynamic-rendering); [Search Engine Roundtable](https://seroundtable.com/google-dynamic-rendering-workaround-33897.html)
- Music markup: [Google, 2011](https://developers.google.com/search/blog/2011/08/new-rich-snippets-format-for-music); [schema.org MusicRecording](https://attic.schema.org/MusicRecording); [Open Graph](https://ogp.me/)
- DSA: [Crowell](https://www.crowell.com/en/insights/client-alerts/notice-and-action-mechanisms-in-the-dsa-balancing-the-removal-of-illegal-content-and-the-freedom-of-expression); [Conventus](https://conventuslaw.com/?p=113214); [European Commission FAQ](https://digital-strategy.ec.europa.eu/en/faqs/dsa-transparency-database-questions-and-answers); [Art. 17 text](https://www.springlex.eu/en/packages/dsa/dsa-regulation/article-17/)
- R2 pricing: [Cloudflare docs](https://developers.cloudflare.com/r2/pricing); [platform pricing](https://developers.cloudflare.com/r2/platform/pricing/)
- Fingerprinting: [Chromaprint README](https://github.com/acoustid/chromaprint); [AcoustID](https://en.wikipedia.org/wiki/AcoustID)

## Help-sync verdict for this document

This document changes nothing user-visible in SynthCrate or Pena e Artë: no `helpContent.ts`, manual or tour change is needed *for the document itself*. The prompt it contains names the Help changes for each phase.

## Revision notes (2026-11-24, review pass)

| # | Where | Change | Why |
|---|---|---|---|
| 1 | P0 G1; "Before you launch" step 1 | `TenantEntity` must be gone; `StudioId` may remain only in files the extraction report lists as kept dormant | Dormant payment/billing code and `AuditLogEntry` keep `StudioId` (audit `:95`, `:113`; instructions §14), so the old zero-hits gate would stop every run |
| 2 | 0.1 | Resume an existing `feat/risk-areas-hardening` branch | The two-night split failed on `checkout -b`, and a fresh branch from `main` would not contain unpushed night-one work |
| 3 | P1.5, P3.2, P5.1 | `ModerationFlag` created in P1 | P3 wrote an entity that P5 defined later |
| 4 | Section 1 | P3 depends on P1 | It needs `Track`, `TrackOwnershipGuard` and `ModerationFlag` |
| 5 | 2.1 item 11, P4.1, P5.4 | Design choices numbered D11a–d | "D11" named two different choices |
| 6 | P4.1, P4 tests | Replay never returns 500; same-`clientEventId` replay writes nothing | The unique index on `(ClientEventId, TrackId)` collided with the replay row |
| 7 | F19, P4.2, P4 tests | Device cookie off until Legal decides | Whether a fraud-prevention cookie needs consent is Legal's call and was not flagged |
| 8 | P1.2 | Dev audio gateway on an allow-list (Development + test) | `!IsProduction()` also enabled it on staging |
| 9 | Header, P2, P6, Sources | Sitemap citation pointed at Google's URL-structure page; stray `?authuser=2` / `?rand=8808` removed; Beatport claim re-checked | Citation hygiene. Other benchmark claims are as the authoring session wrote them, not re-verified |

## Revision note (2026-11-27, pre-run cleanup P6)

Claude Code, pre-run cleanup (`docs/claude/overnight-prompt-pre-run-cleanup-2026-11-27.md` P6.1). Only these changes: the stale "repo does not exist yet" paragraph replaced by one status line; the soft-delete line under "Before you launch" marked recorded 2026-11-27 with its method; P1 gains the suspended-creator integration test (in Tests and the definition of done), which the Decisions Log requires; G1 and G2 carry a dated status line because they now pass (G1 with the list's own migration exclusion spelled out). Nothing else was rewritten. Since the pre-run cleanup, table names are snake_case (Identity tables are `users`, `roles`, `user_roles`…) and `artists.slug` is unique with soft-deleted slugs reserved; the run report of that cleanup has the details.
