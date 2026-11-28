# Bot challenge for anonymous writes (F13)

**Owner:** Phi · **Status:** honeypot and rate limits only (risk-areas P4–P5, 2026-11-28)

## Question
Do the anonymous write endpoints need a bot challenge (CAPTCHA or an invisible challenge), and which one?

## Anonymous writes today and their defences
| Endpoint | Defences in place |
|---|---|
| `POST /api/v1/reports` (P5) | Honeypot field (filled: 202, nothing stored); `report-create` rate limit (10 per hour per user, else per hashed client address); length caps; the target must be public; one row, no side effect; reporter-abuse signal (off until thresholds are set, F14) |
| `POST /api/v1/plays/start`, `/complete` (P4) | Off by default; HMAC tokens with expiry and single use; `plays` rate limit; server-side timing plausibility; fraud sweep with reason codes; counts decided later, not in the request |
| `POST /api/v1/public/traffic/beacon`, artist view counter (inherited) | `public-write` rate limit |

## Options
| Option | Privacy | Accessibility | Notes |
|---|---|---|---|
| Image or audio CAPTCHA (e.g. reCAPTCHA v2) | Sends visitor data to Google; consent questions in the EU | Poor; puzzles fail many disabled users | Not suitable for plays at all |
| Invisible risk-scoring (reCAPTCHA v3, hCaptcha passive) | Third-party scripts and scoring; consent likely needed | Better, with fallback challenges | Score thresholds to tune |
| Privacy-focused challenge (Cloudflare Turnstile, Friendly Captcha proof-of-work) | No tracking cookies (vendor claims to verify) | Mostly invisible; proof-of-work costs slow devices | Server-side verification call per submission |
| None beyond today's measures | Best | Best | Relies on rate limits and the sweep |

## Recommendation
None for plays: the token, sweep and rate-limit design is the defence, and a challenge per play is unacceptable UX.
For reports, add an invisible, privacy-focused challenge (Turnstile-class) **only if** report spam appears in
practice: watch dismissed-report volume and the reporter-abuse signal. Legal to confirm consent needs before any
third-party script.
