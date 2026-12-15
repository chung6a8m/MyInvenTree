# Task 9 — technical review and P1 acceptance evidence

Reviewed code: `a0ac02c97ae9b0664d23d3102d5fda57d6a52120` on [PR #9](https://github.com/chung6a8m/MyInvenTree/pull/9). Review date 2026-12-15 UTC+07. This is evidence and a technical disposition, not owner approval to merge or a P1 exit.

## Green code evidence

| Workflow | Evidence | Result |
| --- | --- | --- |
| Real React / .NET integration | [PR 49437180165](https://github.com/chung6a8m/MyInvenTree/actions/runs/49437180165), [push 49437174169](https://github.com/chung6a8m/MyInvenTree/actions/runs/49437174169) | Debug and Release each 36/36 .NET + 8/8 Chromium, no skips/flakes |
| Foundation | [49437180258](https://github.com/chung6a8m/MyInvenTree/actions/runs/49437180258) | PASS |
| Pinned upstream | [49437180161](https://github.com/chung6a8m/MyInvenTree/actions/runs/49437180161) | PASS |
| Discovery capture | [PR 49437180228](https://github.com/chung6a8m/MyInvenTree/actions/runs/49437180228), [push 49437174161](https://github.com/chung6a8m/MyInvenTree/actions/runs/49437174161) | PASS; 23 observations |

Direct job logs [Debug 152177064779](https://github.com/chung6a8m/MyInvenTree/actions/runs/49437174169/job/152177064779) and [Release 152177065052](https://github.com/chung6a8m/MyInvenTree/actions/runs/49437174169/job/152177065052) inspected: frozen pinned frontend built; real PostgreSQL migrations, Kestrel HTTPS, canonical fixture validator 11/11, 36 .NET tests and eight actual browser tests each profile. No API/static 404 or 5xx observed in either successful browser log. Expected 401/403/400 cases remain. Anonymous trace end still receives 403 before a valid session/CSRF exists; authenticated trace receives 200. Do not relax CSRF for this optional trace.

Eight browser cases in [Bootstrap.spec.ts](../../src/MyInvenTree.Web/e2e/Bootstrap.spec.ts): anonymous/invalid CSRF, real secure login/bootstrap/settings controls, create metadata preview, persisted edit metadata preview, actual dependent control triggering OPTIONS with changed child metadata, restricted actor, logout/revoked replay, persisted expiry. Task 9 browser milestone is proven on this code; not all supplemental exact-value contracts are proven.

## Independent discovery artifact review

[Artifact 16831687353](https://github.com/chung6a8m/MyInvenTree/actions/runs/49437174161/artifacts/16831687353), 15,657 bytes, downloaded and parsed all 23 JSON entries. Calculated SHA-256 matches GitHub metadata: `39eceeb63000269cd3bb705f89f3f9f67691131d226b401315f047defa1652db`.

| GET route / query | Anonymous | Restricted | Superuser | Captured successful shape |
| --- | --- | --- | --- | --- |
| /api/notifications/?read=false&limit=1 | 401 | 200 | 200 | Paginated empty results |
| /api/instance-info/?model_type=part&model_id=1 | 401 | 200 | 200 | Three zero attachment/note/parameter counts |
| /api/parameter/?model_type=part&model_id=1&limit=100 | 401 | 200 | 200 | Paginated empty results |
| /api/tag/?search=&limit=20 | 401 | 200 | 200 | Paginated empty results |
| /api/part/1/bom-validate/ | 401 | 403 | 200 | BOM validation/check fields |
| /api/part/1/requirements/ | 401 | 403 | 200 | Ten stock/order/build quantities |
| /api/part/1/serial-numbers/ | 401 | 403 | 200 | latest and next (next redacted) |

13 x 200, 7 x 401, 3 x 403; both real sessions retained 200. Synthetic zeros/empty lists are observations of that isolated database, not permissible production placeholders. Do not implement these seven endpoints just to make CI green: their consumers have been disabled or removed from selected P1 flow and the green browser logs show no calls. They remain future domain-contract inputs, not P1 endpoint parity claims. No new canonical fixture or fabricated empty response.

## Required evidence inventory

| Canonical case(s) | Production test location / scope |
| --- | --- |
| auth-bootstrap-01 | tests/Compatibility/BootstrapContractTests.cs — shape, client version, public-only projection |
| auth-session-anonymous-01, auth-login-01, auth-session-01, auth-roles-01, auth-logout-01, auth-expired-01 | tests/Integration/AuthContractTests.cs — real sessions/roles, captured shape and explicit scoped differences; expiry/replay separately covered |
| part-form-options-01, part-form-edit-options-01, part-form-dependent-01, part-form-permission-01 | tests/Compatibility/OptionsMetadataContractTests.cs — real grants/persistence, nested schema, dependent context, deny and no mutation |
| Additional Task 7/8 captures | [Task 7](task7-auth-capture.md), [Task 8](task8-capture.md): 64 HTTP/HTTPS auth observations and 55 compatibility observations; separate from 11 original fixtures |
| Task 9 discovery | 21 route probes + 2 retained sessions, reviewed above; seven deferred routes are not implemented |
| Actual browser | 8/8 each Debug/Release on reviewed head; real TLS/actor/settings/form/control/logout/expiry |

11/11 canonical IDs have a production test location, but selected projections intentionally differ; 11/11 fixture validation is not a parity denominator. 36 backend test methods and 8 browser cases per profile are separate measured inventories.

## Technical dispositions and open gate

- T9-D01: reproducible Git archive from pinned exact frontend tree and frozen lockfile rather than large vendor copy; keep original license, provenance and dependency notices. This implements reproducible import but is a proposed source layout decision.
- T9-D02: temporary metadata-only Parts route using actual upstream React components and modal hooks; scalar persisted Part detail, disabled Submit/keyboard write, no label printing, no fake stock or relation data, notifications disabled. This is necessary for approved scope WF-01/WF-02, but a frontend divergence to review, not Category parity or permanent P2 design.
- T9-D03: retain strict auth/CSRF, narrow explicit grants, JSON-only browser adapter, honest capability flags, read-only settings. Prior T7/T8 differences are not blanket approved by browser PASS. Operational provisioning/cleanup/distributed limiting/trusted proxy remain release gaps.
- T9-D04: seven discovered APIs above are outside the selected browser flow; keep absent and fail honestly, do not use the capture to create synthetic business state.

Round 3 adds a **shared live public-contract projection** for 34 global + 17 user settings, all 87 status entries and 22 HTTP probes (14 required browser JSON/HEAD/auth-check outcomes, 8 diagnostic slash/Accept/media probes). Same manifest and sanitizer for the pinned upstream HTTP runner and actual .NET HTTPS BrowserContext. Public boolean values/JSON type are preserved, arbitrary strings and choices are SHA-256 digests of canonical JSON, status labels/colors/names hashed, no headers except content type/Allow and redirect-presence/empty flags; no raw credentials, private settings, user identities or HTML are exported. Diagnostic probes do not require exact parity; compare artifacts independently and disposition each material difference before approval. Four sanitizer tests and required HTTP checks fail closed. New artifacts are not canonical fixtures. The eight browser tests now also require actual dependent selected value (12mm → 24mm), actor identity/role and direct restricted preview denial. These are stronger tests on a new head, not proven by prior green CI.

**Remaining P1 blockers:** new round 3 CI + artifact comparison and explicit review of required setting/status and media differences, role/profile/error and cookie dispositions inherited from Task 7/8, source-import/preview divergence approval, historical RED coverage (only actual observed failing cases claimed), final scope/acceptance sign-off. Do not mark WF-01/WF-02 Verified or merge/start P2 from this evidence alone. No source/backend endpoint or original fixture changes in this review round.
