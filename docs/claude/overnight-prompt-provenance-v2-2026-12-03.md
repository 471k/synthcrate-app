# Overnight prompt: AI-only store R1, provenance v2 (D31, 2026-12-03)

**Requester:** Phi (picked "AI-only store, stage R1", 2026-12-03 02:09) · **Origin:** roadmap
`claude-shared\handoffs\desktop-spec-ai-store-roadmap-2026-12-02.md` §3 R1, decisions PD38 (AI-only store, 2026-12-02),
AS1 and AS3 (form sheet `2026-12-03b`, 02:42; recorded in `handoffs\desktop-decisions-2026-11-30.md`). Facts read by
Desktop from `main` at `ff49793`, 2026-12-03 ~02:45. · **Mode:** fully autonomous, no user present. Never stop to ask.
A STOP skips that phase and anything depending on it: record why and continue.
**Run order:** after D29, D30 and D21 have merged (D29 touches the provenance form's disabled state; rebase on it).
**GitHub:** **local only.** No push, PR or merge: Phi's PD46 go-ahead covered D29/D30/D21 only. Record "waiting for
Phi's go-ahead". Never write a closing keyword followed by `#<number>`.

**Purpose.** Replace the v1 declaration (one generator, a vocals mode, Edited/Arranged flags) with a per-part
declaration in the five areas distributors use (composition, lyrics, vocals, instrumentation, post-production), record
the generator plan and download channel (AS3), enforce the AI-only rule at publish (PD38), and compute the Fully AI /
AI-assisted label (AS1). Existing readers of `VocalsMode` and `HumanEditing` keep working because both become derived.

---

## 0. Before anything
```bash
git status --short; git fetch --prune origin
git rev-parse --short main; git rev-parse --short origin/main   # equal: D21's merge (or the newest merge named in
                                                                # handoff-2026-11-30.md); record it
gh pr list --state open --json number                           # []
```
Differs from the handoff → STOP and report. `git checkout main && git pull --ff-only && git checkout -b
feat/provenance-v2-2026-12-03`. Baseline (full suite, as in D29 §0). Red → STOP. Run report
`docs/claude/run-report-provenance-v2-2026-12-03.md`, checklist P1–P6 + Close.

## 1. Facts (from `ff49793`; re-read on the branch)

| # | Fact | Where |
|---|---|---|
| F1 | `TrackProvenance` (1:1 with track): `GeneratorId`, `GeneratorVersion`, `OtherGeneratorName`, `VocalsMode` (Instrumental, SyntheticVocals, HumanVocals, MixedVocals), `HumanEditing` flags (Edited, Arranged), `DisclosureText`, attestation (version, at, by), `AiClassification?` (FullyAi, AiAssisted; never computed, F15), timestamps. `Declare(ProvenanceDetails, now)` validates; `IsComplete` = generator + version + attestation. Every save appends `TrackProvenanceHistory` (same fields, append-only). | `SynthCrate.Domain/Provenance/TrackProvenance.cs`, `ProvenanceEnums.cs` |
| F2 | `PUT /api/v1/creator/tracks/{id}/provenance` (`CreatorAndAbove`) → `SaveTrackProvenanceCommand`: `CatalogOwnershipGuard.LoadOwnedTrackAsync` (404 for others), `EnsureNotSuspended`, current attestation version check, attest (owner only), history snapshot. Request `SaveTrackProvenanceRequest(GeneratorId, GeneratorVersion, OtherGeneratorName, VocalsMode, HumanEditing[], DisclosureText, AttestationVersion, Attested)`. `GET …/provenance` → `CreatorTrackProvenanceResponse`. | `API/Endpoints/CreatorCatalogEndpoints.cs:41-42`; `Application/Tracks/Commands/ProvenanceCommands.cs`; `Contracts/Requests/ProvenanceRequests.cs` |
| F3 | Publish (`PublishTrackHandler`) requires complete provenance with a known attestation version. | `ProvenanceCommands.cs:115-145` |
| F4 | Public: `PublicTrackResponse.Provenance` = `PublicProvenanceResponse(GeneratorName, GeneratorVersion, VocalsMode, HumanEditing[], DisclosureText, Summary)`; `ProvenanceText.Summary` writes the sentence also used as the JSON-LD description. Frontend `ProvenanceBadge` / `ProvenancePanel` on the track page. | `Contracts/Responses/ProvenanceResponses.cs`; `Application/Tracks/ProvenanceText.cs`; `features/tracks/components/ProvenanceBadge.tsx` |
| F5 | Other readers of `VocalsMode` / `HumanEditing`: the Discover vocals filter and `GET /api/v1/tracks?vocals=` (UX4), the row payload `ChartTrackResponse.VocalsMode` and `RowProvenance` (D24), `AiScanFlagRules` (`AiVocalsDeclarationMismatch`), `AiDetectionJobs`, `AiDetectionQueries`, `SeoQueries`, `ChartQueries`, tests and seeds. | `git grep -n "VocalsMode\|HumanEditing"` |
| F6 | There is no real catalog data (PD2): local and test data only, so a mechanical backfill is enough. | Decisions Log PD2 |
| F7 | `docs/specs/ai-classification-rule.md` describes F15's options; AS1 now decides it. | as listed |
| F8 | Distributors and DDEX ERN 4.3.2 describe AI involvement per contribution area (vocals, instrumentation, composition, post-production, lyrics); YouTube's ERN values are all / partly / none / unknown. Sources in the roadmap §1 (soundcredit.com AI credits post; interspacemusic.com blog; support.google.com/youtube/answer/17124251). | roadmap §1 |

## 2. Decisions

| ID | Decision | By | Phase |
|---|---|---|---|
| PD38 | AI-only store: every published track involves generative AI | Phi, 2026-12-02 | P2 |
| AS1 | Fully AI when composition, instrumentation and vocals (if any) are AI-generated and no part is human-performed; otherwise AI-assisted. Human mixing, trimming, mastering don't change it. A filter facet, not a quality badge. | Phi (form, 2026-12-03 02:42) | P2 |
| AS3 | Record generator plan and download channel now (required on the form); enforce nothing until Legal (AS10). | Phi (form, 2026-12-03 02:42) | P1–P3 |
| PV1 | **Parts and origins.** `ProvenancePart`: Composition, Lyrics, Vocals, Instrumentation, PostProduction. `PartOrigin`: AiGenerated, AiAssisted, Human, NotApplicable. Stored as five non-null origin columns plus five nullable `…ToolName` columns (max 100: only when a part used a tool other than the main generator, and only for AI origins), on `track_provenances` **and** `track_provenance_history`. Explicit columns, not JSON, so later filters can query them. | Desktop spec (D31) | P1 |
| PV2 | **Validation** (domain `Declare` + FluentValidation, same messages): Composition can't be NotApplicable. Lyrics other than NotApplicable needs Vocals other than NotApplicable ("A track with lyrics has vocals: set Vocals, or set Lyrics to \"None in this track\"."). Instrumentation and Vocals can't both be NotApplicable. A tool name is refused for Human/NotApplicable. **PD38 gate:** at least one part AiGenerated ("SynthCrate only accepts music made with generative AI. Mark at least one part as made by AI."). Main generator + version stay required (the main tool). | Desktop spec (D31) | P1–P2 |
| PV3 | **Derived v1 fields** (set by `Declare`, never by the request): `VocalsMode` from Vocals: NotApplicable→Instrumental, AiGenerated→SyntheticVocals, Human→HumanVocals, AiAssisted→MixedVocals. `HumanEditing`: Edited when PostProduction is Human or AiAssisted; Arranged when Composition is Human or AiAssisted. F5's readers stay unchanged. | Desktop spec (D31) | P1 |
| PV4 | **Classification (AS1)**, one pure function `ProvenanceClassification.Classify(parts)`, set by every `Declare`: FullyAi when Composition = AiGenerated, Instrumentation ∈ {AiGenerated, NotApplicable}, Vocals ∈ {AiGenerated, NotApplicable}; otherwise AiAssisted. **Desktop's reading, flagged for Phi:** AS1 names three parts, so Lyrics (like PostProduction) doesn't change the label; human-written lyrics sung by AI stay Fully AI. Detection results are not combined into the label in R1 (the AI detection panel stays as it is). | Desktop spec (D31) | P2 |
| PV5 | **AS3 fields:** `GeneratorPlan` (string, max 64, required on save; "unknown" accepted like the version, with examples "Free", "Pro", "Premier") and `DownloadChannel` enum (GeneratorWebsite, GeneratorApp, GeneratorApi, ThirdPartyTool, Other; required on save). Nullable columns (older rows), on both tables. No publish block on their values. | Desktop spec (D31) | P1 |
| PV6 | **Backfill** (in the migration, SQL, for `track_provenances` and `track_provenance_history`): Composition = Arranged ? AiAssisted : AiGenerated; Instrumentation = AiGenerated; Vocals: Instrumental→NotApplicable, SyntheticVocals→AiGenerated, HumanVocals→Human, MixedVocals→AiAssisted; Lyrics = Instrumental ? NotApplicable : AiGenerated; PostProduction = Edited ? Human : AiGenerated; tool names null; plan and channel null; `AiClassification` computed by PV4's rule in SQL for `track_provenances`. A migration test proves the mapping on seeded v1 rows. | Desktop spec (D31) | P1 |
| PV7 | **API shapes.** Request: replace `VocalsMode` and `HumanEditing` with `Parts: IReadOnlyList<ProvenancePartRequest(string Part, string Origin, string? ToolName)>` (exactly the five parts, each once), plus `GeneratorPlan`, `DownloadChannel`. Responses (`TrackProvenanceResponse`, `PublicProvenanceResponse`) **add** `Parts`, `Classification` (`"FullyAi"`/`"AiAssisted"`/null) and, creator-side only, `GeneratorPlan`, `DownloadChannel`; they keep `VocalsMode` and `HumanEditing` (derived). Plan and channel are not public. | Desktop spec (D31) | P1–P3 |

## 3. Do not touch / do not build blind
| Item | Why |
|---|---|
| Combining detection with the label (Inconclusive / Not scanned states) | Later; detection stays in its own panel (AD1–AD8). |
| A Discover "AI involvement" filter facet | AS1 says facet; it changes the D26 filter grid and its 11-row density test. Spec next, separately. |
| Enforcing generator plans or channels | Legal (AS3, AS10). |
| A moderation ground "AI-only rule", new flag text or notices for `AiScanScoresHuman` | Moderation/compliance: Desktop specs it with open questions. PD38 enforcement stays as AD6. |
| Attestation wording, upload help wording about the AI-only rule | Legal/Marketing (AS10); placeholders stay. |
| DDEX import/export | Spec only (P5). |
| "In the style of <artist>" fields | Never (do-not-build-blind list). |
| `main` directly, pushes, PRs; `chore/extraction`, `c2508a9`; CD; dormant modules | Rules. |

## 4. Constraints (restated)
No new npm/NuGet packages. EF Core migrations only through `dotnet ef migrations add AddProvenanceParts --project
SynthCrate.Infrastructure --startup-project SynthCrate.API`; check the model snapshot; the migration must apply on an
empty database and on one with v1 rows. MediatR + FluentValidation; no logic in endpoints; no new endpoint; the
existing `CreatorAndAbove` policy and `CatalogOwnershipGuard` (404 for another creator, admin passes) stay, with their
integration tests. RTK Query; no `useEffect` for data; TypeScript strict, no `any`; explicit C# types. Never log PII;
no secrets. Tests ship with every change; build and test after each phase.

---

## P1. Domain, persistence, migration (PV1, PV3, PV5, PV6)
Enums, entity fields and `Declare` (taking `ProvenanceDetails` with the parts, plan and channel), history snapshot copy,
EF configuration (enums as strings, as the existing ones), migration with PV6's SQL. **Tests (unit):** every PV2 rule
and message; PV3 derivations for all origins; snapshot copies every new field. **Integration:** migration backfill test
(v1 rows → expected parts and classification); existing provenance tests updated to the new request shape.
**Commit:** `feat(provenance): per-part AI declaration, generator plan and download channel`.

## P2. Rules: PD38 gate and classification (PV2, PV4)
`ProvenanceClassification.Classify` + table tests (every combination of the three core parts × Lyrics/PostProduction
values, including the flagged lyrics case). Publish: a track whose saved provenance fails the PD38 gate can't publish
(message as PV2). **Integration:** save refused without an AiGenerated part (400 with the message); publish refused for
a backfilled row that somehow lacks one; classification returned on GET and on the public read; **another creator still
gets 404** on GET and PUT; suspended owner 403; admin passes. **Commit:** `feat(provenance): AI-only rule at publish and the Fully AI / AI-assisted label`.

## P3. API and public read (PV7)
Request/response changes, `ProvenanceText.Summary` (adds "Fully AI." or "AI-assisted." after the generator; keep the
rest of the sentence), JSON-LD description follows. F5 readers unchanged (derived fields): prove it with the existing
Discover vocals-filter, row payload and AI-detection mismatch tests passing unchanged.
**Commit:** `feat(provenance): expose parts and the label on creator and public reads`.

## P4. Frontend (creator form + track page)
`ProvenanceForm`: main generator + version (as now); "Plan" (text, required, hint "The plan you had when you made it,
for example Free or Pro. \"unknown\" is fine.") and "Where you downloaded it" (select, PV5 values with plain labels:
"The generator's website", "The generator's app", "The generator's API", "Another tool", "Other"); a "How each part was
made" group with five rows, labels "Composition (melody, chords, structure)", "Lyrics", "Vocals", "Instruments",
"Mixing and mastering", each a select ("Made by AI", "AI-assisted (a person and AI together)", "Made by a person",
"None in this track") and, for AI origins, an optional "Different tool for this part" text; the computed label shown
live ("This track will be labelled Fully AI" / "AI-assisted") with one line explaining the rule; PV2 errors inline;
the free-text "What you did" stays (`DisclosureText`). D29's suspended state (disabled + describedby) applies to the new
controls. Track page `ProvenancePanel`: the label with a short explanation, then the five parts (origin, tool when
set); `ProvenanceBadge` unchanged. Types and MSW fixtures updated.
**Tests (Vitest):** form states (loading, error, empty first save, saved, stale attestation), each PV2 message, live
label, suspended disabled state; panel rendering of all origins and the label. **Playwright:** a creator declares parts,
saves, publishes, and the public track page shows the label and parts; axe on both pages.
**Commit:** `feat(tracks): per-part provenance form and label on the track page`.

## P5. DDEX mapping (spec only)
`docs/specs/ddex-ai-disclosure-mapping.md`: a table from each SynthCrate field (five parts × origin, tool, generator,
version, plan, channel, classification) to the ERN 4.3.2 AI-disclosure fields, from the roadmap's sources (F8) and the
DDEX documentation you can reach; mark anything you can't verify "to verify". No code.
**Commit:** `docs(specs): DDEX AI disclosure mapping for provenance v2`.

## P6. Help, docs, records
**Help (definition of done):**
- `helpContent.ts` `creator-ai-provenance`: steps rewritten for the new form (main generator and version; plan and
  where you downloaded it; how each part was made; the label it shows; the attestation; publish). Add a tip: "SynthCrate
  only accepts music made with generative AI: at least one part must be made by AI." Keep the existing tips that still
  hold.
- `listener-ai-labels`: the track page now shows "Fully AI" or "AI-assisted" and how each part was made; one step
  explaining the label ("Fully AI: the music, instruments and any vocals were generated by AI; AI-assisted: a person
  made or performed at least one of them.").
- `frontend/public/user-manual/index.html`: the same two sections.
- Tours: `creatorTour.ts` "Your tracks" body: "declare how it was made" → "declare how each part was made"; no new step.
**Docs:** `database.md` (new columns, enums, backfill), `architecture.md` Feature Module Map Catalog row (provenance
v2) and Decisions Log rows AS1, AS3, PV1–PV7 (+ Code's own); `ai-classification-rule.md`: a status line "Decided:
AS1 (2026-12-03), implemented in D31" (don't rewrite the spec). Copy this prompt to
`docs/claude/overnight-prompt-provenance-v2-2026-12-03.md`.
**Commit:** `docs(help): per-part provenance and the AI label`, then `docs(claude): record AS1, AS3 and provenance v2`.

**Benchmark (per phase, for the run report):** Beatport tags AI-assisted tracks and withholds fully AI ones; Traxsource
labels Human-Made / AI-Assisted with detection vendor chips; distributors and DDEX ERN 4.3.2 use per-area disclosure
(F8). SynthCrate's divergence: every track is AI-made, so the label separates Fully AI from AI-assisted, never human.

## Close
Self-check: clean build; unit, integration, Vitest, Playwright green; `dotnet format --verify-no-changes`; `tsc -b`;
lint; migration applies on empty and v1 databases; no drift into §3; Help updated; no PII in logs.
`claude-shared\handoffs\code-report-provenance-v2-2026-12-03.md` (README row verbatim; open items: PV4's lyrics reading
for Phi, the filter facet, detection combination, plan enforcement), handoff refresh, log lines. "Waiting for Phi's
go-ahead" for `feat/provenance-v2-2026-12-03`.
