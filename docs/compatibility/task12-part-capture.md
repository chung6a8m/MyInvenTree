# Task 12 — Part CRUD owning-task capture (in progress)

Base: main `fae82136623088cabf8623206bf6afddcffe20b0`. Branch: `p2/task-12-part-crud`. Upstream: InvenTree 1.7.6 @ `0a803ef22a736a479439a73d4776ed26abb59924`. Governing [Task 11 handoff](task11-closeout.md), [approved P2 decisions](p2-decisions.md) and [plan](../superpowers/plans/2026-12-15-p2-catalog-companies.md).

## Gate 1 — before production changes

Source findings, not live proof: pinned Part model declares exact (name, IPN, revision) uniqueness, distinct NULL semantics. PART_ALLOW_DUPLICATE_IPN defaults true; false adds a case-insensitive nonblank IPN check. Active deletion and locked deletion with locking enabled are rejected. Structural categories are invalid. Serializer defaults copy_category_parameters=true and can create stock/sourcing/parameters; target Task 12 must not implement those effects.

Dedicated workflow captures real authenticated lifecycle, actor/CSRF/OPTIONS, search/filter/paging, validation, tuple/IPN behavior and deferred-effect probes in two isolated profiles (default and unique IPN). Independent SQL row hashes exclude only MPTT physical Part coordinates. Named upstream-only cases allow specific deferred side-effect tables. Uncertain HTTP hypotheses accept explicit alternatives; review actual status and state before freezing target expectations.

No production code, capture PASS, independent RED/GREEN, or P2 exit claimed. Review capture artifacts and case inventory; supplement edit/regex/revision/locking setting probes and audit pinned React dependencies. Preserve all 11 canonical fixtures and frozen Task 10 observations.

## Target work still open

- Independent RED, real HTTP/PostgreSQL. No passing fixture replay.
- Extend existing CatalogPart, preserve IDs/grants; settings-backed rules, unique constraint, bounded DTO, shared locks, category eligibility, grants/audit atomically. No auto-delete grant.
- Safe unreferenced inactive/unlocked delete, no initial stock/supplier/copy/variant effects. No fabricated stock values.
- Actual pinned React Part table/detail/forms, only Part capability enabled; retain authorization/CSRF and unsupported-submit negatives.
- Debug/Release, migration upgrade, concurrency/rollback and real browser save/reload/denial; review and separate merge authorization.

Status: capture authored; pending CI and artifact review. Local shell cannot resolve GitHub or run .NET SDK; executable evidence must come from GitHub Actions.
