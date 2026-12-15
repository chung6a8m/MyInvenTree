# MyInvenTree P0–P1 Foundations Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Xác nhận được baseline InvenTree 1.7.6, thu thập hợp đồng React/API và triển khai nền tảng ASP.NET Core 10 có thể chạy/test một hành trình bootstrap + authentication + dynamic form.

**Architecture:** Giữ React baseline, chạy API .NET 10 modular monolith, dùng compatibility adapter và PostgreSQL/EF Core 10 riêng. P0 là discovery và spike; P1 chỉ dựng nền và form flow nhỏ, không tự nhận đã port Catalog hay Inventory.

**Tech Stack:** ASP.NET Core 10, C#/.NET SDK 10, EF Core 10, PostgreSQL, xUnit, ASP.NET Core integration test host, React baseline, Node/Playwright, Docker; các package/queue bổ trợ phải được đánh giá trước khi thêm.

**Spec:** [2026-12-14-port-strategy-design.md](../specs/2026-12-14-port-strategy-design.md)

## Global Constraints

- Upstream cố định `1.7.6` / `0a803ef22a736a479439a73d4776ed26abb59924`; không dựa trên `master` trôi.
- Backend dùng ASP.NET Core **10**, EF Core **10**, PostgreSQL; React giữ theo baseline ở giai đoạn đầu.
- Không tự đoán API path/response/`OPTIONS`/auth: lấy từ capture P0 và capture bổ sung từ pinned upstream trước khi implement endpoint tương ứng. [MVP scope §2/§4](../../mvp-scope.md) và [ADR-0004](../../architecture/adr/0004-p0-react-cookie-and-options-spike.md) là acceptance bắt buộc cho P1, không chỉ là thông tin tham khảo.
- Không đưa plugin Python, Django admin, migration production hay tất cả module nghiệp vụ vào P1.
- API adapter không lấn vào domain; server-side permission mặc định deny.
- Dữ liệu/test DB riêng, không ghi dữ liệu production/secret vào repo; không dual-write Django/.NET.
- Mỗi task phải tạo kết quả kiểm chứng được, commit nhỏ, test-first khi có hành vi.
- Chỉ đổi `Not assessed` → `Captured`/`Verified` trong [parity matrix](../../compatibility/matrix.md) khi có bằng chứng.

## Review Focus

Năm loại điều kiện dễ lỗi nhất được test ở task sở hữu:
1. **Unknown auth/session settings**: client phải nhận lỗi đúng khi không đăng nhập/expired (Task 7).
2. **Form metadata phụ thuộc giá trị trường**: OPTIONS theo form state phải trả đủ fields/choices (Task 8).
3. **Untrusted data / secret trong fixture**: validator phải từ chối token/credential và upstream SHA sai (Task 2).
4. **Schema migrations chạy lại**: clean PostgreSQL phải migrate lặp an toàn (Task 6).
5. **Frontend lệch bootstrap contract**: test browser không chỉ kiểm tra HTTP 200, phải render/login/load form (Task 9).

---

## Task 1 — P0: Baseline nguồn có thể tái tạo

**Files:**
- Create: `scripts/verify-upstream.sh`
- Modify: `UPSTREAM.md` (nếu có phát hiện chênh lệch)
- Test: shell command tích hợp trong script.

**Interfaces:**
- Consumes: `UPSTREAM_DIR` (mặc định `.upstream/inventree`).
- Produces: kiểm tra `git rev-parse HEAD` đúng pinned SHA; exit 0 khi đúng, non-zero khi sai hoặc không có source. Không check-in clone upstream.

- [x] **Step 1: Viết test/validator** kiểm tra thiếu checkout và checkout SHA khác phải thất bại; dùng shell `test` và `git -C ... rev-parse HEAD`.
- [x] **Step 2: Xác nhận red case**: chạy `bash scripts/verify-upstream.sh` khi chưa có checkout, kỳ vọng non-zero với thông báo thiếu baseline.
- [x] **Step 3: Lấy baseline** trong thư mục ngoài Git tracking: `git clone https://github.com/inventree/InvenTree.git .upstream/inventree`, `git -C .upstream/inventree checkout 1.7.6`.
- [x] **Step 4: Xác nhận green case**: `bash scripts/verify-upstream.sh` exit 0; SHA output chính xác; negative test dùng checkout khác (trong temp clone) phải fail.
- [x] **Step 5: Commit** script, .gitignore entry `.upstream/` (nếu cần) và cập nhật tài liệu; không commit bản sao upstream.

**Bằng chứng hoàn thành (14/12/2026):** [PR #1](https://github.com/chung6a8m/MyInvenTree/pull/1), [GitHub Actions — kiểm thử từ checkout thật](https://github.com/chung6a8m/MyInvenTree/actions/runs/49235479735). Bốn negative cases và authentic checkout `1.7.6` @ `0a803ef22a736a479439a73d4776ed26abb59924` đã PASS; chưa chạy ứng dụng upstream hoặc capture contract (thuộc Task 2–3).

## Task 2 — P0: Thu thập và kiểm soát contract fixtures

**Files:**
- Create: `tests/Compatibility/Fixtures/README.md`
- Create: `scripts/verify-contract-fixtures.mjs`
- Create: `tests/Compatibility/Fixtures/boot-auth/<case-id>.json` và `tests/Compatibility/Fixtures/part-form/<case-id>.json` theo capture thật.
- Modify: `docs/compatibility/matrix.md`

**Interfaces:**
- Consumes: live upstream 1.7.6 isolated instance và schema trong [contracts.md](../../compatibility/contracts.md).
- Produces: fixture JSON gồm `case_id`, `upstream`, `role`, `request`, `expected`, `preconditions`, `source` và `domain_assertions`; validator CLI exit 0 nếu tất cả hợp lệ, non-zero nếu SHA sai, chưa đủ required fields hoặc có credential.
- Không cố định exact API URL trước khi audit frontend/backend.

- [x] **Step 1: Tạo fixture giả lỗi** sai SHA và có chuỗi `Authorization: Token ...`; thêm test cho validator phát hiện lỗi.
- [x] **Step 2: Chạy** `node scripts/verify-contract-fixtures.mjs`, kỳ vọng FAIL ở fixture sai.
- [x] **Step 3: Viết validator tối thiểu**, loại bỏ test fixture giả khỏi bộ fixture hợp lệ, ghi P0 case-ID matrix và capture các request thật từ hệ upstream (auth/bootstrap, Part `OPTIONS`, dependent fields, error permission).
- [x] **Step 4: Chạy lại**, kỳ vọng PASS; rà soát fixtures không chứa user data, token hay secret; review từng case và cập nhật `Captured`.
- [x] **Step 5: Commit** validator, fixture đã scrub và matrix.

**Tiến độ Task 2:** đã thêm validator, negative tests, HAR importer, danh mục case và CI. [Run 49237307338](https://github.com/chung6a8m/MyInvenTree/actions/runs/49237307338): validator PASS (synthetic invalid fixtures được từ chối), strict gate FAIL do thiếu 11 case. Thêm workflow live HTTP capture chạy source pinned trong SQLite isolated runner; candidate không tự commit. Run 49237968573 đã thu hai response thật (bootstrap 200, anonymous session 401), được đọc từ artifact 16728442127 và review/commit; flow dừng ở login. Run 49242944072 xác nhận login HTTP 500 dù có CSRF và verified synthetic email. [Run 49243609669](https://github.com/chung6a8m/MyInvenTree/actions/runs/49243609669) dùng server-side seeded Django sessions để capture độc lập; 6 fixture được review theo checksum và commit `0b3eb1cf7757bfb514824de8e97b057f1ad97982`. Roles candidate ban đầu bị từ chối vì scrubber làm mất permission-map values; sửa path-aware scrub, recapture [Run 49244682946](https://github.com/chung6a8m/MyInvenTree/actions/runs/49244682946), review và commit `7650add4ee7e47c6cc2b49194e3878d7923a38b5`. Stack trace xác định seed thiếu UserProfile; bổ sung get_or_create, không sửa upstream. Đã thêm paired OPTIONS harness cho Part label dialog dùng upstream test driver, không mở scope triển khai label P1. [Run 49245135824](https://github.com/chung6a8m/MyInvenTree/actions/runs/49245135824) xác minh paired dependent OPTIONS 200/200, label default 12 → 24; commit `7ffd645fda6a54480a9f13906f1f081d881c9dd7`. [Run 49245352637](https://github.com/chung6a8m/MyInvenTree/actions/runs/49245352637) xác minh login HTTP 200 và session GET 200 với password method; Part detail sau login trả 401, trong khi lần capture độc lập trước đó trả 200. 11/11 case đã review và commit, giữ workflow matrix ở `Not assessed` vì chưa có .NET/browser parity; strict fixture CI [Run 49246374644](https://github.com/chung6a8m/MyInvenTree/actions/runs/49246374644) PASS: `Validated 11 captured case(s); pending 0`, validator tests 18/18 PASS. Step 3–5 hoàn thành theo fixture gate tại thời điểm đó; xem kết quả full live capture cuối cùng bên dưới. Xem [runbook](../../../tests/Compatibility/Fixtures/README.md) (đường dẫn từ root: `tests/Compatibility/Fixtures/README.md`).

**Review follow-up Task 2:** [Run 49253933389](https://github.com/chung6a8m/MyInvenTree/actions/runs/49253933389) khoanh vùng 401: session row bị xóa ngay trong collection OPTIONS trả 200, không phải lỗi serializer Part detail. Login thật mới với React auth/bootstrap và detail-first/collection/detail-after-collection đều 200. Pinned source: lazy create LOGIN_ENFORCE_MFA chạy after-save hook kết thúc tracked UserSession kể cả default False. Harness materialize đúng default trước khi seed session, không thay đổi chính sách MFA; bổ sung bắt buộc kiểm tra session còn authenticated sau OPTIONS, React bootstrap và logout/revocation trên cùng session thật. **Full CI cuối cùng PASS trên code commit `2203319ba4075b63c71cd2f483d7dd0b892d64ba`**: baseline [Run 49259733935](https://github.com/chung6a8m/MyInvenTree/actions/runs/49259733935); validator [Run 49259734149](https://github.com/chung6a8m/MyInvenTree/actions/runs/49259734149) (19/19 tests, 11/11 cases, pending 0); live capture [Run 49259734249](https://github.com/chung6a8m/MyInvenTree/actions/runs/49259734249) (4/4 Python tests, 11/11 candidate IDs, artifact 16737782904). Log xác nhận MFA setting ban đầu chưa tồn tại, default được bảo toàn, session thật giữ nguyên qua hai OPTIONS và chỉ bị thu hồi khi logout. Blocker 401 đã được xử lý trong capture harness. Task 2 hoàn thành trong phạm vi wire capture; không thay đổi fixture gốc hay trạng thái workflow parity. Cookie attributes, browser E2E và .NET parity vẫn thuộc Task 3/P1.

## Task 3 — P0: Spike tương thích React, auth và OPTIONS

**Files:**
- Create: `docs/compatibility/p0-spike-findings.md`
- Update: `docs/architecture/adr/0002-compatibility-boundary-and-database.md` hoặc ADR mới nếu quyết định khác.
- Isolated spike only: `spikes/frontend-compat/` retained temporarily for reproducible CI, not production source; no P1 scaffold.
- Create: `scripts/build-aspnet.ps1`, `scripts/test-p0-spike.ps1`, `.github/workflows/p0-aspnet-spike.yml` (user requirement: pwsh, selectable BuildProfile, Linux RID only).

**Interfaces:**
- Consumes: captured fixtures Task 2, React baseline và thử nghiệm API .NET nhỏ không dùng dữ liệu thật.
- Produces: bảng `works / fails / unknown` cho bootstrap, login, GET/OPTIONS form, dependent fields, logout/expired session; quyết định auth/CSRF và metadata strategy.

- [x] **Step 1: Ghi các acceptance smoke cases**: anonymous load, auth flow, form opening, OPTIONS with changed parent value, expired credentials.
- [x] **Step 2: Thử với prototype nhỏ** (có thể mock DB; không nhận là sản phẩm), ghi các case thất bại và nguyên nhân.
- [x] **Step 3: Sửa prototype vừa đủ** chứng minh feasibility hoặc xác định blocker; lặp lại các smoke cases.
- [x] **Step 4: Ghi quyết định**: protocol auth, required bootstrap fields, method-specific OPTIONS, CORS/CSRF, unsupported frontend features và chi phí.
- [x] **Step 5: Commit** spike findings + ADR/compatibility matrix; giữ prototype riêng chỉ để tái lập CI theo yêu cầu. Không đưa prototype vào production; review và gỡ khi không còn cần.

**Tiến độ Task 3:** prototype fixture-backed .NET 10 và PowerShell build (commit `bb9f2a2`), browser smoke + CI (commit `89913c3`). [Spike findings](../../compatibility/p0-spike-findings.md) ghi acceptance, source audit và lịch sử CI. [ADR-0004](../../architecture/adr/0004-p0-react-cookie-and-options-spike.md) Accepted ở mức hướng giao thức P0 trên PR branch, chưa xác nhận production auth/metadata. P1 chưa bắt đầu; Task 4 gate chưa mở. Không đánh dấu Verified hay tự merge.

**First spike CI / fix:** [Run 49266587822](https://github.com/chung6a8m/MyInvenTree/actions/runs/49266587822) Release/linux-x64 restore/build/publish PASS, strict 11/11, 5/11 smoke PASS; React actual login/logout PASS, OPTIONS 204 and form tests FAIL. [Baseline PASS](https://github.com/chung6a8m/MyInvenTree/actions/runs/49266587791). Step 2 observed failure; Vite 7.3.7 CORS before proxy is the source-supported hypothesis. Disable only spike Vite CORS middleware (same-origin), add direct/proxied regression; Step 3 was confirmed by the final CI below. See findings. No fixture changes or workflow parity upgrade.

**Final Task 3 evidence:** [Run 49290434451](https://github.com/chung6a8m/MyInvenTree/actions/runs/49290434451) PASS (code `6e9182a8d5af0bd5a60ff48b73c2e1871cd8465d`; Release/Linux x64 build/publish 0 warnings/errors; strict 11/11 fixtures; 13/13 smoke, failures 0), [Run 49290434436](https://github.com/chung6a8m/MyInvenTree/actions/runs/49290434436) PASS. Direct/proxy OPTIONS 401/200/403 and JSON identical, actual React login/form/dependent/logout green. Steps 3–5 completed in PR #3 (implementation, ADR and documentation); review/merge completed (PR #3 merged into main on 2026-12-14). Remaining P1 gaps: real bootstrap/config/profile/settings response capture, cookie attrs/TLS, TTL expiry, production Identity/permissions/metadata and full selected browser journeys; no full Part CRUD/label printing. Debug build selectable, not executed. [Findings and tentative Task 7–9 effort inputs](../../compatibility/p0-spike-findings.md); At Task 3 completion, Task 4 was still open; see the Task 4 deliverable below for its subsequent sign-off. No fixture changes, no parity promotion.

## Task 4 — P0: Exit gate và phạm vi chính thức

**Files:**
- Create: `docs/mvp-scope.md`
- Update: `docs/roadmap.md`, `docs/risks.md`, `docs/compatibility/matrix.md`

**Interfaces:**
- Consumes: Tasks 1–3, audit client/plugin, data/source inventory và resource estimate.
- Produces: signed-off list MUST/SHOULD/OUT-OF-SCOPE, mandatory contract fixtures, migration source determination, auth decision, revised P1/P2/P3 estimates.

- [x] **Step 1: Đưa scope/unknowns lên review** với workflow IDs và acceptance metrics cụ thể.
- [x] **Step 2: Kiểm tra gate**: không thiếu quyết định auth/metadata bắt buộc; nếu thiếu, ghi blocker và không coi P0 complete.
- [x] **Step 3: Cập nhật tài liệu** với phạm vi, excluded plugins/clients và quyết định nguồn dữ liệu (D-01 greenfield; owner đã xác nhận).
- [x] **Step 4: Commit** scope và roadmap; chỉ bắt đầu P1 khi gate được thông qua.

**Task 4 deliverable:** [MVP scope và P0 exit gate](../../mvp-scope.md), [roadmap](../../roadmap.md), [risk register](../../risks.md), [matrix](../../compatibility/matrix.md). Source-level client/plugin/data audit giới hạn và re-estimate P1 14–24 ED, P2 15–25 ED, P3 25–40 ED (chưa contingency). G01–G03 PASS theo CI/evidence Tasks 1–3. Ngày 2026-12-14, [Owner approval record, 2026-12-14](https://github.com/chung6a8m/MyInvenTree/pull/4#issuecomment-7700660609) xác nhận cả bốn quyết định: scope, browser-only/client/plugin exclusions, D-01 greenfield, provisional one-engineer estimate. G04–G07 PASS sau recheck; **P0 exit PASS (7/7) trên PR #4**. Baseline CI của commit đề xuất [push PASS](https://github.com/chung6a8m/MyInvenTree/actions/runs/49295432417) và [PR PASS](https://github.com/chung6a8m/MyInvenTree/actions/runs/49295530645). Task 4 hoàn thành deliverables/sign-off trên nhánh [PR #4](https://github.com/chung6a8m/MyInvenTree/pull/4); chỉ bắt đầu Task 5–9 từ main sau khi PR này qua review/CI và merge. Không đổi fixture/parity, không waive production auth/metadata/security/DB/browser acceptance. QA/UAT/capacity thực tế còn là planning risks.

## Task 5 — P1: Solution, host và test harness

**Files:**
- Create: `MyInvenTree.slnx`
- Create: `src/MyInvenTree.Api/MyInvenTree.Api.csproj`, `src/MyInvenTree.Api/Program.cs`
- Create: `src/MyInvenTree.Core/MyInvenTree.Core.csproj`
- Create: `src/MyInvenTree.Infrastructure/MyInvenTree.Infrastructure.csproj`
- Create: `tests/Unit/MyInvenTree.UnitTests.csproj`, `tests/Integration/MyInvenTree.IntegrationTests.csproj`, `tests/Compatibility/MyInvenTree.CompatibilityTests.csproj`
- Test: `tests/Integration/HealthEndpointTests.cs`

**Interfaces:**
- Produces: `GET /health/live` trả 200 trong test host; `Program` entrypoint cho WebApplicationFactory; dependency direction API → Core, Infrastructure → Core.

- [x] **Step 1: Viết failing HTTP test** `HealthEndpoint_ReturnsOk` dùng WebApplicationFactory, check 200 cho `/health/live`.
- [x] **Step 2: Chạy** `dotnet test tests/Integration/MyInvenTree.IntegrationTests.csproj --filter HealthEndpoint_ReturnsOk`, kỳ vọng test FAIL/endpoint chưa có.
- [x] **Step 3: Tạo solution/projects/host**, register health endpoint và testing entrypoint. Chưa tạo Catalog/Stock CRUD chỉ để có cấu trúc.
- [x] **Step 4: Chạy** `dotnet build MyInvenTree.slnx` và `dotnet test tests/Integration/MyInvenTree.IntegrationTests.csproj --filter HealthEndpoint_ReturnsOk`, kỳ vọng PASS.
- [x] **Step 5: Commit** scaffold và test.

**Task 5 evidence (14/12/2026):** RED commit [90cae00](https://github.com/chung6a8m/MyInvenTree/commit/90cae0020db7dda32c62c98709e853ebba3da944), [run 49305351883](https://github.com/chung6a8m/MyInvenTree/actions/runs/49305351883): Release build PASS (0 warnings/errors), đúng 1 test FAIL, expected OK/actual NotFound. Draft scaffold được chuẩn bị trên nhánh Task 4 đã sign-off trước merge; sau PR #4 merge, đồng bộ main `60490f3f005c0eb605abece01f4dd6b350edebe0` bằng merge commit, không merge P1 vào main. GREEN bổ sung ASP.NET Core health checks, public partial Program, liveness độc lập với dependency, test chống regression khi một dependency unhealthy. GREEN commit [f02e61e](https://github.com/chung6a8m/MyInvenTree/commit/f02e61ebc64c3b63c8c75c82dedfa91d16930192), [run 49307781263](https://github.com/chung6a8m/MyInvenTree/actions/runs/49307781263) completed/success: Linux x64 / PowerShell Debug và Release đều build PASS (0 warnings/errors), 2/2 liveness tests PASS mỗi profile (0 failed/skipped); [baseline 49307781200](https://github.com/chung6a8m/MyInvenTree/actions/runs/49307781200) PASS. Filter `FullyQualifiedName~HealthEndpointTests` bao gồm cả test bắt buộc `HealthEndpoint_ReturnsOk`. [PR #5](https://github.com/chung6a8m/MyInvenTree/pull/5) chờ review/merge; Task 5 implementation/acceptance đã có bằng chứng GREEN. Unit/Compatibility skeleton chưa có business/contract tests; 11 captured fixtures không đổi, không nâng parity. Không bắt đầu Task 6–9 hoặc tự merge PR.

## Task 6 — P1: PostgreSQL + EF migration và durability skeleton

**Files:**
- Create: `src/MyInvenTree.Infrastructure/Persistence/MyInvenTreeDbContext.cs`
- Create: `src/MyInvenTree.Infrastructure/Persistence/OutboxMessage.cs`
- Create: `src/MyInvenTree.Infrastructure/Persistence/Migrations/<generated-files>`
- Create: `tests/Integration/DatabaseMigrationTests.cs`
- Create: `compose.yaml` (development PostgreSQL, không chứa production secrets)

**Interfaces:**
- Produces: `MyInvenTreeDbContext` EF Core 10 với unique `OutboxMessage.Id`, state/payload/timestamps và migration EF; kết nối DB cung cấp qua config/secret env. Không quyết định vendor của job queue ở task này.
- Consumes: solution Task 5.

- [x] **Step 1: Viết failing integration test** `FreshDatabase_MigratesTwiceWithoutError` trên PostgreSQL container; thêm test `DuplicateOutboxId_IsRejected`.
- [x] **Step 2: Chạy** `dotnet test tests/Integration/MyInvenTree.IntegrationTests.csproj --filter "FullyQualifiedName~DatabaseMigrationTests"`, kỳ vọng FAIL.
- [x] **Step 3: Implement** DbContext, migration, constraints, DB connection registration; không dùng EF InMemory để thay PostgreSQL test.
- [x] **Step 4: Chạy lại**, kỳ vọng PASS; `docker compose config` hợp lệ, credentials không hardcode cho production. Smoke backup/restore dữ liệu synthetic vào PostgreSQL sạch, xác nhận schema và dữ liệu/constraints sau restore; không import dữ liệu production.
- [x] **Step 5: Commit** DB layer và tests.

**Task 6 evidence (14/12/2026):** Main đã merge PR #5 tại `232a1ba0438f24d4ed4b42bf7dbfdb1e8dde4e3e`. RED [b3614d7](https://github.com/chung6a8m/MyInvenTree/commit/b3614d737b9c790f634905b0bcee32a9781ce87f), [run 49332175742](https://github.com/chung6a8m/MyInvenTree/actions/runs/49332175742): Debug/Release build 0 warnings/errors, 2/2 liveness PASS mỗi profile; 3/3 PostgreSQL tests FAIL đúng kỳ vọng (migration list empty / SQLSTATE 42P01 missing outbox table). Scaffolding attempt [72900c7](https://github.com/chung6a8m/MyInvenTree/commit/72900c718d733d9e5b783907fbc1b917ee928d82) fail NETSDK1004 do chưa restore packages; [d84b245](https://github.com/chung6a8m/MyInvenTree/commit/d84b245ab39a94e1ca8b87963b2451fa67f8dd66) bổ sung restore và smoke restore sang PostgreSQL container độc lập. GREEN [run 49332637871](https://github.com/chung6a8m/MyInvenTree/actions/runs/49332637871) completed/success: cả Debug/Release tạo migration bằng EF CLI 10.0.16, Compose config PASS, build 0 warnings/errors, 2/2 liveness và 3/3 PostgreSQL integration tests PASS (0 failed/skipped mỗi profile). Migration `20261214161721_InitialOutbox`, Designer và model snapshot được lấy từ output Release của runner, commit vào source và bỏ bước scaffolding tạm; CI tiếp theo kiểm tra chính migration đã commit, không sinh lại trên mỗi build. Kiểm tra migration history, model snapshot drift, dữ liệu còn nguyên khi migrate lần hai, duplicate ID SQLSTATE 23505 đúng PK, và pg_dump/pg_restore vào instance sạch với schema/history/payload/timestamps/constraint sau restore. PostgreSQL 17 (major tag 17-bookworm, không khóa digest), EF 10.0.16, Npgsql provider 10.0.4, Testcontainers.PostgreSql 4.17.0. ConnectionStrings:MyInvenTree chỉ lấy qua configuration; liveness không phụ thuộc DB. Không auto-migrate khi host start, không production credentials/data, không chọn queue/dispatcher/retry semantics; không nâng parity và chưa kết thúc P1 gate. Committed-migration head [`62d51a4`](https://github.com/chung6a8m/MyInvenTree/commit/62d51a46157f63878f62fd7309105d330fe88b3f) đã PASS [foundation CI](https://github.com/chung6a8m/MyInvenTree/actions/runs/49333206745) và [baseline CI](https://github.com/chung6a8m/MyInvenTree/actions/runs/49333205221) (Debug/Release mỗi profile 0 warnings/errors, 2/2 liveness, 3/3 PostgreSQL, 0 skipped). Review PR #6 phát hiện Compose healthcheck có thể nhận nhầm temporary Unix-socket server khi initdb; đã chuyển sang TCP loopback và thêm CI smoke trên Compose volume sạch + EF CLI `database update`. Xem [PR #6](https://github.com/chung6a8m/MyInvenTree/pull/6) để xác nhận kết quả CI của head sau review và trạng thái merge.

## Task 7 — P1: Current actor, authentication adapter và authorization

**Files:**
- Create: `src/MyInvenTree.Core/Security/ICurrentActor.cs`
- Create: `src/MyInvenTree.Core/Security/IPermissionEvaluator.cs`
- Create: `src/MyInvenTree.Api/Security/CurrentActor.cs`
- Create: `src/MyInvenTree.Api/Security/AuthenticationSetup.cs`
- Test: `tests/Integration/AuthContractTests.cs`, `tests/Unit/PermissionEvaluatorTests.cs`

**Interfaces:**
- `ICurrentActor`: `string? SubjectId { get; }`, `bool IsAuthenticated { get; }`.
- `IPermissionEvaluator`: `ValueTask<bool> IsGrantedAsync(string resource, string action, string? resourceId, CancellationToken ct)`.
- Consumes: ADR-0004 và [MVP scope §4](../../mvp-scope.md#4-quyết-định-authmetadata-và-contract-gate); browser same-origin password-session, không tự chọn JWT. Capture auth/config/session/roles và cookie/negative cases từ pinned upstream trước implementation, scrub secret/cookie values, giữ attributes. Phối hợp Task 8–9 capture startup requests còn thiếu.
- Produces: backend identity và deny-by-default permission policy cho protected API.

- [ ] **Step 1: Capture bổ sung và test trước**: 7 auth fixtures hiện có + required auth/config/session/roles và negative captures tại scope §4. Test invalid password, anonymous/revoked/TTL-expired/malformed session (TTL riêng với revoked replay), missing permission, missing/invalid/cross-session CSRF và invalid origin, HTTPS cookie attributes, rotation sau login, logout/replay và session durability trên PostgreSQL; đúng actor có quyền được chấp thuận. Không ghi credential/cookie value vào fixture.
- [x] **Step 2: Chạy** `dotnet test tests/Integration/MyInvenTree.IntegrationTests.csproj --filter "FullyQualifiedName~AuthContractTests"`, kỳ vọng FAIL trước khi có auth adapter.
- [x] **Step 3: Implement** adapter/auth handler, current actor và server-side permission policy deny-by-default, opaque session store bền vững, rotation/revoke/expiry và antiforgery gắn session/identity cho unsafe methods theo ADR-0004; không copy dictionary/double-submit sơ khai từ spike.
- [ ] **Step 4: Chạy integration + unit + auth contract tests**, tất cả required cases PASS; kiểm chứng CSRF/session/HTTPS/permission trên implementation thật, không đánh dấu PASS từ spike hoặc test skip.
- [x] **Step 5: Commit** security và tests.

**Task 7 implementation status — PR #7, backend CI verified / owner-directed integration:**
- Capture HTTP/HTTPS both PASS (60 candidates), pinned upstream and artifact digests reviewed. Original 11 P0 fixtures untouched.
- RED verified: CI run 49339236764; anonymous HTTP 404 vs expected 401 before endpoint wiring. Both profiles build, liveness 2/2, PostgreSQL 3/3, permissions 18/18.
- Persistence stage: CI run 49340394177; both profiles build and real PostgreSQL durability/security tests PASS.
- Registered password-session authentication, actor, exact grant policy, session-bound CSRF and same-origin transport; login/session/logout, config, auth-check, me and roles routes. Added real HTTP/PG lifecycle tests and production policy tests on isolated test-only routes.
- Initial full adapter CI 49342682925 and round-1 review CI 49344480471 passed Debug and Release; round-1 capture 49344480528 and upstream gate 49344480551 also PASS. Round 2 suppresses unsupported broad staff/superuser capabilities in the React projection, makes same-session CSRF recovery idempotent across hosts, and uses routed endpoint metadata for DB-independent liveness; CI 49347070811, 49347070783, 49347070809 PASS. Round 3 restores the upstream authenticated-login conflict (409), prohibits live-session actor switching in the store, adds two upstream capture cases per transport and exercises the shared production security pipeline for test-only POST/OPTIONS. Auth routes explicitly declare anonymous access individually. Round-3 CI at `7138bf0debca8cc07e8f2fae1c7e1085460b40ac` verified: [49352566326](https://github.com/chung6a8m/MyInvenTree/actions/runs/49352566326) Debug/Release 32/32 tests each, zero skips/failures; [49352566411](https://github.com/chung6a8m/MyInvenTree/actions/runs/49352566411) HTTP/HTTPS 32/32 cases each (64 total), including 409 conflict and 200 retained session; [49352566318](https://github.com/chung6a8m/MyInvenTree/actions/runs/49352566318) upstream PASS. All nine review findings fixed and verified. Owner directs integration of PR #7 into main after PASS (2026-12-15 UTC+07). Steps 1 and 4 remain partially open for acceptance: review supplemental capture redactions and proposed differences, real .NET browser/TLS and role/profile/error compatibility evidence. The full selected React journey belongs to Task 9. Do not mark WF-01 or any endpoint Verified before its acceptance criteria. No Task 8 endpoints added. This merge is not P1 parity or production acceptance.
- See [Task 7 evidence and security decisions](../../compatibility/task7-auth-capture.md).

## Task 8 — P1: Bootstrap, OPTIONS metadata và HTTP compatibility

**Files:**
- Create: `src/MyInvenTree.Core/Contracts/IOptionsMetadataProvider.cs`
- Create: `src/MyInvenTree.Api/Compatibility/BootstrapEndpoints.cs`
- Create: `src/MyInvenTree.Api/Compatibility/OptionsEndpoints.cs`
- Create: `tests/Compatibility/BootstrapContractTests.cs`
- Create: `tests/Compatibility/OptionsMetadataContractTests.cs`
- Modify: `docs/compatibility/matrix.md`

**Interfaces:**
- `IOptionsMetadataProvider.GetOptionsAsync(...) : Task<JsonObject>` (namespace `System.Text.Json.Nodes`); context phải bao gồm endpoint, action method, actor (current actor hoặc explicit argument), object/resource ID khi applicable, và form values. Actor/resource context lấy từ request đã xác thực, không tin client body; kiểm tra permission trước trả metadata, unknown context/action fail closed. Chốt signature cụ thể ở Task 8 theo ADR-0004.
- Route/method/DTO mapping dựa trên **fixture Task 2 và capture bổ sung scope §4**, không đoán endpoint;
- Consumes: Task 7 auth/permissions. Output: method-specific field metadata, dependent fields and bootstrap settings cho những case trong phạm vi P1; không expose private settings.

- [ ] **Step 1: Capture trước và viết failing HTTP contract tests** cho bootstrap/config/settings/status/icons/startup routes còn thiếu, Part detail GET dùng cho edit, 4 form fixtures hiện có và negative metadata contexts/methods. HTTP OPTIONS trả `actions.POST`/`actions.PUT`/`actions.GET` theo captured behavior; PATCH maps to PUT trong frontend. Test body-dependent metadata, actor/object permissions (401/403 theo contract), unknown fields/actions và no side effects.
- [x] **Step 2: Chạy** `dotnet test tests/Compatibility/MyInvenTree.CompatibilityTests.csproj`, kỳ vọng FAIL.
- [x] **Step 3: Implement** small compatibility adapter + typed metadata provider và selected Part detail read để mở form edit; không Part save/label print/full CRUD. Không replay fixture/stub làm production provider, không expose private settings hay giả mạo capability.
- [x] **Step 4: Chạy lại tests**, kỳ vọng PASS; so expected JSON/status/error với upstream, rà soát không có invalid “Verified”.
- [x] **Step 5: Commit** adapter/tests/matrix.

**Tiến độ Task 8 (15/12/2026):** [Draft PR #8](https://github.com/chung6a8m/MyInvenTree/pull/8). Bootstrap RED/GREEN và 47 supplemental live candidate observations PASS; [report](../../compatibility/task8-capture.md). CI [49364181951](https://github.com/chung6a8m/MyInvenTree/actions/runs/49364181951) PASS Debug/Release cho code `af528e1`: 64 collection / 60 detail fields, nested schema, 4 form fixtures, PostgreSQL Part detail/migration, permission/negative/no-mutation tests, dependent label profile metadata, selected global/user settings/status và disabled trace. Icon catalogue/asset preparation bổ sung tại `13864b4`, [CI 49364753558](https://github.com/chung6a8m/MyInvenTree/actions/runs/49364753558). Fixture gốc không thay đổi. Không có Part save/full CRUD, label print, plugin support hay private settings. CI icon đã PASS 35/35 mỗi Debug/Release profile, zero skip/failure, trên code `13864b4`. Step 2 có RED evidence từ bootstrap; Step 3–5 có implementation/test/docs evidence trong phạm vi adapter hiện tại. Step 1 chưa tick: không có RED run độc lập cho từng bổ sung contract, một số unsupported HTTP methods/media và root OPTIONS chưa capture/test đầy đủ. Review proposed divergences và selected browser acceptance còn mở. Không promote parity. Giữ Draft, không merge.


**Final technical review Task 8 (15/12/2026 UTC+07):** [PR #8](https://github.com/chung6a8m/MyInvenTree/pull/8), reviewed code `4ab972a13d9f579ff7b8ebb2d4134aec892b7bbd`, F01–F10 fixed and CI-verified. [Foundation 49369376776](https://github.com/chung6a8m/MyInvenTree/actions/runs/49369376776) 36/36 each Debug/Release, zero failure/skip; [capture 49369376778](https://github.com/chung6a8m/MyInvenTree/actions/runs/49369376778) 55 reviewed observations, artifact 16799721054 SHA-256 verified; [baseline 49369376774](https://github.com/chung6a8m/MyInvenTree/actions/runs/49369376774) PASS. Root OPTIONS is implemented and confirmed, not an open route. [Final capture and technical dispositions T8-D01–D06](../../compatibility/task8-capture.md#final-capture-verification-and-technical-integration-disposition--2026-12-15-utc07) close the scoped backend review without claiming owner parity sign-off. Step 1 stays unchecked because independent historical RED runs for all supplemental endpoints are incomplete; required supplemental exact-value/HTTP/media/redirect behavior and any unknown startup paths must be captured and verified in Task 9 as needed by the pinned browser. Do not waive required tests or fabricate RED history. Task 9 starts with failing real browser tests and proves minimum settings, read-only controls, real edit values, metadata and disabled unsupported actions under correct permissions. All Task 9 checklist items and P1 gate unchanged. No canonical fixture/status promotion. Technical integration recommendation PASS, Draft pending owner authorization; no main merge or Task 9 launch in this update.

## Task 9 — P1: React integration, reproducible dev env và CI

**Files:**
- Create: `src/MyInvenTree.Web/` (source frontend từ upstream baseline, giữ notices/lockfiles)
- Create: `src/MyInvenTree.Web/e2e/Bootstrap.spec.ts` (đường dẫn chỉnh theo layout frontend sau khi import)
- Create: `.github/workflows/ci.yml`
- Create: `docs/development.md`
- Modify: `THIRD_PARTY_NOTICES.md`, `README.md`, `compose.yaml`

**Interfaces:**
- Consumes: Task 8 API và captured bootstrap/auth/form contract.
- Produces: hướng dẫn setup một lệnh/thao tác rõ ràng, CI build .NET + unit/integration/contract tests, E2E bootstrap/form thuộc scope, frontend served với backend mới.

- [ ] **Step 1: Viết failing browser test** trên actual pinned React app: load/login/bootstrap → create/edit form với metadata và edit value thực → dependent OPTIONS → logout/revoked replay; anonymous/forbidden/expired/invalid CSRF negative paths. Không mock network/API; capture các startup routes chưa biết trước endpoint implementation và xác nhận case fail khi backend chưa kết nối.
- [x] **Step 2: Import source frontend tại pinned commit**, không cập nhật dependencies hoặc redesign UI trong cùng PR; giữ MIT/notice theo yêu cầu.
- [x] **Step 3: Đấu API base, bootstrap/auth/metadata adapter**, thêm dev configuration, chỉ sửa frontend khi có bằng chứng thật sự cần.
- [x] **Step 4: Chạy** clean .NET 10 build/test solution, Playwright theo command upstream frontend và `docker compose config`; dùng PowerShell, selectable Debug/Release, Linux x64 theo yêu cầu build đã ghi ở Task 3. Release tối thiểu trong CI, có Debug verification trước P1 gate. 11 fixtures hiện có + toàn bộ capture bổ sung required, real PostgreSQL và negative/security/browser tests PASS; không tính fixture validation/spike hoặc skip là .NET parity.
- [x] **Step 5: Thêm CI** lặp lại build/tests và hướng dẫn local setup; cập nhật parity matrix, required denominator/test locations và evidence. Mandatory tests chưa PASS là P1 blocker, không tự waive; nếu phát hiện protocol incompatible, reopen ADR/gate hoặc review explicit divergence.
- [x] **Step 6: Commit** React + license provenance + E2E + CI + docs.

**Task 9 initial candidate:** Test-first source commit `395ed002fcd05be9fdab8aecbc67ca1ce5ebc4cd` defines eight actual-browser candidates; no independent executed RED evidence claimed. Reproducible pinned Git-subtree materialization under ignored Web staging (proposed instead of vendoring), frozen-lock frontend build, same-origin Kestrel HTTPS static hosting, isolated PostgreSQL migration/seed, PowerShell Linux x64 runner, Debug/Release CI and [runbook](../../development.md) added. Existing backend and fixtures are not replaced with mocks. Browser-dependent wire case is not yet a rendered control; unknown startup captures, supplemental exact-value comparisons, read-only UI controls and unsupported-action behavior remain mandatory. Steps 1–6 and P1 completion gate remain unchecked until CI/evidence and review; do not promote parity or start P2.

**Task 9 round 1:** [integration 49416629084](https://github.com/chung6a8m/MyInvenTree/actions/runs/49416629084) built and ran real pinned React + PostgreSQL/Kestrel HTTPS; 36/36 .NET per profile, 5/8 browser each, three failures (duplicate login navigation, CategoryDetail permission outside scope, enabled Submit after persisted edit). Round 2 addresses these, adds actual dependent UI and settings controls, capture workflow for discovered routes; see [evidence and remaining gates](../../development.md#task-9--round-1-results-and-round-2-changes-2026-12-15-utc07). No PASS claimed for round 2. No fixture/status promotion, no P1 exit.


**Scope hardening:** Source audit of the pinned PartDetailsPanel showed fallback numeric zeros for missing stock/requirements. Those are not real quantities; round 2 follow-up disables unsupported BOM/requirement/instance-info/serial/parameter queries, excludes all non-scalar detail fields and other panels, hides image editing, limits edit form to the persisted scalar vocabulary, disables notification polling and notification button, and tests the unavailable-stock notice. No fake zero or category/list/notifications response. Capture route queries now use the source-audited notification, instance-info, parameter and tag query parameters. This is an explicit P1 UI divergence, not full upstream parity or an owner-approved permanent design.

**Task 9 round 2 GREEN / review:** head `a0ac02c`, [integration 49437174169](https://github.com/chung6a8m/MyInvenTree/actions/runs/49437174169) Debug/Release 36/36 .NET + 8/8 actual Chromium each, no skips/flakes; foundation and upstream PASS. Independently checked [capture artifact 16831687353](https://github.com/chung6a8m/MyInvenTree/actions/runs/49437174161/artifacts/16831687353), 23 observations, SHA-256 matches. Seven discovered APIs now absent from successful browser request logs, not implemented or counted as parity. Step 3 and two P1 implementation checklist items have GREEN evidence. Step 1 has actual round-1 RED after integration, not an independently executed pre-connection RED; Step 2/6 generated source import choice needs review. Step 4/5 remain open for supplemental value/media comparisons and full acceptance. Round 3 adds stronger browser assertions and a shared safe live projection for 51 settings, 87 status codes, 22 HTTP probes; CI pending. [Technical review and gate](../../compatibility/task9-review.md). No canonical fixture/status promotion or P1 exit.

**Task 9 round 3 GREEN / final technical review:** head `e42afab`, [integration 49438515640](https://github.com/chung6a8m/MyInvenTree/actions/runs/49438515640), [capture 49438515402](https://github.com/chung6a8m/MyInvenTree/actions/runs/49438515402), foundation/baseline PASS. 36/36 backend + 8/8 browser + 4/4 sanitizer per profile, 11/11 strict fixtures. Four independent archive digests verified; identical Debug/Release projections; 37/51 settings values match, 14 intended values and all read-only differences reviewed; 87/87 status entries match; 14/14 required HTTP outcomes, six diagnostic status differences. [T9-D01–D08 and final review](../../compatibility/task9-review.md#final-round-3-technical-review--2026-12-15-utc07). Step 5 technical CI/runbook/matrix evidence complete; Steps 2/4/6 await owner acceptance of the scoped import/compatibility decisions; Step 1 remains partial (historical RED gap). Technical review PASS for the selected implementation conditional on acceptance, recommend Ready for review, no merge or P1 exit yet. Current mandatory checks not waived; WF-01/WF-02 and canonical fixture status unchanged pending decision.

**Task 9 final acceptance:** **P1 exit = PASS (scoped foundation; 2026-12-15 UTC+07).** Owner accepted T9-D01–D08 and explicitly authorized merge/closure ([approval record](https://github.com/chung6a8m/MyInvenTree/pull/9#issuecomment-7720202436)); [PR #9](https://github.com/chung6a8m/MyInvenTree/pull/9) merged into main at [`d2e1503`](https://github.com/chung6a8m/MyInvenTree/commit/d2e1503f08387a274010429764b7098232740036). Reviewed executable code `e42afab41a661c8ee13324a51bb48514bc51a3bb` had all round-3 workflows PASS: 36/36 .NET, 8/8 real Chromium, 4/4 sanitizer per Debug/Release, 11/11 strict fixture validation, 14/14 required HTTP outcomes, 87/87 status entries, reviewed settings and diagnostic differences. WF-01 and WF-02 are Verified for their approved P1 scope with documented Accepted divergences, not whole-upstream wire parity. No historical RED evidence is fabricated (T9-D08 accepted). No Catalog writes, Inventory, label printing or production-readiness claim; P2 planning is next, P2 implementation has not started. Step 1 historical execution requirement remains explicitly partial (original checkbox left unchecked to preserve truth): owner accepted the documented historical process gap under T9-D08; actual round-1 RED and round-2/3 GREEN retained, all current mandatory tests pass. Steps 2–6 complete. Task 9 status Completed with accepted historical limitation; no additional historical run claimed. [Full acceptance record](../../compatibility/task9-review.md#owner-acceptance-and-p1-exit--2026-12-15-utc07).

## P0–P1 completion checklist

- [x] Upstream SHA và nguồn fixture có thể verify lại (P0 CI evidence).
- [x] Scope và danh sách must-have clients/plugins/data được sign off (2026-12-14; [record](https://github.com/chung6a8m/MyInvenTree/pull/4#issuecomment-7700660609)).
- [x] Auth/CSRF/bootstrap/`OPTIONS` compatibility decision có evidence (P0 protocol direction, không phải production acceptance).
- [x] Clean .NET 10 build, PostgreSQL migrations + restore smoke, CI chạy.
- [x] React baseline có E2E login/bootstrap/form/dependent/logout với .NET backend thật, không mock network.
- [x] Mandatory P1 acceptance tại MVP scope §2/§4: 11 captured fixtures + required follow-up captures/contract tests, secure cookie/TLS/rotation/TTL/revocation/durability/CSRF/permission, metadata context/no mutation, Release CI và Debug verification đều PASS; không tính skips hoặc spike vào production acceptance.
- [x] Không có claim Catalog/Inventory hoàn tất trước P2/P3.
- [x] Risk register, parity matrix và next-phase estimate cập nhật (Task 4 sizing provisional đã được owner duyệt; actual capacity/QA/UAT cần lập kế hoạch).

Sau P1, lập plan/PR cụ thể cho **P2 Catalog vertical slice** và **P3 Inventory**. Không triển khai P2–P7 chỉ vì file roadmap đã được commit.

**P0–P1 completion checklist: 8/8 gate items satisfied within approved scope; P1 closed.** The Task 9 Step 1 historical limitation is separately accepted, not counted as a historical test run. Next: prepare P2 Catalog/Companies vertical-slice implementation plan; capture actual create/update/search/filter/validation/permission contracts before implementation. No P2 code started.
