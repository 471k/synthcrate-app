# AI detection score on catalog cards and in structured data (spec only, O3)

**Owner:** Phi · **Status:** not built — spec from `overnight-prompt-ai-detection-2026-11-28.md` §6

## Question
Should the AI involvement percentage appear beyond the track page: on catalog cards (charts, genre, release, creator
lists), in JSON-LD, in meta descriptions or in the crawler shell?

## What the AI detection run did
Track page only. `PublicTrackResponse.AiDetection` feeds the track page panel; `SeoPayloadBuilder`, `JsonLd`, the crawler
shell, embeds and every list payload are unchanged.

## Trade-offs
- **Search snippets lag corrections.** A meta description or JSON-LD value is cached by search engines for days or
  weeks. When an admin hides a disputed score, or a rescan changes it, the old number keeps showing in results.
- **schema.org has no property for it.** `MusicRecording` has nothing for detector output; a custom property would be
  ignored by search engines and could read as a claim of fact.
- **Cards amplify errors.** A wrong number on a chart row reaches far more people than one on a track page, with no room
  for the "It can be wrong" line or the Help link.
- **Peers:** no peer shows a public number anywhere (Traxsource shows labels and removes fully AI tracks; Deezer tags).

## Options
1. Keep it on the track page only (today).
2. A small label on cards (e.g. "Scored" / "Inconclusive") without the number, linking to the track page.
3. The number on cards too.

## Recommendation
Option 1 until the score's accuracy on this catalog is measured (see the SoundPatrol pilot). If cards need a signal,
Option 2. Never in structured data or meta descriptions.
