# Prompt: local check of the signed-link email preview (D42, 2026-12-05)

**Requester:** Phi · **Origin:** Desktop chat 2026-12-05 01:24, Phi picked "Email preview check"; PD73 (a) (form sheet
`2026-12-05a`, submission `1kfpi41tmi4ngt1ti7zi`, 01:21). The check has been owed since D32 (queue "Desktop owes": "Modal
check of the signed-link preview: owed the next time a local email notification exists"). Facts read by Desktop from `main`
(`bb169c6`) at 01:27. · **Mode:** fully autonomous, no user present. Never stop to ask; a STOP ends that part and is
reported.
**GitHub: no go-ahead in this run.** Nothing is pushed, no PR is opened, nothing is merged. Records are committed to a
local branch only (§4).
**Scope:** observe and report. **No app code, test, config or Help change.** A defect found here is written up (what,
where, how to reproduce, the suspected cause from live source) and Desktop specs the fix; don't fix it in this run.

## 0. Live-state check and housekeeping (STOP and report if a line differs)
```bash
git status --short                                              # empty (dirty → `chore: checkpoint before preview-check`, never a stash)
git fetch --prune origin
git rev-parse --short main; git rev-parse --short origin/main   # bb169c6 twice
gh pr list --state open --json number                           # []
git branch --merged main --list fix/notification-iframe-test-2026-12-04   # listed
git branch -d fix/notification-iframe-test-2026-12-04          # PD73: safe delete only; if it refuses, record it and go on (never -D)
grep -c '^NOTIFICATION_PREVIEW_LINK_KEY=.' .env                 # 1 (PD59 added it; never print the value). 0 → STOP: the check needs the key
```
**`claude-shared\log.md` line endings.** Since D41, lines 1–255 end in CRLF and the newer lines in LF (at 23:44 on
2026-12-04 the whole file was LF). Convert the file to LF in place without changing any text, then prove it:
`wc -l` unchanged, `grep -c $'\r'` → 0, and the byte count dropped by exactly the number of CRs counted before. Find which
of your tools wrote CRLF in D41 (likely a whole-file rewrite on append) and from now on append with a plain `>>` (LF) so
it doesn't recur. This conversion is the one permitted rewrite of the append-only log; add a log line saying so.

## 1. Decisions
Taken: EP1–EP5 and PD49 (a) signed single-use links (2026-12-03); PD53 (a) `frame-src 'self'`; PD59 (a) local preview
key; PD71 (a) (the iframe tests wait for the frame); PD73 (a) (§0). Open, not to be guessed: none. If the check shows a
behaviour that needs a product choice, record it as a question for Phi in the code report.

## 2. Make a real email notification locally (no SQL inserts)
Use the run skill: `bash .claude/skills/run-synthcrate-app/start.sh` (dev auto sign-in on; demo creator
`creator@synthcrate.test`, "Cato Demo"; switcher bottom left for Admin/Listener). Facts on `bb169c6`:
- Email `NotificationLog` rows come from `ModerationNotifier` (`Application/Moderation/ModerationServices.cs`): a
  decision other than `Dismiss` writes an `InApp` row **and** an `Email` row for the creator
  (`NotificationRecipientType.Artist`, `RecipientId` = the creator's artist id), even if the local mail send fails (the
  `Email` row then has `IsSuccess = false`). An appeal decision writes another pair ("Your appeal was upheld").
- The list is `GET /api/v1/notifications` (`ListenerAndAbove`, rows filtered by `NotificationReadRule`); the preview link
  is `POST /api/v1/notifications/{id}/preview-link` (`ListenerAndAbove`, rate limit `preview-link`); the link it returns is
  `/api/v1/notifications/{id}/preview?t=<token>`, served with `Content-Security-Policy` = `NotificationEndpoints.PreviewContentSecurityPolicy`,
  `X-Content-Type-Options: nosniff`, `Cache-Control: no-store`, `Referrer-Policy: no-referrer`.
Steps, all on the local database only, through the app's own UI or API:
1. As Admin, issue a moderation decision on one of the demo creator's seeded tracks (an action that is not `Dismiss`;
   pick one that doesn't count as a strike if the form offers that), with facts text "D42 local preview check".
2. As the demo creator, appeal it; as Admin, uphold the appeal, so the track is restored (`ModerationTargets.RestoreAsync`).
   Record the track's status before and after; they must match. If restore doesn't bring it back, record that as a
   finding and leave the local data as it is.

## 3. The check (record every result; screenshots under `.claude/skills/run-synthcrate-app/.run/`, gitignored)
Drive it with a short Playwright script kept under `.run/` (not committed), signed in as the demo creator, at 1280 px
and 360 px:
1. Notifications page lists the two `Email` rows from §2. Open the decision email: the modal shows **"Loading the
   email…"** first, then an iframe with `title="Email preview"` whose `src` starts with
   `/api/v1/notifications/<id>/preview?t=`, and **no** "Showing a simplified preview." line (that line means the
   fallback, i.e. the link path failed; record the `preview-link` response status if so).
2. The frame shows the email styled (paragraphs, bold "Ground:" / "Facts:"), not raw tags. Screenshot both widths.
3. Response of the preview document: the four headers above, exact values; status 200; `text/html; charset=utf-8`.
4. Single use: request the same link a second time (fetch from the page context, no Bearer header) → not 200; record the
   status. Then a fresh open of the same email in the modal works again (a new link).
5. Expiry: request a new link, wait 65 s, fetch it → not 200 (TTL 60 s, EP2); record the status.
6. Not logged: `grep -c` the API log (`.run/api.log`) and the Vite log for the token values you used → 0 hits each. Never
   print a token; compare by count only.
7. Another user: as the demo Listener, `POST …/<creator's email id>/preview-link` → 404 (never 403). As Admin → also
   404 on `bb169c6`: `NotificationReadRule` (`Application/Notifications/Queries/GetNotificationsQuery.cs:116-121`) gives
   an admin only `RecipientType.Admin` rows. Record both statuses; don't change the rule (a different result is a finding).
8. The browser console on the Notifications page and the frame: no CSP violation and no error (record any).
9. The SMS / in-app row (if listed) still opens without a frame.
Then `bash .claude/skills/run-synthcrate-app/stop.sh` (containers keep running).

## 4. Records (local branch, not pushed)
Branch `docs/preview-check-2026-12-05` from `main`. Run report `docs/claude/run-report-preview-check-2026-12-05.md`: each
§3 item with its result (pass / fail / status code), screenshots named (not committed), the §2 data created and the
track's status before/after, the log.md conversion counts, findings with suspected cause, "no Help change", local verify
commands. Copy this prompt to `docs/claude/overnight-prompt-preview-check-2026-12-05.md`. If §3 shows nothing new, no
Decisions Log row; if it shows a defect or a choice, add one row per finding ("D42-Fn …, open, Desktop to spec"). Commit
`docs(claude): record the signed-link preview check`, body `[skip-help-sync]`. **Don't push**; the next records PR carries
the branch (Desktop will name it).

## Do not touch
App code, tests, `docker-compose.yml`, nginx, CSP, `.env` (read only; never print a value), migrations, MSW; any branch but
the one deleted in §0 and the new docs branch; `chore/extraction`, `chore/codeql-and-local-redis`, commit `c2508a9` (the
repo is public); CD stays disabled; dormant modules (Billing and Subscriptions, PromoCodes, Referrals, payment plumbing)
stay off; another project's Vite and containers. No new packages (Playwright and Chromium are already installed). No
PII in logs or the report: no email addresses or tokens; ids are fine.

## Self-check
`git status` shows only the docs branch's commit; `git diff --stat main docs/preview-check-2026-12-05` lists only the two
`docs/claude/` files; the API and Vite are stopped; log.md is LF throughout; no token or address in any file you wrote.

## Close
`claude-shared\handoffs\code-report-preview-check-2026-12-05.md`: §0 results (branch delete, log.md counts), the §3 table,
findings, questions for Phi, the local branch name and commit, the README row verbatim; handoff refresh; log lines (LF).
