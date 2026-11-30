# CLAUDE.md — SynthCrate

> Read this first, then the file in `docs/claude/` for the layer you are working on.

## What this repo is

SynthCrate is a Beatport-style catalog, store and charts platform for AI-generated music. This repo is
the application: an ASP.NET Core API (`SynthCrate.{Domain,Application,Infrastructure,API,Contracts}`), a
React frontend (`frontend/`), tests (`tests/`) and infrastructure (`k8s/`, `docker/`). Its platform layer
was extracted from an earlier multi-tenant SaaS (see `docs/claude/template-reuse-audit-2026-11-24.md`);
the extraction is recorded in `docs/claude/run-report-extraction-2026-11-24.md`. Product priority:
**traffic first, monetization later**. Billing and payments code is kept dormant, never deleted.

Roles: `listener` (anyone with an account), `creator` (uploads and manages their own work),
`label_manager` (**dormant** until labels exist), `admin` (platform admin, acts on any row). Policies:
`ListenerOnly`, `ListenerAndAbove`, `CreatorAndAbove`, `LabelManagerOnly`, `AdminOnly` (`ExternalApiAccess`
went with the external API).

## Read these before writing code

| Working on | Read |
|---|---|
| Anything | this file |
| Backend / API | `docs/claude/backend.md` |
| Frontend / React | `docs/claude/frontend.md` |
| Database / EF Core | `docs/claude/database.md` |
| Cross-cutting patterns, Feature Module Map, Decisions Log | `docs/claude/architecture.md` |
| Naming, formatting, style | `docs/claude/conventions.md` |
| Prior work (don't redo or contradict it) | `docs/claude/overnight-prompt-*.md`, `docs/claude/*-audit-*.md`, `docs/claude/run-report-*.md` |

**Every decision is recorded in the `architecture.md` Decisions Log.** There is no separate decisions
file. Live source beats docs: if a doc and the code disagree, trust the code, finish the task, and fix
the doc in the same change. Never reconstruct a signature from memory; open the file.

## Non-negotiable rules

1. **Data isolation: global catalog + ownership guards** (decided by Phi, 2026-11-24).
   - Every **write** to an owned row goes through an ownership guard in the handler (`OwnershipGuard`,
     `Application/Common/Guards/OwnershipGuard.cs`, added by the extraction's tenancy phase). It returns
     404, never 403, when the row is missing or belongs to someone else, lets `admin` through, and depends
     on no query filter. (The template's `ArtistOwnershipGuard` relied on the tenant filter and was deleted.)
   - Every **read of a non-public row** goes through the same guard; public reads use the catalog
     visibility rule.
   - Every such write and non-public read gets an integration test proving another user gets 404.
   - **As long as any global query filter exists** (today: seven soft-delete filters), `IgnoreQueryFilters()` is
     allowed only with an explicit `admin` check or a row in the approved-usages table in
     `architecture.md`.
2. **RBAC at the endpoint.** `.RequireAuthorization("<Policy>")` on every endpoint, except `/auth`,
   `/health` and the rows of the "AllowAnonymous Exceptions" table in `architecture.md`. A new anonymous
   endpoint, read or write, adds a row with its mitigation in the same change.
3. **Never log PII.** Logs carry `user_id` and `request_id`. Never emails, names, phone numbers, IP
   addresses in clear, payment data or OAuth tokens. Per-recipient outcomes live in rows, not log lines.
   Rows that must hold identifying data for abuse checks store IPs hashed or truncated.
4. **No secrets in source.** Environment variables or Vault only: nothing in code, appsettings, tests,
   fixtures or docs.
5. **Structured logs only.** Serilog message templates. No `Console.WriteLine`, no `console.log` in
   production paths.
6. **Match the current industry standard for every role.** Catalog and store: Beatport, Bandcamp,
   SoundCloud, Traxsource, Juno Download. AI-native: ElevenMusic, Mureka, Suno/Udio community features.
   Admin: B2B SaaS back-office standards. Search the web rather than relying on memory, and flag any gap
   explicitly: shipping a substandard pattern silently is worse than flagging it.
7. **Keep Help in sync, every time.** Every user-visible change updates, in the same change,
   `frontend/src/features/help/helpContent.ts`, `frontend/public/user-manual/index.html`, and any affected
   tour step in `frontend/src/features/help/tours/`. Changes with no user surface say "no Help change".

## Branches and commits

1. `git status` first. A dirty tree gets a checkpoint commit (`chore: checkpoint before <task>`), never a
   stash.
2. Branch from an up-to-date `main`: `feat/<slug>`, `fix/<slug>`, `chore/<slug>`, `docs/<slug>`.
3. Small Conventional Commits (`feat(catalog): ...`); the scope is the feature folder.
4. Build and run the relevant tests after each phase; never stack a phase on a red build.
5. Never push to `main`, force-push, deploy to production, or run destructive operations on shared data.
   **CD is disabled** (`docs/infra/cd.yml.inherited`) until SynthCrate infrastructure exists.
6. Enable the secret-scan hook once per clone: `git config core.hooksPath .githooks`.
7. Every run ends with `docs/claude/run-report-<slug>-<YYYY-MM-DD>.md`: what was built, deviations,
   open decisions, tests, Help surfaces, known gaps, and local verify commands.

## Common commands

```bash
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.UnitTests -c Release --no-build
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build   # Docker running
dotnet format SynthCrate.slnx --verify-no-changes
dotnet ef migrations add <Name> --project SynthCrate.Infrastructure --startup-project SynthCrate.API
cd frontend && pnpm install --frozen-lockfile && pnpm exec tsc -b && pnpm lint && pnpm test
```

## Never

- Add an ORM or data-access library besides EF Core.
- Bypass ownership checks or query filters without an explicit, recorded admin exception.
- Keep sessions, rate limits, locks, play dedupe or chart state in memory instead of Redis or the database.
- Create an endpoint without a FluentValidation validator, or business logic without a test.
- Use `var` for non-obvious C# types, or `any` in TypeScript.
- Serve originals publicly, or put user input in storage keys.
- Use `IR2Service` for audio objects (`audio/incoming/`, `audio/original/`): audio goes through `IAudioStorage`, the
  private bucket, which has no public-URL method (PD4).
- Store IP addresses in clear, in logs or rows.
- Activate a dormant module (Billing and Subscriptions, PromoCodes, Referrals, the payment-provider plumbing;
  `Features:<Module>:Enabled`, architecture.md "Feature switches") unless a prompt says so. Messaging, GiftCards, SavedPaymentMethods and the rest of Payments were
  deleted in the extraction (Phi, 2026-11-25); restore them from the seed commit only on a decision.
- Ship a user-facing change without updating Help.
