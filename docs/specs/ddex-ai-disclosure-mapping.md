# DDEX AI disclosure mapping for provenance v2 (D31 P5)

**Owner:** Desktop / Phi · **Status:** spec only, no code (D31, 2026-12-03). Nothing in SynthCrate reads or writes DDEX
today; this records how provenance v2 would map when an import or export is built. Anything not checked against the
DDEX data dictionary is marked **to verify**.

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

## Mapping: SynthCrate → ERN 4.3.2 (export)

| SynthCrate field | ERN 4.3.2 | Rule | Status |
|---|---|---|---|
| Recording as a whole (from the five parts) | `SoundRecording/ContainsAI` | `All` when every part other than `NotApplicable` is `AiGenerated` (no person contributed). `Partly` otherwise. `None` never occurs: PD38 needs one `AiGenerated` part. | verified elements; rule is SynthCrate's |
| Release | `Release/ContainsAI` | `All` when every track on the release is `All`, otherwise `Partly`. | verified element; rule is SynthCrate's |
| `CompositionOrigin` | contributor with a composer role | `AiGenerated` → a `GenerativeAI` special contributor with the composer role (`AiContribution` `All`). `AiAssisted` → the creator with the composer role and `AiContribution` = `Partly`. `Human` → the creator, `AiContribution` = `None`. | elements verified; **role name to verify** (`Composer`?) |
| `LyricsOrigin` | contributor with a lyricist role | as composition; `NotApplicable` → no lyricist contributor | **role name to verify** (`Lyricist`?) |
| `VocalsOrigin` | contributor with a vocal performer role | as composition; `NotApplicable` → no vocal contributor (an instrumental) | **role name to verify** |
| `InstrumentationOrigin` | contributor with an instrument performer role | as composition; `NotApplicable` → no instrument contributor | **role name to verify** |
| `PostProductionOrigin` | contributors with mixing and mastering roles | as composition (both roles) | **role names to verify** (`MixingEngineer`, `MasteringEngineer`?) |
| `…ToolName` (per part) | none found | Could be the display name of that part's `GenerativeAI` contributor, if ERN allows a name on a special contributor. | **to verify** |
| Generator (`GeneratorId` / `OtherGeneratorName`) | none found | Same option as the tool names: the name of the `GenerativeAI` contributor for every part without its own tool. | **to verify** |
| `GeneratorVersion` | none found | No home found; not exported. | **to verify** |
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
| no `ContainsAI` | the creator declares by hand | No default: the form starts empty, as on a first save. |
| missing generator, plan, channel, version | the creator completes them | They are required on save; an import doesn't invent them. |

Composer, lyricist, performer and engineer role names, and how ERN names a special contributor, have to be confirmed in
the DDEX `ContributorRole` AVS before either direction is built.

## Open, for Desktop

1. Confirm the `ContributorRole` values for the five areas, and whether a `GenerativeAI` contributor can carry a
   name, which is where the generator and tool names would go.
2. YouTube's "unknown" value: the DDEX AVS read here has no `Unknown`. Check YouTube's help page and whether YouTube
   uses its own extension.
3. Whether a later DDEX "Generative AI Declaration" standard (reported by secondary sources as in development) adds
   per-area or per-tool fields. If it does, this mapping gets a v2.
