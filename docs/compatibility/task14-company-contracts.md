# Task 14 — Company owning-task discovery and RED record

**Status:** In progress — discovery + independent RED preparation. **Date:** 2026-12-16 (UTC+07). **Branch/PR:** [p2/task-14-company / PR #14](https://github.com/chung6a8m/MyInvenTree/pull/14). **Base:** `main` after [Task 13 merge](https://github.com/chung6a8m/MyInvenTree/pull/13). Task 14 is independent from Tasks 15–17; **P2 exit is OPEN**.

## Pinned source audit (source-backed, not yet live HTTP freeze)

Source: InvenTree **1.7.6**, SHA `0a803ef22a736a479439a73d4776ed26abb59924`:

- [Company model](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/company/models.py#L89-L279): `name` required/max 100, `description` max 500, `website`/ `link` URL max 2000, `phone` max 50, `email` nullable/blank, `contact` max 100, `tax_id` max 50, `currency` 3-character validated code. `active` defaults true; `is_supplier` defaults true; `is_customer`, `is_manufacturer`, `is_internal` default false. Explicit DB unique pair `(name,email)`; confirm null/blank and case behavior from live capture before target constraints.
- [Company API](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/company/api.py#L41-L96): `/api/company/` GET/POST and `/api/company/{pk}/` GET/PUT/PATCH/DELETE. Filters: `is_customer`, `is_manufacturer`, `is_supplier`, `is_internal`, `name`, `active`; search: name, description, website, tax_id; ordering: active, name, parts_supplied, parts_manufactured. Confirm OPTIONS, pagination, actor responses and error field keys from actual upstream.
- [Company serializer](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/company/serializers.py#L113-L208): name/description/contact information and role flags; currency required via serializer; parts_supplied and parts_manufactured read-only annotations. `primary_address`, `image`, `tags`, `parameters` and `duplicate` are **not** a grant to implement contacts, addresses, files, tags, imports or generic copy in Task 14. Either evidence-backed real projections or capability-gate unsupported consumers; never manufacture counts.
- [Owner-approved P2 decisions](p2-decisions.md): exact child/object grants; visible collection results filtered before pagination/serialization; creator receives exact view/change only when corresponding collection changes allowed, no automatic delete; CSRF and locked transaction revalidation; restrict destructive lifecycle, no implicit cascading deletion, no stock/order side effects.

## Scope boundary

**Included:** Company persistence, CRUD, active and supplier/manufacturer/customer role flags (plus disposition for `is_internal`), relevant contact scalar fields, selected filters/search/order/pagination/OPTIONS, exact object grants, audit, migration, actual pinned React Company list/create/edit/detail/reload, and both positive/negative tests. **Excluded:** ManufacturerPart, SupplierPart, supplier price breaks (Task 15); contacts/addresses and protected files (Task 16 or separately approved); purchasing, sales, stock, notifications, arbitrary generic model extensions, Python plugins. A Company role does not create order or purchasing privileges.

## Discovery program added to PR

- `scripts/seed-task14-company.py`: isolated synthetic upstream seed and explicit editor/read-only Company RuleSets, no production data.
- `scripts/capture-task14-company.py`: fixed case IDs, genuine login/session, collection/detail/OPTIONS, six actors including anonymous/revoked, filters, role combinations, invalid data, duplicate pair, edit/delete, denial/CSRF. Independent **read-only SQLite** snapshots hash Company rows plus all other selected business tables before/after each request, failing on unexpected changes. The seeded linked Company is deliberately probed for upstream delete semantics; such behavior is **not** approved as target cascade.
- Sanitized JSON candidates + per-file SHA-256 digest in short-retention GitHub Actions artifacts. No raw cookies/passwords, raw response dumps, server logs or canonical fixture rewrite; all candidates stay **Pending review** until independently inspected. Expectation ranges are hypotheses, never frozen parity.
- `tests/scripts/test_capture_task14_company.py`: synthetic helper regressions for atomic rejection, exact row changes, restricted cascade allowlist and case inventories.
- `.github/workflows/capture-task14-company.yml`: pinned upstream hash verification, isolated SQLite/real Django API, real login, capture and artifact upload. Must validate and examine logs + archive/digests before locking observed statuses/error fields.

## Independent target RED preparation

`tests/Integration/CompanyApiTests.cs` contains five named **real PostgreSQL + HTTP** scenarios:

1. `CompanyLifecycle_CreatorGrantsPersistEditReloadAndRestrictiveDelete`
2. `CompanyVisibility_FiltersBeforeCountPaginationAndHidesObjects`
3. `CompanyRoleFilters_ReflectRealMultiRoleTransitions`
4. `CompanyValidation_RejectsInvalidAndDuplicateWithoutStateChange`
5. `CompanyMutation_RequiresCsrfAndAdvertisesOnlyAuthorizedOptions`

`.github/workflows/task14-company.yml` builds full .NET 10 solution in **Debug and Release** and executes the five tests, preserving TRX artifacts and checking named case inventory. The target Company route has not yet been implemented; initial RED is intentional. **Only real assertion failures with all five cases executed, zero skipped, can establish valid RED**. A build failure, fixture failure, container startup problem or missing TRX is not accepted as RED. Existing P1/Task 11–13 regressions must not be silently excluded. Acceptance workflow must become all-GREEN before closeout.

## Remaining gates (not yet verified)

- [ ] Confirm upstream live capture, independently verify archive/member hashes, review and freeze selected Company status/error/metadata/row deltas; determine actual serializer defaults and duplicate/null behavior.
- [ ] Verify five actual assertion RED in both Debug and Release (zero skipped, no infra errors) and add derived edge cases for concurrency, object grant revocation, linked delete lifecycle, OPTIONS/filter privacy and upgrade migration.
- [ ] Implement Company model, EF migration, application invariants, collection/detail/OPTIONS, explicit grant provisioning/revocation, atomic audit, restrictive deletes and safe role transitions.
- [ ] Compare target contract and persisted PostgreSQL state to reviewed upstream observations, documenting deliberate stricter authorization and other scoped differences.
- [ ] Enable only selected real pinned React Company capabilities, run browser create/edit/reload/search/denial (no mocks or fixture replay).
- [ ] Full Debug/Release GREEN, migration from clean and populated database, original P0 fixtures unchanged, review high/critical findings and separate owner-authorized closeout/merge. P2 and Task 15 remain OPEN.

**Estimate:** Owner-approved revised Task 14 allocation 2–3 engineering days is a provisional planning baseline, not an actual effort, completion promise or reason to bypass mandatory evidence. Remaining P2 Tasks 14–17 allocation after Task 13 was 10–16 ED (13–20 with rounded contingency).

## Review round 2 — verified capture evidence and guardrails (2026-12-16)

- [Capture run #49739728410](https://github.com/chung6a8m/MyInvenTree/actions/runs/49739728410) completed validate + capture successfully and produced [artifact #16971408691](https://github.com/chung6a8m/MyInvenTree/actions/runs/49739728410/artifacts/16971408691) (archive reported SHA-256 `749022ced0f6db121350389953002b04f49cb43e1888c7b213d091c0f6cd701a`). Independent inspection of the downloaded archive found 67 individual candidate JSON files plus one digest manifest; **67/67 member SHA-256 checks matched**; manifest had zero capture failures. The artifacts remain *review candidates*, not frozen target parity.
- Observed: creation defaulted `currency` to `USD` for the selected seed, a subsequent full `PUT` without currency returned 400 (field `currency`); duplicate `(name,email)` returned 400 with `non_field_errors`; a Company with all three supplier/manufacturer/customer flags false was accepted (201). These are selected observations, not a claim about all upstream configurations.
- The linked Company DELETE yielded HTTP 204 and modified the `manufacturers`/`suppliers` tables. **Do not reproduce cascade deletion in MyInvenTree**: D-P2-03 mandates restrictive lifecycle and separate authorization. The rule set granting the synthetic editor Company access still yielded HTTP 403 in this oracle; no assumption of upstream grant equivalence is authorized.
- The dedicated Task 14 HTTP run [#49739728407](https://github.com/chung6a8m/MyInvenTree/actions/runs/49739728407) ran five assertion-RED tests against missing Company routes. P1 React/.NET integration [#49739728412](https://github.com/chung6a8m/MyInvenTree/actions/runs/49739728412) also failed because its full .NET test invocation includes the same five intentional Company RED tests (62 other integration tests passed in the inspected Release log). This is **not** an independent demonstrated React regression, but all final workflows must be GREEN.
- Review hardening: enforce the exact 67-case capture inventory and valid digests, reject upload of incomplete capture artifacts, and parse actual Company rows when asserting role-filter responses rather than matching a PK substring in raw JSON. No Company production implementation, frozen parity or GREEN is claimed by this review.
