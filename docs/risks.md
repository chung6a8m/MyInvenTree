# Risk register — MyInvenTree

**Khởi tạo:** 2026-12-14. Điểm dưới đây là đánh giá **định tính trước P0**, không phải kết quả audit thực tế. Cập nhật owner, likelihood và impact sau khi kiểm kê code/data.

| ID | Rủi ro | Mức ban đầu | Cách giảm thiểu | Gate liên quan |
| --- | --- | --- | --- | --- |
| R-01 | React phụ thuộc contract ngầm: `OPTIONS`, session, bootstrap, filters | Critical | Capture contract + spike form/login + E2E trước mở rộng | P0/P1 |
| R-02 | Race condition gây oversubscription, double receipt/ship | Critical | Transaction/conditional update, idempotency, concurrent integration tests | P3–P6 |
| R-03 | Dữ liệu cũ không map đúng relationships, serial, audit, attachment | High | Dry-run, mapping IDs, reconciliation, rehearsals; no dual-write | P0/P7 |
| R-04 | Quy tắc build tracked-output bị làm phẳng | High | Golden workflows cho BOM, allocate, consume, build output trace | P5 |
| R-05 | Plugin Python/Django admin bị hiểu nhầm là tương thích | High | Scope rõ; inventory plugin; tích hợp riêng hoặc loại trừ | P0/P7 |
| R-06 | Nhiều tính năng đồng loạt nhưng không có vertical slice | High | Definition of Done theo use case; pilot sớm; milestone gates | Mọi phase |
| R-07 | Drift do upstream thay đổi sau baseline | Medium | Pin SHA, upgrade PR riêng, repeat golden tests | Mọi phase |
| R-08 | Mất event/task khi commit hoặc retry | High | Durable jobs, outbox, idempotent consumers và monitoring | P1/P3 |
| R-09 | Authorization khác baseline, lộ file hoặc data qua filter | Critical | Deny-by-default, permission E2E, negative tests, protected attachments | P1–P7 |
| R-10 | Ước lượng không có đủ đầu vào | High | Re-estimate sau P0; bỏ scope thay vì bỏ tests; capacity rõ ràng | P0 |

## Quản trị rủi ro

- PR liên quan R-01/R-02/R-03/R-09 phải nêu test hoặc lý do chưa thể test, không được ngầm đánh dấu đóng.
- Nếu phát hiện invariant upstream mâu thuẫn thiết kế, dừng đưa luồng đó vào release và ghi ADR/accepted divergence.
- Theo dõi quyết định, người phụ trách và trạng thái từ P0 qua issue/milestone. Danh sách này **không giả định** đã tạo issue GitHub tương ứng.
