# Second AI-detection vendor: SoundPatrol (spec only)

**Owner:** Phi (Finance for cost) · **Status:** not built — spec from `overnight-prompt-ai-detection-2026-11-28.md` §6

## Question
Should SynthCrate add SoundPatrol beside SH Labs, and for what?

## Context
- SoundPatrol offers "Provenance" (detection across 16+ generators with model attribution) and a neural-fingerprint
  engine aimed at unlicensed use, covers and derivatives. It may therefore also serve F9 (near-duplicate detection,
  `ai-fingerprint-duplicate-detection.md`) and impersonation checks.
- No public API, pricing or data terms: sales-led. A contact is needed before any estimate.
- Traxsource runs SH Labs and SoundPatrol together (since 1 July 2026).

## What the AI detection run stubbed
The vendor-neutral port `IAiMusicDetector` (`SynthCrate.Domain/Interfaces`) with one adapter (SH Labs). Each scan row
stores its `Vendor`. A second adapter is a new class plus a registration choice; the dispatcher, quota and read models do
not change. The quota is per vendor plan, so a second vendor needs its own limits section.

## Options
1. **Second opinion on disputed scans only:** run SoundPatrol on `AiScanScoresHuman` flags and creator review requests.
   Low volume, low cost, most value per call.
2. **Consensus of both:** every scan goes to both; the public number shows only when they agree. Doubles cost and
   latency; needs a rule for disagreement.
3. **Replace SH Labs:** only if SoundPatrol is clearly better on SynthCrate's catalog and its terms are acceptable.

## Recommendation
Option 1 first: second opinion on `AiScanScoresHuman` and review requests. Pilot on a sample with known generators
(Suno, Udio, ElevenMusic, Mureka) to measure agreement before anything public depends on it.

## Generator-name mapping (O7)
Both vendors name generators in their own words ("Suno", "ElevenLabs Music", "Google Lyria 3", "Other AI"). To flag a
declared-vs-detected **generator** mismatch, map vendor names onto `AiGenerator` slugs (a small table, admin-editable,
with "unmapped" as a state). Not built: today the creator and admin views show the declared and detected generators side
by side, and no flag is raised. Owner Phi; pairs with `ai-classification-rule.md` (F15).
