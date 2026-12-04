# Run report: AI-only store R1, provenance v2 (D31, 2026-12-03)

Prompt: `docs/claude/overnight-prompt-provenance-v2-2026-12-03.md` (Desktop's D31; decisions PD38, AS1, AS3, PV1–PV7).
Run by Claude Code from 2026-12-03 23:03 to 2026-12-04 00:10 (Europe/Paris), first of D31 → D32 → D33.
**GitHub: local only.** Branch `feat/provenance-v2-2026-12-03`, no push, PR or merge. **Waiting for Phi's go-ahead.**

## 0. Live state and baseline

- 23:03: the tree was clean. `main` = `origin/main` = **`de4558d`** after `git fetch --prune`. That's D21's merge
  (#48), the newest merge named in `handoff-2026-11-30.md`. `gh pr list --state open` returned `[]`. The branch was cut
  from `main`.
- Baseline on `de4558d`, all green:
  - build: 0 warnings
  - unit: 1992; integration: 454
  - Vitest: 1602
  - Playwright: 230
  - `tsc -b`: clean; lint: 0 errors / 7 warnings
- The baseline's `dotnet format` step ran after my first P1 edit had landed and reported that file's line endings. The
  build had finished at 23:03:46, before that edit (23:05), so the baseline is valid. The final format check is clean.

## Checklist

| Phase | What | Commit | State |
|---|---|---|---|
| P1 | Parts, origins, tool names, plan, channel; derived v1 fields; migration `AddProvenanceParts` with the PV6 backfill | `426b693` | done |
| P2 | PD38 gate at save and at publish; `ProvenanceClassification.Classify` (AS1/PV4) | `4f66f2d` | done |
| P3 | Creator and public reads add `Parts`, `Classification` (creator: plan and channel); summary names the label | `fc161bf` | done |
| P4 | Creator form (plan, channel, five parts, tool names, live label); track-page panel; e2e with axe | `8c97947` | done |
| P5 | `docs/specs/ddex-ai-disclosure-mapping.md` (spec only) | `751c936` | done |
| P6 | Help (two articles, manual, creator tour); records (database.md, Decisions Log, classification spec, prompt copy) | `1f80785`, `85dfe85` | done |
| Close | Self-check, this report, code report, handoff refresh, log lines | this commit | done |

## What was built

**Domain (`SynthCrate.Domain/Provenance`)**
- `ProvenancePart`, `PartOrigin` and `DownloadChannel` enums.
- `ProvenanceParts`, a record of five `PartDeclaration(Origin, ToolName?)`. It provides:
  - `FromV1` (the PV6 mapping in code);
  - `DerivedVocalsMode` and `DerivedHumanEditing` (PV3);
  - `Normalized()`, which trims tool names and turns blank ones into null.
- `ProvenanceRules.Problems(parts)`: every PV2 rule, with the PD38 gate last. The domain and the validator both call
  it, so their messages are the same.
- `ProvenanceClassification.Classify(parts)`: FullyAi when Composition is AiGenerated and Instrumentation and Vocals
  are each AiGenerated or NotApplicable; otherwise AiAssisted.
- `TrackProvenance.Declare`:
  - validates the generator, version, plan, channel and parts;
  - stores the parts;
  - derives `VocalsMode`, `HumanEditing` and `AiClassification`;
  - copies everything except the classification to the history row.
- `Track.Publish` refuses a saved row with no AI-generated part (`AiOnlyMessage`), which covers rows saved before the
  rule existed.

**Persistence**
- Five `{Part}Origin` columns (varchar 20, not null, enum as string), five `{Part}ToolName` columns (varchar 100,
  null), `GeneratorPlan` (64) and `DownloadChannel` (20) on `track_provenances` and `track_provenance_history`.
- The migration adds the columns, then runs the PV6 backfill SQL on both tables and the AS1 classification on
  `track_provenances`. The snapshot changed by additions only.

**API**
- `SaveTrackProvenanceRequest` replaces `VocalsMode` and `HumanEditing` with `Parts`, `GeneratorPlan` and
  `DownloadChannel`. The validator requires the five parts, each exactly once, and enum names, not numbers.
- `TrackProvenanceResponse` adds `Parts`, `Classification`, `GeneratorPlan` and `DownloadChannel`.
  `PublicProvenanceResponse` adds `Parts` and `Classification`; plan and channel are never public (an integration test
  checks the JSON).
- `ProvenanceText.Summary` (also the JSON-LD description) adds " Fully AI." or " AI-assisted." after the generator.
- No new endpoint, policy or guard. The existing 404 test for another creator still passes.

**Frontend (`features/tracks`)**
- `provenanceParts.ts`: labels, order, the client-side classification and the PV2 messages, word for word as the API
  sends them.
- `ProvenanceForm`:
  - a plan input with a hint, and a "Where you downloaded it" select;
  - a "How each part was made" fieldset with one select per part, plus a "Different tool" input for AI origins;
  - a polite live region with the label the track will get;
  - zod rules that mirror PV2 and show each message inline and in the error summary.
  D29's suspended fieldset covers the new controls.
- The track-page `ProvenancePanel` shows the label ("Fully AI." or "AI-assisted.", with what it means), then the
  generator and the five parts in order. The badge is unchanged.

**Help**
- `creator-ai-provenance` was rewritten, with the AI-only tip. `listener-ai-labels` explains the label and the parts.
- The user manual has the same text.
- The creator tour's "Your tracks" step now says "declare how each part was made".

## Deviations (flagged)

| ID | What | Why |
|---|---|---|
| D31-C1 | PV2 and PD38 refusals return **422**, not the prompt's 400 | `ExceptionMiddleware` maps `ValidationException` and `BusinessRuleViolationException` to 422 for every rule in the app |
| D31-C2 | On a first save, every part, the plan and the channel start empty ("Choose…") | Each part gets an explicit answer, with no default a creator could save without reading. Saved rows prefill |
| D31-C3 | The tool field shows only for AI origins, and a hidden field's value is dropped | So PV2's tool-name message can't appear in the form. The API enforces it, and tests cover it |
| D31-C4 | The panel shows the label and parts **instead of** the summary sentence | The sentence stays as the badge's title and the JSON-LD description |
| D31-C5 | `Declare` also requires the plan and a defined channel. History has no classification column | Domain and validator agree; the label can be derived from the stored parts |
| D31-C6 | DDEX `ContainsAI` is not the AS1 label | Human lyrics sung by AI are Fully AI here but `Partly` in ERN 4.3.2 |

## Open decisions (for Phi, via Desktop)

1. **PV4's lyrics reading.** Lyrics, like mixing and mastering, don't change the label, so human-written lyrics sung
   by AI stay Fully AI. This is Desktop's reading of AS1. It's built that way, and one line in
   `ProvenanceClassification` changes it. Confirmed by Phi (PD54).
2. **The Discover "AI involvement" filter facet.** AS1 calls the label a facet. It's not built (§3), and it changes
   D26's filter grid.
3. **Combining detection with the label** (Inconclusive / Not scanned). Not built (§3).
4. **Enforcing generator plans and channels.** Recorded only; enforcement waits for Legal (AS3, AS10).
5. DDEX: the `ContributorRole` values and a home for generator and tool names, marked "to verify" in the mapping spec.

## Tests (self-check on `85dfe85`)

| Suite | Baseline | Now |
|---|---|---|
| Build (Release) | 0 warnings | 0 warnings, 0 errors |
| `dotnet format --verify-no-changes` | n/a (raced, see §0) | clean (exit 0) |
| Unit | 1992 | **2028** |
| Integration (native MySQL) | 454 | **459** |
| Vitest | 1602 | **1616** (157 files) |
| Playwright (light + dark) | 230 | **232**: 231 passed, plus 1 flaky (below) |
| `tsc -b` | clean | clean |
| Lint | 0 errors / 7 warnings | 0 errors / the same 7 warnings |

**Flaky.** `scroll-restoration.spec.ts` (D29) failed once in the full run, dark only: it waited for scrollY 500 and got
237. It passed 6 of 6 times when run alone (`--repeat-each=3`), and D31 doesn't touch it. It looks like timing under
full-suite load; it's left for Desktop to note.

**New tests**
- Unit:
  - `ProvenancePartsTests`: PV2 in the entity and the validator with the same message, derivations, the `FromV1`
    round trip, tool trim and length, a part twice or unknown, plan and channel, and the history snapshot.
  - `ProvenanceClassificationTests`: all 1,024 origin combinations, named cases, PD38 in the entity and the validator,
    and publish refused.
- Integration:
  - `ProvenancePartsMigrationTests`: migrates to the migration before, inserts every v1 combination plus history,
    migrates forward, and checks the parts, the v1 fields, null plan and channel, and the classification.
  - Endpoint tests: a save without an AI-generated part (422, no history row), stored parts with derived fields and
    label, publish refused for an old row, a suspended owner gets 403, and the public JSON has no plan or channel.
- Vitest: `ProvenanceForm` (17), `ProvenancePanel`.
- Playwright: `provenance-v2.spec.ts` covers declare, live label, save, publish and the public page, with axe on both
  pages in both colour schemes.

**Migration on empty and v1 databases.** The integration fixture migrates an empty database to the latest migration,
and `ProvenancePartsMigrationTests` covers v1 rows. `MigrationDiscoveryTests` confirms the migrations miss no model
change.

## Help surfaces

`helpContent.ts`: `creator-ai-provenance`, `listener-ai-labels`. The `user-manual/index.html` sections match.
`tours/creatorTour.ts` "Your tracks". Help tests: 70 passed.

## §3 "Do not touch": checked

No detection combination, Discover facet, plan enforcement, moderation ground, attestation or upload wording, DDEX
code or "in the style of" field was built. No change to `main`, no pushes, no CD, no dormant module. The diff from
`de4558d` adds no log statement (no PII), no secret and no package.

## Benchmark notes (rule 6)

- Per-area disclosure matches what distributors and DDEX use: vocals, instrumentation, composition, post-production
  and lyrics (Sound Credit's AI credits; ERN 4.3.2 `ContainsAI` / `AiContribution`, read from the DDEX data
  dictionary).
- Beatport tags AI-assisted tracks and withholds fully AI ones. SynthCrate's label is the mirror of that: a facet for
  an AI-only store, not a filter that removes tracks.
- **Gap, flagged:** there's no listener-side filter on the label yet (open decision 2).

## Known gaps

- The form can't show PV2's tool-name message (D31-C3).
- Rows declared before D31 have no plan or channel. They stay publishable, as AS3 enforces nothing, and the next save
  asks for both.
- The DDEX spec has unverified role names and no YouTube "unknown" value.

## Local verify

```bash
git checkout feat/provenance-v2-2026-12-03
dotnet build SynthCrate.slnx -c Release && dotnet format SynthCrate.slnx --verify-no-changes
dotnet test tests/SynthCrate.UnitTests -c Release --no-build
dotnet test tests/SynthCrate.IntegrationTests -c Release --no-build      # native MySQL 127.0.0.1:3306
cd frontend && node node_modules/typescript/bin/tsc -b && node node_modules/eslint/bin/eslint.js . \
  && node node_modules/vitest/vitest.mjs run
PLAYWRIGHT_PORT=5098 node node_modules/@playwright/test/cli.js test e2e/provenance-v2.spec.ts --reporter=line
```
