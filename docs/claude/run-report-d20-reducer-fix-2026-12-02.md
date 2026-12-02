# Run report: CSP report reducer fix, then merge PR #41 (D23, 2026-12-02)

Prompt: `claude-shared\handoffs\desktop-prompt-d20-reducer-fix-2026-12-02.md` (decision PD37). Run by Claude Code,
fully autonomous. Branch `feat/csp-report-only` (was `7781eee`). `main` was `12acbb0` and hadn't moved, so there was
no main merge. GitHub go-ahead: push this branch and merge PR #41 when all 8 required checks are green.

## What was built

`SynthCrate.Application/Security/CspReports/RecordCspReportCommand.cs` (`CspReportReducer`):

- `DocumentPath` uses `uri.AbsolutePath` only when the value parses as an absolute URI **and** its scheme is `http` or
  `https`. Any other value falls back to the trimmed raw value, which is then cut at `?`/`#` and cleaned as before.
- `BlockedOrigin` returns `other` when the value parses with scheme `file` but doesn't start with `file:`
  (case-insensitive). That's a relative value that Linux parses as `file://`. A real `file:` URL still returns `file`.

Why: on Linux (CI and production), `Uri.TryCreate("/creator/tracks?x=1", UriKind.Absolute, ...)` succeeds as a
`file://` URI. `AbsolutePath` then percent-escapes the query and control characters (`/creator/tracks%3Fx=1`,
`/a%0D%0Ab`), so the CSP5 reduction rule wasn't met. On Windows the parse fails, which is why the tests passed locally.

## Tests

`tests/SynthCrate.UnitTests/Security/CspReportReducerTests.cs`. The two tests that failed on Linux are unchanged. Four
tests were added, and the class comment now says every case must hold on both OSes:
`DocumentPath_RelativeValue_IsCutAtQueryOnAnyOs`, `DocumentPath_NonWebScheme_FallsBackToRawValue`,
`BlockedOrigin_RelativeValue_IsOther`, `BlockedOrigin_FileUrl_IsFile`.

| Suite (local, Windows) | Result |
|---|---|
| Build (Release) | 0 errors |
| `dotnet format --verify-no-changes` | clean |
| Unit | 1984 passed |
| Integration (Testcontainers) | 434 passed |
| `tsc -b` / lint | clean / 0 errors, 7 warnings (already there) |
| Vitest | 1507 passed (149 files) |
| Playwright (chromium-light + chromium-dark) | 188 passed |

Linux is proven only by CI's Backend job on #41. No local Linux run was done.

## Deviations

None from the prompt. The repo records were updated alongside the fix: a PD37 row in the `architecture.md` Decisions
Log, and update notes in `run-report-csp-report-only-2026-12-01.md` and `run-report-merge-d18-d20-2026-12-01.md`.

## Open decisions

None new. D21 (CSP enforcement) was blocked only on #41.

## Help surfaces

No Help change (no user-visible change).

## Known gaps

- `DocumentPath` for a non-web absolute URL (for example `file:///etc/passwd?x`) now keeps the scheme in the stored
  path (`file:///etc/passwd`), as PD37 specifies. Browsers send `http(s)` document URLs, so this only matters for
  hand-made reports.

## Local verify commands

```bash
git checkout main && git pull --ff-only
dotnet build SynthCrate.slnx -c Release
dotnet test tests/SynthCrate.UnitTests -c Release --no-build --filter "FullyQualifiedName~CspReportReducerTests"
```
