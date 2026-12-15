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

## Final round-3 technical review — 2026-12-15 UTC+07

Reviewed **code** head `e42afab41a661c8ee13324a51bb48514bc51a3bb`, base main `9381a3facdf8b6c5beb56dcc3cc8c5939983f050`. All seven push/PR runs on that head report completed/success. PR evidence:

| Check | Run | Verified result |
| --- | --- | --- |
| React & .NET integration | [49438515640](https://github.com/chung6a8m/MyInvenTree/actions/runs/49438515640) | Debug/Release each 36/36 .NET + 8/8 Chromium + 4/4 sanitizer tests |
| Foundation | [49438515574](https://github.com/chung6a8m/MyInvenTree/actions/runs/49438515574) | PASS |
| Pinned upstream | [49438515284](https://github.com/chung6a8m/MyInvenTree/actions/runs/49438515284) | PASS |
| Live upstream capture | [49438515402](https://github.com/chung6a8m/MyInvenTree/actions/runs/49438515402) | PASS; discovery and public projection |

Inspected the integration job logs [Debug 152181648406](https://github.com/chung6a8m/MyInvenTree/actions/runs/49438515640/job/152181648406) and [Release 152181648773](https://github.com/chung6a8m/MyInvenTree/actions/runs/49438515640/job/152181648773). Both report 11/11 canonical fixture validation (pending 0), 36/36 .NET test methods, 8/8 actual Chromium cases, no failed/skipped/flaky tests, four sanitizer tests, with no 404 or 5xx in the logged selected SPA traffic. This is 72 backend and 16 browser test executions across the two profiles, **not** 88 different contracts. Expected negative HTTP outcomes remain. Actual 12mm → 24mm selected child field, persisted Part scalar value, disabled submit, read-only settings, actor identity/role, direct restricted route denial, logout/replay and expired session are all tested. No actual Catalog mutation, label print or stock operation is claimed.

### Independent artifact verification and exact comparison

Downloaded the four archives below and independently calculated SHA-256 of the ZIP bytes, verified ZIP integrity and parsed JSON. All digests match GitHub metadata. Both public .NET projections identify the same pin/schema and PR run. Upstream identifies capture run 49438515402. No raw cookie/header/body or secret was used for the comparison.

| Artifact | Bytes | SHA-256 |
| --- | ---: | --- |
| [16831293987 — upstream](https://github.com/chung6a8m/MyInvenTree/actions/runs/49438515402/artifacts/16831293987) | 8642 | `59172c73196df0eac78c987d11d8149450510260f462a5115af0c76b0d0088a6` |
| [16832617589 — Debug](https://github.com/chung6a8m/MyInvenTree/actions/runs/49438515640/artifacts/16832617589) | 8538 | `9ac3322c255bacc2b4960f61374c086b93cec85838b11c64f37e6d1e5b494fd1` |
| [16832482681 — Release](https://github.com/chung6a8m/MyInvenTree/actions/runs/49438515640/artifacts/16832482681) | 8542 | `0385ae231b4272f7fe2159e61aebc94cc8706889f34c12179b2fe98f3ac2a9c9` |
| [16831279016 — discovery](https://github.com/chung6a8m/MyInvenTree/actions/runs/49438515402/artifacts/16831279016) | 15666 | `ac32564752ed9b1aee27bf98fd8fd6b3468c7c50ece160c86563ad556b8dc7ee` |

Discovery has 23 unique IDs, correct upstream SHA/source, 13 x 200, 7 x 401, 3 x 403; same route/role outcomes as round 2. No new P1 endpoint needed. Debug and Release are **identical across the full settings/statuses/http projections**. Projection comparison excludes outer host/source provenance and measures only the fields in the manifest, not every raw response field.

| Comparison | Exact agreement / denominator | Meaning |
| --- | --- | --- |
| Settings value | 37/51 (global 22/34; user 15/17) | 14 intentional value differences, below |
| Settings type, choices count, choices digest | 51/51 for each field | No type/choice drift in selected vocabulary |
| Settings read_only | 0/51 | All deliberately read-only in .NET; upstream global false, user field absent/null |
| Status class digest | 11/11 | All groups match |
| Status entry key, name, label, color digests | 87/87 | All four projected entry fields match; MachineStatus is the empty group |
| Required browser HTTP outcomes | 14/14 | Both hosts meet required 200, no redirect, applicable JSON content or empty HEAD; not equality of every header |
| All HTTP probe status | 16/22 | Six diagnostic differences, below |
| All HTTP projected fields | 5/22 | 17 have differences; actual Allow is intentionally narrower, plus diagnostic/media differences |

### Settings disposition — 14 value differences and 51 read-only differences

All value differences are enumerated. `INVENTREE_INSTANCE` has different value digests (instance identity/configuration, not a requirement to present the upstream instance name). The other 13 values are true upstream → false .NET:

- Global (11): AUDIT_LOG_ENABLED, BARCODE_ENABLE, BUILDORDER_ENABLED, LABEL_ENABLE, LOGIN_ENABLE_PWD_FORGOT, PART_COPY_BOM, PART_COPY_PARAMETERS, PART_CREATE_SUPPLIER, PART_ENABLE_LOCKING, PURCHASEORDER_ENABLED, SALESORDER_ENABLED.
- User (2): DISPLAY_STOCKTAKE_TAB, SHOW_SPOTLIGHT.

These switches would otherwise advertise or enable operations outside P1 (audit/business, barcode, orders/builds, label execution, reset flow, copy/create/lock, stocktake and search). Retain honest disabled behavior. Global/user read_only is an explicit difference for all 51 projected settings; actual controls are disabled and valid-CSRF deferred writes fail. The 37 equal values and identical types/choices need no change. Only selected public keys were compared; private settings, arbitrary instance data and future persistent setting edits remain outside this proof.

### HTTP disposition — selected browser outcome vs exact wire behavior

All 14 required probes pass on both hosts. Five probes are identical in the entire projection: auth-config-browser, auth-session-browser, root-browser-get, root-browser-options, root-html-accept. The latter actually returns JSON 200 on both in these captures; do not infer general HTML renderer support.

| Probe / group | Upstream → .NET observed result | Technical disposition |
| --- | --- | --- |
| auth-check-browser | 200, empty body both; text/html → absent content type | Browser uses status; retain empty success |
| global-browser, icons-browser, me-browser, part-collection-options, part-detail-get, part-detail-head, part-detail-options, status-browser, user-browser | 200 both; Allow differs | Only implemented methods or no explicit Allow on successful GET; do not advertise unimplemented mutations or OPTIONS. Keep method-specific metadata distinct from HTTP write capability. |
| root-no-slash | 302 redirect → 200 JSON | Canonical browser sends /api/; same authorized public bootstrap, no external redirect. Alias diagnostic, not canonical requirement. |
| auth-no-slash | 302 redirect → 200 empty | Canonical browser uses /auth/; same auth gate, no external redirect. |
| global-no-slash | 404 → 200 | Canonical browser uses trailing slash. Alias retains same authenticated projection, not a new capability. |
| session-extra-slash | 404 → 200 | Canonical browser uses slashless session path; same authentication/session policy on alias. |
| root-unsupported-accept | 406 → 200 JSON | Browser JSON Accept works. General content negotiation outside approved client scope; no claim of 406 parity. |
| detail-options-form | 200 → 415 | Browser uses JSON for form context, not form-encoded body. Retain strict JSON parser and no writes; do not add parser just for diagnostic parity. |
| part-no-slash | 404 both; Allow differs | Same rejection, no fake success. |

Exactly six diagnostics have a different status, two of those a different redirect flag. The 14 Allow differences include the nine required successful GET/HEAD/OPTIONS probes grouped above and five diagnostics (root-no-slash, global-no-slash, session-extra-slash, detail-options-form, part-no-slash). No required success status, JSON media or HEAD/body check is outstanding. No claim of generalized HTTP/API, unsupported media, method or alias parity. Reopen if a newly scoped client relies on these variants. Do not advertise unsupported methods to reproduce upstream headers.

### Final technical dispositions for owner review

The tested implementation meets the selected React/browser behaviors with the explicitly reviewed scope below. The technical review is **PASS for the scoped P1 implementation, conditional on accepting the listed differences**. It is not final owner acceptance, production release or whole-upstream parity.

| Decision | Recommended disposition | Why / reopen condition |
| --- | --- | --- |
| T9-D01 | Accept reproducible materialization of exact pinned React tree, retained original notices/lockfile/dependency inventory, rather than vendoring the upstream tree | Reproducible fresh CI build; no dependency update. Reopen if offline/vendored distribution becomes required. |
| T9-D02 | Accept temporary P1 metadata-preview Parts route and disabled mutation controls; actual upstream forms and persisted scalar edit values | Actual E2E and scope WF-02; not permanent redesign or Category parity. Replace with P2 vertical slice after capture. |
| T9-D03 | Accept password-only same-origin auth projection, omitted unsupported MFA/WebAuthn/SSO/reset/signup/plugin features, honest server identity/capability flags and minimized actor profile/explicit grants (including no broad staff/superuser capability projection) | Task 7/8 capture and production security tests, actual actor/browser/TLS. Do not weaken security or enable unsupported capability to imitate source. Reopen if those clients/features enter scope. |
| T9-D04 | Accept deferral of seven optional discovery API routes and associated disabled/removed consumers in selected P1 flow | 23 reviewed discovery observations, no missing-route failures in actual E2E. No fake domain data. Capture/reopen when implementing real related workflows. |
| T9-D05 | Accept read-only selected public settings and the 14 intentional values above | 51 settings compared, actual UI tests. No claim of full settings persistence; re-evaluate enable flags as functionality lands. |
| T9-D06 | Accept JSON-only browser transport, actual/narrower Allow, the eight diagnostic results and empty auth-check media difference above, retained body limits, generic deny/error responses | 14/14 required outcomes; selected canonical forms and security behavior pass. Six diagnostic status differences explicitly recorded, no broad wire-parity claim. Reopen for additional clients/methods/media. |
| T9-D07 | Accept stronger server-side cookie/session/CSRF and permission semantics from Tasks 7–8: durable anonymous prelogin state, rotation, host-only/Lax/HTTPS Secure, 14-day authenticated TTL, session-bound CSRF, deny-by-default and exact grants; no independent year-long CSRF cookie or raw Django-specific error text parity | 64 auth capture observations and security/negative tests; real TLS/browser verified. Keep operational gaps explicit; re-evaluate lifecycle, cleanup, distributed rate limits, trusted proxy, account admin before production. |
| T9-D08 | Record the historical test-first evidence gap transparently | Test source preceded integration, round 1 had actual RED and rounds 2–3 actual GREEN; no independently executed pre-connection RED or independent historical RED for every Task 8 supplemental endpoint. No fabricated evidence. Owner must explicitly accept this process limitation or request an additional separately labeled retrospective negative verification; it does not waive current mandatory regression/security tests. |

The existing Task 7 and Task 8 technical dispositions are incorporated by reference only within this scope ([Task 7](task7-auth-capture.md), [Task 8 T8-D01–D06](task8-capture.md)). This final comparison resolves the previously open **selected public value/status/media review**, actual browser/TLS and optional route classification. All 11 canonical IDs have production test mappings, 14 required positive transport probes pass, eight browser cases pass and 36 .NET methods pass per profile. 64 + 55 prior supplemental observations and 23 discovery observations are not additional independent parity tests. No blanket waiver or assertion of exact full auth/profile/error equivalence.

**Next decision:** owner reviews and explicitly accepts T9-D01–D08 (or requests changes). Recommend moving PR #9 from Draft to Ready for review, not merging it or marking final P1 exit without that decision. Steps 2/4/6 and historical Step 1 remain acceptance-dependent; Step 5 technical CI/docs work is complete. WF-01/WF-02 and canonical fixture status are not promoted before approved divergence/sign-off and integration. P2 not started. Production provisioning, session retention/lifecycle, distributed throttling, trusted proxy, domain/attachment permissions and operational readiness remain tracked. This evidence update changes documentation only, not the reviewed executable code, test inventory, workflows, dependencies or fixtures.

## Owner acceptance and P1 exit — 2026-12-15 UTC+07

The project owner explicitly stated in ChatGPT: “Tôi chấp thuận T9-D01–D08 để hoàn tất nghiệm thu Task 9, merge PR #9 và đóng P1.” Recorded at [owner acceptance comment](https://github.com/chung6a8m/MyInvenTree/pull/9#issuecomment-7720202436). This is a transcription of owner approval, not a separate independent GitHub review or signature. Approval applies to the exact eight dispositions in the preceding technical review (documentation head `4d1ec756b976aefecc891c380922c7739bc57652`). T9-D01 through T9-D08 are all **Accepted**. The historical independent RED limitation is an accepted process exception, not additional executed evidence or a waiver of current mandatory tests.

**P1 exit = PASS (scoped foundation; 2026-12-15 UTC+07).** Owner accepted T9-D01–D08 and explicitly authorized merge/closure ([approval record](https://github.com/chung6a8m/MyInvenTree/pull/9#issuecomment-7720202436)); [PR #9](https://github.com/chung6a8m/MyInvenTree/pull/9) merged into main at [`d2e1503`](https://github.com/chung6a8m/MyInvenTree/commit/d2e1503f08387a274010429764b7098232740036). Reviewed executable code `e42afab41a661c8ee13324a51bb48514bc51a3bb` had all round-3 workflows PASS: 36/36 .NET, 8/8 real Chromium, 4/4 sanitizer per Debug/Release, 11/11 strict fixture validation, 14/14 required HTTP outcomes, 87/87 status entries, reviewed settings and diagnostic differences. WF-01 and WF-02 are Verified for their approved P1 scope with documented Accepted divergences, not whole-upstream wire parity. No historical RED evidence is fabricated (T9-D08 accepted). No Catalog writes, Inventory, label printing or production-readiness claim; P2 planning is next, P2 implementation has not started.

At the merge decision, GitHub reported no unresolved review threads, no conflict, and main unchanged from the reviewed base. GitHub accepted a normal merge with expected-head SHA, no forced update or protection bypass. The reviewed code head had all seven push/PR runs green; a comparison confirmed the intervening seven changed files were Markdown only, and the merge tree was identical to that documentation head. On documentation head `4d1ec756b976aefecc891c380922c7739bc57652`, [baseline 49439878664](https://github.com/chung6a8m/MyInvenTree/actions/runs/49439878664), [foundation 49439878717](https://github.com/chung6a8m/MyInvenTree/actions/runs/49439878717) and [capture 49439878599](https://github.com/chung6a8m/MyInvenTree/actions/runs/49439878599) were completed/success; [repeat integration 49439878632](https://github.com/chung6a8m/MyInvenTree/actions/runs/49439878632) and [push integration 49439869850](https://github.com/chung6a8m/MyInvenTree/actions/runs/49439869850) were still in progress at verification. Closure relies on the unchanged executable code and completed round-3 evidence, not a claim those additional runs had completed. Main CI on merge/closure commits is separate and must be investigated if a regression is reported.

### Final acceptance inventory

| Requirement | Disposition |
| --- | --- |
| WF-01 and WF-02 | 2/2 Verified within approved scope and eight accepted dispositions |
| Canonical endpoint IDs | 11/11 exercised by production contract tests; accepted documented wire/capability/transport differences; fixture source bytes unchanged |
| Required browser positive HTTP outcomes | 14/14 both hosts; 22 probes total, 16/22 status agreement, 5/22 full projection equality, diagnostic differences accepted |
| Settings and status | 37/51 value matches, 14 accepted value differences, 51/51 type/choices matches, 51 read-only differences accepted; 87/87 status entries match |
| Supplemental capture | 64 auth, 55 Task 8, 23 discovery observations reviewed; distinct from production test denominator |
| Build, DB, security, browser | Both profiles PASS on reviewed code, no failed/skipped/flaky tests; real PostgreSQL/HTTPS, no mock network |
| Historical RED | Actual round-1 failures and rounds 2–3 GREEN recorded; missing independent historical runs expressly accepted, not claimed to have occurred |

P1 is closed as a platform foundation gate only. Carry production provisioning and credential lifecycle/revocation, session cleanup, distributed rate limiting, trusted proxy, future attachment/domain authorization, outbox dispatch, release licensing/operations, actual QA/UAT and capacity into later planning. Existing risk register and approved provisional P2/P3 sizing remain; no new staffing commitment or P2 work is inferred. See [P1 gate record](../mvp-scope.md#8-p1-exit-gate--task-9) and [matrix](matrix.md).
