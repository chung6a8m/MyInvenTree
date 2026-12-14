# Lộ trình MyInvenTree (P0–P7)

- **Ngày lập:** 2026-12-14
- **Phương án:** React giữ nguyên giai đoạn đầu, ASP.NET Core 10 modular monolith.
- **Baseline:** [InvenTree 1.7.6](../UPSTREAM.md).
- **Tình trạng:** toàn bộ giai đoạn dưới đây đang **Planned**, chưa có code/đạt nghiệm thu.
- **Nguyên tắc:** hoàn thành luồng nghiệp vụ có test, không dựa trên % model/endpoint đã viết.

Các thời lượng chỉ là **ước lượng sơ bộ** theo giả định hai backend .NET, một full-stack, QA và chuyên gia nghiệp vụ bán thời gian. Cần re-estimate sau P0 và mỗi gate.

| Phase | Mục tiêu | Kết quả kiểm tra được | Thời lượng tham chiếu |
| --- | --- | --- | --- |
| **P0** Baseline + discovery | Pin upstream, inventory API/use cases, chụp contract, spike React/backend | Scope MVP và parity matrix được rà soát; spike nạp app/auth/form; xác định dữ liệu và integration bắt buộc | **1–2 tuần** |
| **P1** Platform foundation | API, auth, settings, EF/PostgreSQL, CI, React bootstrap, permission, vận hành dev | Build/test/deploy lặp lại, login và form mẫu hoạt động trên backend .NET | **2–3 tuần** |
| **P2** Catalog/Companies | Part/category/parameter, company/supplier/manufacturer, attachment | Create/update/search Part và đối tác qua UI, metadata + quyền + migrations + tests | **2–3 tuần** |
| **P3** Inventory | Location/stock item, nhận/điều chỉnh/chuyển, split/merge theo scope, serial/batch, lịch sử, barcode | Test atomicity/concurrency/traceability/permissions + stock reconciliation; pilot giới hạn | **4–6 tuần** |
| **P4** Purchasing | Purchase order, nhận một phần/nhiều lần, liên kết stock | Receipt tạo một lần, remaining đúng, retry an toàn, audit đầy đủ | **2–4 tuần** |
| **P5** Manufacturing | BOM, build, allocate, consume, outputs, traceability | Tracked/untracked component → output đúng, build partial, không double consume | **4–6 tuần** |
| **P6** Sales | Sales order, allocation, shipment, returns theo scope | Giao từng phần và return đúng tồn/trạng thái, không oversubscription | **2–3 tuần** |
| **P7** Production readiness | Security, tải, reports/labels thiết yếu, migration rehearsal, backup/restore, cutover | UAT, restore và rollback/forward-fix runbook, reconciliation, smoke tests | **3–5 tuần** |

**Tổng tham chiếu tuần tự:** 20–32 tuần; cộng khoảng 25% dự phòng thành 25–40 tuần (**xấp xỉ 6–10 tháng**) cho bản nghiệp vụ cốt lõi *giới hạn phạm vi*. Không phải ước lượng cho parity 100% tất cả InvenTree. Pilot P3 có thể định hướng 3–4 tháng nếu P0 chứng minh phạm vi hợp lý.

## P0 — Việc phải làm đầu tiên

1. Khóa release + commit và môi trường upstream; ghi fingerprint/schema/version.
2. Kiểm kê các route/field/error/bootstrap mà frontend sử dụng; chụp fixtures của một hành trình login → Part form → save.
3. Liệt kê use case kho/mua/sản xuất/bán theo tác động và mức rủi ro; xác định test baseline.
4. Kiểm tra nguồn dữ liệu cần migration (nếu có), số lượng và customizations/plugins.
5. Làm spike kỹ thuật để chứng minh session/CSRF/token, `OPTIONS` metadata và API adapter.
6. Chốt MVP scope, non-goals, measurable acceptance, confidence và ước lượng mới.

**Gate P0:** không mở rộng P2+ nếu chưa có baseline tái lập, parity matrix khả dụng, quyết định auth/metadata và danh sách dữ liệu cần chuyển. Nếu spike thất bại, cập nhật ADR/ước lượng trước P1.

## P1 — Nền tảng tối thiểu

- Repo có solution .NET 10, unit/integration/contract test harness và môi trường PostgreSQL test.
- CI chạy trên PR, test report rõ, lint/format/security cơ bản; không yêu cầu dashboard vận hành quá sớm.
- Login/logout + bootstrap + permission check + errors + `OPTIONS` cho form mẫu đã xác minh.
- Database migrations độc lập; shared transaction strategy và audit/outbox skeleton nếu cần cho luồng đầu tiên.
- Logging/health checks/secrets, Docker Compose dev và tài liệu local run.

**Gate P1:** setup clean, app khởi động ổn định và luồng React đã chọn thực sự dùng API .NET; không chỉ UI mock hoặc controller CRUD.

## P2–P3 — Pilot quản lý kho

P2 phải chứng minh một **vertical slice** hoàn chỉnh trên Part, không chỉ tạo bảng. P3 ưu tiên invariant stock trước mở rộng UI: nhận, chuyển, điều chỉnh; kiểm chứng permission, concurrent requests, serial/batch trace và lỗi rollback. Những tính năng chưa port phải bị vô hiệu hóa/ghi rõ khi pilot.

**Gate pilot sau P3:** dữ liệu và quyền đúng, concurrency/retry đã kiểm thử, lịch sử có thể đối soát, backup/restore rehearsal, người dùng kho có thể dùng các luồng đã duyệt.

## P4–P6 — Gắn quy trình liên module

Mỗi phase có acceptance tiêu biểu:

- **P4:** PO partially received, over-receipt bị chặn theo rule đã xác nhận, duplicate receipt không sinh hai movements.
- **P5:** allocate BOM theo loại tracked/untracked, partial completion, component-output link còn sau hoàn thành.
- **P6:** partial shipment, reservation không vượt tồn, return cập nhật lịch sử/trạng thái đúng.

Chi tiết ngoại lệ phải được capture và quản lý trong [parity matrix](compatibility/matrix.md).

## P7 — Release gate

- Migration dry-run và production-like rehearsal có reconciliation và báo cáo sai lệch.
- Backup **và restore** được diễn tập; xử lý phát sinh sau cutover đã có quy trình.
- Security/access checks, perf test trên workload đã đo, failure/retry/long-running jobs.
- UAT theo từng vai trò; tài liệu vận hành, monitoring, incident response và cutover.
- Không có lỗi mở mức nghiêm trọng liên quan integrity/authorization; toàn bộ `Verified` có test.

## Chỉ số theo dõi

| Metric | Định nghĩa |
| --- | --- |
| Verified use cases | Số use case có acceptance + tests / tổng use case thuộc scope MVP |
| API parity | Số contract fixture passing / số fixture required cho client chọn |
| Integrity | Số invariant failure trong concurrency/retry tests và rehearsal (mục tiêu 0) |
| Migration reconciliation | Chênh lệch sau import theo record/quantity/traceability (mục tiêu 0 với các dimension trong scope) |
| Operational readiness | Số check mandatory đã pass / tổng check cho release |

**Không dùng tổng số API routes hoặc % source files được port như metric duy nhất.**

## Ranh giới version và mở rộng

Sau P7, backlog riêng cho plugin Python, mobile/third-party clients, reporting nâng cao, HA/multi-tenant và parity của module ngoài MVP. Cập nhật baseline upstream theo một change request có contract regression tests, không tự merge `master` vào sản phẩm .NET.

Xem [risk register](risks.md), [kiến trúc](architecture/overview.md), [test strategy](testing/strategy.md), [migration](migration/strategy.md) và [P0–P1 plan](superpowers/plans/2026-12-14-p0-p1-foundations.md).
