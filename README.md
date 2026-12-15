# MyInvenTree

**Port backend InvenTree sang ASP.NET Core 10**, giữ frontend React ở giai đoạn đầu.

> **Trạng thái (15/12/2026):** P0/P1 exit PASS; WF-01/WF-02 Verified trong phạm vi P1. P2 Task 10 và Task 11 đã merge. **Task 12 — Part CRUD: technical acceptance PASS trên `fef0bcb`, 7/7 workflows, 66/66 .NET và 11/11 Chromium mỗi Debug/Release.** [PR #12](https://github.com/chung6a8m/MyInvenTree/pull/12) · [closeout/handoff](docs/compatibility/task12-closeout.md), hiệu lực khi PR merge vào main. Category/Part CRUD và ACL đã được kiểm chứng trong phạm vi đã chọn. WF-03 toàn phần chưa Verified; Task 13 Parameters là bước tiếp theo, chưa bắt đầu. P2 exit OPEN; Inventory, label printing và production readiness chưa đạt.

- **Upstream:** [inventree/InvenTree](https://github.com/inventree/InvenTree)
- **Baseline cố định:** release `1.7.6`, commit `0a803ef22a736a479439a73d4776ed26abb59924` ([quy tắc theo dõi upstream](UPSTREAM.md)).
- **Hướng đi đã chọn:** giữ React, thay Django/DRF backend bằng ASP.NET Core 10; cấu trúc backend dạng *modular monolith*, PostgreSQL + EF Core 10.
- **Mục tiêu:** hành vi nghiệp vụ được kiểm chứng, API cần thiết tương thích với client đã lựa chọn, dữ liệu được chuyển đổi và đối soát an toàn.
- **Không phải mục tiêu của MVP:** viết lại toàn bộ frontend, tương thích tất cả Python plugin, sao chép schema Django hoặc đạt parity 100% mọi tính năng ngay lập tức.

## Đọc tài liệu theo thứ tự

1. [Thiết kế đã chốt](docs/superpowers/specs/2026-12-14-port-strategy-design.md) — phạm vi, quyết định, ràng buộc và nguyên tắc.
2. [Lộ trình P0–P7](docs/roadmap.md) — milestone, phạm vi ưu tiên, điều kiện nghiệm thu.
3. [Kiến trúc đích](docs/architecture/overview.md) và [ADR](docs/architecture/adr/0001-use-react-and-modular-monolith.md) — ranh giới module và quyết định kỹ thuật.
4. [Hợp đồng API](docs/compatibility/contracts.md) / [ma trận tương thích](docs/compatibility/matrix.md) — cách kiểm tra parity; chưa đánh dấu endpoint là hoàn tất khi chưa thử nghiệm.
5. [Chiến lược kiểm thử](docs/testing/strategy.md) và [migration](docs/migration/strategy.md) — cách chứng minh đúng và chuyển dữ liệu.
6. [MVP scope và P0 exit gate](docs/mvp-scope.md) — phạm vi/acceptance, client/plugin/data decisions, re-estimate và sign-off đã ghi nhận; [kế hoạch thực thi P0–P1](docs/superpowers/plans/2026-12-14-p0-p1-foundations.md).
7. [Quy tắc đóng góp](CONTRIBUTING.md), [thông báo bên thứ ba](THIRD_PARTY_NOTICES.md).

## Các nguyên tắc không thương lượng

- **Inventory sở hữu mọi biến động tồn kho.** Purchasing, Manufacturing, Sales không tự ghi thẳng số lượng tồn.
- Bảo toàn transaction, kiểm soát cạnh tranh, quyền hạn, truy vết serial/batch và lịch sử.
- Đối chiếu hành vi với một phiên bản InvenTree được khóa; khi có khác biệt phải ghi rõ và được chấp nhận.
- Tương thích HTTP/API **không đồng nghĩa** tương thích Python plugin hoặc tương thích nguyên schema Django.
- Không cho Django và .NET cùng ghi vào cơ sở dữ liệu production trong quá trình chuyển đổi mặc định.

## Quy trình bắt đầu

P0 đã có baseline, captured contracts, spike và [MVP scope/gate PASS](docs/mvp-scope.md). Owner duyệt browser-only, D-01 greenfield và provisional sizing. PR #4 đã merge vào main. Task 5 dựng solution/host/test harness độc lập với spike; Task 6 dựng persistence và PostgreSQL riêng; Task 7–9 đã bổ sung auth, compatibility adapter và React trong phạm vi P1 đã nghiệm thu. Không dùng spike làm production backend. Xem [P1 exit gate](docs/mvp-scope.md#8-p1-exit-gate--task-9).

[Lộ trình](docs/roadmap.md) đã re-estimate P1–P3 theo planning basis một engineer; chưa phải lịch cam kết. Re-estimate mỗi gate; actual capacity/QA/UAT còn cần xác nhận.

## Chạy nền tảng .NET (P1 Task 5)

Cần .NET SDK 10, theo `global.json`; CI chạy Linux x64, PowerShell 7 và build Debug/Release. Từ repo root:

```powershell
dotnet build MyInvenTree.slnx
dotnet test tests/Integration/MyInvenTree.IntegrationTests.csproj --filter HealthEndpoint_ReturnsOk
dotnet run --project src/MyInvenTree.Api -- --urls http://127.0.0.1:5080
```

Trong terminal khác:

```powershell
(Invoke-WebRequest http://127.0.0.1:5080/health/live).StatusCode
```

Kỳ vọng `200`. Liveness chỉ báo process HTTP còn hoạt động, không kiểm tra DB/readiness và không tiết lộ thông tin dependency. Unit và Compatibility là test project skeleton cho các task sau; chưa có test nghiệp vụ hoặc test parity .NET ở hai project này. 11 fixture upstream hiện có vẫn được quản lý bằng quy trình P0. Chưa cần database hoặc credentials để chạy Task 5.

## PostgreSQL development (P1 Task 6)

Cần Docker Engine/Compose v2, .NET SDK 10 và PowerShell 7. PostgreSQL 17 chạy local qua loopback; healthcheck đợi server TCP chính thức (không phải server Unix socket tạm của initdb); không dùng compose này cho production. Tạo một password dev ngẫu nhiên lần đầu, giữ lại an toàn nếu tái sử dụng volume. Không đưa password/connection string vào Git; .env local được ignore.

```powershell
if (-not $env:MYINVENTREE_POSTGRES_PASSWORD) {
    $env:MYINVENTREE_POSTGRES_PASSWORD = [Guid]::NewGuid().ToString('N')
}
$port = if ($env:MYINVENTREE_POSTGRES_PORT) { $env:MYINVENTREE_POSTGRES_PORT } else { '5432' }
$env:ConnectionStrings__MyInvenTree = "Host=127.0.0.1;Port=$port;Database=myinventree;Username=myinventree;Password=$env:MYINVENTREE_POSTGRES_PASSWORD"
docker compose config --quiet
docker compose up -d --wait
dotnet restore MyInvenTree.slnx
dotnet tool restore
dotnet ef database update --project src/MyInvenTree.Infrastructure --startup-project src/MyInvenTree.Api
```

Lệnh `dotnet ef database update` có thể chạy lại. Host không tự chạy migration khi khởi động; liveness vẫn chạy được khi không có database/config. Configuration key là `ConnectionStrings:MyInvenTree` (environment variable `ConnectionStrings__MyInvenTree`); dùng secret provider phù hợp ở môi trường triển khai. Ví dụ trên dành cho password hex sinh ngẫu nhiên; nếu dùng password có ký tự đặc biệt, tạo connection string bằng connection-string builder/secret provider. Đổi password env không tự đổi password đã lưu trong volume PostgreSQL.

Kiểm thử độc lập, không cần Compose instance hoặc connection string local: Testcontainers tự tạo PostgreSQL container dùng password và host port ngẫu nhiên. Không có skip khi Docker không khả dụng.

```powershell
dotnet test tests/Integration/MyInvenTree.IntegrationTests.csproj --filter 'FullyQualifiedName~DatabaseMigrationTests'
```

CI kiểm tra Debug/Release, khởi động Compose với volume dev sạch và chạy EF CLI database update, migration history/model snapshot, chạy migration hai lần, unique primary key, và pg_dump/pg_restore dữ liệu synthetic vào PostgreSQL instance sạch độc lập; kiểm tra payload, state, timestamp và unique constraint sau restore. Backup smoke không phải production recovery runbook. EF Core 10.0.16 / Npgsql EF provider 10.0.4 / PostgreSQL 17-bookworm; tag theo major có thể nhận patch updates. Bảng `outbox_messages` mới là durability schema: UUID do caller cung cấp, state, JSONB payload, UTC timestamps và index state/created_at_utc; chưa có dispatcher hoặc bảo đảm delivery/retry. `docker compose down` dừng container, giữ volume. Chỉ dùng `docker compose down -v` khi cố ý xóa toàn bộ dữ liệu dev synthetic.

## Task 8 — chuẩn bị icon assets và kiểm thử compatibility

Từ repository root, chuẩn bị danh mục Tabler Icons thực từ upstream đã khóa phiên bản trước khi build/test hoặc publish (không commit thư mục generated):

```bash
# Chỉ clone nếu chưa có pinned checkout
git clone --depth 1 --single-branch --branch 1.7.6 https://github.com/inventree/InvenTree.git .upstream/inventree
bash scripts/verify-upstream.sh
bash scripts/import-task8-icons.sh
dotnet test tests/Compatibility/MyInvenTree.CompatibilityTests.csproj
```

Script từ chối checkout sai SHA hoặc có thay đổi, kiểm tra chính xác blob hashes, giữ nguyên license. Nếu đã có checkout đúng thì bỏ qua lệnh clone. `/api/icons/` trả 503 nếu thiếu tài sản; không trả catalogue giả. Kiểm thử metadata cần Docker để tạo PostgreSQL riêng. Task 8 chỉ đọc Part và dựng metadata; chưa thực hiện lưu Part, in label hoặc import React app. Xem [Task 8 implementation, evidence và proposed divergences](docs/compatibility/task8-capture.md).

## Task 9 — React integration (Completed / P1 PASS)

Xem [development runbook](docs/development.md) để build source React pinned và chạy bộ browser test thật trên HTTPS Kestrel + PostgreSQL với PowerShell/Linux x64. [PR #9](https://github.com/chung6a8m/MyInvenTree/pull/9) có [CI round 3 PASS](https://github.com/chung6a8m/MyInvenTree/actions/runs/49438515640) trên code `e42afab`: Debug/Release mỗi profile 36/36 .NET, 8/8 Chromium, 4/4 sanitizer. [Review kỹ thuật và các khác biệt T9-D01–D08](docs/compatibility/task9-review.md) đã đối chiếu capture thật; [owner đã chấp thuận T9-D01–D08](https://github.com/chung6a8m/MyInvenTree/pull/9#issuecomment-7720202436), PR #9 đã merge, P1 exit PASS, WF-01/WF-02 Verified trong phạm vi P1. Không dùng spike backend hoặc mock API để nghiệm thu; chưa có Part CRUD hay label print.

## Giấy phép

Xem [LICENSE](LICENSE) và [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). Upstream InvenTree dùng giấy phép MIT. Khi sao chép phần đáng kể của upstream (ví dụ frontend), phải giữ thông báo copyright và permission đi kèm. Việc có tài liệu trong repository này **không có nghĩa** mã nguồn upstream đã được import.


## Task 10 — P2 discovery & scope closeout

[Kế hoạch P2](docs/superpowers/plans/2026-12-15-p2-catalog-companies.md), [D-P2-01–05 đã duyệt](docs/compatibility/p2-decisions.md), [closeout & handoff](docs/compatibility/task10-closeout.md). 157 scoped discovery observations, 11 P0 fixtures nguyên trạng; toàn bộ 6 CI workflows trên executable `69d879f` PASS. Không phải P2 parity hoặc Catalog CRUD. Tại thời điểm closeout Task 10, Task 11–17 có estimate 18–27 ED, 23–34 ED có dự phòng 25%; xem cập nhật Task 11 bên dưới.

## Task 11 — PartCategory (closeout effective on merge)

[PR #11](https://github.com/chung6a8m/MyInvenTree/pull/11) · [closeout / Task 12 handoff](docs/compatibility/task11-closeout.md). Hierarchy, protected Category API, offline grant provisioning and audit, PostgreSQL migration and actual pinned React Category lifecycle; executable `000e48b` PASS all five PR workflows. Part/Stock/bulk writes remain gated. Task 12–17 remaining arithmetic from the approved allocation: 15–23 ED (19–29 ED including rounded 25% contingency), not a measured actual or new owner-approved estimate.


## Task 12 — Part CRUD (closeout effective on merge)

[PR #12](https://github.com/chung6a8m/MyInvenTree/pull/12) · [final review, evidence and Task 13 handoff](docs/compatibility/task12-closeout.md). Scoped Part collection/detail CRUD, exact ACL, PostgreSQL persistence, pinned React save/edit/search, documented compatibility differences and all seven PR workflows PASS on `fef0bcb`. 16/16 dedicated tests and 66/66 full .NET + 11/11 Chromium per build profile. No stock or parameter mutation. Remaining approved allocation for Tasks 13–17: 12–19 ED (15–24 ED with contingency); not measured actual effort.
