# Backlog entry: admin support access ("view as" / impersonation) (2026-11-27)

**Requester:** Phi · **Origin:** decisions form 2026-11-27, "confirm removal, write a backlog spec to rebuild it before public launch" · **Type:** specification only. **Nothing here is built, and it must not be built blind** (auth and authorization item; open questions below need a human).
**Assumed tenancy model:** global catalog + ownership guards (Decisions Log, 2026-11-24). No tenant claim exists.
**Verified against live source** (`chore/extraction`, HEAD `686d527`, 2026-11-27) with `git grep -i impersonat`.

## 1. Current state (verified)

- The backend has no impersonation code: no token issuing, no allow-list, no middleware gate (removed with the studio features, Decisions Log 2026-11-25).
- **Dead remnants remain in the frontend** that the extraction's dead-code pass missed: `frontend/src/features/platform/platform.types.ts` (`ImpersonationTokenResponse`, `ImpersonationSessionResponse`, `ImpersonationSessionPageResponse`) and test fixtures that still build `auth.impersonation` and `ui.impersonationScopeError` / `impersonationSessionExpired` / `studioSuspended`. They call no endpoint. Remove them in the pre-run cleanup, then add the new shapes only when this spec is approved.
- Existing building blocks: `AuditLogEntry` (`ActorUserId`, `ActorRole`, `Action`, `TargetType`, `TargetId`, PII-scrubbed `Metadata`, non-tenant) with `AuditLogBehavior`; policy `AdminOnly` (`RequireRole("admin")`); rate limiting; `NotificationService`.

## 2. Why before public launch (benchmark, searched 2026-11-27)

Admin back-offices commonly offer "act as user" with guardrails: a reason and case id, scope limited to the user and task, auto-expiry, an immutable audit log and separated duties ([AppMaster](https://appmaster.io/blog/secure-admin-impersonation-guardrails)); only some admins hold the right, protected accounts (other admins) can't be impersonated, and the impersonated user is notified ([Ory](https://www.ory.com/docs/guides/user-impersonation)). A bare "log in as user" button without consent is a SOC 2 and GDPR exposure ([Ory](https://www.ory.com/blog/identity-level-impersonation)). **Deliberate divergence from the template:** the template's version served studio support; here the main uses are support ("why can't I upload?") and moderation of creators, so the first build is **read-only**.

## 3. Target behaviour

**Phase A, read-only "view as" (recommended first build).**
1. `POST /api/v1/platform/support-sessions` (`AdminOnly`): body `{ targetUserId, reason, caseRef }`. Validator: reason 10-500 chars, `caseRef` required, target must exist, target role must not be `admin`, admin cannot target themselves.
2. Returns a short-lived token (15 minutes, no refresh) carrying `sub` = target, `act` = admin id, `scope` = `read`. Authorization handlers treat `scope=read` as: every non-GET request returns 403. No write ever executes under it.
3. Every request under the token is audit-logged (`Action` = `support.view`, `TargetType` = route group, metadata whitelist only: method, route template, status) via the existing `AuditLogBehavior` path; start and end are `support.session.start` / `support.session.end`.
4. The target user gets an in-app notification and an email through `NotificationService` ("support viewed your account, case `<ref>`"), without the admin's personal details.
5. Frontend: the admin's own token is kept separately from the support token; a persistent, non-dismissable banner shows who is being viewed, time left and an End button; expiry returns to the admin session.
6. Admin screen: session list filterable by admin, target and date (`DataTable`).

**Phase B, write-capable impersonation (only if Phase A proves insufficient).** Separate decision. Adds explicit per-session scopes, a second-person approval or a user consent flag, and a hard deny list (account deletion, email/password change, payout or payment settings, takedown appeals).

## 4. Do not touch

Dormant Billing/Payments modules and their studio keys; `OwnershipGuard` behaviour (support tokens must not widen it: a read-scoped token acts as the target for reads only); `AuditLogEntry`'s schema (reuse, don't alter; if a column is needed, flag it).

## 5. Do not build blind (open questions for Phi / Legal)

1. **Consent model.** Is notification after the fact enough, or does the creator opt in at sign-up (Terms)? **Legal** (GDPR lawful basis, retention of support logs).
2. **Who may use it.** Only `admin`, or a new narrower `support` role? Adding a role touches the role ladder and Help.
3. **Four-eyes.** Require a second admin for Phase B?
4. **Retention** of `support.*` audit rows (Legal L1).
5. **Takedown conflicts.** May an admin view a creator who is the subject of an open takedown, and is that logged differently?

## 6. Tests (when built)

- Unit: validator rejects short reason, missing case, admin target, self target; token carries `act`; read scope denies every non-GET.
- Integration (real database): another role gets 403/404 on the endpoint; admin gets a token; under the token a write returns 403 and nothing changes; each request writes an audit row; session expiry returns 401; the target receives the notification.
- Frontend: loading, error and empty states of the session list; banner shown, End returns to the admin session; token separation.

## 7. Help sync (when built)

`frontend/src/features/help/helpContent.ts`: add article id `support-access` to the Account group ("What happens when support views your account"); one FAQ. `frontend/public/user-manual/index.html`: regenerate from the same content (anchor `support-access`). Tour: none needed for listeners and creators; add one `adminTour` step for the session list. Admin-only screens still get the admin tour step.

## 8. Constraints for the eventual prompt

No new packages without flagging; no `useEffect` for data fetching; strict TypeScript, no `any`; explicit C# types; MediatR + FluentValidation, no logic in endpoints; every endpoint `.RequireAuthorization()` with `AdminOnly`; never log PII (audit metadata whitelist); Serilog structured logs only; tests ship with the change.
