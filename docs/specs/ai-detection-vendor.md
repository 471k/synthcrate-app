# AI-detection vendor at ingestion (F10)

**Owner:** Phi · **Status:** built (SH Labs), 2026-11-28 — `overnight-prompt-ai-detection-2026-11-28.md`, run report `docs/claude/run-report-ai-detection-2026-11-28.md`. F10 is closed: SH Labs now, SoundPatrol later (`docs/specs/ai-detection-soundpatrol.md`). The sections below are kept as the history of the question.

## Question
Should uploads go through an AI-music detector, which one, and what would SynthCrate do with the result?

## Context
SynthCrate is a catalogue *for* AI-generated music. Detection is therefore not for banning AI; it is for **checking
creators' declarations** (P2 provenance) and spotting fraud patterns.

Peers use vendors:
- Beatport works with Beatdapp, which it expanded to AI detection
  ([Beatportal](https://www.beatportal.com/articles/1571333-beatport-expands-beatdapp-partnership-to-detect-ai-generated-music));
- Traxsource is reported to use SH Labs and SoundPatrol (secondary source);
- Deezer tags fully AI tracks and plans to commercialise its own detector
  ([TechRepublic](https://www.techrepublic.com/article/news-deezer-ai-music/)).

## What this run built instead
Nothing that detects:
- creators declare the generator, vocals mode and human editing, and accept a versioned attestation before
  publishing (P2);
- `AiClassification` exists, nullable and never computed (F15, design choice D11d);
- a "missing or false AI disclosure" moderation ground exists for reports (P5).

## Uses, if adopted
1. **Declaration check:** a creator who declares "human vocals" on a track a detector scores as fully synthetic
   raises a moderation flag for review. No automatic action.
2. **Fraud signal:** detector output joined with play-fraud signals (P4) to spot farms of generated filler.
3. **Not** a publishing gate (AD6: detection never gates, removes, demotes or ranks anything).
4. **Shown publicly (decision AD2, Phi, 2026-11-28),** as an "AI involvement" percentage (the share of analysed
   10-second windows scoring as AI, AD5) on the track page only, with the verdict, likely generator and stem scores.
   This replaces the earlier "not shown publicly as a verdict" position. Mitigations: below a confidence floor the page
   says "Inconclusive" with no number; the scan date and detector are shown with "It can be wrong" and a Help link;
   creators can ask for a review; admins can hide a public score (audited, reversible); results never reach JSON-LD,
   meta descriptions, the crawler shell or catalog cards (O3). No peer shows a public number (Traxsource shows labels):
   a deliberate divergence.

## Options
- **Vendor API** (Beatdapp, SH Labs, SoundPatrol, Deezer when available): fastest; per-track cost; audio leaves the
  platform (Legal review of terms); results are not explainable to a creator disputing them.
- **Open-source classifier in the audio worker:** no data sharing; accuracy unknown on new generators; maintenance
  burden.
- **None:** rely on declarations, reports and moderation (today's state).

## Recommendation
Keep declarations plus moderation for launch. Pilot one vendor on a sample (accuracy across Suno, Udio, ElevenMusic
and Mureka outputs; cost per track; data terms) before committing, and wire any result in only as a moderation flag.
