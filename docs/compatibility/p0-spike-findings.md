# P0 Task 3 — React, authentication và OPTIONS compatibility spike

**Trạng thái: P0 feasibility PASS; 13/13 smoke groups, 11/11 strict fixture gate, pending 0; review/merge PR #3 chưa hoàn tất.** Đây là prototype throwaway, không phải P1 production backend. Baseline `1.7.6` @ `0a803ef22a736a479439a73d4776ed26abb59924`. PR #2 đã merge; [11/11 fixture đã capture](../../tests/Compatibility/Fixtures/README.md). Không overwrite fixture hoặc nâng parity.

## 1. Acceptance smoke cases

Mỗi case phải chạy against Kestrel thật trong Chromium, không route interception, không dùng production data. `works` = observed pass trong CI có run/commit; `fails` = observed failure có nguyên nhân; `unknown` = chưa chạy/không đủ bằng chứng. Bảng ghi kết quả quan sát của lần chạy cuối [Run 49290434451](https://github.com/chung6a8m/MyInvenTree/actions/runs/49290434451) trên code commit `6e9182a8d5af0bd5a60ff48b73c2e1871cd8465d`. Lần chạy đầu và nguyên nhân FAIL được giữ ở mục 6.

| Case | Acceptance | Status |
| --- | --- | --- |
| S1 Anonymous load | Browser GET /api/ 200, apiVersion 570; session 401; protected OPTIONS 401; React login username/password render | works |
| S2 Login + bootstrap | POST login with CSRF 200; session authenticated; /auth/ and /api/user/me/?roles=true; real React login reaches home URL | works |
| S3 Create/edit form | Collection OPTIONS POST; detail OPTIONS PUT for PATCH; GET synthetic Part; actual upstream OptionsApiForm renders name and edit value | works |
| S4 Dependent fields | Browser sends OPTIONS body for two synthetic machines; default 12 → 24; unknown machine 400; actual upstream DependentField emits changed context and renders nested child | works |
| S5 Permission | Restricted authenticated actor session 200; Part/label OPTIONS 403; anonymous 401 | works |
| S6 Logout/revoked | DELETE session 401; actual UI goes to login; replay old cookie and protected OPTIONS 401 | works |
| S7 CSRF | Missing header/wrong origin 403, invalid password denied, no logout without header, HttpOnly session/readable CSRF | works |

S4 is representative Part label metadata, NOT proof that Part create/edit has a server-dependent field or printing support. The harness mounts real upstream OptionsApiForm/DependentField on the actual SPA after login; a synthetic text input replaces the machine picker to avoid adding machine-list endpoints. Full Part page navigation, save/validation, actual label dialog and machine lookup remain unknown. S6 covers revoked and stale credentials, matching the actual upstream auth-expired-01 fixture (revoked session replay); clock-based TTL expiry is implemented but not separately exercised. S4 verifies the actual changed request body, response default 24 and rendered child, not the complete machine picker or its displayed default after reset. These remain production acceptance work.

## 2. Source audit and required bootstrap surface

Pinned source links (not runtime parity):

| Contract | Observed source / required behavior |
| --- | --- |
| Bootstrap settings | [main.tsx](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/src/main.tsx), [LocalState](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/src/states/LocalState.tsx): inject INVENTREE_SETTINGS api_host, base_url, server_list/default_server, show_server_selector. |
| Server info | GET /api/ fixture: server, instance, version, apiVersion, default_locale, worker/plugin flags, customize, settings, system_state and remaining captured fields. Preserve shape; do not assert every field is mandatory. |
| Additional startup | [ServerApiState](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/src/states/ServerApiState.tsx): GET /api/auth/v1/config; [global states](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/src/states/states.tsx): settings global/user, generic/status, icons, trace end. These are explicit synthetic stubs in spike, not captured responses. |
| Auth | [App.tsx](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/src/App.tsx), [auth.tsx](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/src/functions/auth.tsx), [UserState](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/src/states/UserState.tsx): cookie/CSRF, GET /auth/, GET user/me/?roles=true. Actual bootstrap uses combined user/roles, not separate roles endpoint alone. |
| OPTIONS | [ApiForm](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/src/components/forms/ApiForm.tsx), [forms.tsx](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/src/functions/forms.tsx), [DependentField](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/src/components/forms/fields/DependentField.tsx): actions keyed by method; PATCH → PUT; child metadata refreshed from OPTIONS JSON body. |
| Cookie attributes | [settings.py L914–950](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/InvenTree/settings.py#L914-L950): COOKIE_MODE configurable, default False; CSRF/session SameSite share mode; Secure when configured/None and overridden false in DEBUG. Captured fixtures redact Set-Cookie; actual upstream cookie attributes still need live capture. |

## 3. Prototype and boundaries

- [Spike](../../spikes/frontend-compat/) is an isolated net10.0 minimal API with no third-party .NET packages, no DB, no P1 solution. Fixture-backed responses are consciously replayed for transport/shape feasibility; auth session lifecycle and permission decisions are executed dynamically with two synthetic identities and runner-generated password. Unknown machine, unknown route, and unauthorized actor are rejected. No Part write, printing or production authorization.
- Vite serves exact React source at pinned SHA; adds runner-local bootstrap settings and same-origin API proxy. No tracked upstream source changes. No browser network mocks or fake 200 for unknown routes. Two public logo/splash assets are served from pinned checkout. Auxiliary settings/profile/config/status/icon responses are explicitly mock data.
- Browser only sees http://127.0.0.1:4173; Kestrel listens on 127.0.0.1:8000. Spike SameSite=Lax, session HttpOnly and CSRF readable; Secure=false only for loopback. Server-side opaque sessions with expiry/revocation. Header + cookie + allowed origin check on writes is a spike, not production-grade antiforgery.
- Real React application login route and selected actual form components are tested, not entire app dashboard, Part page or end-to-end write. A failing case remains fails/unknown; no blanket catch-all stubs.

## 4. Build and CI (PowerShell, Linux only)

Prerequisites Linux x64, .NET SDK 10, PowerShell 7+, Node 24, Git, Yarn classic 1.22.22, Chromium dependencies and network for pinned clone/package restore.

```powershell
# Build and publish ASP.NET Core prototype; default Release
pwsh -File scripts/build-aspnet.ps1 -BuildProfile Release
pwsh -File scripts/build-aspnet.ps1 -BuildProfile Debug

# Build + strict fixture gate + pinned upstream React + Chromium smoke
pwsh -File scripts/test-p0-spike.ps1 -BuildProfile Release
```

`$BuildProfile` ValidateSet(Debug, Release); `$RuntimeIdentifier` ValidateSet(linux-x64); no Windows/macOS/ARM target yet. RID is concrete Linux x64, not generic OS name. Restore/build/publish use same RID; framework-dependent output in `.upstream/p0-spike/publish/`. CI [P0 ASP.NET Core compatibility spike](../../.github/workflows/p0-aspnet-spike.yml) runs on ubuntu-24.04, shell pwsh, manual choice Debug or Release (PR defaults Release). Non-zero restore/build/publish/smoke fails CI. Release was actually run; Debug is selectable but has not been executed in this evidence set. Pinned tag SHA checked and tracked files checked unchanged. Browser logs only fixed case IDs/status; no screenshot/HAR/cookie/credential artifacts. Processes stopped in finally. Local .upstream logs ignored.

## 5. Decisions, open issues and effort

[ADR-0004](../architecture/adr/0004-p0-react-cookie-and-options-spike.md) is Accepted for the P0 protocol direction on this PR branch, subject to repository-owner review. Same-origin password cookie session and method-specific/dependent metadata transport are now supported by both source audit and successful Chromium smoke. Full production auth implementation (Identity/session store, antiforgery with identity binding, Secure TLS and expiry tests, deny-by-default authorization), actual config/settings shapes, true form metadata provider, and unknown bootstrap requests are P1 work. MFA/SSO, email reset, token clients, third-party plugins, label print, cross-origin and actual CRUD excluded from this prototype. Do not use fixture-backed adapter as production. Task 4 must account for unresolved bootstrap/auth risks and update the project-level estimate; the following is a provisional work-package sizing, not a committed timeline.


### P1 effort inputs (provisional, not a delivery commitment)

Assumption: one experienced .NET/full-stack engineer, existing reviewed fixtures and baseline, test infrastructure from Tasks 5–6 available; work only for the minimal browser password-session/bootstrap/form flow. Rough engineering-day ranges, excluding full Catalog writes, data migration, MFA/SSO, token clients and independent QA/review:

| Work package | Engineering days | Risk driver |
| --- | --- | --- |
| Task 7 auth/permission/CSRF | 3–5 | durable sessions, logout/expiry, cookie attribute capture, TLS/antiforgery and deny-by-default tests |
| Task 8 bootstrap/metadata | 4–7 | capture real auxiliary routes; method/context provider, nested metadata and errors |
| Task 9 React/CI integration | 3–5 | upstream asset/config integration, complete selected workflow, browser negative paths and Linux CI |

Total 10–17 engineering days for Tasks 7–9 only; parallelism, staffing and remaining scope are not confirmed. Task 4 must reconcile these rough inputs with Tasks 5–6, actual data/client needs and the original P1 estimate before committing a schedule.

## 6. Evidence and gate

Code commits: [ASP.NET Core + pwsh build](https://github.com/chung6a8m/MyInvenTree/commit/bb9f2a2b3c1efbad0e665d7a861200dd7f9852e7), [browser harness + CI](https://github.com/chung6a8m/MyInvenTree/commit/89913c37e3648b50ad09a7e796ae2dd30ee0f4a6). First CI on `4fd2436`: [baseline PASS](https://github.com/chung6a8m/MyInvenTree/actions/runs/49266587791); [spike FAIL](https://github.com/chung6a8m/MyInvenTree/actions/runs/49266587822), strict 11/11 fixtures, Release/linux-x64 restore/build/publish with 0 warnings/errors; 5/11 smoke cases works, 6/11 fails. Actual React login/bootstrap and logout/replay passed. React Part OPTIONS returned 204 rather than 200 with metadata; form probes timed out. See diagnosis below. The subsequent run is recorded below. Do not advance to P1 before Task 4 exit gate or change parity status. Prototype source is retained under spikes solely to make the requested CI repeatable, and should be removed when the production solution and tests replace it.

### OPTIONS transport blocker — first run and fix

Pinned lockfile uses Vite 7.3.7. [Server middleware](https://github.com/vitejs/vite/blob/v7.3.7/packages/vite/src/node/server/index.ts#L886-L920) registers CORS before proxy. The cors middleware defaults to terminating OPTIONS with 204. This explains observed 204 in React log and is consistent with failed HTTP OPTIONS assertions; the first run did not isolate individual failed assertions. Set `server.cors: false` in the spike-only Vite config because the browser and API are same origin. Keep Kestrel authorization, CSRF, origin check, upstream source and fixtures unchanged. Add direct-versus-proxied status + JSON equality tests for anonymous 401, admin 200 (collection/detail and both dependent contexts), restricted 403; also deny an untrusted preflight CORS grant. New smoke suite has 13 groups; original 11 retained, with additional safe numeric diagnostics. The next run confirmed the transport fix. No production CORS policy decision is inferred from the test proxy.


### Final spike verification (14 December 2026)

- Code commit [6e9182a](https://github.com/chung6a8m/MyInvenTree/commit/6e9182a8d5af0bd5a60ff48b73c2e1871cd8465d); baseline [Run 49290434436](https://github.com/chung6a8m/MyInvenTree/actions/runs/49290434436) PASS, spike [Run 49290434451](https://github.com/chung6a8m/MyInvenTree/actions/runs/49290434451) PASS (linux-spike job 151656166218).
- Strict fixture gate: `Validated 11 captured case(s); pending 0`. PowerShell Release/linux-x64 restore/build/publish succeeded with 0 .NET compiler warnings and 0 errors. Chromium smoke reported **13/13 works, failures 0** (all original 11 groups plus two proxy regression groups).
- Direct Kestrel vs Vite OPTIONS status/JSON: anonymous Part 401/401; admin Part collection/detail 200/200; both dependent contexts 200/200; restricted Part and label 403/403. Foreign-origin preflight receives no CORS grant. This establishes the Vite 204 blocker is resolved without changing backend security or fixtures.
- Actual pinned React login page, password login POST 200, /auth/ and user/me/?roles=true 200, auxiliary settings/status/icons stubs 200, collection/detail OPTIONS 200, detail GET 200, rendered name/edit value; DependentField sent changed machine body, received default 24 and rendered child. Actual UI logout/replay 401. Wire checks verified invalid password, missing CSRF, wrong origin, no logout without CSRF, HttpOnly session/readable CSRF, 401 vs 403, unknown machine 400 and unknown route 404. First-run red / final-run green evidence is retained.
- A few unsupported-route 401 diagnostics during anonymous React startup remain; exact paths were intentionally not logged. Full dashboard and actual Part write workflow were not accepted or tested. The React component harness and auxiliary stubs are not full frontend E2E or production parity. Upstream cookie attributes, real config/profile/settings schemas, clock-driven expiry and TLS/secure-cookie tests remain open P1 work. Debug build remains untested; GitHub Actions emitted Node runtime/deprecation warnings, distinct from the 0 .NET compiler warnings.

**Conclusion:** Task 3 implementation and feasibility acceptance complete on the PR branch. ADR-0004 records the selected direction, not independent human approval. Keep WF-01/WF-02 Not assessed, all 11 endpoint cases Captured; no Accepted divergence or Verified promotion. PR #3 still requires repository-owner review/merge. Task 4 owns final MVP scope and P0 exit; P1 is not started.
