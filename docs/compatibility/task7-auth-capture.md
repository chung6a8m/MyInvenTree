# Task 7 — Authentication capture gate (draft)

**Baseline:** InvenTree 1.7.6 @ `0a803ef22a736a479439a73d4776ed26abb59924`.
**Status:** capture/test-first in progress; no production auth endpoint or parity claim.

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
designed. The types are not yet registered in the HTTP host. The independent PostgreSQL
store now adds a separate auth migration: users, exact grants, and sessions
with SHA-256 digests of high-entropy random keys and CSRF tokens, nullable
actor for pre-login sessions, explicit expiry and revocation. Both login
rotation and logout use conditional atomic updates; rotation and successor
insert share one transaction. Session resolution and grant lookup exclude
inactive accounts. Lifetime is an explicit caller policy, not an inferred
upstream default. No password verifier, credential provisioning, authentication
handler, cookie/origin middleware or public auth route is wired yet.

Store tests use separate real PostgreSQL contexts, concurrent rotation,
cross-session cookie+header mismatch, expiry at a controlled time, revoke/replay,
digest-only persistence and disabled users. These do not replace the HTTP
contract tests. The migration snapshot was authored to match the EF model and
must pass the existing pending-model-changes and repeatable migration tests.

[Initial CI run 49339236764](https://github.com/chung6a8m/MyInvenTree/actions/runs/49339236764)
confirmed both builds, 18/18 permission tests, 2/2 liveness, 3/3 database tests
PASS in each profile; anonymous HTTP RED expected 401 vs actual 404.
The first `AuthContractTests` test consumes the reviewed anonymous session
fixture, not a replay stub; its red state on the Task 6 host is intentional.
The P1 Debug/Release CI runs this test as a normal mandatory test (no skips
or ignored failures). Unit tests cover exact permission grants and anonymous,
unknown, malformed and object-scope denials. Full login, expiry, CSRF,
durability and role HTTP tests must follow after capture review.

Do not merge the draft while capture, implementation and security tests are
incomplete. Do not mark WF-01 or endpoint fixtures Verified from this stage.
