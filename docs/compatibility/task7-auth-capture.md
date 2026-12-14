# Task 7 — Authentication capture gate (draft)

**Baseline:** InvenTree 1.7.6 @ `0a803ef22a736a479439a73d4776ed26abb59924`.
**Status:** Task 7 backend implementation and all three review rounds verified by CI; owner directed integration of PR #7 into main. P1 acceptance/parity remains open.

## Scope and provenance

The existing 11 reviewed P0 fixtures and strict validator remain unchanged.
The new [workflow](../../.github/workflows/capture-task7-auth.yml) uses the
same isolated upstream installation and MFA default initialization as P0.
It runs fresh synthetic SQLite instances separately:

- HTTP: upstream DEBUG=true and default SameSite setting; record actual attributes.
- HTTPS: DEBUG=false, explicitly configured Secure/Lax, real TLS termination
  on loopback port 8443, trusted runner-local certificate, and fixed upstream
  loopback target. No TLS verification bypass or external traffic.

The source-audited routes are `/api/auth/v1/config`, `/api/auth/v1/auth/session`,
`/api/auth/v1/auth/login`, `/auth/`, `/api/user/me/?roles=true`, and
`/api/user/me/roles/` (see ADR-0004 and pinned upstream URLs/views).
The additional restricted Part OPTIONS probe is a permission contract, not
implementation of Task 8.

## Evidence to review

Each matrix job uploads only its own scrubbed candidate artifact. It records
status, JSON structure and known safe strings, response cookie attributes
(no cookie values), cookie-change booleans, role, method/path and request
field names. Unknown strings are redacted, non-JSON error/debug pages are not
retained, and non-allowlisted cookies are omitted. Thus these are **not yet
canonical fixtures**; any redacted value that matters to the contract requires
source audit and a reviewed recapture. No automatic promotion.

- Anonymous/config/auth-check/me/roles, real admin and restricted logins,
  authenticated session/combined user-me/roles/config; missing permission.
- Wrong password; missing/invalid/cross-session CSRF header and invalid Origin
  on unsafe logout; verify the original session survives rejected requests.
- Logout then replay the prior cookie; malformed cookie.
- TTL expiry separate from revoke: confirm an active persisted session row,
  set its expiry into the past on the disposable SQLite DB, retain row and
  send original cookie. This exercises persisted expiry, not an elapsed
  wall-clock wait or deletion.
- HTTP and HTTPS Set-Cookie attributes and rotation observations. Browser
  transport behavior and full cross-session cookie+header substitution
  remain required .NET tests; do not assume Django and the stricter P1 policy
  behave identically.

Review both matrix jobs, every artifact and its provenance; record exact
status/body/attributes, review divergences (especially unsupported MFA/SSO
flows), and only then design/register endpoints. The stricter session-bound
antiforgery and deny policy are mandatory even if upstream accepts a
cross-session pair. Any failure leaves the gate open.

## Backend groundwork and tests

The core actor/permission contracts use server-supplied identity and exact
resource/action/object grants, not client-supplied roles. No implicit
collection-to-object grant or superuser wildcard is assumed. Action vocabulary
is limited to view/add/change/delete until explicit domain authorization is
designed. The second implementation stage added the independent PostgreSQL
store added a separate auth migration: users, exact grants, and sessions
with SHA-256 digests of high-entropy session keys and session-bound CSRF tokens, nullable
actor for pre-login sessions, explicit expiry and revocation. Both login
rotation and logout use conditional atomic updates; rotation and successor
insert share one transaction. Session resolution and grant lookup exclude
inactive accounts. Lifetime is an explicit caller policy. The third stage registered the HTTP
adapter described below; there is still no production credential provisioning route.

Store tests use separate real PostgreSQL contexts, concurrent rotation,
cross-session cookie+header mismatch, expiry at a controlled time, revoke/replay,
digest-only persistence and disabled users. These do not replace the HTTP
contract tests. The migration snapshot was authored to match the EF model and
passed the existing pending-model-changes and repeatable migration tests in both profiles (run 49340394177).

[Initial CI run 49339236764](https://github.com/chung6a8m/MyInvenTree/actions/runs/49339236764)
confirmed both builds, 18/18 permission tests, 2/2 liveness, 3/3 database tests
PASS in each profile; anonymous HTTP RED expected 401 vs actual 404.
The first `AuthContractTests` test consumes the reviewed anonymous session
fixture, not a replay stub; its red state on the Task 6 host is intentional.
The P1 Debug/Release CI runs this test as a normal mandatory test (no skips
or ignored failures). Unit tests cover exact permission grants and anonymous,
unknown, malformed and object-scope denials. Full login, expiry, CSRF, durability and role HTTP tests have since been added; see the current adapter CI.

The original draft hold applied while implementation/security CI was incomplete.
The final integration decision and remaining acceptance work are recorded below.
Do not mark WF-01 or endpoint fixtures Verified from this stage.


## Reviewed capture and adapter decisions

Run [49339312299](https://github.com/chung6a8m/MyInvenTree/actions/runs/49339312299)
passed both HTTP and HTTPS, 30 cases each, with the pinned SHA in every case.
Downloaded archive digests checked against the run metadata:

- HTTP artifact 16782706683: SHA-256 0fb3209297e92e67f90f48b6e942c171c6d35ad30643a96673bad02bad1b539f
- HTTPS artifact 16784270622: SHA-256 15c580a48631e609813a6518f33d57dd16a76c91ec6b2749572e1e9737bea9b0

Observed: login 200; wrong password 400; anonymous, revoked, malformed and
persisted-expired session 401; logout 401; invalid/missing/cross-session CSRF
header and foreign Origin 403; restricted Part OPTIONS 403. HTTPS session
cookie is Secure, HttpOnly, Lax, path /, host-only; Max-Age 1209600 seconds.
The captured config advertises WebAuthn/MFA, and anonymous flows include
mfa_login_webauthn. The upstream password error message was observed; the
redacted code was source-audited in django-allauth 65.19.6 account/adapter.py
(username_password_mismatch). Capture candidates remain distinct from the 11
original reviewed fixtures. Redacted details require follow-up capture before
claiming exact parity.

The new HTTP adapter is wired after the capture gate, with the following
**proposed differences (not accepted divergences)**:

- Browser-only password flow: omit the unsupported WebAuthn login flow and
  advertise empty MFA/social capabilities; activity tracking is disabled.
  Tests explicitly remove only the unsupported flow when comparing the
  original anonymous/logout fixtures.
- Durable anonymous prelogin session (30 minutes) binds CSRF to the session.
  Authenticated session uses the observed 14-day TTL; both cookies rotate
  at login, share the expiry, are host-only/Lax and Secure on HTTPS. No
  separate year-long CSRF cookie. Explicitly configured loopback HTTP only.
- Unsafe requests require same origin/referer and a matching cookie/header
  bound to the persisted session. Return a generic 403 detail without
  reproducing upstream Django-specific CSRF reason strings.
- Passwords verified using ASP.NET Core Identity PasswordHasher; per-process
  IP rate limit 10 attempts/minute is defense in depth, not distributed
  account throttling. No account provisioning or public signup route yet.
- Roles and permissions are projected from actual explicit collection grants.
  No implicit superuser wildcard, object-to-collection elevation, synthetic
  upstream group memberships or 116 unimplemented model grants. Both roles and
  me deliberately project is_staff/is_superuser as false until those broad
  capabilities have actual enforcement; persisted legacy flags are unchanged.
  Combined me uses real identity and minimal profile, empty groups/tips. Full profile,
  ruleset/group projection and exact error payload parity remain open.
- No Part or bootstrap endpoint added in Task 7. Protected endpoints must
  explicitly RequirePermission(resource, action, optionalRouteKey) where
  domain authorization is needed. All mapped endpoints must explicitly declare
  anonymous, authenticated-only or resource authorization; unclassified mapped
  endpoints fail closed (401/403), even for a valid session.
- Non-loopback deployments require Authentication:PublicOrigin. Loopback HTTP
  also requires an actual loopback connection peer; a loopback Host or forwarded
  header alone is insufficient. Missing peer metadata fails closed. Reverse proxy
  deployment additionally needs explicit trusted forwarded-header handling; the adapter does not trust forwarded
  headers itself. HTTPS cookie flags are checked via TestServer request
  scheme; live .NET browser/TLS transport verification remains pending.

Store persistence CI [49340394177](https://github.com/chung6a8m/MyInvenTree/actions/runs/49340394177)
passed Debug and Release; HTTP RED remained until the adapter commit.
Do not mark the P1 gate Verified based solely on these implementation changes.
See the final integration decision below; no Task 8 implementation is included.

The fourth stage also tests the production permission policy against test-only
collection/object endpoints (401, 403 and allowed 204). No fake business route
is exposed by the production host. Login/session comparison consumes original
fixtures, normalizing only generated ID and authentication time. Roles compare
captured keys and actual grant values; exact upstream role projection is not
claimed.

## PR #7 security review hardening

The initial full adapter CI [49342682925](https://github.com/chung6a8m/MyInvenTree/actions/runs/49342682925) passed both profiles before this review. Three review findings are addressed in code: (1) unclassified mapped routes now deny even authenticated users, (2) the loopback HTTP exception requires a loopback connection peer and does not trust forwarding headers, and (3) the session GET endpoint has a per-process/per-IP budget of 60 requests/minute, enforced with the existing login limit before authentication/persistence access. Rejections are 429/no-store and issue no cookies or session rows. Regression assertions are in AuthContractTests. Round 1 verified: [49344480471](https://github.com/chung6a8m/MyInvenTree/actions/runs/49344480471) passed both profiles; [49344480528](https://github.com/chung6a8m/MyInvenTree/actions/runs/49344480528) passed HTTP/HTTPS capture and [49344480551](https://github.com/chung6a8m/MyInvenTree/actions/runs/49344480551) verified upstream at bc96e70.

The session GET limit mitigates anonymous row amplification but does not replace a global/distributed limit, a retention/cleanup policy, or operational capacity controls. Those and real browser/TLS verification remain open before production readiness. No capture fixture was modified and no compatibility exception is accepted by this review.

## PR #7 review round 2

Three additional findings at bc96e70:

- Capability projection: pinned [UserState.tsx](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/src/states/UserState.tsx#L152-L201) returns true for all role/model permission checks when is_superuser is true; [NavigationDrawer.tsx](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/src/components/nav/NavigationDrawer.tsx#L145-L157) exposes admin/system navigation for is_staff. The Task 7 backend intentionally has neither broad capability. Both DTOs now suppress the flags while retaining explicit grants and the database fields. The HTTP test seeds both stored flags true and checks projection plus actual 403 for missing grants. This is a proposed compatibility divergence, not approval of it.
- CSRF recovery: pinned [auth.tsx](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/src/functions/auth.tsx#L75-L86) clears the readable cookie before basic login. Previously two repairs of the same session could return different tokens, so out-of-order responses could leave a valid session with an invalid CSRF pair. Use a domain-separated HMAC-SHA256 keyed by the random 256-bit HttpOnly session key to derive a stable CSRF token per session; persist only both SHA-256 digests. Different sessions (including login rotations) derive different tokens. A CSRF token/digest cannot be used to recover the session key; someone already possessing the bearer key could recover CSRF through GET session anyway. No extra shared secret or schema change. Earlier random-CSRF rows remain valid until repair, which converges on the derived digest. Tests cover separate PostgreSQL contexts and hosts, stale cookies, cross-session mismatch, revoke and expiry. This fixes same-session concurrent repairs, not every possible browser ordering across login/logout/session rotation.
- Process liveness: the previous skip used an exact path string, not the selected endpoint; casing/trailing-slash variants could still resolve persistence with a stale cookie. The old regression could also pass because TestServer had no allowed peer. The liveness endpoint now has explicit skip-session metadata and the test sets the canonical HTTPS origin with an empty DB connection string, testing canonical and alternate paths.

Round 2 verified at 7116e6b: [49347070811](https://github.com/chung6a8m/MyInvenTree/actions/runs/49347070811) passed both profiles, [49347070783](https://github.com/chung6a8m/MyInvenTree/actions/runs/49347070783) passed both capture transports and [49347070809](https://github.com/chung6a8m/MyInvenTree/actions/runs/49347070809) passed upstream verification. Real browser/TLS, capture redactions, role/profile parity acceptance, distributed rate limiting, session cleanup and account provisioning remain open. Account administration must revoke old sessions on disable/password change before reactivation is supported; Task 7 has no such mutation endpoint. No fixtures, migration or Task 8 endpoint changes.

## PR #7 review round 3

- Authenticated login conflict: pinned django-allauth 65.19.6 [LoginView](https://github.com/pennersr/django-allauth/blob/65.19.6/allauth/headless/account/views.py#L133-L145) returns [ConflictResponse](https://github.com/pennersr/django-allauth/blob/65.19.6/allauth/headless/base/response.py#L153-L155) for an authenticated browser; pinned [React auth.tsx](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/src/functions/auth.tsx#L108-L140) handles 409 by logging out. The old adapter silently rotated a live authenticated session to another account (or the same account), which could change the actor in other tabs. Now a well-formed login with valid CSRF on an authenticated session returns 409 with status envelope, no new cookies and no revocation. The store independently restricts atomic promotion to anonymous predecessors. Repeated login and different-account conflict/retained session are tested. The capture script adds two cases per transport (32 per transport, verified in round-3 CI below) for the 409 and retained actor. Original 11 fixtures unchanged.
- Security composition coverage: the earlier permission test host called authentication/authorization but omitted CSRF and rate limiting. Extracted the production pipeline into a shared registration method and use it in the integration harness. Test-only POST and OPTIONS routes cover anonymous, missing grants, missing/foreign/cross-session CSRF/origin, read-only OPTIONS and a permitted write, with a counter proving rejected requests never reach the handler. Remove inherited AllowAnonymous from the auth route group; classify each existing endpoint individually so a future protected route in that prefix is not implicitly anonymous.

Round-3 CI and upstream capture have now passed on the reviewed code SHA; see the evidence below. No schema change, fixture promotion, business endpoint or Task 8 implementation. Actual browser/TLS and approved differences remain acceptance work (full selected React journey belongs to Task 9); account lifecycle/cleanup and distributed rate limiting remain as documented.

## Final review evidence and integration decision — 2026-12-15 (UTC+07)

Verified the exact reviewed code head `7138bf0debca8cc07e8f2fae1c7e1085460b40ac` before recording this documentation-only update. All three review rounds (nine findings total) have fixes and successful CI on their respective code heads. GitHub reports completed/success for all round-3 workflows:

| Check | Evidence | Result |
|---|---|---|
| P1 .NET foundation | [49352566326](https://github.com/chung6a8m/MyInvenTree/actions/runs/49352566326) | Debug and Release PASS |
| Capture Task 7 auth contracts | [49352566411](https://github.com/chung6a8m/MyInvenTree/actions/runs/49352566411) | HTTP and HTTPS PASS |
| Verify upstream baseline | [49352566318](https://github.com/chung6a8m/MyInvenTree/actions/runs/49352566318) | PASS |

Verified job logs: **32 .NET tests per profile, 64 executions total, zero failed/skipped**. Per profile: 5 liveness, 3 database/migration/backup-restore, 18 permission evaluator, 5 durable session persistence, 1 HTTP contract test (multiple assertions in the lifecycle test). Build, Compose validation/smoke and EF CLI migration also PASS. Debug job [151877570089](https://github.com/chung6a8m/MyInvenTree/actions/runs/49352566326/job/151877570089); Release job [151877569206](https://github.com/chung6a8m/MyInvenTree/actions/runs/49352566326/job/151877569206).

Capture logs show **32 cases per transport (64 total)**, with five sanitization tests passing per job. The new authenticated-login-conflict and conflict-session-retained probes return 409 and 200 respectively in both HTTP and HTTPS. The capture script also asserts the original session key and actor remain unchanged. Artifact metadata reported by GitHub (not a claim of independent archive download/digest verification in this final review):

- HTTP artifact 16791577124: sha256:883364cce802c147210d0433a6cc31ace105af76ec042c4c4b69ade3812f7ad2.
- HTTPS artifact 16791712059: sha256:df91b5a3dcd8556da3bd9aa2be7c767acb1c74e74ecda78534af777c67cd07c2.

The owner explicitly directed updating the results and merging PR #7 after round-3 CI passed. This authorizes integrating the tested backend foundation; it is not independent approval of every proposed compatibility divergence, exact parity, or production readiness. The 11 canonical P0 fixtures and their statuses remain unchanged. Do not promote WF-01 or any endpoint to Verified. The documentation update does not alter tested source, tests, workflow files, or fixtures.

Remaining acceptance work: review supplemental capture redactions and proposed role/profile/error/cookie differences; verify real .NET browser/TLS transport (upstream TLS capture and TestServer scheme checks are distinct evidence); complete selected React journey under Task 9 and the full P1 gate. Operational gaps remain account provisioning and revocation on disable/password change, session retention/cleanup, distributed rate limiting and trusted reverse-proxy configuration. These are carried forward explicitly, not waived by the merge. Task 8 is not implemented by this PR.
