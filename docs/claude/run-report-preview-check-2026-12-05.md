# Run report: local check of the signed-link email preview (D42, 2026-12-05)

Prompt: `docs/claude/overnight-prompt-preview-check-2026-12-05.md` (Desktop's D42; PD73 (a) in §0). Run by Claude Code on
2026-12-05 from about 01:30 to 01:50 (Europe/Paris), autonomously. **No GitHub go-ahead**: nothing pushed, no PR. These
records sit on the local branch `docs/preview-check-2026-12-05`.

**Scope:** observe and report. No app code, test, config or Help change. This closes the modal check owed since D32.

**Result: every §3 item passed (12 of 12 checks).** There are no findings, so no Decisions Log row.

## 0. Live state and housekeeping

- Every line matched: clean tree; `main` = `origin/main` = `bb169c6` after `git fetch --prune`; no open PRs;
  `fix/notification-iframe-test-2026-12-04` listed by `git branch --merged main`; `.env` has one non-empty
  `NOTIFICATION_PREVIEW_LINK_KEY=` line (counted, never printed).
- **PD73:** `git branch -d fix/notification-iframe-test-2026-12-04` → "Deleted branch … (was 82817de)". No refusal.
- **`claude-shared\log.md` back to LF:**

  | | Lines | Bytes | CR bytes |
  |---|---|---|---|
  | Before | 261 | 67888 | 255 (lines 1–255; lines 256–261 were LF) |
  | After | 261 | 67633 | 0 |

  - Bytes dropped by 255, exactly the CRs counted. No text changed: the file with CRLF → LF equals the original with its
    CRs removed (checked byte for byte).
  - **The cause was D41's close-out.** A Python edit script rewrote `log.md` (and the handoff) through a text-mode
    `open(p, "w")`. On Windows that writes every `\n` as `\r\n`. Appends now use a plain `>>`.
  - `handoff-2026-11-30.md` had the same cause (LF before D41, all CRLF after), so it was restored to LF too: 685 lines,
    685 CRs removed, 50010 → 49325 bytes. This goes beyond the prompt's wording; see Deviations.
  - Note: in Git Bash, `grep -c $'\r'` reports 0 even on the CRLF file (it strips CRs), so the counts above come from a
    byte-level Python count. `grep` agrees with 0 after the conversion.

## 2. The data (local database only, through the API)

The demo creator ("Cato Demo") has one track: "EF10 check track" (`dbffeda7-f1a3-4b37-9737-6ef214b39fe0`, release
`b8e0556a-…`).

| Step | Call (dev role) | Result |
|---|---|---|
| Before | `GET /api/v1/creator/tracks/{id}` (creator) | `Published`, `publishedAt` 2026-12-02T13:05:00.150351Z; release `Published`; no notices, no notifications |
| Decision | `POST /api/v1/platform/moderation/decisions` (admin): `Hide`, ground `Other`, `countsAsStrike: false`, facts "D42 local preview check" | 201, decision `41b9bf86-c483-44ca-b7d6-a52ede007b03`, `previousStatus: Published`; track `Hidden` |
| Appeal | `POST /api/v1/creator/moderation/{decisionId}/appeal` (creator) | 200, appeal `4993791c-4237-4099-8ee1-7892cbb1df99`, `Pending` |
| Uphold | `POST /api/v1/platform/moderation/appeals/{id}/decide` (admin), `upheld: true` | 200, `Upheld`; track back to `Published` |
| After (and again at the end) | `GET /api/v1/creator/tracks/{id}` | `Published`, same `publishedAt`; release `Published`. **Matches the before state** |

Four notification rows were written for the creator, each as an `InApp` + `Email` pair:

| Id | Channel | Subject | `IsSuccess` |
|---|---|---|---|
| `ee4946b7-2c65-4d09-b95c-e5813615402c` | Email | A moderation decision about your track "EF10 check track" | false (no local mail sender, as expected) |
| `b2f7a3e3-4d44-4545-9aa5-c5cf86182889` | InApp | same | true |
| `3a60c85c-ab89-4840-91e0-4dbd1d5dee13` | Email | Your appeal was upheld | false |
| `4e40436e-4ef9-447e-a101-615e6ed68ffb` | InApp | same | true |

The decision, the appeal and the four rows stay in the local database.

## 3. The check

- Driven by a Playwright script under `.claude/skills/run-synthcrate-app/.run/` (not committed), signed in as the demo
  creator (dev auto sign-in), at 1280 px and 360 px.
- The other-user and expiry steps used dev tokens from Node.
- Tokens stayed in memory, and only statuses, header values and counts were printed.

| # | Check | Result |
|---|---|---|
| 1 | Notifications page lists the two `Email` rows | **pass**: 4 rows, 2 Email |
| 1 | Open the decision email | **pass**. "Loading the email…" appeared first (seen by a DOM observer), then `iframe[title="Email preview"]` with `src` = `/api/v1/notifications/ee4946b7-…/preview?t=<token>`, no `srcdoc`, sandbox `allow-top-navigation-by-user-activation`, and **no** "Showing a simplified preview." line. `preview-link` 200 |
| 1 | The appeal email too | **pass**: link frame, document 200, no fallback line |
| 2 | Styled, not raw tags (1280 and 360) | **pass**: 4 paragraphs, bold "Ground:" and "Facts:", no raw tags, 0 scripts in the document; frame 310×480 px at 360 |
| 3 | Preview document response | **pass**: 200; `text/html; charset=utf-8`; `Content-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; img-src https: data:; base-uri 'none'; form-action 'none'; frame-ancestors 'self'` (= `PreviewContentSecurityPolicy`); `X-Content-Type-Options: nosniff`; `Cache-Control: no-store`; `Referrer-Policy: no-referrer` |
| 4 | Single use | **pass**: the same link again, from the page with no Bearer header and no cookies → **401**. Reopening the email made a new link, document 200 |
| 5 | Expiry | **pass**: new link 200 (`expiresAt` about 60 s ahead); after 65 s → **401** |
| 6 | Not logged | **pass**: 5 tokens used; 0 hits in `.run/api.log` and 0 in `.run/vite.log`, for the full token and for its first 16 characters |
| 7 | Another user | **pass**: the demo Listener `POST …/ee4946b7-…/preview-link` → **404**; Admin → **404** (as `NotificationReadRule` says on `bb169c6`) |
| 8 | Console, page and frame | **pass**: no CSP violation and no error. The one console line is the 401 resource error from item 4's deliberate re-request |
| 9 | Non-email row | **pass**: the in-app ("Platform") row opens with no iframe and its plain-text body (no SMS rows exist locally) |

**Harness note.** The first run reported item 8 as failed: four `SecurityError: … localStorage … sandboxed` page errors.
They came from the script's own Playwright init script, which Playwright injects into every frame, including the
sandboxed preview frame. The app wasn't the source (the preview document has 0 scripts). Limiting the init script to
the top frame removed them, and the rerun passed 12 of 12. Both runs agreed on every other item.

**Screenshots** (in `.claude/skills/run-synthcrate-app/.run/`, gitignored, not committed): `d42-notifications-1280.png`,
`d42-notifications-360.png`, `d42-decision-email-1280.png`, `d42-decision-email-360.png`, `d42-appeal-email-1280.png`,
`d42-inapp-1280.png`.

Then `stop.sh`: API (5078) and Vite (5099) stopped; the MySQL and Redis containers keep running.

## Findings

None. Every §3 item behaved as EP1–EP5, PD49 and PD53 specify.

**Observations (not defects, no Decisions Log row):**
- The moderation email HTML sets no font, so the frame renders in the browser's default serif. Most mail clients do
  the same. This is about the email template, not the preview; for Desktop to judge.
- The ground and redress sentences still carry `[PLACEHOLDER: Legal wording pending]` (known; waits for Legal).
- An admin can't preview a creator's email (404). This matches today's `NotificationReadRule`, which gives an admin
  only `RecipientType.Admin` rows, so it isn't a finding.

## Deviations

- `claude-shared\handoffs\handoff-2026-11-30.md` was converted back to LF along with `log.md`. The prompt named only
  the log, but the handoff was damaged by the same D41 script. The conversion is line-ending only (685 lines, 685 CRs
  removed, no text changed).
- Item 7 and item 5 used dev tokens from Node rather than the browser; the prompt allowed the app's API.

## Help surfaces

No Help change (observation only; no user surface changed).

## Known gaps

- The local dev server sends no CSP for the app page, so `frame-src 'self'` (PD53) isn't exercised here. It stays
  covered by `pnpm test:csp` (nginx).
- No SMS row exists locally; item 9 used the in-app row.
- Mail sending isn't configured locally, so the Email rows say "Failed"; the preview doesn't depend on it.

## Local verify

```bash
bash .claude/skills/run-synthcrate-app/start.sh > .claude/skills/run-synthcrate-app/.run/start.log 2>&1 < /dev/null
# then, signed in as the demo creator: open /notifications, open an Email row, and check the frame is "Email preview"
# with a /preview?t= src and no "Showing a simplified preview." line
curl -s -X POST http://localhost:5099/api/v1/dev/sign-in -H 'Content-Type: application/json' -d '{"role":"listener"}'   # then POST …/preview-link for a creator's email id → 404
bash .claude/skills/run-synthcrate-app/stop.sh
```
