# Chiến lược kiểm thử và Definition of Done

- **Baseline:** [InvenTree 1.7.6](../../UPSTREAM.md).
- **Tình trạng:** P0 có fixture/baseline/spike CI. Task 5 có solution, xUnit v3 và WebApplicationFactory, kiểm thử HTTP liveness; Unit/Compatibility chưa có test nghiệp vụ, Task 6 bổ sung PostgreSQL integration bằng Testcontainers (migration hai lần/model drift, unique PK, backup/restore sang instance độc lập), chạy Debug/Release; chưa có .NET parity hay transaction/concurrency tests nghiệp vụ.
- **Đích:** hành vi đúng và an toàn dữ liệu được chứng minh, không chỉ compile và trả HTTP 200.

## 1. Test pyramid

| Lớp | Những gì kiểm tra | Dạng/môi trường |
| --- | --- | --- |
| Unit | Invariants, permission decision rules, state transitions, validations, decimal/units | Tests .NET nhanh, domain code không cần DB |
| Integration | FK/unique, transaction/rollback, locking/concurrency, EF migrations, outbox, worker idempotency | **PostgreSQL thật**, container test cô lập |
| Contract / parity | HTTP routes, verbs, body/status/errors, pagination/filter, `OPTIONS`, auth, attachment, field metadata | Fixtures capture từ upstream 1.7.6 và HTTP tests .NET |
| End-to-end | React load/login, Part form, stock workflow, PO/build/SO được chọn | Browser automation (ví dụ Playwright) |
| Migration & operations | Dry-run, idempotent import, reconciliation, backup/restore, permissions, cutover | Source/target snapshots test + staging |
| Performance/security | Concurrent writers, load theo workload, leak permissions, abusive input, background job failures | CI một phần; staging/release gate |

## 2. Test domains quan trọng

### Inventory/transactions

- Chỉ đủ tồn cho một trong hai allocation đồng thời: hai yêu cầu 7 trên available 10 **không được** cùng thành công.
- Lỗi giữa stock update và audit/outbox làm rollback toàn bộ; không tạo movement mồ côi.
- Retry cùng receipt/shipment identifier không tạo hai movements hoặc tăng/giảm stock hai lần.
- Split/merge/transfer giữ quantity tổng theo business rule và không mất serial/batch trace.
- Locked/structural/external location và stock status được xử lý đúng theo baseline; test cả trường hợp bị từ chối.
- Serial uniqueness và decimal precision được cưỡng chế trong DB/application đúng phạm vi.

### Orders/manufacturing

- Partial PO receipt cập nhật remaining quantity và stock tương ứng.
- Build tracked component giữ link với từng build output theo rule upstream; untracked component theo build order.
- Partial build completion và repeated requests không consume hai lần.
- Sales partial shipment, reserved/allocated stock và return có history/state đúng.

### Security/contracts

- Anonymous, role thiếu quyền, object permission, token/cookie expired, CSRF khi dùng cookie-based auth.
- GET list không trả object không có quyền; attachment private không mở public qua URL.
- `OPTIONS` method-specific metadata, dynamic choices, dependent fields, validation error shape.
- Empty list, large pagination, missing vs null, mixed time zones, unicode/diacritics, decimal/date formatting.

### Jobs/migration

- Worker crash trước/sau ack, duplicate delivery, retry/backoff và dead-letter.
- Import hai lần không nhân đôi stock/order; removed attachment được báo lỗi có thể sửa.
- Restore từ backup trả lại state hợp lệ và tái chạy migration trong môi trường kiểm thử.

## 3. Golden fixtures và so sánh

Fixture hợp đồng tuân [contract specification](../compatibility/contracts.md). Để mỗi request có upstream source tag/commit, role, preconditions, expected HTTP response và state changes. Chuẩn hóa volatile fields theo danh sách review: server timestamps, generated IDs khi đã có explicit mapping; **không** bỏ qua quantity, permissions, status, serial/batch, traceability và validation semantics.

Contract snapshots phải được capture từ môi trường upstream thật, không viết tay theo phỏng đoán rồi gọi đó là upstream ground truth.

## 4. Gate theo phase

| Gate | Test tối thiểu để qua |
| --- | --- |
| P0 | Snapshot upstream reproducible; các contract/flow ưu tiên có capture hoặc gap được ghi rõ; spike kết luận |
| P1 | Clean build, migrations/test DB, auth/permission negative tests, frontend bootstrap/form E2E, `OPTIONS` parity |
| P2 | Catalog/Company HTTP + domain + permission/validation tests, React create/edit/search |
| P3 | Stock concurrent integration, rollback, idempotency, serial/batch, history reconciliation, pilot E2E |
| P4 | Partial receipt + duplicate retry + state reconciliation |
| P5 | Tracked/untracked BOM/build, partial completion, traceability |
| P6 | Partial shipment/returns, no oversubscription, auth |
| P7 | Staging UAT, backup AND restore, migration rehearsal, regression, load/security và runbook |

Một gate không pass nếu test bỏ qua bằng `skip` mà không có accepted gap/release decision.

## 5. Thực hành CI và test data

- Test chạy trên PR; phân tách nhanh (unit/contract), DB integration và E2E cho thời gian phản hồi hợp lý, nhưng không bỏ DB integration ở release gate.
- CI dùng PostgreSQL container với reset dữ liệu test sạch; không dùng EF InMemory để chứng minh transaction/locking.
- Fixture deterministic, seed ID mapping có kiểm soát; không sử dụng token/credential thật hoặc data production.
- Báo cáo test failure và coverage cho domain critical paths. Coverage % là tín hiệu phụ, không thay được invariant tests.
- Với mỗi regression upstream mới, thêm fixture/test và liên kết PR, không sửa golden expected một cách im lặng.

## 6. Definition of Done cho một use case

- [ ] Phạm vi input/output, upstream reference và thay đổi đã được review.
- [ ] Validation/authorization kể cả negative path được enforce server-side.
- [ ] State transition/transaction/audit/outbox (nếu có) đúng và test được.
- [ ] HTTP contract/`OPTIONS` và React E2E cần thiết đã pass (hoặc divergence được chấp nhận).
- [ ] Database constraints, concurrency/idempotency, migration impacts được kiểm tra nếu tác động dữ liệu.
- [ ] Logging không lộ secret, test repeatable trên máy khác/CI.
- [ ] Cập nhật [parity matrix](../compatibility/matrix.md), docs và link bằng chứng.

**Không đánh dấu workflow Verified chỉ vì endpoint trả kết quả trong demo.**
