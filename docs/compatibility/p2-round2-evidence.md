# Task 10 — round 2 capture evidence review

**Date:** 2026-12-15 UTC+07. **Status:** technical review of the first discovery slice complete; P2 entry/design gate remains open. Source branch head [2a90805](https://github.com/chung6a8m/MyInvenTree/commit/2a908056f66d7c5c7fac925da917147b1dbbae3a), PR test merge SHA `5072e9f9518d041a9dca8006043730590226fb3e` (parents main 153903e and reviewed head; identical Git tree `eb1d99de3fa034f8771e662cd70496c651376d59`). Upstream 1.7.6 @ `0a803ef22a736a479439a73d4776ed26abb59924`. Manifest blob `b9bd80ea4fb343db1291410346511d15008ff432`; not frozen as P2 acceptance denominator. No new implementation, canonical promotion or owner approval.

## CI evidence

| Run | Outcome |
|---|---|
| [49447220787](https://github.com/chung6a8m/MyInvenTree/actions/runs/49447220787) | strict P0 fixtures PASS |
| [49447220788](https://github.com/chung6a8m/MyInvenTree/actions/runs/49447220788) | P0 spike PASS |
| [49447220815](https://github.com/chung6a8m/MyInvenTree/actions/runs/49447220815) | P1 foundation Debug/Release PASS |
| [49447220856](https://github.com/chung6a8m/MyInvenTree/actions/runs/49447220856) | P1 actual React/.NET Debug/Release PASS; each profile 18 unit + 4 compatibility + 14 integration = 36/36 .NET, 8/8 browser, 4/4 sanitizer; zero failed/skipped, zero browser flaky |
| [49447215782](https://github.com/chung6a8m/MyInvenTree/actions/runs/49447215782) | push live capture PASS; snapshot preflight, 61/61 candidates |
| [49447220857](https://github.com/chung6a8m/MyInvenTree/actions/runs/49447220857) | PR live capture PASS; snapshot preflight, 61/61 candidates |

Both P2 validation jobs passed byte-identity check of 11 canonical fixtures, strict validator 11/11, Task 8 sanitizer 3/3, Task 10 tests 11/11, 61-case manifest. This confirms the legacy table-name fix; no status hypothesis or state check was relaxed.

## Independent artifact inspection

Downloaded both archives through GitHub Actions, computed SHA-256 over the actual ZIP bytes locally, and compared against GitHub metadata. Opened all entries, recomputed each candidate SHA-256 and matched digest index exactly (61/61 each; 62 entries including index; no missing/extra candidates). Compared parsed candidates across executions: **all 61 identical after excluding only top-level captured_at/source/head_sha** for this reproducibility comparison; no normalization of response, request, IDs, state or metadata. Actual candidate normalization remains empty. PR run's test merge tree equals push commit tree.

| Artifact | Size | SHA-256 (verified locally) |
|---|---:|---|
| [16836003247](https://github.com/chung6a8m/MyInvenTree/actions/runs/49447215782/artifacts/16836003247) (push) | 142719 bytes | `9136b4cb995270fc6e843c0b03068c959470424b4d8803e8c44335e6ef26110d` |
| [16837210870](https://github.com/chung6a8m/MyInvenTree/actions/runs/49447220857/artifacts/16837210870) (PR) | 142798 bytes | `7bc2b8e6a03c4445d8be03e24d86843e3e3da54f013ca211cd1d8bdd70e1991e` |

A separate local check reconstructed the expected route/method/actor/body/CSRF/status/state sequence from the pinned manifest and actual seed bindings; checked all 61 IDs, actual request fields, statuses, provenance and state deltas; sequential before/after continuity and initial/final equality passed. CI ran the repository validator directly. No claim of full raw wire equality, archive persistence beyond Actions retention (7 days), or local execution of Django/.NET. The two verified ZIPs are review evidence; this durable record remains after artifact expiry. Recapture exact pinned source if archive unavailable; do not invent a fixture or substitute this projection for a complete contract.

## Per-family observed outcomes (45 cases)

Every row represents the 5 separately captured case IDs `p2-{prefix}-{list|detail|options-create|options-edit|anonymous}`. The first four return 200 for synthetic superuser; anonymous detail returns 401. JSON responses use application/json. All 45 have equal before/after scoped snapshots.

| Prefix | Task | list | detail | OPTIONS create | OPTIONS edit | anonymous detail |
|---|---:|---:|---:|---:|---:|---:|
| cat | 11 | 200 | 200 | 200 | 200 | 401 |
| part | 12 | 200 | 200 | 200 | 200 | 401 |
| template | 13 | 200 | 200 | 200 | 200 | 401 |
| category-param | 13 | 200 | 200 | 200 | 200 | 401 |
| param | 13 | 200 | 200 | 200 | 200 | 401 |
| company | 14 | 200 | 200 | 200 | 200 | 401 |
| manufacturer | 15 | 200 | 200 | 200 | 200 | 401 |
| supplier | 15 | 200 | 200 | 200 | 200 | 401 |
| attachment | 16 | 200 | 200 | 200 | 200 | 401 |

## Additional observations (16 cases)

| Case ID (p2- prefix) | Actual | Reviewed behavior / state |
|---|---:|---|
| cat-tree | 200 | bare array, order 2,1,3; child 3 parent 1; unchanged |
| cat-readonly-list | 200 | count 3, first page 2,1; model-wide permission; unchanged |
| cat-readonly-other | 200 | category 2 visible; target 404 proposed for actor with only A grant; unchanged |
| cat-restricted-detail | 403 | permission-denied JSON; unchanged |
| cat-readonly-options | 200 | actions only GET despite Allow GET,PUT,PATCH,DELETE,HEAD,OPTIONS; unchanged |
| cat-create-denied | 403 | read-only actor denied create; unchanged |
| cat-create-csrf | 403 | invalid CSRF request header; response detail redacted; unchanged |
| cat-revoked | 401 | stale session replay after real logout; unchanged |
| cat-create | 201 | new category pk 4, parent 1; names/description/structural captured |
| cat-invalid-parent | 400 | parent field error (message redacted); unchanged |
| cat-patch | 200 | pk 4 description becomes P2 edited; other rows unchanged |
| cat-cycle | 400 | self-parent rejected, parent field error (message redacted); unchanged |
| cat-delete | 204 | no body/content-type, pk 4 removed; both cascade flags false |
| instance-info | 200 | attachment_count=1, parameter_count=1, note_count=0; conditional scope, unchanged |
| param-restricted-list | 200 | bare empty array (no limit in this request); unchanged; not 403 |
| attachment-restricted-detail | 403 | detail redacted; unchanged |

Total statuses: 43×200, 1×201, 1×204, 2×400, 10×401, 4×403. Methods: 35 GET, 19 OPTIONS, 4 POST, 2 PATCH, 1 DELETE. Actors: 39 superuser, 9 anonymous, 5 editor, 4 read-only, 3 restricted, 1 revoked. Task counts: 18/5/17/5/10/6 (Task 11–16). 60 JSON bodies, one empty DELETE, no redirects. 58/61 before/after snapshots equal; three intended category mutations only. All nine other-table counts unchanged, including stock=0; initial/final snapshot equal. This is **not** proof of every column/side effect, audit history, grants, file data or PostgreSQL concurrency: snapshot contains five category columns and nine table counts, not full rows elsewhere.

## Findings that must inform later tasks

1. **Authorization / D-P2-02.** Upstream category read-only actor can read other category and list count=3; exact object grants must instead filter before counts/paging/tree expansion and deny other object. Upstream OPTIONS Allow is not a user-specific authorization signal; actions only GET for read-only. Do not blindly enable PUT/PATCH/DELETE from Allow. Generic parameter/attachment linked-model rights differ from exact parent-object ACL. Restricted parameter list returns 200 empty array in the captured unpaginated request; target collection/parent policy and shape are an explicit design review decision, not a fake empty response. Existing P1 Part denial remains until separately reviewed. Test collection-only, creator grants/rollback, admin-like explicit grants, cross-object reads and revoke concurrency before implementation. Capture actual wall-clock expiry separately (revoked replay is not expiry).
2. **Category / Task 11.** Category search with limit=2, ordering=name returns total=3 and page pk 3,2; tree endpoint bare array. Create response part_count/subcategories are null, subsequent patch yields 0; don't conflate these. Parent is related-field metadata; name required; structural optional/default false. Both parent validation cases return 400 with parent field key, exact text redacted. Recapture actual pathstring/next URL with safe source-reviewed projection, legitimate moves, descendant/cycle, structural transitions, nonempty delete and concurrent tree cases before code.
3. **Part / Task 12.** OPTIONS POST includes nested initial_stock, initial_supplier, duplicate and copy_category_parameters default=true. The P2 UI and adapter must explicitly exclude unsupported side effects; category parameter copying needs approved behavior (including default). Actual upstream stock-derived values in the synthetic seed are zero, not permission to return fabricated stock values in P2. No Part writes captured in Task 10.
4. **Parameters / Task 13.** Actual model_type response uses dotted `part.part` even though query uses `part`; choice values use dotted labels; unique options 0 none, 1 model-type, 2 global. Text value has data_numeric=null. Need capture numeric/units/checkbox, inherited defaults, uniqueness, parent authorization and template write restrictions. Use explicit alias handling, not arbitrary content type resolution.
5. **Company/sourcing / Tasks 14–15.** Actual Company multi-role flags and linked counts 1/1; manufacturer and supplier links agree with base Part. Supplier pack_quantity is string "1", pack_quantity_native numeric 1.0 (read-only metadata), primary true despite form default=false. Do not assume this one value defines conversion/rounding/uniqueness or primary transition. Capture incompatible units, duplicate SKU/MPN, role/relationship lifecycle and concurrent primary changes. Pricing remains conditional; no stock/procurement fake values.
6. **Attachment / Task 16.** Part metadata has model_type=part (short label, unlike Parameter), model_id=1, file_size=18, filename=p2.txt; actual file URL redacted; no HTTP file bytes captured. OPTIONS advertises multipart/form-data, external link and generic model types; narrow target transport and parent set. Pinned [attachment choices validator](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/common/validators.py#L85-L108) uses InvenTreeAttachmentMixin. [PartCategory](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/part/models.py#L64-L71) lacks this mixin, unlike [Part](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/part/models.py#L464-L477) and [Company/ManufacturerPart/SupplierPart](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/company/models.py). Captured OPTIONS includes the four short labels, not PartCategory. Revise proposed D-P2-04 parent allowlist to Part, Company, ManufacturerPart, SupplierPart; only Part metadata was actually exercised. Capture each selected parent and upload/download/HEAD/ACL/bytes before Task 16. No category attachment promise.
7. **Evidence quality / scope.** 36/61 response bodies contain at least one redacted value (715 total redaction markers); redactions include metadata labels/type strings, URL/path, timestamps and error messages. Accept these as scrubbed discovery evidence for observed statuses, shape and retained values only, not exact golden wire fixtures. Need targeted safe text projection/review for required fields. Capture browser network journey for selected P2 paths, actual upstream expiry, additional per-resource mutations and permission variants; preserve original P0 fixture gate. No full user-facing P2 workflow or target implementation tested by these upstream observations.

## Disposition

All 61 are **captured and reviewed as first-slice sanitized observations** (no missing or mismatching cases on the two runs). They are not canonical fixtures, a frozen denominator, or .NET Verified parity. WF-03/04/11 remain Not assessed; P1 regressions PASS on executable head. No owner-approved design/authorization divergence or merge yet. Retain proposed 18–27 ED for Tasks 11–17 (+25% contingency 23–34 ED); findings support the additional effort, but actual resource estimates remain provisional until detailed scope/owner review. Task 10 gate open: missing P2 browser route evidence, true expiry, independently executed RED history, exact text projection where needed and approved D-P2-01–05/frozen scope; explicitly decide capture completeness before merge. No Task 11 starts.
