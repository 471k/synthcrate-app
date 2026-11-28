# Repeat offenders and automatic suspension (F14)

**Owner:** Legal · **Status:** signals built, thresholds unset, no automatic action (risk-areas P5, 2026-11-28)

## Question
When does a pattern of upheld moderation decisions (or of unfounded reports) lead to a warning, a suspension, or
loss of the ability to report? Is any of it automatic?

## What exists
- Each decision can count as a strike (`CountsAsStrike`).
- `Moderation:RepeatOffender:WindowDays` and `:ThresholdStrikes` raise one open `RepeatOffenderThreshold` flag per
  creator when reached. **Unset: off.**
- `Moderation:ReporterAbuse:WindowDays` and `:ThresholdDismissed` raise a `ReporterAbuse` flag per reporter account
  or anonymous device hash. **Unset: off.**
- `Moderation:AutoSuspend` is a documented `false`. **No code suspends anyone automatically.** Suspension is always an
  admin decision, with a frozen statement of reasons and an appeal.
- Upheld appeals restore exactly; a reversed decision should not count as a strike. That rule is to confirm; today
  the count includes decisions later reversed.

## DSA reference (Legal decides applicability)
- Article 23 requires suspending, for a reasonable period and after a prior warning, users who frequently provide
  manifestly illegal content, and suspending the processing of notices from people who frequently submit manifestly
  unfounded ones ([Conventus](https://conventuslaw.com/?p=113214)).
- Decisions must come with a statement of reasons (Art. 17), which is built.
- Micro and small enterprises are exempt from some online-platform duties (Art. 19).

## Decisions needed
1. Strike window and threshold; which grounds count (e.g. rights infringement and impersonation, not spam).
2. Whether a warning must precede suspension, and its wording (F2).
3. Suspension length (fixed period vs until review) and reinstatement.
4. Whether reversed decisions are excluded from strike counts (recommended: yes).
5. Reporter-side: threshold for "manifestly unfounded", and what happens: deprioritise, then pause their reports for a
   period.

## Recommendation
Keep humans in the loop: thresholds raise queue flags, and an admin issues the warning or suspension with a statement
of reasons. Implement strike exclusion for reversed decisions before setting any threshold. Revisit automation only
with Legal sign-off and data on false positives.
