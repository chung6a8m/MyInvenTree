# Checklist release và cutover

> **Trạng thái:** mẫu checklist **chưa thực hiện**; áp dụng cho pilot P3 và bản nghiệp vụ cốt lõi P7 theo phạm vi phù hợp. Không xem các mục dưới đây là đã được kiểm chứng.

## 1. Trước ngày release

- [ ] Chốt release SHA, upstream baseline và [parity matrix](../compatibility/matrix.md) của những workflows được hỗ trợ.
- [ ] Security review: roles/permissions, session/token/CSRF, secrets, protected attachments, logging redaction.
- [ ] Unit/integration/contract/E2E suites pass; regression được liên kết với CI run và môi trường PostgreSQL.
- [ ] Concurrency/idempotency/load tests đã chạy cho các thao tác stock, receipt, build và shipment thuộc scope.
- [ ] Database migration áp dụng được trên snapshot production-like; thời gian downtime đo và chấp thuận.
- [ ] Chạy backup và **restore thật**; snapshot nguyên vẹn, RPO/RTO được chấp thuận.
- [ ] Công cụ migrator dry-run và reconciliation ký xác nhận cho records, quantities, serial/batch và attachment.
- [ ] Worker/outbox backlog, retries, dead-letter và monitoring có runbook xử lý.
- [ ] Báo cáo/nhãn/client/plugin ngoài scope được tắt rõ hoặc thông báo cho người dùng.
- [ ] UAT đã duyệt cho role/nghiệp vụ mục tiêu; các lỗi integrity/security blocker đã xử lý.

## 2. Trong cutover

- [ ] Thông báo và đặt hệ nguồn read-only hoặc dừng ghi tại mốc đã chốt.
- [ ] Snapshot cuối cùng + checksum/version + thủ tục bảo vệ backup.
- [ ] Chạy migration, ghi rejected/skipped, không bỏ qua lỗi âm thầm.
- [ ] Reconciliation và smoke tests (login, Part, stock, nghiệp vụ cross-module trong scope).
- [ ] Kiểm tra routing/client credentials và quyền file, theo dõi lỗi/log/queue.
- [ ] Tuyên bố go/no-go từ người chịu trách nhiệm và ghi thời điểm hệ mới nhận giao dịch.

## 3. Sau cutover

- [ ] Kiểm tra stock state và history theo dimension đã chốt.
- [ ] Theo dõi error rate, latency, dead letters, orphan relations, permission denials và data consistency.
- [ ] Hướng dẫn người dùng và bộ phận hỗ trợ báo case ID/reproduction.
- [ ] Giữ backup theo chính sách; không xóa dữ liệu nguồn trước hạn retention.
- [ ] Ghi rõ bất kỳ thay đổi schema/data thủ công nào và hậu kiểm.

## 4. Nếu phải dừng/rollback

Rollback *trước* khi backend mới nhận ghi có thể dựa trên source snapshot và đảo traffic. Rollback *sau* khi backend mới nhận ghi **không thể** chỉ khôi phục source cũ mà không làm mất các giao dịch mới: phải thực hiện export/replay/reconciliation hoặc forward-fix theo runbook đã chuẩn bị. Người quyết định, deadline, liên hệ stakeholder và điều kiện go/no-go phải được gán thực tế trước khi phát hành.

Liên kết: [migration strategy](../migration/strategy.md), [testing](../testing/strategy.md), [roadmap](../roadmap.md).
