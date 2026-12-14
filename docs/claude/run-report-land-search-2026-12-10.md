# Run report: landing catalog search, nginx logs without IPs or queries (D54 Part A)

Prompt: `docs/claude/overnight-prompt-land-search-compact-filters-2026-12-10.md` (Desktop's D54, rev. 3), Part A. Run by
Claude Code on 2026-12-14 from about 17:05 (Europe/Paris); the file keeps the prompt's date. Decisions carried out:
PD120, PD121, PD124, PD125. No STOP.

This report is in the branch's records commit, so it is written before the pull request exists. The PR number, the
checks and the merge commit are in `claude-shared\handoffs\code-instructions-desktop-2026-12-10.md`.

**Live-state check.** A first start on 2026-12-14 stopped at §0.1: the prompt expects only Dependabot #56 and #63 open,
and #74 and #76 had been opened on 2026-12-12. Phi then said to run with both open. They are untouched. Everything else
in §0.1 matched (`main` `bc7adbe`, the branch at `7eb2447` and never pushed, 0 open code-scanning alerts).

## 1. What was built

| # | Change | Commit |
|---|---|---|
| A1 | `e2e/account-actions.spec.ts`: the axe check on the Account page and the action pages is one test per width (1280, 360) instead of one test for both. Same steps, assertions, order and labels; each test has its own `accountServer` and sign-in | `0a1d5a8` |
| A2 | `frontend/nginx.conf.template`: `map $request_uri $request_path`, `log_format path_only`, and at server level one `access_log … path_only` and one `error_log … crit`. New guard `scripts/__tests__/nginxAccessLog.test.ts` (8 tests). The preview location, its format and its test are unchanged | `99cb2f3` |
| A3 | Records: Decisions Log PD120, PD121, PD122, PD124, PD125; the `/api/v1/search` AllowAnonymous row; `backend.md`'s search privacy line, which still said nginx records query strings; a pointer at the top of D53 Part C's run report; the prompt copy; this report | this commit |

D53 Part C's eight commits (`10ff93c` to `7eb2447`) are landed as built. `run-report-catalog-search-2026-12-09.md`
describes them.

## 2. A1 durations

Each test alone, three times in each project, against the 30 s timeout:

| Test | chromium-light | chromium-dark |
|---|---|---|
| at 1280 | 22.8 s, 17.8 s, 20.5 s | 16.3 s, 14.9 s, 17.8 s |
| at 360 | 13.8 s, 16.0 s, 17.1 s | 14.0 s, 13.4 s, 16.5 s |

No run passed 24 s, so there is no `test.slow()`. The 22.8 s was the first run after Vite's cold start. In the full
suite: 17.0 s and 15.4 s in light, 17.0 s and 18.1 s in dark.

## 3. A2: the image's logging, replaced

`docker run --rm nginxinc/nginx-unprivileged:1.27-alpine cat /etc/nginx/nginx.conf`:

```nginx
error_log  /var/log/nginx/error.log notice;      # main level
log_format  main  '$remote_addr - $remote_user [$time_local] "$request" '
                  '$status $body_bytes_sent "$http_referer" '
                  '"$http_user_agent" "$http_x_forwarded_for"';
access_log  /var/log/nginx/access.log  main;     # http level
```

The server-level directives in our template replace both for every request the server handles. The main-level
`error_log … notice` still covers nginx's own start, stop and worker messages.

**`nginx -t`** passes on the rendered template (command in §7).

**Live check, 2026-12-14.** The API and frontend images were built from the branch and run on a throwaway Docker
network with their own empty MySQL 8.4 and Redis, not through `docker compose up`: the API migrates its database at
start, and the dev database should not get an unmerged branch's migration. The migration, `AddCatalogSearchIndexes`
included, applied cleanly there. Containers, network and images were removed afterwards. Every request also sent a
marked `User-Agent`, a `Referer` with a query and an `X-Forwarded-For` address.

```
[14/Dec/2026:16:24:00 +0000] "GET /search HTTP/1.1" 200 3432 0.000
[14/Dec/2026:16:24:00 +0000] "GET /api/v1/search HTTP/1.1" 200 242 0.048
[14/Dec/2026:16:24:00 +0000] "GET /api/v1/tracks HTTP/1.1" 404 79 0.087
[14/Dec/2026:16:24:00 +0000] "GET /discover HTTP/1.1" 200 3376 0.000
```

| Check | Result |
|---|---|
| `d54probe` (the query marker) anywhere in the container's output | 0 |
| The user-agent marker | 0 |
| Access lines holding an IPv4 address | 0 |
| API stopped, `/api/v1/tracks?genre=d54probe` | `"GET /api/v1/tracks HTTP/1.1" 504 167 60.018`, and 0 new lines in nginx's error output |
| Malformed requests carrying the marker (bad protocol version, garbage line, two `Host` headers, a 40 KB header, a bad escape, a 9 KB path) | 505, 400 or 414; path-only or empty access lines; 0 error lines; the marker 0 times |

The 404 on `/api/v1/tracks?genre=d54probe` is the API's answer to a genre that doesn't exist (the database was empty).
A stopped API container gave 504 (its name no longer answers) after nginx's default 60 s connect timeout, not 502.
**No line naming a client address or a request reached nginx's error output,** so there is no question for Phi here.

**Benchmark.** OWASP Logging Cheat Sheet, section "Data to exclude" (read 2026-12-14): access tokens, session ids and
"sensitive query parameter values" should not be recorded directly. It does not list search text, and it names the
user's IP address among the fields an application *may* record. Leaving the IP out is therefore this project's own,
stricter rule (CLAUDE.md rule 3), not OWASP's.

## 4. Help surfaces

No Help change for A1 to A3 (a test, server logs, docs). Search's own Help came with D53 Part C.

## 5. Suite on the branch (`99cb2f3`)

| Suite | D53 Part C (`7eb2447`) | Now |
|---|---|---|
| Unit | 2414 | 2414 |
| Integration | 672 | 672 |
| Vitest | 1897 | 1905 (+8) |
| Playwright | 326 | 328 (+2) |
| `test:csp` | 16 | 16 |
| Lint | 0 / 7, raw-palette ok | 0 / 7, raw-palette ok |
| Entry chunk | 299.7 KB | 299.7 KB of 325 KB |

Build 0 warnings, `dotnet format --verify-no-changes` and `tsc -b` clean. Every suite was green on its first run; PD65's
rerun was not needed.

## 6. Known gaps

- This covers the frontend container's nginx only. Whatever sits in front of it in production (an ingress or a CDN)
  writes its own access logs; its format has to be checked when that infrastructure exists.
- With `crit`, nginx no longer says why a gateway request failed (refused, timed out). That cost is accepted in PD125.

## 7. Verify locally

```bash
cd frontend
node node_modules/vitest/vitest.mjs run scripts/__tests__/nginx
PLAYWRIGHT_PORT=5098 node node_modules/@playwright/test/cli.js test e2e/account-actions.spec.ts -g "pass axe at"
docker run --rm -e BACKEND_HOST=127.0.0.1 -e BACKEND_PORT=8080 -e IS_STAGING= -e CSP_IMAGE_ORIGINS= -e CSP_UPLOAD_ORIGINS= \
  -v "$PWD/nginx.conf.template:/etc/nginx/templates/default.conf.template:ro" nginxinc/nginx-unprivileged:1.27-alpine \
  sh -c "/docker-entrypoint.d/20-envsubst-on-templates.sh >/dev/null; nginx -t"      # Git Bash: MSYS_NO_PATHCONV=1
```
