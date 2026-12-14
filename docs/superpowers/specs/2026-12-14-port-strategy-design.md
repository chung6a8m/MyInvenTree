# MyInvenTree — Thiết kế chiến lược port backend

- **Trạng thái:** Approved (quyết định kiến trúc/phạm vi cấp cao)
- **Ngày:** 2026-12-14
- **Nguồn:** [InvenTree 1.7.6](../../../UPSTREAM.md)
- **Đích:** ASP.NET Core 10
- **Quyết định được duyệt:** Phương án A — giữ React, thay backend bằng .NET, triển khai modular monolith và tăng dần độ tương thích.

> Đây là **đặc tả mục tiêu**, không phải báo cáo rằng hệ thống đã được triển khai hoặc kiểm chứng. Các công nghệ phụ trợ chưa chốt được đánh dấu là lựa chọn đề xuất.

## 1. Mục đích

Tạo MyInvenTree — một hiện thực .NET của những nghiệp vụ InvenTree được lựa chọn — nhằm có thể phát triển và vận hành trên nền ASP.NET Core 10, bảo toàn các hành vi quan trọng của quản lý part, tồn kho, mua hàng, sản xuất, bán hàng và truy vết. Ưu tiên một backend có thể kiểm chứng và bảo trì hơn là sao chép file Python, model Django hoặc diện mạo UI.

Đối tượng hưởng lợi: người dùng kho, mua hàng, sản xuất, bán hàng, quản trị và những ứng dụng tích hợp trong **phạm vi client đã chọn**. Quy mô triển khai thực tế, yêu cầu HA/SLA, localization và danh sách plugin bắt buộc phải được xác nhận trong P0.

## 2. Tiêu chí thành công

1. **Functional correctness:** các use case đã đánh dấu hỗ trợ cho cùng kết quả nghiệp vụ như baseline, trừ sai khác được chấp nhận bằng văn bản.
2. **Client compatibility:** React baseline có thể thực hiện các luồng đã chọn mà không cần viết lại sâu; endpoint, quyền, metadata form và lỗi được kiểm tra bằng contract tests.
3. **Data integrity:** không phát sinh âm tồn ngoài quy tắc cho phép, oversubscription, serial trùng, duplicate receipt/shipment hoặc mất dấu vết dưới concurrency/retry.
4. **Migration safety:** công cụ dữ liệu đích có dry-run, mapping, reconciliation và backup/cutover rehearsal; giữ được các quan hệ theo phạm vi.
5. **Operability:** build/test/deploy lặp lại, logging, health checks, restore đã thử, permissions và security kiểm tra được.
6. **Traceability:** mỗi use case có upstream reference, trạng thái parity, test và người quyết định chấp nhận sai khác.

## 3. Phạm vi và loại trừ

### MVP đã đề xuất

- Identity/permissions/settings cần cho client được chọn.
- Part/category/parameters, company/supplier/manufacturer part và attachment thiết yếu.
- Stock location, stock item, serial/batch, nhận/điều chỉnh/chuyển tồn, phân bổ, lịch sử, barcode cơ bản.
- Purchasing → stock receipt; BOM → build allocation/consumption/output; Sales → allocation/shipment.
- Migration cho dữ liệu trong phạm vi, báo cáo/nhãn thiết yếu theo nhu cầu thực tế, kiểm thử và vận hành.

### Chưa thuộc MVP mặc định

- Viết lại React sang Blazor hoặc thay toàn bộ UX.
- Chạy trực tiếp Python plugins, giữ nguyên Django admin hoặc tái hiện toàn bộ plugin framework.
- Toàn bộ endpoint/mobile/plugin/report của upstream với parity 100%.
- Microservices, event sourcing toàn diện, nhiều database/tenant và đồng bộ ghi Django–.NET song song.
- Khẳng định tương thích với instance đang dùng bất kỳ plugin hay schema extension nào trước khi khảo sát.

Chức năng ngoài MVP phải có nhãn `Out of scope`/`Not assessed`, không ẩn như thể đã hoạt động.

## 4. Các phương án đã cân nhắc

| Phương án | Lợi ích | Chi phí/rủi ro | Quyết định |
| --- | --- | --- | --- |
| A. React + .NET backend | Tái sử dụng frontend, cô lập rủi ro backend | Phải mô phỏng đầy đủ hợp đồng frontend sử dụng | **Chọn** |
| B. .NET backend + viết lại UI | Chủ động toàn stack | Gấp đôi phạm vi, khó so sánh hành vi | Không chọn giai đoạn đầu |
| C. Django và .NET song song | Phù hợp một số lộ trình thay nóng | Auth, transaction, đồng bộ dữ liệu phức tạp | Không chọn mặc định |

## 5. Kiến trúc và ranh giới

- **Deployment:** một ASP.NET Core API host (modular monolith), một frontend React, PostgreSQL, worker công việc nền, file storage và công cụ migration độc lập. Containerization cho dev/test ban đầu.
- **Module:** Identity & Administration, Catalog/Companies, Inventory, Purchasing, Manufacturing, Sales, Reporting/Integrations. Chỉ expose application use case; module khác không ghi bảng nội bộ trực tiếp.
- **Persistence:** EF Core 10 với schema .NET riêng; khởi đầu một DbContext có module ownership logic để tối ưu transaction; có thể tách nếu có bằng chứng lợi ích.
- **API adapter:** định nghĩa HTTP/DTO/schema tương thích ở rìa hệ thống; không buộc domain C# dùng quy ước Django.
- **Async:** job/outbox có trạng thái bền vững, có cơ chế retry + idempotency. Chốt framework/queue sau spike trong P1.
- **Identity:** triển khai xác thực phù hợp React baseline, permissions theo nghiệp vụ; không đồng nhất authN với authZ. Chốt kỹ thuật session/token dựa trên contract captures.

Chi tiết: [kiến trúc](../../architecture/overview.md) và các [ADR](../../architecture/adr/0001-use-react-and-modular-monolith.md).

## 6. Bất biến nghiệp vụ

**Inventory:**
- Mỗi thao tác thay đổi stock phải kiểm tra permission, trạng thái part/location, đơn vị, số lượng và constraints trước khi commit.
- Quyền sở hữu tồn nằm ở Inventory; không cho Purchasing, Manufacturing hoặc Sales tự sửa số lượng.
- Stock mutation + lịch sử + event yêu cầu phát phải nguyên tử; request retry không tạo nghiệp vụ trùng.
- Không phân bổ hai lần vượt khả dụng. Bảo toàn serial/batch, traceability, link split/merge và quyền trên trạng thái bị khóa.
- Trạng thái và lượng tồn vật lý, lượng khả dụng, lượng đã phân bổ là các khái niệm được định nghĩa riêng.

**Purchasing:** receipt một phần/nhiều lần phải cập nhật đúng đơn, tồn, giá trị truy vết và không ghi nhận trùng.

**Manufacturing:** tracked component phải giữ được mối liên hệ tới từng build output khi upstream áp dụng; tính hợp lệ của BOM, allocation, consumption và output được kiểm tra dưới transaction.

**Sales:** allocation/shipment/returns không được làm mất traceability hoặc ghi số lượng sai khi giao một phần/retry.

Quy tắc chi tiết sẽ được trích từ baseline bằng test và tài liệu nghiệp vụ trong P0–P3; mô tả trên là invariant đích, không phải tuyên bố đầy đủ mọi ngoại lệ upstream.

## 7. Hợp đồng giao diện và tích hợp

- Khảo sát endpoint theo các nhóm: HTTP path/method, list pagination/filter/sort, field shape, status/error, query parameters, permission, file/media, upload, bootstrap settings và auth lifecycle.
- Đặc biệt tái hiện `OPTIONS` metadata (method-specific field definitions, choices, required/read-only, dependent fields) cho form React.
- Test được khả năng nạp React, đăng nhập, tạo/sửa Part và xử lý error messages khi chưa mở rộng sang những module tiếp theo.
- Không phá vỡ contract công khai đã xác nhận chỉ vì muốn tên C# đẹp hơn: dùng adapter.
- Mọi khác biệt có chủ đích phải được ghi lý do, client affected, người phê duyệt và test bảo vệ.

Xem [quy ước contract](../../compatibility/contracts.md) và [ma trận](../../compatibility/matrix.md).

## 8. Dữ liệu và chuyển đổi

Thiết kế database riêng; xây migrator có kế hoạch mapping ID, thứ tự import quan hệ, dry-run, resumability/idempotency, logs và báo cáo reconciliation. Khảo sát đặc biệt tài khoản/password/token, lịch sử, attachment, serial/batch, trạng thái order và liên kết build. Hạn chế trigger phụ khi nạp dữ liệu lịch sử. Không cùng ghi production database Django/.NET. Cutover phải có backup, read-only window, rehearsal, smoke tests và phương án phục hồi dữ liệu phát sinh sau chuyển đổi.

Chi tiết: [migration](../../migration/strategy.md).

## 9. Bảo mật và vận hành

- Deny-by-default; server-side authorization cho read/write/action đặc biệt; audit actor/action/time.
- Quy định login/session/token/CSRF/CORS theo yêu cầu client; không mặc định JWT là tương thích.
- Không commit dữ liệu production hay secret. Đóng gói secrets qua môi trường secret store.
- Health checks, structured logs, metrics trọng yếu, job monitoring, database migration strategy, backup và restore.
- Tất cả test DB/concurrency chạy trên PostgreSQL thật, không chỉ in-memory EF provider.

## 10. Delivery và nghiệm thu

Theo [roadmap P0–P7](../../roadmap.md): baseline → foundation → catalog → stock → purchasing → manufacturing → sales → readiness. Giai đoạn P3 đủ mở pilot kho **chỉ** cho những tính năng có test/permissions/migration hoàn chỉnh; đầy đủ nghiệp vụ cốt lõi cần P4–P7.

Mỗi use case chỉ coi là Done nếu có contract (khi áp dụng), validation, authorization, transaction/audit, migration impact, integration test, E2E quan trọng và cập nhật parity matrix. Gặp sai khác nghiệp vụ hoặc rủi ro dữ liệu chưa xử lý phải block release.

## 11. Điều đã quyết định và điều còn phải chốt

**Đã quyết định:** React giai đoạn đầu, backend ASP.NET Core 10, modular monolith, PostgreSQL/EF Core 10, database riêng, baseline 1.7.6, inventory ownership, test đối chiếu, no blanket plugin compatibility.

**Cần chốt trong P0/P1:** danh sách use case/client và plugin bắt buộc; có dữ liệu production cần nhập hay không; định dạng ID, auth protocol thực tế, chính sách lượng âm/đơn vị/tiền, HA/SLA, nhà cung cấp file storage, job backend, báo cáo MVP, performance target và quy trình cutover cụ thể. Mặc định triển khai giới hạn, an toàn và có test; không tự suy diễn parity.

## 12. Chỉ dẫn cho người triển khai

- Xem [plan P0–P1](../plans/2026-12-14-p0-p1-foundations.md) trước khi viết code.
- Mọi thay đổi phạm vi hoặc architecture đáng kể dùng ADR mới/PR có mô tả.
- Ưu tiên luồng end-to-end nhỏ được kiểm thử thay vì tạo đồng loạt model/controller.
- Không gọi bất kỳ tính năng nào là `Verified` nếu chưa có bằng chứng chạy thử.

