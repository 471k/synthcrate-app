# Overnight prompt: Discover audit fixes (D62, 2026-12-23)

**Requester:** Phi. Audit asked for 2026-12-18; answers N51, N52, N54, N55 submitted 2026-12-18 01:18; go-ahead in chat
2026-12-23 20:41 ("i approve. continue with everything else").
**Origin:** `desktop-spec-discover-audit-2026-12-18.md` (background only; this prompt replaces it where they differ, see §2).
Facts read by Desktop from `main` `56f69fb` on 2026-12-23.
**Mode:** fully autonomous, no user present. Never stop to ask; a STOP ends the run with nothing pushed.
**Order:** this run goes first. `desktop-prompt-theme-foundation-2026-12-23.md` (D63) runs after it merges.
**GitHub:** one branch, one PR. Under PD145 Code merges it itself with a merge commit when §9 is clean, all 7 required
checks are green on the PR head, there is no conflict and no STOP. Otherwise the PR stays open and Code names the gate.
Never push to `main`, never force-push, no closing keyword followed by `#<number>`.
**Deploying:** not part of this run. CD stays disabled.

```bash
git status --short          # first. Dirty: commit `chore: checkpoint before discover-audit`, never a stash
git checkout main && git pull --ff-only && git checkout -b feat/discover-audit-2026-12-23
git config core.hooksPath .githooks
```
`.claude/settings.local.json` was untracked on 2026-12-23. Leave it out of every commit.

## 0. Live-state check (report and STOP if it differs)

```bash
git fetch --prune origin
git rev-parse --short main            # 56f69fb
git rev-parse --short origin/main     # 56f69fb
gh pr list --state open --json number,author --jq '.[] | "\(.number) \(.author.login)"'   # Dependabot only: 56, 63, 74, 76
gh api repos/471k/synthcrate-app/code-scanning/alerts --jq '[.[] | select(.state=="open")] | length'   # 0
```
**Baseline** (rerun once): unit 2499, integration 706, Vitest 2020, Playwright 378, `test:csp` 18, lint 0 errors / 7
warnings, entry 303.5 KB of 325 KB. Vite allows one dev server per project: stop a running one before Playwright.

## 1. Decisions

Record in the `architecture.md` Decisions Log (numbers as in `desktop-decisions-2026-11-30.md`):
- **PD154 (N51):** a daily sweep gives existing tracks a preview, 25 tracks a run.
- **PD155 (N52):** a listed track without a preview keeps showing no control and no words (confirms PD149).
- **PD156 (N54):** the key above the list is reworded and links Help. Changes PD131's text, not its design.
- **PD157 (N55):** the column headers look like plain labels. Sort stays in the header band (PD88, PD97).

Code's own decisions are numbered from **PD164** (PD158 to PD163 are Phi's, for D63 and later runs).
Not to reopen: PD87 (BPM, key, waveform wait on F12), PD89 (Discover subtitle is Marketing's), PD123 (queue and playlists),
PD130 to PD153. **Flag, never guess:** whether public visibility should also require a genre; any fix to stored data.

## 2. What live code changed since the spec

- **Length header (spec C4.1):** the header span and the cell already share `COLUMN_CLASS.length` (`w-12 text-right`) in
  `trackListContext.ts`. The audit judged it from a picture. Phase D measures it and changes nothing if it is right.
- **Failure bound (spec C1.2):** no database column is needed. A Redis marker with an expiry does it (Phase A). No migration
  in this run; if one seems necessary, STOP.
- **Tooltip (spec QW4):** there is no tooltip primitive in `shared/components/ui`. Don't add a package (Phase E).

## 3. The change

### Phase A. Previews for tracks that have none

**Step 0, read-only, dev database.** Report counts of Published tracks with: no `OriginalObjectKey`; no
`PreviewObjectKey`; no `DurationMs`; no `GenreId`; and the total. Report `Preview:Worker:Mode` in force, whether `ffmpeg`
answers, and whether audio storage is configured (yes/no, never values). Name why the audit's screenshot track had no play
control. If a Published track without a genre can come from any path except seed data or a direct write, report the path;
don't repair rows.

**Today:** `PreviewSyncJob.RunAsync(Guid[] trackIds)` (`SynthCrate.Infrastructure/Jobs/PreviewJobs.cs`) queues a render for a
Processed or Published track with an original and no preview, but only for ids it is handed:
```csharp
else if (workerOn && !track.HasPreview && track.OriginalObjectKey is not null
         && track.Status is (TrackStatus.Processed or TrackStatus.Published))
```
Nothing selects such tracks.

**Target:** `PreviewBackfillJob` in the same file.
- `[AutomaticRetry(Attempts = 0)]`, `[DisableConcurrentExecution(...)]` as the AI-detection dispatcher does it.
- Return early, with one Information line and the reason, unless `EffectiveWorkerMode == PreviewWorkerMode.InProcess`,
  `audio.IsConfigured` and `await renderer.IsAvailableAsync(ct)`. Otherwise a missing ffmpeg would mark every track as tried.
- Select ids, newest `PublishedAt` first (nulls last), then `Id`: `Status` Processed or Published, `OriginalObjectKey != null`,
  `PreviewObjectKey == null`, release not Hidden or TakenDown and not deleted. The default soft-delete filter stays on:
  **no `IgnoreQueryFilters()`** here. `AsNoTracking`, ids only, in pages, until the batch is full.
- Skip ids tried recently. New port `IPreviewBackfillMarks` in `Application/Previews` (`Task<IReadOnlySet<Guid>>
  FindRecentAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)`, `Task MarkAsync(IReadOnlyCollection<Guid> ids, TimeSpan
  ttl, CancellationToken ct)`), Redis implementation beside the existing Redis services, on `IConnectionMultiplexer` like
  `RedisAiDetectionQuota`. Key `preview:backfill:{trackId:N}`, value `1`. Losing Redis only means an earlier retry.
- Mark first, then `jobs.EnqueuePreviewSync(ids)`. Don't write a second render path: `PreviewSyncJob` re-reads each track and
  applies `MustNotBeHeard`, so a takedown in between still wins.
- One Information line: found, skipped as recent, queued. Counts only: no ids of people, no keys, no paths.
- New options in `PreviewOptions`, with rules in `PreviewOptionsValidator` and values in `appsettings.json`:
  `BackfillBatchSize` = 25 (0 to 200; 0 turns the sweep off), `BackfillRetryHours` = 168 (24 to 720). Two new config keys:
  name them in the run report.
- Register in `SynthCrate.API/Program.cs` beside `preview-orphan-cleanup`: id `preview-backfill`, `Cron.Daily(hour: 3, minute: 50)`.

Out of scope: tracks with status `Failed`. Their creators were told to upload again.

**Tests.** Unit: options bounds; early return for each of the three conditions (nothing marked, nothing queued); batch size 0.
Integration, beside `PreviewJobTests.cs`: picks only eligible tracks (one fixture row per excluded reason: other status, no
original, has a preview, deleted, release hidden, release taken down); newest first; stops at the batch size and takes the
next ones on the next run; a marked track is skipped and returns after expiry; a track taken down between select and sync
gets no render; the log line holds no key. A backfilled track also gets its duration (PD148), in the existing real-ffmpeg
test, skipped where CI has no ffmpeg.

**Benchmark.** Beatport puts Play on every Top 100 row (https://www.beatport.com/top-100, read 2026-12-18). **Partial** now,
**Present** for every track with an original after the sweep. Divergence kept: a 120 s clip.
**Cost (engineering estimate; Finance decides, N45):** about 1.9 MB a clip, so 25 a day adds about 1.4 GB a month at most.
**Help:** no Help change. Check that `listener-preview-player` doesn't say previews exist only for new uploads; fix it if so.

Commit: `feat(previews): daily sweep for tracks without a preview`.

### Phase B. The key says what the five lines are

**Today**, `frontend/src/features/tracks/components/ProvenanceLinesKey.tsx`: `<p>Five lines per track.</p>`, then four swatches.

**Target:**
- The sentence becomes `Five lines show who made each part:`. The four swatches and labels stay, same order.
- After the list, a plain `<a>`: `What the five parts are`, to `${USER_MANUAL_HREF}#listener-ai-labels` (that section exists,
  manual line 550). Put the address in `shared/constants/help.ts` as `FIVE_PARTS_HELP_HREF`: D64 uses it too.
  `text-link underline underline-offset-2`, the focus ring, and a 24 px target without a taller line (`-my-1 py-1`).
- The key must stay one 16 px line at 1280 px. `e2e/public-page-breakpoints.spec.ts` pins the list top (306, and 374 with a
  filter): those numbers must hold. Below that it wraps.

**Tests:** `ProvenanceLines.test.tsx` line 112 (new text); the link's name and address; axe on Discover and a chart at 1280 and
360 in both schemes; no sideways scroll at 320. Update the comment that quotes the old text at line 143 of the e2e file.
**Benchmark.** Beatport shows no per-part provenance: a deliberate divergence, which is why the key must explain itself.
**Help:** `helpContent.ts` line 661 and `user-manual/index.html` line 640 quote "Five lines per track.": both become
`"Five lines show who made each part" above the chart is the key to the lines on each row`, rest unchanged, and both add
`Select "What the five parts are" there to read more.` Grep both files for other quotes. Tours: check `listenerTour.ts`
(`listener-provenance-lines`); it names the lines, not the key, so expect no change.

Commit: `feat(tracks): the five-lines key explains itself and links Help`.

### Phase C. Even filter row

**Today**, `DiscoverPage.tsx` line 115: `{hint && <FieldHint id={hintId} className={compact ? "mt-1" : undefined}>{hint}</FieldHint>}`.
Two of five filters carry a hint, so the row is ragged.

**Target:** in the compact grid the hint is `sr-only`; in the phone sheet it stays visible. `aria-describedby` is unchanged, so
the accessible descriptions asserted near lines 376 and 569 of `DiscoverPage.test.tsx` still hold. Re-measure the spacing that
the comment at lines 340 to 341 explains (it counts the hint line) and update it.
**Tests:** those two stay green; a hint is hidden in the grid and visible in the sheet; the five triggers share one top edge at
1280; the density tests pass, and the list may start higher, so update their recorded numbers with the measured ones.
**Benchmark.** Beatport's filters show no helper line. **Present** after.
**Help:** read the `discover-browse` article and manual section. If a sentence relies on a visible hint, put its meaning in the
sentence. Otherwise: no Help change, stated in the report.

Commit: `fix(discover): one height for the filter row`.

### Phase D. Column headers as plain labels

**Today**, `TrackList.tsx`: the header band is `text-xs font-medium text-muted-foreground`, plain spans.
**Target:** `font-normal`, default cursor, no hover style, no icon. Not buttons, no `aria-sort`. The Sort select keeps its own
look and place. Then measure: at 1280 the right edge of "Length" and of its values may differ by at most 1 px. If they
differ more, fix the shared class; if not, report the numbers and change nothing.
**Tests:** a unit test that header cells are not interactive; an e2e check of the two right edges.
**Benchmark.** Beatport's Top 100 headers are labels too. **Present.** **Help:** no Help change.

Commit: `fix(tracks): column headers read as labels`.

### Phase E. Small fixes

1. **A visible name for the provenance button.** `RowProvenance.tsx`'s sparkle button is named only by `aria-label`
   (`How {title} was made`). Show the same words in a small label on hover and on keyboard focus. No package, no `title`
   attribute. It must follow WCAG 1.4.13: Escape hides it, the pointer can move onto it, it stays until dismissed. It is
   `aria-hidden` (same words as the name), absent on touch, hidden while the panel is open, and never causes sideways scroll at
   320. If it needs an effect, only the keyboard listener is allowed (as in `PublicPageHeader.tsx`).
   Tests: appears on hover and focus, goes on Escape and blur, the button's name is unchanged.
   Help: no Help change (the articles already describe the button by what it does; check).
2. **Target size, report first.** Run axe's `target-size` rule (WCAG 2.5.8, AA, 24 px) on Discover, a chart and a genre page at
   1280 and 390. Fix only what the rule names. The repo's 44 px is a project target, not this rule.
3. **Dev sign-in bar.** Build for production and search `dist` for `DevRoleSwitcher` and `dev-sign-in-mode`. Report. If found:
   STOP.

Commit: `fix(tracks): visible name for the provenance button`.

## 4. Do not touch

- `chore/extraction`, commit `c2508a9`: never pushed (public repo). CD disabled. No migration, no package.
- `index.css` tokens, fonts, radius, button and card styles: D63 replaces them next.
- `HomePage`, `PublicPageHeader`, `SiteFooter`: a later theme run.
- `Plays:IngestionEnabled` stays false (N47). Dormant modules stay off. `k8s/` (N50 has its own prompt).
- `PreviewRenderJob`'s render path, `PlayButton`, the player.
- Dependabot PRs and other people's PRs.

## 5. Do not build blind

Sortable headers; a label for tracks without a preview; a genre rule in `CatalogVisibility`; repair of stored rows; the
creator-chosen preview start (PD142 P5); a per-part filter (PD139, spec owed by Desktop); a batch above 25.

## 6. Constraints

- No new npm or NuGet package. RTK Query for all data; no `useEffect` for fetching (approved exceptions: `conventions.md`).
- TypeScript strict, no `any`. Explicit C# types, no `var` for non-obvious ones. MediatR and FluentValidation, no logic in
  endpoints, a validator on every endpoint, `.RequireAuthorization("<Policy>")` on every endpoint; a new anonymous endpoint
  adds its AllowAnonymous row; `OwnershipGuard` plus a 404 integration test on owned writes and non-public reads. This run
  adds no endpoint; if one seems needed, STOP.
- Never log PII, storage keys or paths. No IPs in clear. No secrets in source. Serilog templates only.
- Sweep state in Redis, never in memory. Tailwind classes only (the enforced CSP refuses `style=""`), token colours only.
- Loading, error and empty states keep working on Discover and the charts.

## 7. After each phase

```bash
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.UnitTests -c Release --no-build
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build     # Phase A
cd frontend && pnpm exec tsc -b && pnpm lint && pnpm test && pnpm build && pnpm check:bundle   # B to E
```
Never start a phase on a red build. PD65: one rerun for a known flake, then STOP.

## 8. Docs in the same change

`architecture.md` (Decisions Log, previews row in the module map); `backend.md` "Previews" (the sweep, two options);
`frontend.md` "Five lines" and "Track lists" (key text, headers, hints); `ui-reference-2026-11-28.md` "Done since".

## 9. Final self-check

1. Clean build; all suites green; counts against §0; `dotnet format SynthCrate.slnx --verify-no-changes`; lint 0 errors;
   entry at most 306 KB.
2. `git diff --stat main`: nothing from §4; no file under `Migrations/`.
3. No PII, key or path in the new log lines. No in-memory state.
4. Help files changed in Phase B; every "no Help change" stated with its reason.
5. Screenshots in the report: Discover at 1280 and 390 and a chart at 1280, before and after, both schemes.

## 10. Deliverables

- Commits as named, plus `docs(claude): D62 decisions, notes and run report`.
- `docs/claude/overnight-prompt-discover-audit-2026-12-23.md` (this file, moved by Code) and
  `docs/claude/run-report-discover-audit-2026-12-23.md`: built, step 0 numbers, deviations, open decisions, test counts, Help
  surfaces, known gaps, local verify commands.
- `claude-shared\handoffs\code-instructions-desktop-<date>.md`, a refresh at the top of the newest handoff, `log.md` lines.
- Then run D63 if this merged.
