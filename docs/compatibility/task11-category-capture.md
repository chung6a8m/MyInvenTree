# Task 11 — PartCategory: owning-task capture gate

Status: **In progress — capture implementation; live review and target implementation pending.**
Base: `4e3fe1edaf27554677dda410fc142d3a264722ee` (merged PR #10). Owner instruction: “Triển khai Task 11 — PartCategory”. This starts Task 11, not permission to merge or extend the approved P2 scope.

## Gate before production implementation
The [Task 10 handoff](task10-closeout.md) requires live owning-task evidence first. The new workflow uses a separate runner-local DB, real pinned upstream sessions and isolated synthetic fixture trees. It does not change the frozen 61-case manifest, 157 reviewed observations or 11 P0 canonical fixture bytes. The existing P2 discovery workflow's path filters now cover shared scripts, tests, fixture inputs and UPSTREAM.md (T10-C03). No claim that a skipped or pending workflow passed.

| Probe group | Coverage |
| --- | --- |
| Category list/tree/selection | Root and descendant, parent/cascade/depth/top-level, path detail, exclude_tree, exact name, search, ordering, pagination, count ordering, tree search/expand/max_level; invalid filter/order, HEAD/slashless |
| Actors and metadata | Real superuser/editor/read-only/restricted/anonymous/revoked sessions, OPTIONS/context, detail/HEAD, tree, related select, denied writes and invalid CSRF |
| Scalar/hierarchy | Duplicate root and sibling, case variant and cross-parent, missing/blank/null/long name, nullable/blank fields, invalid parent, structural with direct/descendant Parts, create/edit/move/delete lifecycle, self/descendant cycle, descendant path after rename |
| Destructive upstream semantics | Four independent nonempty subtrees with direct and nested unreferenced Parts, all flag combinations; omitted flags and empty deletion using UI string booleans |

Pinned source: [Category API](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/part/api.py), [Category serializers](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/part/serializers.py), [PartCategory](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/part/models.py), [tree implementation](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/InvenTree/models.py), [TreeField](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/src/components/forms/fields/TreeField.tsx).

Observations retain actual HTTP status and allowlisted response structure, scrubbed row deltas, independent before/after state digests and exact selected hierarchy/Part state checks. Unknown text remains redacted; inspect/resolve such gaps before relying on metadata. Destructive cases run on synthetic data only, never on target or production. Upstream accepts reparenting/deletion side effects; target will reject nonempty deletion and non-default destructive flags per D-P2-03. Upstream model-wide access is not target exact-grant acceptance.

## Remaining exit work (not passed)
- [ ] Review completed live artifacts and hashes; resolve remaining selected metadata/query/error contract gaps, including valid icon and exact related-selection behavior. Do not promote candidates to canonical fixtures automatically.
- [ ] Write target RED tests independently and observe failure.
- [ ] Implement framework-independent category rules, persistence migration (including nullable CategoryId on existing Part), ID bounds and DB constraints, grant provisioning/audit and account/session/grant/tree lock protocol.
- [ ] Implement authorized list/detail/tree/HEAD/OPTIONS and mutations with CSRF, visible ancestor filtering, safe counts, atomic creator grants, restricted deletion; real PostgreSQL concurrency and migration-upgrade tests.
- [ ] Restore only actual pinned Category React capability; preserve P1 Part mutation restrictions and no stock/location/bulk/starred behavior. Browser save/reload/move/delete and denial.
- [ ] Debug/Release full regression, parity/intentional divergences and state checks, review and owner-authorized closeout.

This checkpoint changes discovery tooling and documentation only. No target production API, migration or UI mutation has been enabled, no RED/GREEN evidence for target implementation yet, P2 exit remains OPEN.
