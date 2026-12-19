# Task 15 — ManufacturerPart & SupplierPart

**Status:** Draft implementation on `p2/task-15-manufacturer-supplier-parts`; not accepted until CI, review and the sourcing contract-capture gate are complete.
**Upstream baseline:** InvenTree 1.7.6, commit `0a803ef22a736a479439a73d4776ed26abb59924`.
**Approved scope:** P2 decisions D-P2-01 through D-P2-03 and Task 15 in the P2 Implementation Plan.

## Resources and endpoints

| Resource | Collection | Detail |
| --- | --- | --- |
| ManufacturerPart | `/api/company/part/manufacturer/` | `/api/company/part/manufacturer/{id}/` |
| SupplierPart | `/api/company/part/` | `/api/company/part/{id}/` |

Collection/detail adapters implement GET, HEAD, OPTIONS, POST, PUT, PATCH and DELETE where authorized. List queries support selected filters, search, ordering and limit/offset pagination.

## Domain rules

- Both resources reference a purchaseable base Part.
- ManufacturerPart requires a visible Company with `is_manufacturer=true` on create and full update. The `manufacturer` request field is required and non-null.
- ManufacturerPart requires the `MPN` field in create/full-update payloads; a JSON null value is rejected by the API, as observed in the live upstream capture.
- SupplierPart requires a visible Company with `is_supplier=true` and a nonblank SKU.
- SupplierPart may optionally reference a ManufacturerPart, but the linked ManufacturerPart must use the same base Part.
- MPN uniqueness is `(part, manufacturer, MPN)`; SKU uniqueness is `(part, supplier, SKU)`. The API rejects null MPN; existing nullable database storage is retained for now.
- Company role removal is rejected while SupplierPart/ManufacturerPart rows still reference that Company. The Company advisory lock serializes the check with sourcing writes.
- Parent deletion is restrictive. A ManufacturerPart cannot be deleted while SupplierParts reference it.

## Pack quantity and primary supplier

- `pack_quantity` retains the raw text form and `pack_quantity_native` stores a positive `decimal(20,10)` value.
- Empty/null pack quantity defaults to `1`; numeric quantity must be positive and has at most 10 decimal places.
- If a unit suffix is supplied, it must match the Part's native `units` value. Cross-unit conversion is not implemented in this slice; advanced units remain conditional on captured compatibility and an explicit scope decision.
- A create without an explicit primary value defaults to primary when no other primary exists. Explicit demotion can leave zero primary rows. At most one row per Part may be primary, enforced by a PostgreSQL partial unique index.
- Primary changes are saved in phases: clear existing primary slots first, then promote the target row. Deleting a primary row clears its slot before promoting a replacement.

## Authorization and audit

- Collection access requires the exact collection `view` grant; creation additionally requires collection `add`.
- Detail reads require collection view, exact object view and visible parent Part/Company relationships.
- Detail update/delete require the matching exact object grant.
- Linked Part and Company rows are filtered by the actor's visibility before serialization. SupplierPart is hidden when its linked ManufacturerPart is not visible.
- A creator receives exact object `view` and receives exact `change` only when collection `change` was granted.
- Delete removes exact grants and writes audit entries in the same transaction.
- The local-only `sourcing-grant` command provisions/revokes grants after authenticating an active operator; it is not an HTTP grant-administration endpoint.
- Sourcing writes and grant changes use the shared account/grant/company/category lock order plus a Task 15 advisory lock and deterministic row locks.

## React integration

- Part detail exposes the existing upstream sourcing panel only when the Part is purchaseable and the actor has ManufacturerPart or SupplierPart collection view.
- Company detail shows Manufacturer Parts for manufacturers and Supplier Parts for suppliers, gated by the corresponding collection OPTIONS contract.
- Table create/edit/delete affordances use collection add and per-row exact-object permissions.
- Tags, notes, duplicate workflows, import actions, stock availability, on-order quantities and price-break data are excluded from the Task 15 React slice.

## Explicit boundaries

- Supplier price breaks/pricing are deferred to P4 unless live capture proves they are required for the selected P2 journey and that extension is explicitly approved.
- No stock availability, stock movement, purchase-order/receiving behavior, inventory allocation, attachments (Task 16), barcode/labels, plugins or reports.
- No cross-unit conversion in the current slice.

## Verification and open acceptance gate

The PostgreSQL/HTTP suite covers ManufacturerPart lifecycle and required fields, SupplierPart pack quantity and primary transitions, eligibility and same-Part validation, exact-grant visibility, OPTIONS/CSRF, concurrent duplicate creation, grant audit, and Company role retention. The Task 15 workflow runs Debug and Release plus Task 14/Part/migration regression tests and builds the pinned React frontend.

**Not yet complete:** Task 15's approved plan requires capture of both upstream collection/detail/OPTIONS/write paths, related-detail/filter behavior, uniqueness/null/case semantics, role and purchaseable constraints, pack-quantity units, primary/multiple/packaging behavior, and a comparison against the target adapter. The first live capture contains 60 review candidates (run 50365570197, artifact 17258500630). Full differential coverage is still pending. Keep the PR Draft until that evidence is added and differences are reviewed.

## Key files

- `src/MyInvenTree.Api/Compatibility/SourcingEndpoints.cs`
- `src/MyInvenTree.Infrastructure/Persistence/CatalogManufacturerPart.cs`
- `src/MyInvenTree.Infrastructure/Persistence/CatalogSupplierPart.cs`
- `src/MyInvenTree.Infrastructure/Persistence/Migrations/20261216180000_CatalogSourcing.cs`
- `src/MyInvenTree.Infrastructure/Security/SourcingGrantManager.cs`
- `tests/Integration/SourcingApiTests.cs`
- `.github/workflows/task15-sourcing.yml`
- `scripts/apply-task15-overlays.py`

## Follow-up review evidence

Run 50365570197 captured 60 cases on synthetic merge SHA `d7d23c8916eda295af2e5b64f0e9806f2387c72e` (merge of PR head `f33418b99075f7d3a5d443ed4f0eece6f7a54af5` into `571a7a33d94c8a7b8806a1120abcaf67e52bb3c0`). MPN null returned 400; explicit primary demotion left zero primary rows; linked manufacturer deletion cascaded upstream. Target retains restrictive deletion under D-P2-03. Primary sibling changes are treated as transactional aggregate side effects and audited separately; authorization policy for invisible siblings still requires review and tests. New target regressions cover null MPN, demotion, concurrent duplicate SKU and concurrent promotion. Two-actor concurrency, rollback, browser acceptance and full differential coverage remain open.

### Authorization follow-up

Primary sibling mutations require visible parent/object relationships and exact sibling change grants, checked inside the write transaction. If a required sibling is hidden or not changeable, reject the entire operation with generic 403; no partial writes or sibling identifiers are returned. This is a deliberate stricter target policy under D-P2-02, pending owner review. The regression suite now covers hidden sibling denial, visible sibling without change grant, authorized promotion and concurrent promotion by two actors. Browser acceptance, full differential comparison, and dedicated fault-injection rollback remain open.

### Rollback verification follow-up

HEAD b81030e passed all 13 PR workflows (Task 15 run 50427200505: 8 sourcing and 22 regression tests per profile, zero skips). The test-only PostgreSQL trigger added in d6260b7 rejects promotion with SQLSTATE 23514 after the first persistence phase. Regression 753e88a requires HTTP 400 and identical independent domain snapshots including grants and audit. The new test is pending CI; it does not establish rollback acceptance until executed successfully. Browser write acceptance and full differential comparison remain open.
