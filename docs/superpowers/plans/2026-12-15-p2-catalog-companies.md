# MyInvenTree P2 — Catalog & Companies Implementation Plan

> **For agentic workers:** Use `superpowers:subagent-driven-development` or `superpowers:executing-plans` if available. Execute task-by-task; stop at review gates. Checkboxes record actual evidence, not intent. Do not claim RED/GREEN, parity or owner approval without evidence.

**Status:** Approved — 2026-12-15 (UTC+07). Owner approved this Implementation Plan P2 and authorized committing the document to the repository. Task 10 technical discovery and detailed owner approval complete; separate review/closeout/merge authorization recorded in [Task 10 closeout](../../compatibility/task10-closeout.md). Task 10 closure is effective upon successful PR #10 merge. Task 11 technical acceptance PASS and owner authorized closeout/merge; [Task 11 closeout](../../compatibility/task11-closeout.md) becomes effective on PR #11 merge. Task 12 technical acceptance PASS and conditional owner closeout/merge authorization recorded in [Task 12 closeout](../../compatibility/task12-closeout.md), effective on PR #12 merge. Task 13 scoped technical acceptance PASS and owner-authorized closeout documented in [Task 13 closeout](../../compatibility/task13-closeout.md), effective only upon PR #13 merge. Tasks 14–17 have not started; P2 exit remains open.

**Owner approval record — 2026-12-15 (UTC+07):** The project owner stated in ChatGPT: “Tôi phê duyệt Implementation Plan P2, commit tài liệu vào repository”. This is a transcription of the owner's approval of the plan, its proposed directions and planning basis, not an independent GitHub review or signature. The detailed design/scope dispositions, captured case inventory, deviations and task/phase acceptance remain subject to the review gates below; this approval does not certify implementation, tests, or P2 parity.

**Goal:** Complete WF-03 (Part/category/parameters), WF-04 (companies/sourcing) and the attachment slice of WF-11 through real pinned React + .NET HTTP + PostgreSQL. Maintain WF-01/WF-02 security/metadata regressions and prepare an explicit P3 handoff.

**Architecture:** Extend P1 modular monolith, API compatibility adapter, Core domain/application and Infrastructure persistence; retain one PostgreSQL database and existing DbContext. Inventory remains the sole owner of stock mutations. Protected attachment storage is a proposed P2 decision (see D-P2-04).

**Tech stack:** ASP.NET Core 10, .NET 10 SDK, EF Core 10/Npgsql, PostgreSQL 17, xUnit, Testcontainers, Playwright/Chromium, pinned React and lockfile, PowerShell 7 Linux x64 Debug/Release CI. Use versions already pinned by the repository, no speculative dependency upgrade.

**Implementation base:** MyInvenTree main `b1573a11a1ba9253f614c80d5069b04e4c534e00` ([commit](https://github.com/chung6a8m/MyInvenTree/commit/b1573a11a1ba9253f614c80d5069b04e4c534e00)); recheck main at execution. Upstream InvenTree `1.7.6` @ `0a803ef22a736a479439a73d4776ed26abb59924` ([UPSTREAM](https://github.com/chung6a8m/MyInvenTree/blob/b1573a11a1ba9253f614c80d5069b04e4c534e00/UPSTREAM.md)).

**Spec:** [Port strategy](https://github.com/chung6a8m/MyInvenTree/blob/b1573a11a1ba9253f614c80d5069b04e4c534e00/docs/superpowers/specs/2026-12-14-port-strategy-design.md), [MVP scope and P1 gate](https://github.com/chung6a8m/MyInvenTree/blob/b1573a11a1ba9253f614c80d5069b04e4c534e00/docs/mvp-scope.md), [P0–P1 plan](https://github.com/chung6a8m/MyInvenTree/blob/b1573a11a1ba9253f614c80d5069b04e4c534e00/docs/superpowers/plans/2026-12-14-p0-p1-foundations.md), [P1 acceptance/T9-D01–D08](https://github.com/chung6a8m/MyInvenTree/blob/b1573a11a1ba9253f614c80d5069b04e4c534e00/docs/compatibility/task9-review.md), [matrix](https://github.com/chung6a8m/MyInvenTree/blob/b1573a11a1ba9253f614c80d5069b04e4c534e00/docs/compatibility/matrix.md).

Repository document: `docs/superpowers/plans/2026-12-15-p2-catalog-companies.md`.

## 1. Entry state and acceptance scope

P0 PASS (7/7); P1 PASS (scoped foundation) following owner acceptance of T9-D01–D08 and [PR #9](https://github.com/chung6a8m/MyInvenTree/pull/9) merge `d2e1503f08387a274010429764b7098232740036`. Recorded [round-3 CI](https://github.com/chung6a8m/MyInvenTree/actions/runs/49438515640) on reviewed executable code `e42afab41a661c8ee13324a51bb48514bc51a3bb`: 36/36 .NET + 8/8 real Chromium + 4/4 sanitizer per Debug/Release; 11/11 canonical fixture validation. These are historical P1 results, not newly executed tests or full upstream parity. WF-03/04/11 remain Not assessed at planning time.

| Workflow | Scope / acceptance |
| --- | --- |
| WF-03 MUST P2 | PartCategory hierarchy and Part create/read/update/search/filter/pagination, selected lifecycle and parameter templates/values; actual browser persists data; validation errors and permissions; all selected use cases have contracts and DB tests. |
| WF-04 MUST P2 | Company CRUD and role flags, ManufacturerPart and SupplierPart CRUD/search/link; reject invalid relations; minimal supplier pricing if required by selected UI or confirmed P4 dependency. |
| WF-11 MUST P2 slice | Essential attachments to selected Catalog/Companies resources; upload/list/read/download/delete, real bytes, size/hash, denied download and object ACL. Barcode P3 and report/label P7 remain unverified. |
| WF-01/02 regression | Existing password session/CSRF/HTTPS, metadata method/context and permissions, logout/replay/expiry; revise phase-specific P1 no-write assertions only by reviewed scope delta. |

D-01 Greenfield remains Approved: no existing production data import or importer is required. Synthetic seed and schema migration are required; user-facing bulk import/export only if separately scoped. No production migration/rehearsal, Python plugins, MFA/SSO/token clients, full settings management, broad Django admin, notification service or dependency upgrade. No inventory, stock/batch/serial mutation, BOM/build/order, advanced pricing or stock-derived aggregates. Contacts/addresses/advanced parameter and unit types are conditional scope decisions, not automatically promised. Basic lifecycle/delete must be selected explicitly; do not mark a required workflow Verified by hiding missing required behavior.

## 2. Global constraints and decisions

- Baseline exact SHA, isolated clean upstream checkout and synthetic data. Source inspection is discovery, not capture. Capture exact route/method/headers/body/metadata/error/state and permission cases BEFORE corresponding code. Do not write fake expected fixtures or replay captures at runtime.
- Keep all 11 canonical P0 fixtures unchanged. Extend validator with a separate reviewed P2 inventory/manifest (or reviewed versioned extension preserving the original gate); candidate captures and canonical promotions are distinct. Normalize only explicitly enumerated volatile fields/IDs; never hide differences in ACL, relationships, numeric data or state. No secret/cookies/passwords/raw unsanitized artifacts in Git/CI.
- Keep Core independent of EF and ASP.NET. DTO snake_case/`pk`, explicit write allowlist, missing vs null semantics, field errors and status follow captured selected contract. Reject unsupported non-default mutation options and invalid relationships; do not silently ignore an initial-stock request.
- Maintain same-origin HTTPS, server session, CSRF and exact grants (T9-D07). Collection grant is NOT wildcard. Authorization before filter/pagination/aggregate/count and download, also on related IDs, nested details, OPTIONS and each item of any supported bulk operation. New object authorization must be intentional, transaction-safe, audited; no implicit broad staff/superuser bypass.
- All persistence tests use real isolated PostgreSQL, EF CLI-generated migration/designer/snapshot; migrate clean twice, upgrade populated P1 DB, validate constraints and retained identities/grants. No host auto-migration or production seed. Reuse existing DbContext; no duplicate Part stores/routes. No global write-enable or network mocks for acceptance.
- Numeric semantics: preserve original textual representation where contract requires; use `decimal` for quantity/money, explicit precision/scale/rounding, unit conversions with reviewed capability limits; no implicit float parsing for stock or money. Parameter numeric projection semantics must be captured; no fake numbers. Uniqueness and null/case behavior need explicit tests.
- Preserve source provenance and lockfile; overlays reproducible exact-anchor changes only. Enable only proven routes/actions. Never present unsupported Inventory/BOM/pricing/notes/tag/notification data as zero or empty. No fake capabilities or stock creation through Part forms.
- Test first for every new behavior, independently run failing test against prior implementation when practical; record exact code/run and reason. If historical RED cannot be independently run, disclose explicitly; T9-D08 was a historical acceptance, not a blanket waiver for P2. GREEN must be on reviewed code. Require Debug/Release Linux x64, mandatory tests no skips; owner approval before scope divergences and merge/gate closure.

### Approved planning directions — detailed decisions to resolve in Task 10

| ID | Proposal / required disposition |
| --- | --- |
| D-P2-01 | Retain `long` IDs for catalog API entities; use generated positive IDs (identity/sequence) within React safe integer handling; preserve P1 Part IDs and grant bindings, prove sequence after populated upgrade. No global GUID migration. Use one DbContext and explicit FK/typed parent relations rather than generic Django schema. |
| D-P2-02 | Exact-grant list filtering and new-object grant provisioning. Proposed: keep exact `view/add/change/delete` per resource/ID; collection permission to access collection/create plus separately authorized parent links; create only an approved, bounded set of object grants atomically for a permitted creator under server policy (or approved explicit provisioning equivalent). Never let client specify grants; define view-after-create, multi-user grant provisioning/revoke and roles projection. Requires owner review; capture differences vs upstream model-level permissions. |
| D-P2-03 | Select lifecycle and feature boundary. Propose safe empty/unreferenced delete where capture supports; block destructive cascading/reparenting/bulk operations not selected, explicit divergence if upstream differs. Capture duplicate/revision/template/locked/active settings and allowed relationships. Reject initial_stock, copy BOM/tests and stock-related writes; initial_supplier either implement atomically in Task 15 or explicitly exclude in UI/server. Capture category parameter inheritance and unit/choice scope; define whether contact/address/price-break and image support are needed. |
| D-P2-04 | Protected file backend. Propose configured private filesystem outside wwwroot, opaque key, bounded streamed upload, content policy and hash, stage/commit/reconcile with persistent pending/deletion state. Alternative transactional DB-backed blobs if size/ops study justifies. Never choose an arbitrary public media path or insecure direct link. Define limits, allowed types, backup consistency, repair, ACL and operational restrictions. No blanket approval of multipart transport; capture and review T9-D06 scope expansion. |
| D-P2-05 | Retire P1 metadata-only route and global mutation guard incrementally; keep actual pinned React components, gate each enabled route/form on implemented capability plus actual permissions. Document approved phase-specific differences to original canonical metadata (Allow/action/fields) without rewriting fixtures or disabling security tests. |

Decisions may be revised by capture. Any required workflow narrowed below approved acceptance needs explicit scope change, not a silent omission. Record decision, upstream evidence, impact, tests, approver and date in P2 review/ADR as appropriate.

## 3. Source-audited route inventory — candidate, not live verified

Pinned router: [InvenTree/urls.py](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/InvenTree/urls.py); [part/api.py L1523–1660](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/part/api.py#L1523-L1660), [company/api.py L539–617](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/company/api.py#L539-L617), [common/api.py L2033–2189](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/common/api.py#L2033-L2189). Collection/detail below means audit each client-used method separately, not blanket enabling CRUD. Capture exact filters/query aliases, method/OPTIONS and status, slash/HEAD/Accept for selected callers.

| Family | Source-audited routes | Task |
| --- | --- | --- |
| Category | `/api/part/category/`, `/api/part/category/{pk}/`, `/api/part/category/tree/` | 11 |
| Part | `/api/part/`, `/api/part/{pk}/` | 12 |
| Parameters | `/api/parameter/template/`, `/api/parameter/template/{pk}/`, `/api/part/category/parameters/`, `/api/part/category/parameters/{pk}/`, `/api/parameter/`, `/api/parameter/{pk}/` | 13 |
| Company | `/api/company/`, `/api/company/{pk}/` | 14 |
| ManufacturerPart | `/api/company/part/manufacturer/`, `/api/company/part/manufacturer/{pk}/` | 15 |
| SupplierPart | `/api/company/part/`, `/api/company/part/{pk}/` | 15 |
| Conditional PriceBreak | `/api/company/price-break/`, `/api/company/price-break/{pk}/` | 15 (if scope confirmed) |
| Attachment | `/api/attachment/`, `/api/attachment/{pk}/`; actual file URLs, MIME and multipart fields to capture | 16 |
| Dependencies | `/api/instance-info/` (actual counts/ACL; only if needed); `/api/contenttype/`, `/api/selection/`, `/api/tag/`, `/api/company/contact/`, `/api/company/address/` only if chosen browser paths require them and scope is approved | 10 + owning task |

Seven deferred T9 routes: recapture `/api/parameter/` and `/api/instance-info/` for real selected consumers; keep notifications, tags (unless required/approved), Part BOM validation, requirements, serial numbers unavailable. Counts must only reflect implemented/authorized resource data; don't claim zero notes when notes unsupported. Re-evaluate detail UI to avoid missing-route loops. Capture file URL access separately; not inferred from Attachment JSON.

### Model audit references and invariants

- [part/models.py L64–210](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/part/models.py#L64-L210): structural category cannot contain direct Parts; cannot become structural if direct Parts exist; custom delete and tree semantics. Capture delete flags (children/parts) and select bounded behavior. [L1039–1145](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/part/models.py#L1039-L1145): duplicate IPN setting, revision relationship, unique tuple and null vs blank distinction, structural check; do not guess database collation. [PartSerializer.create](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/part/serializers.py#L980-L1060): duplicate/BOM, category parameter copy, initial_stock and initial_supplier have side effects; explicitly bound each option.
- [PartCategoryParameterTemplate](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/part/models.py#L351-L430): unique category/template, default normalization and unit validation. [common/models.py L3068–3186](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/common/models.py#L3068-L3186): choices, unit validation, numeric projection, template uniqueness scopes (none/model/global) and normalized units. Audit template fields/choices and inherited category precedence; no plugin validation promise.
- [company/models.py L563–665](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/company/models.py#L563-L665): manufacturer tuple `(part, manufacturer, MPN)`, nullable values and role/purchaseable choice constraints. [L682–835](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/company/models.py#L682-L835): supplier tuple `(part, supplier, SKU)`, `pack_quantity` blank → `1`, compatible units and positive native value, linked manufacturer same Part. Capture role enforcement vs UI choices and conditional price semantics. Supplier available stock is not Inventory on-hand.
- [common/api.py L910–1009](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/common/api.py#L910-L1009): attachment list/detail/update/delete permissions, upload user, filename rename. Selected object-specific ACL must be at least as restrictive as approved policy, capture deliberate differences; parent `model_type/model_id` must never allow arbitrary object access.

## 4. Data design (proposed, not final schema)

Existing `src/MyInvenTree.Infrastructure/Persistence/CatalogPart.cs` is a `long Id` persisted read model. Extend it and migrate existing rows, don't create a parallel Part table. Keep names/PKs and exact permission keys consistent. Proposed new mapped models: CatalogCategory (self ParentId, structural), ParameterTemplate, CategoryParameterTemplate (unique category/template), PartParameter (PartId + TemplateId, uniqueness per captured rule), Company (role flags), ManufacturerPart (PartId + CompanyId), SupplierPart (PartId + CompanyId, optional ManufacturerPartId), conditional SupplierPriceBreak, Attachment (typed authorized parent reference, storage key, bytes/hash/size/status, actor/time). Persist actor/audit history for selected writes; don't expose unimplemented audit panels as complete. Prefer enforceable FK and checks; for polymorphic attachment parents use typed FK(s) + check exactly one, or another reviewed referentially safe design. Derive path/counts from real authorized rows. A composite FK or equivalent transaction-safe invariant must enforce supplier/manufacturer base-Part match. Protect concurrent tree reparenting and duplicate keys with locking/constraints, not check-then-save alone. Delete/restrict behaviors depend on captures and approved lifecycle. Inventory references default location/default stock values are deferred, except explicitly supported scalar settings; no placeholder FK to nonexistent tables.

## 5. Tasks (one independently reviewable PR per task; numbers are not PR IDs)

### Task 10 — P2 contract discovery, scope & authorization design (2–3 ED)

**Depends on:** merged P1 exit. **Files:** Create proposed `docs/compatibility/p2-contract-inventory.md`, `docs/compatibility/p2-review.md`, `scripts/capture-p2-catalog.py`, `.github/workflows/capture-p2-catalog.yml`, `tests/scripts/test_capture_p2_catalog.py`, `tests/Compatibility/Fixtures/p2/README.md` and reviewed manifest; Modify P2 plan/matrix. Reuse capture loaders and scrubbers from Tasks 7–9, baseline verifier, not P0 spike runtime. No Catalog implementation.

- [x] Step 1 — Reconfirm clean main SHA, existing P1 tests and source provenance; audit actual pinned React route/menu/forms/tables/related selects; inventory all required requests and conditional dependencies (including disabled T9 routes). Record selected workflow and actor matrix.
- [x] Step 2 — Define test manifest by workflow, with stable case IDs, source path, role, preconditions, method, route/query, expected response/status/headers, state assertions, owner task. Include admin-like explicitly granted actor, read-only/restricted, cross-object denial, anonymous, expired/revoked, invalid CSRF; unsafe methods and collection filters. Write validator/sanitizer negative tests (wrong SHA, duplicate ID, credentials, unsupported normalization, missing state for mutations); run RED then GREEN.
- [x] Step 3 — Run live upstream capture against isolated clean baseline, initialize required MFA setting before real sessions as P0 learned; use real browser/session, separate synthetic fixtures per case and state snapshot. Capture representative list/detail/write/OPTIONS, invalid and denied paths. Record optional dependencies discovered; no raw session/credentials in artifacts. Each later task adds its full capture before implementation.
- [x] Step 4 — Review artifact SHA-256, IDs, metadata/state, scrub rules and source; freeze required cases and scope/decision D-P2-01–05. Record specific approved policy for new-object grants, delete, capability, units, media. Set `Captured` only for reviewed real cases; no Verified. Keep original 11/11 gate.
- [x] Step 5 — Scoped review/closeout and separate owner merge authorization recorded; **completion effective only on successful [PR #10 merge](https://github.com/chung6a8m/MyInvenTree/pull/10)**. The 157 observations are frozen for Task 10, not the P2 acceptance denominator. Re-estimate Tasks 11–17: 18–27 ED (23–34 ED with contingency).

**Current evidence:** [source-audited inventory](../../compatibility/p2-contract-inventory.md), [proposed design](../../compatibility/p2-review.md), [round-2 evidence](../../compatibility/p2-round2-evidence.md). On executable head `2a90805`, 6/6 workflows PASS, 61/61 first-slice live observations reviewed and both archive digests verified. P1 Debug/Release regressions and 11 original canonical fixtures PASS. Historical round-2 record: exact scope/denominator and decisions awaited owner; independent historical RED absent and browser/expiry evidence then outstanding. See final scoped review below. Revised D-P2-04 proposes four supported parents (not PartCategory); provisional remaining estimate 18–27 ED retained pending owner review. No canonical promotion, merge, Task 11 or P2 Verified.

**Supplemental evidence / owner package:** [D-P2-01–05](../../compatibility/p2-decisions.md) and [gap register](../../compatibility/p2-discovery-gaps.md) separate Task 10 discovery (proposed 157 observations, 61 original + 96 supplemental) from mandatory owning-task pre-implementation cases. On executable `69d879f`, 157/157 scoped discovery observations and five artifact digests independently reviewed; push/PR capture and all regression workflows PASS. Actual natural short-TTL expiry and unmodified upstream Chromium read/form-open discovery 13/13 complete. See [final evidence](../../compatibility/p2-discovery-gaps.md#final-scoped-technical-review--2026-12-15-utc07). Proposed freeze applies to Task 10 only; owner must approve D-P2-01–05, divergences, remaining capture/test allocation, historical RED limitation and revised 18–27 ED remaining (+25% rounded 23–34 ED). Step checkboxes remain open pending owner gate and remaining explicit limitations; no false completion or frozen final P2 denominator.

**Owner disposition (2026-12-15 UTC+07):** [verbatim approval](../../compatibility/p2-decisions.md#owner-approval-record--2026-12-15-utc07) approves all eight requested items including D-P2-01–05, the 157-observation scoped discovery freeze, documented differences/limitations and owning-task test requirements. Steps 1 and 4 scope/technical review satisfied; Steps 2–3 evidence is accepted only within documented limits (no invented historical RED or isolated-per-case/target-write proof); final integration Step 5 remains open. No test waiver for Tasks 11–17. Original checkbox wording retained for traceability, with no claim that all historical subrequirements were literally met. Owner explicitly directed no automatic merge or Task 11 start.

**Exit / closeout disposition (2026-12-15 UTC+07):** P2 entry/design scope approved; mandatory route/case register and first-slice captures reviewed; baseline/regression and sanitizer checks passed on reviewed executable. Checkboxes 1–4 record the owner-accepted scoped deliverables, NOT literal completion of all original subrequirements: Step 2 lacks independently observed historical RED; Step 3 used a shared disposable seeded oracle and browser read/form-open, not isolated-per-case or target write proof. These limitations are accepted only for Task 10; missing capture blocks owning implementation. Step 5 is effective on successful PR merge. See [closeout](../../compatibility/task10-closeout.md). Task 11 start remains separately authorized.

### Task 11 — PartCategory hierarchy, persistence and real Category UI (2–3 ED)

**Depends on:** 10. **Files (proposed):** Create `src/MyInvenTree.Core/Modules/Catalog/Categories/`, `src/MyInvenTree.Infrastructure/Persistence/CatalogCategory.cs` and application persistence implementation, `src/MyInvenTree.Api/Compatibility/CategoryEndpoints.cs`/metadata provider; Modify `MyInvenTreeDbContext.cs`, `Program.cs`, `IOptionsMetadataProvider.cs`, `scripts/apply-task9-overlays.py`; Add generated migration, `tests/Unit/CategoryRulesTests.cs`, `tests/Integration/CategoryApiTests.cs`, `tests/Compatibility/CategoryContractTests.cs`, selected browser spec and seed extension. Names of new files are proposed, align with repo conventions at execution.

- [x] Step 1 — Capture category root/child list and tree, create/edit/move/delete and OPTIONS; actual filter/ordering/path/count, structural, default_keywords, unknown parent, self/descendant cycle, structural transition with direct Parts, duplicate name behavior, deletion flags/nonempty semantics, anonymous/forbidden and cross-object lookup.
- [x] Step 2 — Write unit/DB/HTTP/contract/browser tests; observe expected failures independently. Include conflicting concurrent reparent requests and parent delete vs child create, no orphan/cycle; reject unauthorized nested parent disclosure.
- [x] Step 3 — Implement application use cases, EF self-FK/indexes and transaction/locking guard; add nullable CategoryId to existing Part with correct mapping, preserve P1 data. Generate migration; test clean twice and P1 upgrade with data/grants. Define authorized derived path/counts from real rows. Do not implement default stock location mutation.
- [x] Step 4 — Add adapter, exact selected filters/pagination/order/OPTIONS and field errors. Implement D-P2-02 collection/create grants as approved; read-only OPTIONS no state change. Restore real category view/tree with only category actions supported; Part write stays disabled until Task 12. Use actual browser path with real DB.
- [x] Step 5 — Green Debug/Release, compare live contracts and final state, record dispositions/CI, review and merge.

**Exit:** category create/edit/search/tree persists, cycle/structural/ACL/delete negative cases safe, migration upgrade clean; no fake Part list or stock. Dependent features not exposed until ready.

**Closeout disposition (2026-12-15 UTC+07):** [Task 11 closeout](../../compatibility/task11-closeout.md). Step 1: 103 owning-task oracle candidates (prior independent archive/file verification). Step 2: independent pre-implementation RED 7/7 for initial target cases, later regression/Chromium additions verified GREEN; no claim every final test has separate RED. Step 3: migration/snapshot authored manually without local SDK, real EF/PostgreSQL migration and populated upgrade tests PASS. Step 4: selected scoped adapter and Category-only pinned React with documented differences; no standalone proposed CategoryContractTests file required by actual organization. Step 5: executable `000e48b` all five PR workflows PASS; closure effective only on successful [PR #11 merge](https://github.com/chung6a8m/MyInvenTree/pull/11). No full WF-03 parity or authorization to start Task 12.

### Task 12 — Part vertical slice: actual create/read/update/search and lifecycle (3–4 ED)

**Depends on:** 11. **Files:** Modify existing `src/MyInvenTree.Infrastructure/Persistence/CatalogPart.cs`, `MyInvenTreeDbContext.cs`, `src/MyInvenTree.Api/Compatibility/OptionsEndpoints.cs`, `PartCollectionMetadataProvider.cs`, `PartAdditionalFieldMetadata.cs`, `src/MyInvenTree.Core/Contracts/IOptionsMetadataProvider.cs`, `Program.cs`, overlays. Create proposed `Core/Modules/Catalog/Parts/`, `Api/Compatibility/PartEndpoints.cs` and DTOs, generated migration; `tests/Unit/PartRulesTests.cs`, `tests/Integration/PartApiTests.cs`, `tests/Compatibility/PartContractTests.cs`, `src/MyInvenTree.Web/e2e/P2Catalog.spec.ts`. Avoid duplicate GET/HEAD route registration; keep one canonical Part state.

- [x] Step 1 — Capture Part list and real create/update/detail/delete in selected scope; name/IPN/revision/units/flags/category/locked/active rules, defaults/read-only fields, duplicate IPN settings case/null/blank, filter/search/pagination, related expansions, absent vs null PATCH, missing/denied FK and field errors. Audit `duplicate`, `initial_stock`, `initial_supplier`, `copy_category_parameters`, images and metadata. Freeze method/action set; unsupported effects reject explicitly, including direct API bypass.
- [x] Step 2 — Write RED tests for real POST → read → PATCH → search, field validation, unique conflict incl concurrent insert, category structural rule, invalid related ID, resource authorization and create-grant atomicity, missing/null updates, readonly or unsupported fields and no partial mutation; test rollback and persistence across session/host restart. Audit sensitive related fields/counts.
- [x] Step 3 — Extend Part schema and service; define settings-backed validation and bounded write DTO, database uniqueness constraints matching chosen captured semantics (case/nullable/blank), EF-generated migration. Enforce no inventory writes. Sequence-generated IDs must follow seeded existing max, retain P1 Part data and object grants on upgrade. Document future relations/constraints for P3/P5.
- [x] Step 4 — Build list/detail/write endpoints, permission-aware metadata, actual role exposure; allow approved Part/category submit paths only, reenable actual pinned Part table and detail/edit UI without global unlock. Hide unavailable stock quantities, related panels and controls; do not send fake zero results. Update P1 test expectations only for deliberate phase change: P1 fixture bytes retained, compare unchanged form/security semantics and reviewed Allow/action/field deltas; preview disabled-submit case becomes supported-write test plus unsupported-submit negative, not deleted coverage.
- [x] Step 5 — Browser creates and edits a new Part then finds it through selected search/filter/page; verify DB state independently; read-only/forbidden actor cannot mutate by UI/HTTP. Debug/Release and compatibility review; merge after approval.

**Exit:** WF-03 Part/category subset works with actual persistence; no Part creation via test-only seed in E2E happy path, no duplicate tables or routes, no stock mutation. WF-03 overall not yet Verified until parameters and final gate.

**Closeout disposition (2026-12-15 UTC+07):** [Task 12 closeout](../../compatibility/task12-closeout.md). Scoped evidence: 114 per policy + 52 supplemental; six initial independent RED cases; actual EF/PostgreSQL migration authored manually, not generated locally; tests organized in PartApiTests/PartPersistenceTests, OptionsMetadataContractTests and Bootstrap.spec rather than every proposed file. Both profiles 16 dedicated Part, 66 full .NET and 11 actual Chromium PASS on `fef0bcb`. Documented scope differences and deferred effects remain; no claim every final test has independent RED or all upstream cases are target parity. Step 5 and task completion effective only when [PR #12](https://github.com/chung6a8m/MyInvenTree/pull/12) reports merged into main. No Task 13 start or full WF-03/P2 exit claim.

### Task 13 — Parameters and category defaults (1–2 ED)

**Depends on:** 11–12. **Files:** Create proposed `Core/Modules/Catalog/Parameters/`, persistence models `ParameterTemplate.cs`, `CategoryParameterTemplate.cs`, `PartParameter.cs`, `Api/Compatibility/ParameterEndpoints.cs` and provider; modify DbContext, Part create application service and frontend overlays; generated migration, `ParameterRulesTests.cs`, `ParameterApiTests.cs`, `ParameterContractTests.cs`, extend P2 browser spec.

- [x] Step 1 — Capture template CRUD, category template assignment, Part parameter CRUD, generic model-type/id filters/choices/units/checkbox, optional selection list dependency and category inherited copy behavior including duplicates/precedence. Determine exact supported template types and uniqueness scope. Capture unsupported types, invalid choice, incompatible units and duplicate values. Verify whether role projection allows template admin actions; no blanket staff role.
- [x] Step 2 — RED tests for category/template uniqueness, valid and invalid defaults, inherited copy on new Part (if selected), no duplicate on retries/updates, invalid choice/unit, template uniqueness normalization and Part ACL, generic model-type spoof and template delete with references. Include concurrent uniqueness cases for selected rules.
- [x] Step 3 — Implement EF models and migration, typed parent link, application validation and selected numeric projection/normalization; preserve raw data string. Support only reviewed units/choices/template types; reject unsupported configurations and capture accepted limitations. Copy defaults inside Part create transaction when requested and supported; no stock or unrelated plugin side effects.
- [x] Step 4 — Implement adapter/OPTIONS and real parameter UI. Reopen T9 parameter consumer only on supported resources; instance-info counts either authorized true counts or keep unsupported consumer disabled pending Task 16. Do not fake notes/attachments. Browser creates template/assignment, saves Part parameter, reloads, sees invalid input rejected.
- [x] Step 5 — Green, compare contract + state, review/merge; WF-03 eligible for technical review but final gate controls Verified status.

**Exit:** selected parameter lifecycle and category inheritance/validation proven, no arbitrary generic-model operations.

**Closeout disposition (2026-12-16 UTC+07):** [Task 13 closeout](../../compatibility/task13-closeout.md). Approved *selected* Part-typed ParameterTemplate/CategoryParameterTemplate/PartParameter scope and upstream observation inventory (170 status/error-key cases) reviewed. Pre-implementation independent 11-test RED on earlier executable; final reviewed executable `d8323a8` has Debug/Release 26/26 dedicated target, 92/92 full .NET, 13/13 real Chromium and nine workflow PASS after P2 Discovery external apt-feed failure was successfully rerun. Original step wording about arbitrary generic models/selection-list capture and full Pint semantics is deliberately narrowed: unsupported capabilities remain deferred; no false claim of full upstream parity. Safe restrictive deletes, exact grants, audit, real migration and UI flows are tested within scope. Step 5/task closure effective only on successful [PR #13 merge](https://github.com/chung6a8m/MyInvenTree/pull/13). P2 exit remains OPEN; Task 14 is separate.\n\n### Task 14 — Company CRUD and role flags (2–3 ED)

**Depends on:** 10; execute after 13 by default to keep PRs independent; may parallelize only after shared grant/adapter/migration contracts stable. **Files:** Create proposed `Core/Modules/Companies/`, `Infrastructure/Persistence/Company.cs`, `Api/Compatibility/CompanyEndpoints.cs`/metadata provider; modify DbContext/Program/role projections/overlays; generated migration, `CompanyRulesTests.cs`, `CompanyApiTests.cs`, `CompanyContractTests.cs`, `src/MyInvenTree.Web/e2e/P2Companies.spec.ts`.

- [ ] Step 1 — Capture Company list/detail/write/options, names/description/website/tax id/active/supplier/manufacturer/customer flags, multi-role combinations, search/order/paging, duplicates, flag transition/deactivation/deletion and unauthorized actor. Determine relation counts/expansions needed; don't infer procurement state.
- [ ] Step 2 — RED tests for valid CRUD, role filters, invalid fields, actor-specific object list/count/pagination, create grants, linked delete/flag-change behavior (add relation tests in 15), null/missing and denial/CSRF. Establish safe delete semantics and audit.
- [ ] Step 3 — Implement Company use cases, persistence and migration, relation-safe policy; DTO and metadata with exact field/default/role names; no customer/supplier order writes. Reevaluate role projection per resource; list only authorized entities. Keep contacts/address/pricing panels disabled until supported/approved.
- [ ] Step 4 — Restore selected company navigation/list/detail/create/edit on real React; browser performs creation and edit/reload/search and permission negatives. No fake counts from unavailable modules. Real derived relation counts added once Task 15 exists.
- [ ] Step 5 — Green both profiles + capture comparison and review/merge.

**Exit:** Company CRUD/search and multi-role flags proven; no order capabilities.

### Task 15 — ManufacturerPart & SupplierPart (2–4 ED)

**Depends on:** 12 and 14. **Files:** Create proposed `Core/Modules/Companies/Sourcing/`, persistence `ManufacturerPart.cs`, `SupplierPart.cs`, optional `SupplierPriceBreak.cs`, `Api/Compatibility/SourcingEndpoints.cs` and metadata providers; modify existing Company and Part services/DTOs/overlays; generated migration, `SourcingRulesTests.cs`, `SourcingApiTests.cs`, `SourcingContractTests.cs`, extend company/catalog browser tests.

- [ ] Step 1 — Capture both collection/detail/OPTIONS/write paths, part/manufacturer/supplier filters/related detail, uniqueness/null/case semantics, purchaseable and role constraints, manufacturer mismatch, `pack_quantity` blank/native/positive/units, active/primary/multiple/packaging as required. Capture Part initial_supplier if selected; decide minimal price break requirement/currency/decimal rules before implementing. If P4 needs pricing but not P2 UI, record explicit P4 prerequisite rather than fake price.
- [ ] Step 2 — RED tests for correct links, wrong role/nonpurchaseable Part and invalid/missing/unauthorized FK, same Part invariant, duplicate SKU/MPN tuples incl concurrent create, positive native pack and incompatible units, delete/flag transition with references, authorization in related selects/counts. Include rollback of multi-object initial supplier create if selected, and price-break thresholds/rounding if selected.
- [ ] Step 3 — Implement domain services and schema, enforce FK/unique and matching Part relation at DB or equivalent transaction-safe boundary. Reuse approved conversion service with explicit limits; preserve raw pack text and native decimal value; no plugin-provided availability or fake stock. Update Company lifecycle validation for linked rows. Make any supported initial_supplier a single authorized transaction with all effects/grants.
- [ ] Step 4 — Adapter/metadata and actual pinned React sourcing tables/forms; filter manufacturer choices to same Part and authorized objects, verify server rejects bypass. Browser creates manufacturer/supplier links to Part; reload both Part and Company details, validates invalid relation. Enable conditional price feature only when proven and approved.
- [ ] Step 5 — Green contract/integration/browser tests, review state comparison and merge.

**Exit:** WF-04 selected company/sourcing workflow works end-to-end; P4 can reference stable identities, unit/price limitations documented. No purchase/stock logic.

### Task 16 — Essential Attachments & media authorization (2–4 ED)

**Depends on:** 12, 14, 15 for supported parent scope. **Files:** Create proposed `Core/Modules/Attachments/` (service/storage abstraction), `Infrastructure/Attachments/` (storage adapter/reconciliation), persistence `CatalogAttachment.cs`, `Api/Compatibility/AttachmentEndpoints.cs`/metadata; modify DbContext/Program/auth transport & overlays/instance counters only as needed; generated migration, `AttachmentRulesTests.cs`, `AttachmentApiTests.cs`, `AttachmentContractTests.cs`, `src/MyInvenTree.Web/e2e/P2Attachments.spec.ts` and private storage dev/test configuration.

- [ ] Step 1 — Capture actual attachment endpoints, `model_type/model_id`, upload multipart keys, field errors/metadata, parent types chosen, filename/content-disposition/content-type/link/redirect behavior, delete/update/comment/rename if selected, HEAD/range if used by browser. Capture ACL and file URL behavior across actors; define storage and limits D-P2-04, including safe handling of active content/external URL attachments. Review expansion of P1 JSON-only contract before enabling multipart.
- [ ] Step 2 — RED tests: upload binary fixture and verify size/SHA-256/download bytes, parent/object denial for list/count/detail/download/HEAD/delete, cross-parent ID tampering, anonymous/revoked/expired/CSRF, path traversal/encoded traversal, unsafe MIME/oversize, missing file, duplicate filename, interrupted stream, cancellation, DB failure after staging, storage failure, delete failure, crash/retry and reconciliation. No public file URL or storage key bypass.
- [ ] Step 3 — Implement storage outside webroot with server-generated keys, bounded streaming, sanitized filename/content-disposition, safe MIME/attachment response, checksum and audit. Persist authorized metadata and explicit state: stage content; commit pending record; publish only after durable content; transition ready; compensate/reconcile failed/pending operations. For deletion revoke visibility in DB before physical removal; retry cleanup idempotently. Test crash windows with injected failures. If DB blobs selected instead, prove transaction/limits/backup. Never claim filesystem+DB are a single ACID transaction.
- [ ] Step 4 — Implement parent-specific ACL for every method (server-side, derive stored parent for detail/download); authorize list before count/pagination, no arbitrary model resolver; use typed parent constraints. Integrate selected attachment tab, upload/download/delete via real browser, verify denial from second session. Enable true authorized counts for supported panels only; leave notes unsupported honest. Document paired metadata+file backup/restore/repair; add isolated restore smoke for selected file set with matching hashes and zero orphan metadata/objects, final pilot restore P3.
- [ ] Step 5 — GREEN Debug/Release incl media negative tests and sanitized captured evidence; review storage recovery/ACL/media divergence and merge.

**Exit:** essential attachments on approved Catalog/Companies parents proven, exact file bytes/hash/size and ACL, deterministic recovery for tested failures. WF-11 only attachment slice eligible; barcode and report/label still pending.

### Task 17 — P2 integration, acceptance & exit gate (1–2 ED)

**Depends on:** 10–16 merged/reviewed. **Files:** Modify `README.md`, `docs/roadmap.md`, `docs/mvp-scope.md`, `docs/compatibility/matrix.md`, `docs/compatibility/p2-review.md`, `docs/risks.md`, `docs/development.md`, this plan, relevant test/runner files; add `docs/compatibility/p2-handoff.md` (proposed).

- [ ] Step 1 — Freeze required-case and browser journey denominator from reviewed manifest; enumerate all tests, approved deviations, open risks and excluded features. No mandatory test removed or skipped without owner scope change. Review actual browser route logs and close missing required routes with live capture + tests; reject fake empty/zero payloads and unsupported action leaks.
- [ ] Step 2 — Full clean pinned build + migrations from empty and populated P1 → P2, twice; rerun synthetic seed deterministically without duplicates, verify FK integrity, existing IDs/grants and data, correct counts/search, backup/restore P2 DB + essential files smoke. Validate all original 11 fixtures byte-identical + P2 reviewed inventory, sanitizer and baseline checks. Run Linux x64 Debug and Release, actual Kestrel TLS + PostgreSQL + pinned React, no network mocks. Keep original 8 P1 security/metadata behaviors with phase-specific reviewed replacements; rerun all existing mandatory tests and new P2 cases, report per-profile counts and failures/skips.
- [ ] Step 3 — Execute required browser acceptance: login → category → Part → edit → search → parameters → company → manufacturer/supplier links → attachment upload/download/delete → logout; alternate actor permission denial and revoked/expired sessions, invalid CSRF, unsupported stock/BOM/label calls. Use real persistence checks independent of response; verify no unauthorized reads or partial writes. Capture positive and negative evidence on exact head, sanitize artifacts and review hashes.
- [ ] Step 4 — Technical review of source, contracts and state, security/ACL and crash recovery; fix findings in new commits and rerun affected/full gates. Record measured ED vs estimate only when actual data exists. Request owner approval of P2 divergences and scope/gate; do not claim independent GitHub review if owner approval transcribed from ChatGPT. No automatic merge or start P3.
- [ ] Step 5 — After explicit owner approval and successful reviewed head/merge, mark WF-03 and WF-04 Verified for selected scope (with accepted divergences); WF-11 attachment slice verified, overall WF-11 not fully Verified. Record final main SHA, run links, counts, approval, exceptions and P2 exit; preserve historical evidence. Update P3 handoff and re-estimate.

## 6. Evidence matrix (initial cases are proposed test names, not captured results)

| ID group | Required proof (at least) | Task |
| --- | --- | --- |
| P2-CAT | category root/child/tree/filter, parent invalid/cycle/concurrent move, structural, bounded delete, permissions, UI | 11 |
| P2-PART | create/read/update/delete selected scope, field-level errors, duplicate/nullable semantics, filtered stable paging, ACL before counts, unsupported initial stock/duplicate side effects, real save/reload | 12 |
| P2-PARAM | template/assignment/value CRUD, default copy/precedence, unique scopes/choice/unit invalid, generic-parent denial | 13 |
| P2-CO | company create/update/search/roles, delete/relation lifecycle, actor denial | 14–15 |
| P2-SOURCE | manufacturer/supplier links, wrong Part/role/FK, uniqueness, pack conversions, conditional pricing, related ACL | 15 |
| P2-MEDIA | actual bytes and hash, list/read/upload/download/delete ACL, traversal/size/MIME/cancel/repair, restored data | 16 |
| P2-REG | P1 fixtures/metadata/security, negative unsupported routes, populated migrations, real end-to-end and regression | 17 |

For each frozen case: case ID, workflow, pinned source + actual upstream capture (actor/seed/request/result), .NET assertion, post-state or no-change assertion, verdict, normalized fields, divergence reference, exact commit and CI evidence. Capture alone does not count as parity. Record functional parity separately from exact wire parity, distinguish security-enhancing differences approved by owner. For each accepted difference record expected behavior/test, business impact and client impact; do not mutate historical captures. No arbitrary percentage target; 100% of agreed MUST case inventory must pass or have explicitly approved/tested divergence.

## 7. CI and Definition of Done

Use repo-existing `scripts/verify-upstream.sh`, `scripts/verify-contract-fixtures.mjs` (existing invocation from CI), `.github/workflows/ci.yml`, foundation workflows, `scripts/test-task9.ps1` and existing test projects. Add proposed `scripts/test-p2.ps1` or extend runner without losing Task 9 gate. Capture runner separate from production test runtime. Suggested current-regression commands (execute in prepared pinned environment; Docker required):

```powershell
bash scripts/verify-upstream.sh
bash scripts/import-task8-icons.sh
dotnet restore MyInvenTree.slnx
dotnet tool restore
dotnet build MyInvenTree.slnx -c Debug
dotnet test MyInvenTree.slnx -c Debug
dotnet build MyInvenTree.slnx -c Release
dotnet test MyInvenTree.slnx -c Release
./scripts/test-task9.ps1 -BuildProfile Debug -RuntimeIdentifier linux-x64
./scripts/test-task9.ps1 -BuildProfile Release -RuntimeIdentifier linux-x64
```

Generate migrations with existing EF CLI convention, e.g. `dotnet ef migrations add <Name> --project src/MyInvenTree.Infrastructure --startup-project src/MyInvenTree.Api`; verify migration and snapshot, apply explicitly in isolated DB via existing runbook. Exact P2 runner invocation and filters to be committed/tested with implementation; no claim these proposed commands were run. CI must exercise migration upgrade with populated data, exact grants, contracts, real browser and scoped sanitized artifacts; required capture jobs and hashes linked to review. No test-only fake endpoints in production. No use of EF InMemory to certify constraints/concurrency. Retain original upstream notices/dependency lockfile and license provenance; add attribution only if needed.

Every task PR: scope and upstream reference, source/capture reviewed before implementation, RED evidence (or explicit process exception), small implementation commits, GREEN exact-head required tests, validation + ACL + rollback/state/audit, migration review, no raw secrets/production data, actual browser evidence for affected flow, documented divergences and review findings, owner merge authorization consistent with existing workflow. No unrelated next task in same PR. Migrations must be additive/safe or explicit approved data migration; rollback before writes can use backup, after user writes forward-fix/export/reconcile plan, not blind destructive downgrade.

## 8. P2 exit gate (all pending)

| Gate | PASS condition |
| --- | --- |
| P2-G01 Scope & decisions | Owner approval of selected cases, D-P2-01–05 or superseding reviewed decisions; no hidden scope expansion/waiver. |
| P2-G02 Contracts | 11 canonical original fixtures unchanged and validation PASS; all required P2 captures source-linked, scrubbed, reviewed; all required selected .NET contract tests PASS with documented owner-approved differences. |
| P2-G03 WF-03 | Actual UI/API/DB category + Part + parameters create/update/search/filter/pagination and lifecycle within scope; negative/permission and state tests green. |
| P2-G04 WF-04 | Actual company and sourcing CRUD/link/search, relationship constraints, required pricing disposition and P4 dependency explicit. |
| P2-G05 WF-11 attachment | Actual protected upload/read/delete, size/hash, denied download, storage failure handling and restore smoke; barcode/labels not claimed. |
| P2-G06 Security/Integrity | Actor/collection/object/FK/OPTIONS/CSRF/media ACL, no unauthorized effects or data leaks, 0 orphan FK/cycles/duplicate violations within selected rules, no stock side effects, no critical/high integrity or authorization findings. |
| P2-G07 CI & operations | Clean and populated upgrade migration, migrate twice, deterministic seed, paired backup/restore smoke; 100% mandatory tests in both profiles, 0 unreviewed skips/failures, real Chromium no mock, reproducible runner. |
| P2-G08 Integration & approval | Exact reviewed executable SHA + links, technical findings closed/accepted by severity, owner sign-off and merge/closure record; matrix/status and P3 handoff updated. |

Do not confuse P2 gate with pilot P3, release P7 or whole-upstream parity. No automatic approval based on green CI. Scope-specific technical review can be complete before owner acceptance; P2 remains open until all gates above satisfied.

## 9. Effort, dependency and risk

| Task | Base ED | Depends on |
| --- | ---: | --- |
| 10 Contract discovery & design | 2–3 | P1 exit |
| 11 Category | 2–3 | 10 |
| 12 Part | 3–4 | 11 |
| 13 Parameters | 1–2 | 11,12 |
| 14 Company | 2–3 | 10 (sequential after 13 by default) |
| 15 Sourcing | 2–4 | 12,14 |
| 16 Attachments | 2–4 | 12,14,15 |
| 17 Exit | 1–2 | 10–16 |
| **Total** | **15–25** | One-engineer planning basis, provisional |

+25% rounded contingency = 19–32 ED (~3.8–6.4 five-day engineering weeks). No staffing assignment, CI/review wait or independent QA/UAT calendar commitment. Reallocation preserves previously approved phase sizing; Task 13 and 16 are aggressive if broad units/choices/media scope is required. Re-estimate after 10; revise scope with owner, not test reductions. Independent parallel work only if actual capacity exists and migration/authorization conflicts coordinated.

### Approved post-Task-10 remaining-effort basis (2026-12-15 UTC+07)

The original estimate above is retained as historical planning context. The owner-approved aggregate remaining estimate for Tasks 11–17 is **18–27 ED**, or **23–34 ED** with 25% contingency rounded upward. The allocation below reproduces the Task 10 review's planning breakdown; it is not a separate staffing/calendar commitment or a measured actual for Task 10. Use this revised remaining-effort basis instead of the historical task-heading estimates.

| Task | Revised planning ED |
| --- | ---: |
| 11 Category | 3–4 |
| 12 Part | 3–5 |
| 13 Parameters | 2–3 |
| 14 Company | 2–3 |
| 15 Sourcing | 3–4 |
| 16 Attachments | 3–5 |
| 17 Exit | 2–3 |
| **Remaining total** | **18–27** |
| **With contingency** | **23–34** |

No scope or test reduction is authorized to meet the estimate. [Owner approval](../../compatibility/p2-decisions.md#owner-approval-record--2026-12-15-utc07). Task 10 actual ED not measured; do not add its original 2–3 estimate as actual effort. After Task 11 closure, the arithmetic remaining allocation for Tasks 12–17 is 15–23 ED (19–29 ED with rounded 25% contingency); Task 11 actual ED also not measured, no new sizing or calendar commitment. After Task 12 closure the remaining Task 13–17 allocation is 12–19 ED (15–24 ED with rounded 25% contingency); Task 12 actual ED not measured. After Task 13 scoped closeout, arithmetic remaining Tasks 14–17 is 10–16 ED (13–20 ED with rounded 25% contingency); Task 13 actual ED not measured. Reassess at next owning-task discovery.

| Risk | Control / trigger |
| --- | --- |
| Exact grants block usable create/list or leak objects | D-P2-02 before Category; multi-actor tests including counts, selects, created grants and rollback. |
| P1 overlay global no-write or broad unlock | Narrow allowlist/capabilities; test keyboard submit and unauthorized direct requests; preserve P1 security. |
| P1 metadata expected shape conflicts with real writes | Preserve source fixtures; explicit stage delta and new live captures; review all changed expectations. |
| Duplicate/null/units/defaults/tree differences | Source + live captures, DB constraints/locking/concurrency and explicit unsupported rules. |
| Supplier/Manufacturer Part mismatch or role changes | FK/transaction-safe cross-reference and linked lifecycle tests; no fake procurement/stock. |
| File bypass or DB/storage split failure | Parent ACL on download/list/count, private storage, staged states and idempotent repair, failure injection/restore. |
| React pulls unimplemented domain routes | Audit requests and gate UI capability; honest unsupported state, no synthetic zeros. |
| Estimate exceeds 25 ED | Re-size after capture; record optional scope decisions, keep all MUST or approve scope change. |

## 10. Handoff to P3

- Catalog stable IDs, active/locked/purchaseable/trackable/virtual flags and unit semantics documented; P3 decides inventory-specific eligibility and stock/location/defaults, no fabricated quantities or cross-module write shortcut.
- Category tree and all relevant FK references documented; P3 owns stock location tree and stock mutations. Part delete/flag rules must be revisited against future StockItem and BOM/order references.
- Supplier pack and optional price schema/contract available to P4; no implicit supplier available = on-hand mapping.
- Shared attachment service ACL/storage/recovery contract available for stock resources after separate capture/security design; extend parent allowlist explicitly.
- Revisit T9-D04 discovery routes `/api/part/{pk}/requirements/`, `/serial-numbers/` in correct future scope; BOM validation P5, notifications/notes/tags only by approved scope. WF-11 barcode/report/label remain open. Production provisioning, session retention, throttling/trusted proxy, outbox dispatcher, full ops/UAT/production readiness remain later risks as in P1.
- P3 planning input: reviewed main SHA, EF migration set, P2 test inventory/CI evidence, approved differences, unresolved risks, measured effort, P3 re-estimate (previous 25–40 ED base). Do not start P3 implementation until owner approves gate.

## Completion checklist

- [x] Task 10 decisions/closeout recorded; merge checkbox effective only when [PR #10](https://github.com/chung6a8m/MyInvenTree/pull/10) reports merged into main.
- [x] Task 11 Category acceptance/closeout recorded; merge checkbox effective only when [PR #11](https://github.com/chung6a8m/MyInvenTree/pull/11) reports merged into main.
- [x] Task 12 Part CRUD acceptance/closeout recorded; merge checkbox effective only when [PR #12](https://github.com/chung6a8m/MyInvenTree/pull/12) reports merged into main.
- [x] Task 13 acceptance/closeout recorded; merge checkbox effective only when [PR #13](https://github.com/chung6a8m/MyInvenTree/pull/13) reports merged into main.
- [ ] Task 14 merged with Company acceptance.
- [ ] Task 15 merged with sourcing acceptance.
- [ ] Task 16 merged with attachment acceptance.
- [ ] Task 17 all P2-G01–G08 satisfied, owner approval and main recorded.
- [ ] P3 handoff and re-estimate recorded; no premature parity promotion.

**Original planning-session limitation:** This plan was prepared by reading the live destination repository's recorded P1 evidence and selected pinned upstream source files. No new runtime capture, build, test, migration, CI rerun or P2 PR/commit was performed here. The candidate routes are source-audited, not observed wire contracts; the case inventory, detailed field/default/unit/permission behavior and new proposed decisions need Task 10+ validation. The repository and original fixtures were not changed during the original planning session. This subsequent owner-approved documentation commit does not change executable code, fixtures, test evidence or workflow parity.
