# Task 12 — Part CRUD owning-task capture and RED

Base: main `fae82136623088cabf8623206bf6afddcffe20b0`. Branch: `p2/task-12-part-crud`. Upstream: InvenTree 1.7.6 @ `0a803ef22a736a479439a73d4776ed26abb59924`. Governing [Task 11 handoff](task11-closeout.md), [approved P2 decisions](p2-decisions.md) and [plan](../superpowers/plans/2026-12-15-p2-catalog-companies.md).

## Verified evidence (2026-12-15 UTC+07)

- [Capture push 49471979259](https://github.com/chung6a8m/MyInvenTree/actions/runs/49471979259), executable head `71ea911496dbd0113ab4d8058de4824cd58843b6`: validate passed, default and unique-IPN live captures 114/114 each. Independently downloaded [default](https://github.com/chung6a8m/MyInvenTree/actions/runs/49471979259/artifacts/16847203270) and [unique](https://github.com/chung6a8m/MyInvenTree/actions/runs/49471979259/artifacts/16845684940) ZIPs, computed both SHA-256 values, checked exact member inventories, all 228 JSON hashes, IDs, pinned SHA, policy, head, and pass markers. See [frozen status manifest](task12-part-status-manifest.json). This is not a new canonical fixture set; captures contain some redacted content. Freeze exact 114-case HTTP status inventory per profile, not byte-for-byte target parity.
- [Independent target RED 49472230056](https://github.com/chung6a8m/MyInvenTree/actions/runs/49472230056), head `8e5f6ebe0f6361c7d4818750f4260360b8a592ae`: Debug and Release builds succeeded, each executed six real PostgreSQL/session HTTP tests, failed 6/6, skipped zero. Actual failures are HTTP/business assertion differences, not setup failures. No production implementation in this RED commit.

## Reviewed selected observations and divergences

| Observation | Captured upstream | Target decision / obligation |
| --- | --- | --- |
| Default create | 201; IPN/revision/units empty strings, description empty, active/component/purchaseable true; nullable keywords/link/category, other flags false, thresholds/expiry zero | Retain existing data; explicit create defaults; omitted PATCH preserves value; null is distinct. |
| Tuple | Duplicate exact name/IPN/revision 400, same name differing case 201 under default IPN policy, repeated empty revision 400, repeated null revision 201 | Case-sensitive DB tuple index, PostgreSQL NULLS DISTINCT; do not silently rewrite old rows. |
| IPN policy | Same IPN with different name, lowercase IPN, trimmed duplicate, case-differing tuple: 201 default, 400 unique; IPN=null 400 | Separate settings-backed case-insensitive nonblank uniqueness, atomic under shared catalog lock; no unconditional unique IPN constraint. |
| Validation | Required nonblank name <=100, no null description/IPN, nullable revision/units, invalid URL/flag/expiry/minimum/category 400, structural category 400 | Bounded allowlist and field errors; no hidden-category existence disclosure. |
| Lifecycle | POST 201, PATCH/PUT 200, clear category 200, move 200, lock/unlock 200, locked description PATCH 200, active/locked delete 400, inactive unlocked delete 204 then 404 | No blanket assumption that locking forbids every scalar PATCH. Restrict deletion, no cascade. |
| Collection | Unpaginated array, paginated count/results; category/cascade/search/order/flag probes 200; invalid/missing-category with cascade may return all upstream | Enforce exact visible part/category grants before filtering/counts; reject inaccessible/missing category instead of revealing or broadening. |
| Actor/metadata | Anonymous/revoked 401, no-view 403, readonly write 403; editor collection actions GET/POST/PUT, detail GET/PUT/DELETE, readonly GET | Do not advertise bulk PUT; exact object and collection authorization with 404 for inaccessible/missing detail; scoped action metadata. |
| Deferred effects | Omitted and true category copy change parameter state; explicit false does not. Positive initial stock changes stock; supplier changes manufacturer/supplier; duplicate changes parameters. Revision_of and variant_of create links. Readonly pk input ignored upstream. | Default copy false; reject unsupported effect requests and client-owned pk. No stock, supplier, params or BOM mutation. |
| Source React audit | PartForms usePartFields includes category/revision, variant, default-location, initial-stock/supplier, duplicate, copy category parameters; PartTable includes stock/order/pricing columns, bulk set-category and order wizard; PartDetail includes BOM/requirements/related panels | Restore selected pinned table/forms, remove unsupported fields/actions/queries, actual browser acceptance required. |

State checks cover Part business columns excluding physical MPTT coordinates, plus the nine non-Part tables listed in each observation, not every upstream table. HTTP statuses now frozen; field values, redacted messages and full settings combinations still require owning-task supplemental review. Additional units/invalid-unit, regex/edit/revision/locking setting variants, field-length and scalar null/omission coverage remain open before claiming full selected parity. No stock counts or future related resource state may be fabricated.

## Target work still open

- Implement schema, settings-backed rules, bounded DTO, shared account/session/grant/tree lock protocol, category eligibility/visibility, atomic grant/audit lifecycle, safe deletion.
- Verify preserved IDs/grants, database concurrency/rollback, upgrade from populated P1/P2; add missing negative/setting cases and explicit compatibility deltas.
- Restore selected actual pinned React Part table/detail/forms, retain P1 security/metadata behaviors with deliberate reviewed deltas and original fixture bytes.
- Debug/Release GREEN, actual Chromium persistence/denial, technical review and separate owner merge authorization.

Status: capture + initial RED evidence verified; Task 12 remains IN PROGRESS. No P2 exit or WF-03 verified claim. Local shell cannot clone GitHub or run .NET SDK; executable evidence is from Actions. Preserve all 11 canonical fixtures and frozen Task 10 observations.

## Persistence implementation checkpoint

Add a forward migration on the existing Part table: exact case-sensitive tuple unique index with NULLS DISTINCT, nonblank name and nonnegative threshold/expiry checks, and high-water identity realignment. Preserve nullable legacy IPN/revision values and exact grants; conflicting legacy data blocks migration, never silently deduplicates. Separate setting-specific IPN uniqueness is not yet implemented. The migration and model snapshot are manually authored because the local shell lacks the .NET SDK; PostgreSQL migration/rollback, conflict and snapshot tests are required before considering this checkpoint GREEN. No write route, metadata or React capability enabled by this migration.
