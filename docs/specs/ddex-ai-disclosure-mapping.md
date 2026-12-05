# DDEX AI disclosure mapping for provenance v2 (D31 P5)

**Owner:** Desktop / Phi · **Status:** spec only, no code. v1 (D31, 2026-12-03); **v1.1 (D43, 2026-12-05, DX1)**: roles
confirmed against AVS edition 12, the AI contributor's names proposed in `DisplayCredits`, YouTube's "unknown" placed.
Nothing in SynthCrate reads or writes DDEX today; this records how provenance v2 would map when an import or export is
built. Anything not checked against the DDEX data dictionary is marked **to verify**.

## Sources read (2026-12-03)

| Source | What it gave | Read |
|---|---|---|
| DDEX data dictionary, ERN 4.3.2: [ContainsAI](https://service.ddex.net/dd/DD-ERN-432/dd/ddex_ContainsAI.html) | `ContainsAI` (0-1) in `ern:Release`, `ern:SoundRecording`, `ern:Text`, `ern:Image`, `ern:Video`; business rules below | yes |
| DDEX data dictionary, ERN 4.3.2: [AiContribution](https://service.ddex.net/dd/DD-ERN-432/dd/ddex_AiContribution.html) | `AiContribution` (0-1) in `ddexC:Contributor` and `ern:EditionContributor`; defaults to `All` for the `GenerativeAI` special contributor, otherwise `None` or `Partly` | yes |
| DDEX AVS [ContainsAI](https://service.ddex.net/dd/DD-ERN-432/dd/avs_ContainsAI.html) (redirects to the current AVS set, version 12) | allowed values `All`, `Partly`, `None` | yes |
| DDEX data dictionary: [GenerativeAI](https://service.ddex.net/dd/DD-ERN-432/dd/ddex_GenerativeAI.html) | the term used for the AI contributor | yes |
| [Sound Credit, AI credits](https://soundcredit.com/blog/sound-credit-introduces-ai-credits), [interspacemusic.com](https://interspacemusic.com/blog/?p=7329) (roadmap §1) | distributors and Spotify describe AI per area: vocals, instrumentation, composition, post-production, lyrics | secondary, not re-read |
| [YouTube help 17124251](https://support.google.com/youtube/answer/17124251) (roadmap §1) | "all / partly / none / unknown" | **not reached** this run; the DDEX AVS has no `Unknown` value |
| LabelGrid DDEX import reference | AI attribution elements first appeared in ERN 4.3.1 (from a search summary) | page refused automated reads: **to verify** |

## Sources read (2026-12-05, by Desktop, for v1.1)

| Source | What it gave | Read |
|---|---|---|
| DDEX AVS edition 12 (2026-09-15): [ContributorRole](https://service.ddex.net/dd/DD-AVS-CURRENT/dd/avs_ContributorRole.html) | confirmed `Composer`, `Lyricist`, `ComposerLyricist`, `Vocalist` (child of `Musician`; parent of `LeadVocalist` and `BackgroundVocalist`), `Musician`, `MixingEngineer`, `MasteringEngineer`, `Arranger`, `StudioProducer`. Not seen: `ComposerAndOrLyricist`, `Instrumentalist` | yes; the page read was cut off, so a value not seen isn't proven absent |
| DDEX knowledge base, "Writer roles" (`kb.ddex.net`) | standards from 2020 on carry `ComposerAndOrLyricist` | yes; **to verify** against the AVS page itself |
| DDEX data dictionary, ERN 4.3.2: [Contributor](https://service.ddex.net/dd/DD-ERN-432/dd/ddexC_Contributor.html) | a choice of exactly one of `ContributorPartyReference` or `SpecialContributor`; `DisplayCredits` (0-n, free text); `InstrumentType` deprecated (DDEX recommends the role for instruments) | yes |
| DDEX AVS edition 12: `SpecialContributorType` | `GenerativeAI`, `Traditional`, `UserDefined`, `VariousArtists` | yes |
| [YouTube help 17124251](https://support.google.com/youtube/answer/17124251) | YouTube needs ERN 4.3.2 or later; its DDEX designations are Fully / Partly / No Gen AI; `unknown` exists only in YouTube's CSV `contains_ai` column, and a delivery with no value is read as unknown | yes |
| [DDEX current allowed value sets](https://kb.ddex.net/reference-material/current-allowed-value-sets) | AVS 12 adds no AI-related `ContributorRole` | yes |
| Spotify and Apple Music announcements (secondary) | Spotify adopted the DDEX-based disclosure in September 2025 and shows "AI credits" (lyrics, vocals, instrumentals, production) in song credits since April 2026; Apple Music's Transparency Tags (March 2026: artwork, track, composition, music video) are its own scheme | secondary |

### What ERN 4.3.2 carries, and what it doesn't

- **Two elements.** `ContainsAI` on the recording or release, and `AiContribution` on each contributor. Both take
  `All` ("All content was created using GenerativeAI"), `Partly` ("Part of the content was created using
  GenerativeAI") or `None` ("No content was created using GenerativeAI").
- **Business rules (SoundRecording).** With `ContainsAI` = `All`, only contributors of type `GenerativeAI` may be
  listed. With `None`, no contributor may have `AiContribution` `Partly` or `All`.
- **The AI contributor.** A contributor whose `SpecialContributor` is `GenerativeAI` has `AiContribution` = `All` by
  default. Human contributors can only be `None` or `Partly`.
- **No per-area element.** The five areas (composition, lyrics, vocals, instrumentation, post-production) are not
  ERN fields. They come out of which contributor **roles** carry an AI contribution. So the per-part declaration maps
  to roles, not to five flags.
- **No AI tool or generator field** was found. The generator, its version and per-part tool names have no confirmed
  home (see the table).
- **The AI contributor has no name element (v1.1).** `ddexC:Contributor` holds exactly one of
  `ContributorPartyReference` or `SpecialContributor`, so a `GenerativeAI` contributor has **no Party and no
  PartyName**. Its only free-text home is `DisplayCredits` (0-n). **Proposal, not decided:** the generator and tool
  names, with version, go in that contributor's `DisplayCredits` (for example "Suno v5"). **To confirm against a
  recipient's ingestion guide before building.**
- **Instruments.** `ddexC:Contributor/InstrumentType` is deprecated; DDEX recommends the role. No instrument detail is
  exported.

## Mapping: SynthCrate → ERN 4.3.2 (export)

| SynthCrate field | ERN 4.3.2 | Rule | Status |
|---|---|---|---|
| Recording as a whole (from the five parts) | `SoundRecording/ContainsAI` | `All` when every part other than `NotApplicable` is `AiGenerated` (no person contributed). `Partly` otherwise. `None` never occurs: PD38 needs one `AiGenerated` part. | verified elements; rule is SynthCrate's |
| Release | `Release/ContainsAI` | `All` when every track on the release is `All`, otherwise `Partly`. | verified element; rule is SynthCrate's |
| `CompositionOrigin` | `ContributorRole` `Composer` | `AiGenerated` → a `GenerativeAI` special contributor with the composer role (`AiContribution` `All`). `AiAssisted` → the creator with the composer role and `AiContribution` = `Partly`. `Human` → the creator, `AiContribution` = `None`. | verified (AVS 12) |
| `LyricsOrigin` | `ContributorRole` `Lyricist` | as composition; `NotApplicable` → no lyricist contributor. When composition and lyrics resolve to the **same contributor** (both AI, or both the creator with the same `AiContribution`), one contributor with `ComposerLyricist` instead of two entries | verified (AVS 12); `ComposerAndOrLyricist` not used (**to verify** whether AVS 12 carries it) |
| `VocalsOrigin` | `ContributorRole` `Vocalist` | as composition; `NotApplicable` → no vocal contributor (an instrumental). The more specific `LeadVocalist` / `BackgroundVocalist` aren't used: SynthCrate records one vocals part | verified (AVS 12) |
| `InstrumentationOrigin` | `ContributorRole` `Musician` | as composition; `NotApplicable` → no instrument contributor. No `InstrumentType` (deprecated), so no instrument detail | verified (AVS 12) |
| `PostProductionOrigin` | `ContributorRole` `MixingEngineer` and `MasteringEngineer` | as composition (both roles) | verified (AVS 12) |
| `…ToolName` (per part) | that part's `GenerativeAI` contributor's `DisplayCredits` | The tool name, with version where known, as one `DisplayCredits` entry. | **proposal, to confirm with a recipient** (DX1) |
| Generator (`GeneratorId` / `OtherGeneratorName`) | the `GenerativeAI` contributor's `DisplayCredits` | The generator name, with `GeneratorVersion` when present ("Suno v5"), on every `GenerativeAI` contributor whose part has no tool of its own. A special contributor has no Party or PartyName, so `DisplayCredits` is the only free-text home. | **proposal, to confirm with a recipient** (DX1) |
| `GeneratorVersion` | inside the generator's `DisplayCredits` text | No element of its own; written after the name. | **proposal, to confirm with a recipient** (DX1) |
| `GeneratorPlan`, `DownloadChannel` (AS3) | none | Not public (PV7) and not exported. They exist for SynthCrate's own rights checks (AS10, Legal). | decided (PV7) |
| `AiClassification` (Fully AI / AI-assisted, AS1) | none | Not exported: a SynthCrate facet. **It is not `ContainsAI`.** Human-written lyrics sung by AI are Fully AI here (PV4) but `Partly` in ERN, because a person is a contributor. | decided |
| `DisclosureText` | none found | Not exported. | **to verify** (a free-text note element may exist) |
| Attestation (version, at, by) | none | Not exported. | decided |

## Mapping: ERN 4.3.2 → SynthCrate (import)

| ERN | SynthCrate | Rule |
|---|---|---|
| `ContainsAI` = `None` | refused | PD38: SynthCrate only accepts music made with generative AI. |
| `ContainsAI` = `All` | every part present in the contributors → `AiGenerated` | Parts with no contributor of their role → `NotApplicable`. Lyrics and vocals must still pass PV2. |
| `ContainsAI` = `Partly` | per role, from each contributor's `AiContribution` | `GenerativeAI` contributor → `AiGenerated`; human with `Partly` → `AiAssisted`; human with `None` → `Human`. Both an AI and a human contributor on one role → `AiAssisted`. |
| no `ContainsAI` | the creator declares by hand | No default: the form starts empty, as on a first save. YouTube reads a missing value as its own "unknown" (below); SynthCrate doesn't. |
| `ComposerLyricist` | composition and lyrics, the same origin for both | as the two roles separately |
| `GenerativeAI` contributor's `DisplayCredits` | the generator or tool name, as text for the creator to confirm | not matched to a known generator automatically |
| missing generator, plan, channel, version | the creator completes them | They are required on save; an import doesn't invent them. |

The role names are confirmed in AVS 12 (v1.1). A special contributor carries no name, only `DisplayCredits`; where the
generator and tool names go stays a proposal until a recipient's ingestion guide confirms it.

## YouTube's "unknown" (v1.1)

YouTube needs ERN 4.3.2 or later, and its DDEX designations are Fully / Partly / No Gen AI, the same three values as
`ContainsAI`. "Unknown" exists only in YouTube's own CSV `contains_ai` column, and YouTube reads a DDEX delivery with no
value as unknown. So it is **YouTube's, not DDEX's**. SynthCrate never sends it: a declaration is required to publish,
so every export has `ContainsAI`. On import, a missing `ContainsAI` already means "the creator declares by hand".

## The per-role export is SynthCrate's rule (v1.1)

ERN has no per-area element; mapping the five parts to contributor roles is **SynthCrate's rule**, not a DDEX one.
Benchmark: Spotify's "AI credits" (lyrics, vocals, instrumentals, production) match SynthCrate's five parts
(composition and lyrics as two, vocals, instrumentation, post-production).

## Later standards (v1.1)

AVS 12 adds no AI-related `ContributorRole`, and no per-area or per-tool element was found. Spotify follows the DDEX
disclosure; Apple Music's Transparency Tags are its own scheme. **No v2 trigger found; recheck at the next AVS edition.**

## Open, for Desktop

1. ~~Confirm the `ContributorRole` values for the five areas~~: confirmed (AVS 12, v1.1). Still **to verify**: whether
   AVS 12 carries `ComposerAndOrLyricist` (the knowledge base says so; the AVS page read was cut off).
2. Whether a `GenerativeAI` contributor can carry a name: it can't (no Party, no PartyName). **To confirm with a
   recipient's ingestion guide**: the `DisplayCredits` proposal for generator and tool names (DX1).
3. ~~YouTube's "unknown" value~~: YouTube's own CSV value, never sent (v1.1).
4. ~~A later DDEX standard~~: none found in AVS 12; recheck at the next AVS edition.
