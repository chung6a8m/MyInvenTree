# Task 13 — Parameters owning-task discovery

Status: IN PROGRESS; baseline main `fae0b2855e5577ff9e23177c8c79ecfeb838e1ed` (Task 12 merged). This checkpoint adds executable upstream discovery only. No target parity, canonical fixture promotion, production code, migration, or browser enablement is asserted.

## Pinned source audit
- [ParameterTemplate and Parameter](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/common/models.py): global case-insensitive template name validation; unique modes 0/1/2; comma-separated choices, checkbox incompatibility with choices/units; unit conversion and normalized uniqueness, string data and numeric projection. Parameter identity is model type + model ID + template; model-type matching has an upstream TODO.
- [Category defaults and copy](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/part/models.py): category/template unique pair; nearest category precedence, no duplicate templates, uniqueness-enforcing templates skipped. Blank/default/disabled and bulk-create projection behavior require live review.
- [API and metadata](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/common/api.py): template staff-or-read-only policy is not target policy; parameter visibility uses model permissions upstream. Target retains exact child, template and parent grants per D-P2-02. Generic model writes outside Part, selection lists and custom units remain deferred.

## Evidence
New workflow captures actual pinned upstream HTTP, with disposable synthetic DB, actual login/revocation/CSRF, bounded redacted payloads, read-only SQL state snapshots, per-case digests. Expected statuses are hypotheses, not a frozen inventory. Required successful lifecycle cases and denial/rollback are checked; review all uncertain status and state observations, including upstream-only destructive reference deletion. No raw logs or credentials uploaded. Existing frozen Task 10–12 and eleven P0 fixtures remain untouched.

## Next gates
1. Review live artifact and exact case inventory, freeze reviewed statuses and state; expand capture where needed (including uniqueness normalization, update behavior and missing auth actions).
2. Independently run real PostgreSQL/HTTP RED for typed parent ACL, uniqueness/races, defaults and inheritance; preserve failing assertions and logs.
3. Add EF models/migration, validation, shared lock/grant/audit integration, transactional default copy, restrict referenced deletion. No fake numeric projection, no stock or unsupported generic writes.
4. Enable selected pinned React parameter consumers only after target API exists; verify actual browser save/reload/negative paths. Keep instance-info omitted until real authorized counts exist.
5. Debug/Release full regression, state/contract review and separate owner closeout/merge. WF-03 and P2 exit remain open.

Local SDK and Git clone unavailable in chat runtime. Actual executable evidence must come from GitHub Actions. No CI PASS is claimed by this checkpoint.

## Initial target RED checkpoint
Seven real PostgreSQL/HTTP tests specify the approved invariants: creator grant lifecycle, duplicate assignments and invalid default, typed Part parent and choices, nearest-category copy/no duplicate on scalar edit, concurrent case-insensitive template names, referenced-template restricted deletion, no blanket staff grant. Reuse the existing Part integration scenario with test-only explicit grants; no existing test assertions changed. Exact wire hypotheses (including selected error status and alias) remain subject to live capture review. The dedicated Debug/Release workflow requires seven executed passing tests and publishes failing TRX during RED. Do not claim independent RED until actual assertion failures (not build/infra errors) are reviewed on a pre-production head. Task 12's copy-disabled regression remains unchanged until the feature is actually implemented; then replace that stage-only assertion with explicit Task 13 acceptance, preserving unrelated effect rejection.
