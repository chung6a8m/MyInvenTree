# P0 Task 3 — React, authentication và OPTIONS compatibility spike

**Trạng thái: lần chạy thực tế đầu tiên FAIL; đang kiểm chứng bản sửa proxy OPTIONS.** Đây là prototype throwaway, không phải P1 production backend. Baseline `1.7.6` @ `0a803ef22a736a479439a73d4776ed26abb59924`. PR #2 đã merge; [11/11 fixture đã capture](../../tests/Compatibility/Fixtures/README.md). Không overwrite fixture hoặc nâng parity.

## 1. Acceptance smoke cases

Mỗi case phải chạy against Kestrel thật trong Chromium, không route interception, không dùng production data. `works` = observed pass trong CI có run/commit; `fails` = observed failure có nguyên nhân; `unknown` = chưa chạy/không đủ bằng chứng. Bảng ghi kết quả quan sát của lần chạy đầu [49266587822](https://github.com/chung6a8m/MyInvenTree/actions/runs/49266587822) trên commit `4fd2436`; bản sửa phải được xác nhận lại bằng CI mới.

| Case | Acceptance | Status |
| --- | --- | --- |
| S1 Anonymous load | Browser GET /api/ 200, apiVersion 570; session 401; protected OPTIONS 401; React login username/password render | fails (React login page works; protected OPTIONS fails) |
| S2 Login + bootstrap | POST login with CSRF 200; session authenticated; /auth/ and /api/user/me/?roles=true; real React login reaches home URL | works |
| S3 Create/edit form | Collection OPTIONS POST; detail OPTIONS PUT for PATCH; GET synthetic Part; actual upstream OptionsApiForm renders name and edit value | fails (OPTIONS 204, form timeout) |
| S4 Dependent fields | Browser sends OPTIONS body for two synthetic machines; default 12 → 24; unknown machine 400; actual upstream DependentField emits changed context and renders nested child | fails (dependent form timeout) |
| S5 Permission | Restricted authenticated actor session 200; Part/label OPTIONS 403; anonymous 401 | fails (restricted OPTIONS assertion) |
| S6 Logout/revoked | DELETE session 401; actual UI goes to login; replay old cookie and protected OPTIONS 401 | fails (React logout/replay works; protected OPTIONS assertion fails) |
| S7 CSRF | Missing header/wrong origin 403, invalid password denied, no logout without header, HttpOnly session/readable CSRF | unknown (login CSRF negative tests and session cookie checks pass; grouped logout/anonymous tests fail) |

S4 is representative Part label metadata, NOT proof that Part create/edit has a server-dependent field or printing support. The harness mounts real upstream OptionsApiForm/DependentField on the actual SPA after login; a synthetic text input replaces the machine picker to avoid adding machine-list endpoints. Full Part page navigation, save/validation, actual label dialog and machine lookup remain unknown. S6 covers revoked and stale credentials; clock-based TTL expiry is implemented but not separately exercised yet.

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

`$BuildProfile` ValidateSet(Debug, Release); `$RuntimeIdentifier` ValidateSet(linux-x64); no Windows/macOS/ARM target yet. RID is concrete Linux x64, not generic OS name. Restore/build/publish use same RID; framework-dependent output in `.upstream/p0-spike/publish/`. CI [P0 ASP.NET Core compatibility spike](../../.github/workflows/p0-aspnet-spike.yml) runs on ubuntu-24.04, shell pwsh, manual choice Debug or Release (PR defaults Release). Non-zero restore/build/publish/smoke fails CI. Pinned tag SHA checked and tracked files checked unchanged. Browser logs only fixed case IDs/status; no screenshot/HAR/cookie/credential artifacts. Processes stopped in finally. Local .upstream logs ignored.

## 5. Decisions, open issues and effort

[ADR-0004](../architecture/adr/0004-p0-react-cookie-and-options-spike.md) is Proposed. Same-origin cookie protocol and method-specific metadata are supported by source audit; feasibility requires successful smoke. Full production auth implementation (Identity/session store, antiforgery with identity binding, Secure TLS and expiry tests, deny-by-default authorization), actual config/settings shapes, true form metadata provider, and unknown bootstrap requests are P1 work. MFA/SSO, email reset, token clients, third-party plugins, label print, cross-origin and actual CRUD excluded from this prototype. Do not use fixture-backed adapter as production. No schedule re-estimate until CI outcomes; Task 4 must account for unresolved bootstrap/auth risks.

## 6. Evidence and gate

Code commits: [ASP.NET Core + pwsh build](https://github.com/chung6a8m/MyInvenTree/commit/bb9f2a2b3c1efbad0e665d7a861200dd7f9852e7), [browser harness + CI](https://github.com/chung6a8m/MyInvenTree/commit/89913c37e3648b50ad09a7e796ae2dd30ee0f4a6). First CI on `4fd2436`: [baseline PASS](https://github.com/chung6a8m/MyInvenTree/actions/runs/49266587791); [spike FAIL](https://github.com/chung6a8m/MyInvenTree/actions/runs/49266587822), strict 11/11 fixtures, Release/linux-x64 restore/build/publish with 0 warnings/errors; 5/11 smoke cases works, 6/11 fails. Actual React login/bootstrap and logout/replay passed. React Part OPTIONS returned 204 rather than 200 with metadata; form probes timed out. See diagnosis below. Re-run required; no green claim yet. Keep PR draft and Task 3 open until reviewed; do not advance to P1 or change parity status. Prototype source is retained under spikes solely to make the requested CI repeatable, and should be removed when the production solution and tests replace it.

### OPTIONS transport blocker — first run and fix

Pinned lockfile uses Vite 7.3.7. [Server middleware](https://github.com/vitejs/vite/blob/v7.3.7/packages/vite/src/node/server/index.ts#L886-L920) registers CORS before proxy. The cors middleware defaults to terminating OPTIONS with 204. This explains observed 204 in React log and is consistent with failed HTTP OPTIONS assertions; the first run did not isolate individual failed assertions. Set `server.cors: false` in the spike-only Vite config because the browser and API are same origin. Keep Kestrel authorization, CSRF, origin check, upstream source and fixtures unchanged. Add direct-versus-proxied status + JSON equality tests for anonymous 401, admin 200 (collection/detail and both dependent contexts), restricted 403; also deny an untrusted preflight CORS grant. New smoke suite has 13 groups; original 11 retained, with additional safe numeric diagnostics. Causal confirmation requires the new run; no production CORS policy decision is inferred from the test proxy.
