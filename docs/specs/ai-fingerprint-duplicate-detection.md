# Near-duplicate audio detection (F9)

**Owner:** Phi · **Status:** not built (risk-areas run, 2026-11-28)

## Question
Should SynthCrate detect near-identical uploads (re-encodes, trims, small edits) as well as byte-identical ones, and
with what?

## What this run built instead
SHA-256 of the stored original (`HashOriginalJob`, P3.2):
- identical bytes from the same creator are refused;
- identical bytes from another creator follow `Upload:DuplicateAcrossCreatorsAction` (default `FlagForReview`, a
  `DuplicateAudio` moderation flag).

A re-encode, a trim or a gain change produces a different hash and passes.

## Options
| Option | Catches | Cost and risk |
|---|---|---|
| Chromaprint fingerprints, compared in-house | Re-encodes and small edits of the same recording; built for identifying near-identical audio and duplicate files, trading precision and robustness for speed ([README](https://github.com/acoustid/chromaprint)) | Native library in the audio worker (F12). **Licence depends on the FFT backend: FFTW3 makes the binary GPL**, so choose the backend deliberately. Needs a similarity index (Hamming distance over fingerprint segments). |
| AcoustID web service | The same, plus matches against the public AcoustID database | **Free for non-commercial use only**; SynthCrate would need a commercial agreement. Sends fingerprints to a third party. |
| Commercial vendor (Audible Magic, Pex, BMAT…) | Re-encodes, plus matches against label catalogues (rights claims) | Per-track fees; contracts; strongest for rights-holder disputes. |
| Do nothing beyond SHA-256 | Exact copies only | Free; misses the common abuse of re-uploading a lightly edited copy. |

**What no fingerprint catches:** two different generations from the same prompt. They are different recordings.
That is a provenance and moderation question (F10, F15), not a duplicate one.

## Recommendation
Chromaprint in the audio worker once F12 is decided, with a non-GPL FFT backend (KissFFT or a platform FFT). Store
fingerprints and flag (never auto-reject) cross-creator matches above a tuned threshold, reusing the `DuplicateAudio`
flag. Revisit a commercial vendor only if rights claims (P5 reports) show catalogue matching is needed.

## Questions to settle first
Licence review of the chosen FFT backend; similarity threshold and its false-positive rate on a sample of real
uploads; whether a match blocks publishing or only flags.
