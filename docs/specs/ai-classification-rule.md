# Deriving "fully AI" vs "AI-assisted" (F15)

**Owner:** Phi / Legal · **Status:** column exists, nullable, never computed (D11d, risk-areas P2, 2026-11-28)

**Decided: AS1 (2026-12-03), implemented in D31** (`ProvenanceClassification.Classify`, PV4; the rest of this spec is kept as written).

## Question
Should SynthCrate label tracks as fully AI-generated or AI-assisted, and by what rule from the declared provenance?

## What creators declare today (P2)
- the generator (from an admin-maintained list, or "Other" with a name) and version;
- the vocals mode (instrumental, AI-generated, human, mixed);
- human editing flags (edited, arranged);
- optional free-text disclosure (not scanned, F4);
- acceptance of a versioned attestation (placeholder wording, F3).

The public page shows a plain sentence built from these, e.g. "Made with AI: Suno (v5). AI-generated vocals. Edited by
a person." `TrackProvenance.AiClassification` exists and stays null.

## Peer references
- **Beatport** bans fully AI-generated tracks and accepts tracks that are majority human-made
  ([Beatport support](https://support.beatport.com/hc/en-us/articles/52381231418004/);
  [DJ Mag](https://djmag.com/news/beatport-banning-fully-ai-generated-tracks)). Its test is human contribution, which
  SynthCrate's declarations only partly capture.
- **Traxsource** labels "human-made" and "AI-assisted" tracks via label declarations
  ([MusicTech](https://musictech.com/news/music/traxsource-labels-identify-human-made-and-ai-assisted-music/)).
- **Deezer** tags fully AI tracks using its own detection
  ([TechRepublic](https://www.techrepublic.com/article/news-deezer-ai-music/)).
- **Industry metadata:** DDEX is adding AI-contribution credits. An export would need a mapping from these fields.

## Candidate rule (for discussion)
- **Fully AI:** a generator produced the audio, the vocals are instrumental or AI-generated, and there is no human
  editing or arranging.
- **AI-assisted:** a generator was used, plus human vocals, human editing, or arranging.
- Anything else, or a missing declaration: no classification.

## Open points
Whether "edited" (e.g. trimming) is enough to leave "fully AI"; whether classification is shown publicly or used only
for filters and exports; how a disputed classification is corrected (moderation ground already exists); DDEX field
mapping.

## Recommendation
Compute the classification server-side from the declaration only when the rule is approved, show it as a filter facet
rather than a badge of quality, and keep the plain-language provenance sentence as the primary public signal.
