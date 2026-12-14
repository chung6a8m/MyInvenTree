# Task 9 — React development and browser acceptance

**Status:** Initial integration candidate, not P1 sign-off. Build and browser CI must establish real evidence; no workflow is Verified by this document.

## Prerequisites and full reproducible command

Linux x64; PowerShell 7; .NET 10 SDK (global.json); Git; Docker with Compose v2; Node 24 and Yarn classic 1.22.22. From repository root:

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
