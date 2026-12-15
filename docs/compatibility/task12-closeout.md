# Task 12 — Part CRUD final review, closeout and Task 13 handoff

**Disposition:** Technical PASS for the scoped Part vertical slice; closure effective only upon successful [PR #12](https://github.com/chung6a8m/MyInvenTree/pull/12) merge into main (GitHub merge record authoritative). P2 exit OPEN; WF-03 overall remains Not assessed pending parameters and Task 17. Task 13 not started.

Date: 2026-12-15 (UTC+07). Owner instructed in ChatGPT: “CI đã PASS, review vòng 2, xử lý findings nếu có; closeout, merge nếu đủ điều kiện”. This is conditional authorization to review, remediate and merge the selected Task 12 slice under its approved design and documented differences, not an independent GitHub approval/signature, approval of every upstream behavior, or authorization to start Task 13.

## Reviewed executable and evidence

Base `fae82136623088cabf8623206bf6afddcffe20b0` (Task 11 merged); executable head `fef0bcb1af4d4feb655126c1a2eee0644cf17092`; tested PR merge `8ad840785e339178b852ce5e40e0c6ecbc26bc42`, same tree `747e123003a3b4e9f12f3a8fd6f9d82c070b5e84` as executable head. Before documentation closeout: 12 commits, 34 changed files, zero behind main, mergeable, no open inline review threads. [Round 2 technical review](https://github.com/chung6a8m/MyInvenTree/pull/12#pullrequestreview-6345894524), [round 1 review](https://github.com/chung6a8m/MyInvenTree/pull/12#pullrequestreview-6345690560), [capture history and deltas](task12-part-capture.md).

| Evidence | Observed result |
| --- | --- |
| [Owning-task capture 49471979259](https://github.com/chung6a8m/MyInvenTree/actions/runs/49471979259) | 114/114 per default and unique-IPN policy, 228 JSON hashes and both ZIP hashes verified in original review |
| [Pre-implementation RED 49472230056](https://github.com/chung6a8m/MyInvenTree/actions/runs/49472230056) | 6/6 real HTTP/DB assertion failures per Debug/Release, no skips; initial scenarios GREEN in later target CI |
| [Part target 49478983541](https://github.com/chung6a8m/MyInvenTree/actions/runs/49478983541) | 3/3 PostgreSQL persistence + 13/13 HTTP per Debug/Release, zero failed/skipped |
| [React/.NET 49478983560](https://github.com/chung6a8m/MyInvenTree/actions/runs/49478983560) | 21 unit + 4 compatibility + 41 integration = 66/66 per Debug/Release; 11/11 actual Chromium per profile, zero failed/skipped/flaky |
| [Foundation 49478983556](https://github.com/chung6a8m/MyInvenTree/actions/runs/49478983556) | Debug/Release PASS incl 4/4 compatibility, migration, auth and permission regression |
| [Task 12 capture 49478983715](https://github.com/chung6a8m/MyInvenTree/actions/runs/49478983715) | 114/114 default + 114/114 unique, 52/52 supplemental default |
| [Task 11 target 49478983528](https://github.com/chung6a8m/MyInvenTree/actions/runs/49478983528) | 3/3 Category rules + 11/11 HTTP per profile, no skips (subset) |
| [Task 11 capture 49478983603](https://github.com/chung6a8m/MyInvenTree/actions/runs/49478983603) | PASS |
| [P2 discovery 49478983557](https://github.com/chung6a8m/MyInvenTree/actions/runs/49478983557) | PASS |

All seven latest PR workflows PASS. Dedicated Part/Category counts are subsets of the full regression inventory, not additive. Actual browser [Debug](https://github.com/chung6a8m/MyInvenTree/actions/runs/49478983560/job/152317500602) and [Release](https://github.com/chung6a8m/MyInvenTree/actions/runs/49478983560/job/152317500256) logs show Part POST 201, PATCH 200, reload and independent DB verification, unsupported writes 400, reader POST/PATCH/DELETE 403; no forced clicks, mock API or seed substitution for the real create. Part delete lifecycle is covered by HTTP tests (not a claim of a positive browser delete). Real PostgreSQL tests verify migration/populated upgrade, identity/grant preservation, duplicate race, invalid payload rollback, category assignment/reassignment and source/target authorization, revocation and replacement HTTP host over same database.

### Independent round-2 capture verification

Downloaded both latest CI archives and computed SHA-256 locally. Verified exact member sets, all 280 case JSON hashes against included manifests, IDs, pinned upstream SHA, tested PR merge SHA, source run, policy and main-case pass markers. For supplemental cases verified success has one Part delta; rejection has no Part delta and unchanged state hash; accepted unit spellings persist exactly.

| Artifact | Cases | ZIP SHA-256 |
| --- | --- | --- |
| [16851825900 default](https://github.com/chung6a8m/MyInvenTree/actions/runs/49478983715/artifacts/16851825900) | 114 + 52 | `c54a3e3f17db715c8e86e6ac24daa55abc3b33f549ba94704bfe0578a1afcbc5` |
| [16850252973 unique](https://github.com/chung6a8m/MyInvenTree/actions/runs/49478983715/artifacts/16850252973) | 114 | `3c8164c077af9373d6e4fbc34b4766ba4766c5a51d5cf7e8c415d467553d0993` |

Capture tests enforce the existing frozen HTTP status inventory. These are reviewed upstream observations, not a new canonical fixture set or a 280-case target parity claim. Original 11 fixtures, Task 10 61-case manifest/157 observations and Task 12 original status freeze remain unchanged.

## Findings and disposition

| Finding | Disposition |
| --- | --- |
| Chromium First Use Tour blocks real click | Dismissed using real upstream UI, not forced click or timeout increase; both profiles GREEN |
| Full PUT missing name incorrectly accepted | HTTP 400 field error, no mutation; GREEN |
| Finite unit allowlist missing valid captured values | 25 accepted nonblank spellings plus blank/null; reject invalid/overlong; GREEN |
| Missing settings, scalar validation, category grant/restart tests | Real HTTP/DB tests added; 13/13 GREEN |
| Cosmetic metadata help-text change broke P1 regression | Restored original help text, no fixture/assertion weakening; 4/4 compatibility each profile GREEN |

No new merge-blocking finding in round 2. Keep prior failed runs and review history. No production-code or test change in closeout; executable acceptance refers to `fef0bcb`, not an unobserved new documentation-head CI result.

## Intentional scope differences and limitations

- D-P2-01–05: long safe IDs, single DbContext, restrictive FK/tuple uniqueness, no implicit cascade or stock creation. Exact object/collection and visible linked-category grants, trusted offline grant command, explicit parent change for reassignment, atomic creator grants/audit, shared account/session/grant/tree locks and strict denial remain governing. No auto-delete grant. Case-sensitive tuple with NULLS DISTINCT and startup-configured separate nonblank case-insensitive IPN uniqueness. Operators must audit legacy data before enabling unique IPN and apply consistent settings to all writers.
- Enforce disabled edit-IPN/revision/locking server-side, rather than copying upstream direct-write bypass; bounded .NET regex rather than complete Python parity; HTTP(S)-only URLs without credentials (upstream accepts FTP); finite observed unit vocabulary, no conversion or custom units. Locked Part may allow supported scalar edits; locked/active deletion follows selected lifecycle. Canonical help text retained for P1 compatibility. Filter and permission differences and field/error redaction are recorded in capture history.
- Explicitly reject unsupported mutation effects: initial stock/supplier, duplication, revision/variant relations, image, bulk writes, parameter copy true; keep parameter copy default false until Task 13 owns the real behavior. No fabricated inventory/sourcing/parameter counts, label printing or order/BOM implementation. No exhaustive field/filter/error/Pint parity, large-catalog load test, or real production process restart claim. Additional future cross-module constraints must be captured before opening related writes.
- Migration/snapshot authored manually due to no local SDK; real EF/PostgreSQL acceptance succeeded in CI. Independent historical RED exists for six initial scenarios, not every added test. Local archive verification is independent; runtime evidence is from GitHub Actions. Owner's conditional merge instruction and approved scope govern the selected slice only; final P2 gate and any further deviations remain separate.

## Task 13 handoff — Parameters and category defaults (not started)

Use merged main and [approved plan](../superpowers/plans/2026-12-15-p2-catalog-companies.md). Capture ParameterTemplate, CategoryParameterTemplate and PartParameter contracts, metadata, typed values, defaults/inheritance, unit and uniqueness semantics; verify authorization of parent and linked templates, rollback and race cases; implement own scoped real PostgreSQL/HTTP and pinned React slice with independent RED/GREEN. Revisit Task 12 parameter copy flag/default only when actual transactional category-default semantics are supported; do not fake parameter results or relax Part/category ACL. Preserve original fixtures, captured Part/Category behavior and all existing regressions. WF-03 overall remains pending final P2 acceptance.

Approved allocation arithmetic: after Task 12's 3–4 ED, remaining Tasks 13–17 are **12–19 ED**, **15–24 ED** rounded with 25% contingency. This is not actual measured effort, new sizing, staffing or calendar commitment.
