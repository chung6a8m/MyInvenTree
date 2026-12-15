# Task 9 — React development and browser acceptance

**Status:** Initial integration candidate, not P1 sign-off. Build and browser CI must establish real evidence; no workflow is Verified by this document.

## Prerequisites and full reproducible command

Linux x64; PowerShell 7; .NET 10 SDK (global.json); Python 3; Git; Docker with Compose v2; Node 24 and Yarn classic 1.22.22. From repository root:

```powershell
npm install --global yarn@1.22.22
./scripts/test-task9.ps1 -BuildProfile Release -RuntimeIdentifier linux-x64
./scripts/test-task9.ps1 -BuildProfile Debug -RuntimeIdentifier linux-x64
```

The script verifies canonical fixtures, materializes and builds the locked frontend, prepares pinned icons, builds/tests all three .NET test projects (minimum existing inventory 36; no skips), validates Compose, creates a **unique disposable Compose project** with database `myinventree_task9` (loopback port 15439 by default), applies migrations twice, seeds random synthetic test accounts and one persisted Part, publishes the actual Kestrel API for linux-x64, starts a loopback HTTPS endpoint (5843 by default), and executes `yarn playwright test --config playwright.task9.config.ts --project chromium` from the imported source tree. The two ports are selectable. Existing dev PostgreSQL volumes are not touched. Browser tests use the real API and PostgreSQL; no mocked network, no P0 spike, no skipped tests or retries. The certificate exception applies only to this local test browser. The backend does not accept HTTP auth or untrusted forwarded headers.

The test-only seed executable refuses non-loopback/non-Task-9 databases and existing data. Its expiry operation updates only the dedicated synthetic test actor's persisted session; it is not an HTTP endpoint and does not wait 14 days. No default password, production credentials or seed data are added to the API. Cleanup stops the process, destroys only the randomly named test Compose project and removes its certificate file. Do not run this harness against production. Browser reports, generated source and local logs remain ignored; do not upload raw traces, cookies, responses or browser state. GitHub masks generated secrets and uploads only backend TRX files.

## Build and serve separately

```powershell
$web = ./scripts/build-task9-web.ps1
bash scripts/import-task8-icons.sh
$env:Frontend__Root = $web.Root
$env:Frontend__ImageRoot = $web.Images
# Configure an existing development PostgreSQL and apply migrations as in README.
# Configure a trusted local certificate and canonical HTTPS origin.
$env:Authentication__PublicOrigin = 'https://localhost:5843'
dotnet run --project src/MyInvenTree.Api -- --urls https://localhost:5843
```

Open `https://localhost:5843/web/login`. The production API does not seed users automatically; use the isolated test harness for an end-to-end synthetic actor. Do not copy runner credentials to an actual deployment. Configured asset paths must be absolute, built and present; startup fails otherwise. Unconfigured frontend keeps backend-only mode (including DB-independent liveness). The SPA fallback is restricted to `/web`, and static bootstrap images to `/static/img`. Unknown API paths never return the React shell. No production deployment or TLS termination model is approved by this runbook.

## Source provenance and acceptance

- Baseline tag 1.7.6 / commit `0a803ef22a736a479439a73d4776ed26abb59924`. Import uses Git archive of the verified frontend subtree, exact original yarn lock and licenses; generated staging is ignored, no dependency bump. Build overlays only same-origin settings and base path. Generated directories under `src/MyInvenTree.Web/.generated.*` can be explicitly removed when no server/test uses them.
- First browser test commit `395ed002fcd05be9fdab8aecbc67ca1ce5ebc4cd` defines eight required candidate tests. No independent RED run is asserted; run results must determine actual blockers.
- The Part create/edit tests deliberately require real upstream dialogs and disabled submission even when dirty. If the app cannot open a form because an upstream request is missing, record its method/path/status, capture the relevant pinned upstream behavior, then implement only after review. Never fabricate a list/stock response or waive the test to make it green.
- The dependent case currently verifies the representative OPTIONS change through a real browser session, not a rendered dependent control. An actual UI path for metadata-only dependency and UI-level read-only settings controls remain required. Label print and Part mutation are not implemented or enabled by this change.
- Required follow-up exact-value/HTTP/media/redirect comparisons and unknown startup routes remain open. A sanitized route/status log is discovery evidence, not a captured upstream contract. Existing capture workflows and canonical fixtures remain unchanged.

The eight browser candidates are only a partial denominator: anonymous/CSRF, real login and secure bootstrap, create metadata, persisted edit metadata, dependent wire, restricted actor, logout/replay, expiry. Add missing required browser/contract cases before P1 acceptance; no skip or prototype counts. See [implementation plan](superpowers/plans/2026-12-14-p0-p1-foundations.md), [scope](mvp-scope.md), [matrix](compatibility/matrix.md) and [upstream notices](../THIRD_PARTY_NOTICES.md).

## Task 9 — round 1 results and round 2 changes (2026-12-15 UTC+07)

Initial code `c53c97e`: [push integration 49416629084](https://github.com/chung6a8m/MyInvenTree/actions/runs/49416629084), [PR integration 49416659374](https://github.com/chung6a8m/MyInvenTree/actions/runs/49416659374), [foundation 49416659301](https://github.com/chung6a8m/MyInvenTree/actions/runs/49416659301) and [upstream 49416659424](https://github.com/chung6a8m/MyInvenTree/actions/runs/49416659424). Real pinned React build, HTTPS Kestrel, migration/seed, and 36/36 .NET tests (18 unit, 14 integration, 4 compatibility; zero skipped) succeeded on each profile. Chromium 5/8 PASS in each profile; 3 FAIL. Login test navigated to /web/login twice in the same context, then waited for a second root request; fix to reuse the opened page. Create test used CategoryDetail which is guarded by part_category view and assumes category/list features outside P1. Do not widen permission or invent rows. Edit test received real OPTIONS 200 + GET 200 and displayed persisted name/description, but dirty Submit was enabled.

Round 2: exact-anchor overlay on a fresh pinned archive; scoped metadata-only page at Parts route replaces unsupported category navigation, uses upstream usePartFields/useCreateApiFormModal/OptionsApiForm and SettingList; real PartDetail edit retained, unrelated action list hidden. Form submit guard covers button, Enter and Ctrl+Enter, with preview warning. Dependent label OPTIONS initial context is passed explicitly, subsequent selection uses upstream DependentField; browser test requires returned child default 12 → 24, rendered child and disabled Print, plus existing wire negative cases. Read-only settings controls now asserted in UI. Import the pinned blank image asset rather than generating a placeholder. No business API or new grants.

Observed browser 404 routes: GET /api/notifications/, /api/part/42/bom-validate/, /api/part/42/requirements/, /api/instance-info/, /api/part/42/serial-numbers/, /api/parameter/, /api/tag/, /static/img/blank_image.png. Capture job requests seven API routes on synthetic pinned upstream for three actors, without logging arbitrary responses; discovery only, not exact query/media/redirect parity. Unauthenticated tracing POST 403 is also observed; do not weaken CSRF. Further review of optional navigation, details, unsupported requests and supplemental contracts remains required; no P1 exit or status promotion. Round 2 CI not yet verified.

**Scope hardening:** Source audit of the pinned PartDetailsPanel showed fallback numeric zeros for missing stock/requirements. Those are not real quantities; round 2 follow-up disables unsupported BOM/requirement/instance-info/serial/parameter queries, excludes all non-scalar detail fields and other panels, hides image editing, limits edit form to the persisted scalar vocabulary, disables notification polling and notification button, and tests the unavailable-stock notice. No fake zero or category/list/notifications response. Capture route queries now use the source-audited notification, instance-info, parameter and tag query parameters. This is an explicit P1 UI divergence, not full upstream parity or an owner-approved permanent design.

## Round 2 GREEN and round 3 contract review

See [Task 9 technical review](compatibility/task9-review.md) for verified round-2 evidence, reviewed route captures and open acceptance. Round 3 uses `scripts/task9-contract-projection.py` and `scripts/task9-public-contract.json`; four pure Python sanitizer tests run before the browser suite. The isolated runner exports only a bounded public projection to `.upstream/task9-public-projections/dotnet-<profile>.json`; the pinned upstream capture exports `upstream.json` under that directory. These files omit arbitrary strings (hashes), identities, raw HTTP bodies and credentials. Compare their field-level digests and observed HTTP metadata before accepting differences. CI uploads these explicitly scoped files only (7-day retention); no raw browser report/state/traces. The previous green head is not evidence for new assertions. P1 gate remains open.

## Task 9 round 3 — final technical comparison (2026-12-15 UTC+07)

On code `e42afab41a661c8ee13324a51bb48514bc51a3bb`: [integration 49438515640](https://github.com/chung6a8m/MyInvenTree/actions/runs/49438515640) PASS 36/36 .NET, 8/8 actual Chromium, 4/4 sanitizer tests per Debug/Release, zero failed/skipped/flaky; [capture 49438515402](https://github.com/chung6a8m/MyInvenTree/actions/runs/49438515402), foundation and baseline PASS. Independently SHA-256 verified all four capture/projection archives. Debug/Release projections equal. Selected settings: 37/51 values identical, 14 intentional differences; 51/51 types/choices match, all 51 read-only divergence. Status: 11/11 classes, 87/87 keys/names/labels/colors match. Required HTTP outcomes: 14/14 both hosts; all HTTP status 16/22, six diagnostic status differences and other projected Allow/media differences documented. Seven discovered routes remain out of selected P1 flow. [Full evidence and T9-D01–D08 technical dispositions](compatibility/task9-review.md#final-round-3-technical-review--2026-12-15-utc07). Technical review PASS for the scoped implementation conditional on owner approval; no owner sign-off, no full parity or P1 exit. Historical independent RED limitation remains explicit. No code, tests, fixtures, or workflows changed by this evidence update.

## P1 exit — Task 9 accepted

**P1 exit = PASS (scoped foundation; 2026-12-15 UTC+07).** Owner accepted T9-D01–D08 and explicitly authorized merge/closure ([approval record](https://github.com/chung6a8m/MyInvenTree/pull/9#issuecomment-7720202436)); [PR #9](https://github.com/chung6a8m/MyInvenTree/pull/9) merged into main at [`d2e1503`](https://github.com/chung6a8m/MyInvenTree/commit/d2e1503f08387a274010429764b7098232740036). Reviewed executable code `e42afab41a661c8ee13324a51bb48514bc51a3bb` had all round-3 workflows PASS: 36/36 .NET, 8/8 real Chromium, 4/4 sanitizer per Debug/Release, 11/11 strict fixture validation, 14/14 required HTTP outcomes, 87/87 status entries, reviewed settings and diagnostic differences. WF-01 and WF-02 are Verified for their approved P1 scope with documented Accepted divergences, not whole-upstream wire parity. No historical RED evidence is fabricated (T9-D08 accepted). No Catalog writes, Inventory, label printing or production-readiness claim; P2 planning is next, P2 implementation has not started.

See [accepted technical review](compatibility/task9-review.md#owner-acceptance-and-p1-exit--2026-12-15-utc07) and [gate record](mvp-scope.md#8-p1-exit-gate--task-9). The development workflow is for isolated synthetic data, not a production deployment. Keep the original pinned upstream, reproducible import, lockfile and notices; P2 must replace preview-only behaviors with real captured and tested CRUD.

## Task 11 — Category development and verification

Scoped Category lifecycle technical PASS on `000e48b`; [closeout](compatibility/task11-closeout.md) effective upon PR #11 merge. Use existing PostgreSQL migration/HTTPS pinned React setup. For isolated development with explicit existing active account and trusted local OS/database access, `dotnet run --project src/MyInvenTree.Api -- category-grant <operator-username> <recipient-account-id> <view|add|change|delete> <collection|category-id> <grant|revoke>` prompts for operator password (interactive, no password argument); CategoryGrantManager audits grant/revoke; no HTTP grant admin. Exact collection/object/ancestor visibility applies; creator gets view and conditional change only, not delete. Do not use production data with synthetic tests. Run dedicated `dotnet test tests/Unit/MyInvenTree.UnitTests.csproj --filter FullyQualifiedName~CategoryRulesTests` and `dotnet test tests/Integration/MyInvenTree.IntegrationTests.csproj --filter 'FullyQualifiedName~CategoryApiTests|FullyQualifiedName~CategoryPersistenceTests'` after preparing pinned assets; `./scripts/test-task9.ps1 -BuildProfile Release -RuntimeIdentifier linux-x64` runs the full actual browser + .NET suite (also run Debug). P2 Part writes remain gated; shared transaction protocol mandatory for future Category-affecting Part writes.


## Task 12 — Part development and verification

[Closeout](compatibility/task12-closeout.md) effective upon PR #12 merge; reviewed executable `fef0bcb` all seven workflows PASS. Part CRUD enabled within selected scope; use same isolated PostgreSQL/HTTPS/pinned React setup. Trusted local interactive grant management: `dotnet run --project src/MyInvenTree.Api -- part-grant <operator-username> <recipient-account-id> <view|add|change|delete> <collection|part-id> <grant|revoke>`; authenticated operator, active accounts, audit, no HTTP grant admin. Category source/target change grants required for reassignment; creator gets scoped view/conditional change, no automatic delete. Apply migrations before writes. `Compatibility:Part` startup settings must match across writers; audit existing IPNs before enabling unique mode. Finite measured unit allowlist; no conversion, inventory, sourcing or parameter-copy mutation yet. Run `dotnet test tests/Integration/MyInvenTree.IntegrationTests.csproj --filter 'FullyQualifiedName~PartApiTests|FullyQualifiedName~PartPersistenceTests'` and `./scripts/test-task9.ps1 -BuildProfile Release -RuntimeIdentifier linux-x64` (also Debug) after pinned assets prepared. Use synthetic data only. See capture history for policy deltas and limits.
