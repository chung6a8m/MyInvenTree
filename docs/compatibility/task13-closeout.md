# Task 13 — Parameters final technical review, closeout and Task 14 handoff

**Disposition:** Scoped Task 13 ParameterTemplate, CategoryParameterTemplate and PartParameter technical acceptance **PASS**. Owner instructed in ChatGPT on **2026-12-16 (UTC+07)**: “Xác nhận, closeout và merge”. This authorizes final review and merge of the approved Task 13 scope after checks pass; it does not approve universal InvenTree parity, close P2, or authorize Task 14 implementation. Closure becomes effective **only when [PR #13](https://github.com/chung6a8m/MyInvenTree/pull/13) is recorded as merged to `main`** (GitHub merge record authoritative).

## Exact executable evidence

Reviewed executable PR head: `d8323a8eb62edf2f968651aa18162039bfb88972`; base `fae0b2855e5577ff9e23177c8c79ecfeb838e1ed`, pinned upstream InvenTree 1.7.6 (SHA `0a803ef22a736a479439a73d4776ed26abb59924`). Documentation-only closeout commits, if any, are not asserted to have separately executed full CI; the tested executable scope is unchanged.

| Evidence | Verified result |
| --- | --- |
| [Task 13 target 49690630433](https://github.com/chung6a8m/MyInvenTree/actions/runs/49690630433) | Debug + Release each: 5/5 domain, 3/3 real PostgreSQL persistence, 18/18 HTTP; **26/26**, no skip |
| [P1 React/.NET 49690630371](https://github.com/chung6a8m/MyInvenTree/actions/runs/49690630371) | Debug + Release each: **92/92** .NET (26 unit, 4 compatibility, 62 integration) and **13/13** real Chromium; no skipped/flaky |
| [Task 13 upstream capture 49690630408](https://github.com/chung6a8m/MyInvenTree/actions/runs/49690630408) | **170/170** scoped upstream candidate statuses and validation error-key inventory; no universal payload parity claim |
| [P2 discovery 49690630430](https://github.com/chung6a8m/MyInvenTree/actions/runs/49690630430) | Failed initial attempt: third-party Microsoft Ubuntu apt repository HTTP 403 during prereq install; **rerun of failed jobs SUCCESS**: validate PASS, capture PASS. Rerun log confirms synthetic discovery, session expiry and **13 upstream browser discovery stages**. |
| Other PR workflows | Task 11 target/capture, Task 12 target/capture, P1 .NET foundation all **PASS** on reviewed head |
| Previous independent evidence | See [Task 13 capture history](task13-parameters-capture.md): preproduction 11 named assertion RED per Debug/Release with independently reviewed TRX archives, reviewed 170-case status/error freeze and previously verified archived hashes. Recent GREEN/late rerun status is from actual job logs, not a new independent ZIP digest audit. |

**All nine latest PR workflows passed after the failed discovery capture job was rerun; do not mislabel the original unsuccessful attempt as successful.** The final source changes from Round 6 were an accessibility fix and test assertions without weakening server validation or authorization.

## Accepted scoped behavior and regression coverage

- Scoped template and category-default lifecycle, Part values and typed Part ownership; source-backed select/filter/OPTIONS shapes, positive and denied API paths.
- Category inheritance and nearest-default precedence; Part creation with requested parameter copying, atomic creation and preservation of permission/grant/audit state; no stock, manufacturing or sourcing side effects.
- Choice, checkbox, selected supported physical-unit parsing and `data_numeric` projection; retain raw values, reject incompatible units and nonfinite/overflow; normalized uniqueness with concurrency and rollback proof.
- Exact object/collection, linked parent/template permission, CSRF, locked Part, grant revocation and safe restrictive delete checks; no unsupported generic model mutation or unrestricted owner access.
- Actual pinned React editor creates template → assigns category default → creates Part copying parameters → rejects invalid edit (HTTP 400, unchanged DB) → accepts valid edit (HTTP 200), reloads and verifies normalized data, creates manual value; independent grant/audit DB observation and collection-only reader denial. All 13 browser scenarios passed in both profiles.
- Real EF migration and guarded destructive downgrade: downgrade refused with rows, exact grants or audit history; backup/restore needed for populated environments. No auto-cascade, orphan or ID reuse.
- Original canonical P0 fixtures and approved D-P2-01–05 remain unchanged. This is a selected functional slice, not complete upstream behavioral parity.

## Findings and limitations retained

| Finding | Closeout disposition |
| --- | --- |
| Chromium `Name` exact label timeout after introducing Task 13 React | Required input accessible names stabilized; test separately asserts form rendering, accessible names and required attributes. Full 13/13 Debug/Release browser GREEN on final executable head. No timeouts, forced clicks or skipped checks. |
| P2 Discovery `apt-get update` 403 | External runner package-feed failure prior to executing discovery; retry of failed jobs completed successfully; no app/fixture/CI-gate relaxation. |
| Referenced-template definition mutation | Conservative immutability on referenced `units`, `choices`, `checkbox`, `unique`; deliberate selected target safety divergence pending broader parity policy. |
| Physical units | Selected reviewed allowlist and normalization; no unrestricted custom units or complete Pint parity. |
| Selection list, arbitrary generic models, bulk writes, unrelated frontend mutations | Deferred / disabled; no claim of universal parameter API/UI compatibility. |
| Downgrade with populated Parameter or security/audit data | Intentionally refused to prevent data/grant loss; backup/forward-fix and operational review required for future rollback. |
| Complete P2 parity and operations gate | **OPEN**: Company, sourcing, attachments, Task 17 whole-phase reconciliation/UAT/ops and owner acceptance remain independent. WF-03 selected Category+Part+Parameters technical slices complete, but P2-G03 final verification and P2 exit are not implied. |

**Review authority and merge:** Owner explicitly requested confirmation, closeout and merge of PR #13 on 2026-12-16. No unresolved Task 13 high/critical findings observed from completed checks, no open inline review threads in reviewed snapshot. Mark ready for review and merge with exact expected head after closeout documentation. Do not claim GitHub approval review when only COMMENTED history exists.

## Task 14 handoff — Company (not started in this PR)

After PR #13 merges, Task 14 may begin in a separate branch/PR based on current `main`, following the approved P2 plan. Reuse existing exact grants, shared EF DbContext/transactions, compatibility OPTIONS/validation, pinned React capability gating, PostgreSQL tests and full regression. Capture real Company roles/CRUD/filtering/permissions and document RED/GREEN before enabling mutations. Do not expand to SupplierPart/ManufacturerPart (Task 15), attachment storage (Task 16), inventory (P3) or declare P2 exit. Revised planning basis after Task 13: Tasks 14–17 **10–16 ED**, or **13–20 ED** with 25% rounded-up contingency (arithmetic remaining estimate, not elapsed/actual engineering time or delivery commitment).
