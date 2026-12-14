# Kiến trúc đích MyInvenTree

> **Trạng thái:** thiết kế được chọn ngày 2026-12-14, P1 Task 5 dựng solution và host liveness; Task 6 thêm EF Core/PostgreSQL và outbox schema tối thiểu; phần nghiệp vụ, dispatcher/worker và React vẫn là thiết kế dự kiến. Tên file/namespace cụ thể được chốt trong từng PR.

## 1. Sơ đồ triển khai

```mermaid
flowchart TD
    UI[InvenTree React frontend - baseline 1.7.6] --> API[ASP.NET Core 10 API]
    API --> ADP[HTTP / Contract compatibility boundary]
    ADP --> MOD[Application use cases - modular monolith]
    MOD --> CAT[Catalog and Companies]
    MOD --> INV[Inventory]
    MOD --> PUR[Purchasing]
    MOD --> MFG[Manufacturing]
    MOD --> SAL[Sales]
    MOD --> ADM[Identity / Administration]
    MOD --> RPT[Reporting / Integrations]
    CAT --> DB[(PostgreSQL)]
    INV --> DB
    PUR --> DB
    MFG --> DB
    SAL --> DB
    ADM --> DB
    RPT --> DB
    MOD --> OUT[(Transactional outbox / jobs)]
    OUT --> WORKER[.NET Worker]
    WORKER --> INT[External systems]
    API --> FILES[Protected file storage]
    MIG[Offline migrator and reconciler] --> DB
```

Sơ đồ minh họa logical ownership; không ngụ ý phải tạo database/schema/EF DbContext riêng cho từng module. Khởi đầu dùng **một PostgreSQL database**; cân nhắc một DbContext nếu tiết kiệm độ phức tạp transaction.

## 2. Dependency và quyền sở hữu

- API chỉ hiểu HTTP/auth/serialization; gọi application use case, không trực tiếp gán số lượng kho.
- Domain không tham chiếu ASP.NET Core, EF Core hoặc DTO React; application service điều phối transaction.
- Infrastructure implement persistence, file storage, outbox, logging integration.
- Module khác tham chiếu contract/use-case công khai của Inventory để biến động tồn; **không** dùng direct table writes. Cross-module synchronous interaction trong cùng process cho luồng cần nguyên tử.
- Worker xử lý tác vụ không cần nằm trong HTTP transaction. Event publish dùng outbox để tránh state commit nhưng message mất.

## 3. Bản đồ module

| Module | Trách nhiệm | Không tự làm |
| --- | --- | --- |
| Identity & Administration | Users/roles/permissions, sessions, settings, audit context | Thay thế rule nghiệp vụ stock |
| Catalog & Companies | Parts, categories, parameters, companies, manufacturer/supplier parts, attachment metadata | Ghi stock movement |
| Inventory | Stock locations, items, serial/batch, availability/allocation, movements, status, traceability | Quản lý trạng thái PO/BOM |
| Purchasing | Purchase orders, lines, approval/receiving workflows | Cập nhật StockItem trực tiếp |
| Manufacturing | BOM, builds, allocations, consumption, outputs, component-output trace | Ghi thẳng quantity |
| Sales | Sales orders, shipment/returns, fulfillment | Sửa quantity ngoài Inventory |
| Reporting & Integrations | Read models, export, webhook, label/report cần thiết | Bỏ qua permission/transaction để xuất dữ liệu |

Mỗi module định nghĩa public command/query, state machine, transaction boundary và permission matrix. Đưa business validation vào domain/application, không gắn cứng vào controller.

## 4. Use case xuyên module: nhận hàng

```text
POST receipt (HTTP adapter)
  -> authorization + validation
  -> Purchasing.ReceiveLine(...)
    -> check remaining order quantity
    -> Inventory.ReceiveStock(...)
      -> validate location, part, serial/batch, units
      -> persist stock item/movement
    -> update received quantity
    -> append audit + outbox
  -> one database commit
  -> HTTP response follows captured API contract
```

Receipt retry mang cùng idempotency/business reference không được tạo hai stock movements; lỗi ở bất kỳ bước nào rollback toàn bộ. Người triển khai phải định nghĩa chính xác transaction isolation/locking theo invariant và kiểm chứng bằng concurrent integration test.

## 5. Domain invariants chủ đạo

**Inventory.** Quantity/stock state là nguồn sự thật duy nhất; phân biệt physical/on-hand, available, reserved/allocated, status. Các công thức và ngoại lệ phải được trích từ upstream và có test. Serial uniqueness được enforce theo quy tắc baseline; batch/serial và split/merge có lịch sử. Location structural/external và permission được kiểm tra trước biến động. Dùng `decimal` cho lượng/tỷ lệ/tiền với precision cụ thể, không dùng floating point cho nghiệp vụ kế toán/tồn kho.

**Manufacturing.** BOM là cấu trúc có versions/rules riêng; tracked items phải bảo toàn liên kết với output khi áp dụng. Không đánh dấu build complete khi chưa giải quyết allocation/consumption theo policy.

**Orders.** Các transition/partially received/partially shipped phải có điều kiện hợp lệ, lock status, kiểm tra remaining quantity và chống double processing.

## 6. API adapter: giữ contract, không bẻ domain

- HTTP paths, trailing slash, verbs, status codes.
- JSON field names, nullability, enums/status values, decimal/date precision.
- Pagination, search, filter, ordering, nested/expanded responses.
- `OPTIONS` field metadata cho dynamic forms, bao gồm choices, defaults, required, read-only và dependent fields.
- Authentication/token/session/CSRF flows, permission exposure, bootstrap settings.
- File upload/download, URLs và quyền truy cập.

Tham khảo [contract specification](../compatibility/contracts.md). Không đặt tên endpoint cố định trước khi capture. Domain C# được quyền khác cấu trúc Django; adapter đảm nhiệm tương thích.

## 7. Data, jobs và reliability

- PostgreSQL + EF Core 10, migrations do MyInvenTree kiểm soát.
- Enforce FK, unique/index constraints quan trọng; use transaction và optimistic/conditional update/pessimistic lock khi phù hợp với invariant.
- Audit log/stock history có semantics được đối chiếu; không dùng log kỹ thuật thay thế lịch sử nghiệp vụ.
- Durable jobs: state/retry/backoff/dead-letter; outbox cùng transaction; consumer idempotent. Redis/queue product cụ thể **chưa quyết định**.
- File storage có phân quyền đọc, metadata, checksum/verification khi migration, backup/restore.
- Observability: structured logs có correlation ID, traces, metrics failure/concurrency/job queue, health checks không tiết lộ secret.

## 8. Solution layout dự kiến

```text
src/
  MyInvenTree.Api/               # host + HTTP adapter
  MyInvenTree.Core/              # application + domain modules
    Modules/
      Catalog/
      Inventory/
      Purchasing/
      Manufacturing/
      Sales/
  MyInvenTree.Infrastructure/    # EF, files, jobs, external adapters
  MyInvenTree.Worker/            # jobs
  MyInvenTree.Web/               # imported/reused React baseline
tools/
  MyInvenTree.Migrator/
tests/
  Unit/
  Integration/
  Compatibility/
  EndToEnd/
docs/
  architecture/
  compatibility/
  migration/
  testing/
```

Task 5 tạo `MyInvenTree.slnx`, API/Core/Infrastructure và ba test project Unit/Integration/Compatibility. API → Core và Infrastructure → Core; Task 6 thêm API → Infrastructure ở composition root để đăng ký DbContext. Core không phụ thuộc ASP.NET Core/EF Core. Schema do EF migration sở hữu; DB connection lấy từ configuration, migration chạy tường minh, không chạy khi host start. Host chỉ có `/health/live`; Worker, Web, Migrator và domain modules chưa tạo. Trong P1, có thể chia theo project nhỏ hơn hoặc gộp một số nơi miễn giữ dependency và module ownership.

## 9. Chưa quyết định / cần spike

- Auth/session/token phù hợp đúng frontend baseline.
- Nguồn `OPTIONS` metadata: mô hình typed definitions, explicit endpoint metadata hay adapter khác.
- Exact database schema, decimal precision, serial uniqueness constraints, ID mapping.
- Job queue/framework, file storage backend, report templating, label printing.
- Throughput/latency, HA/SLA, privacy/compliance yêu cầu từ deployment thực tế.
- Danh sách plugin/external integrations được ưu tiên.

Mỗi lựa chọn ảnh hưởng kiến trúc cần được chứng minh trong P0/P1 và ghi ADR bổ sung. Tránh quyết định theo thói quen nếu chưa có yêu cầu.
