# ADR-0003: Inventory owns stock, transaction và durable background jobs

- **Trạng thái:** Accepted
- **Ngày:** 2026-12-14

## Bối cảnh

Nhập hàng, sản xuất và bán hàng cùng tác động tồn kho. Những thao tác có concurrency, retry hoặc lỗi giữa chừng dễ gây âm tồn, phân bổ vượt quá, duplicate shipment/receipt và mất lịch sử.

## Quyết định

- **Inventory module là chủ sở hữu duy nhất của biến động stock**. Module khác gọi use case công khai thay vì cập nhật bảng stock trực tiếp.
- Ghi business state, stock movement, audit record và outbox event trong cùng transaction khi một thao tác yêu cầu chúng.
- Bảo vệ invariant của aggregate trước concurrent writers: khóa hoặc conditional update/optimistic concurrency đúng trên tài nguyên giới hạn; không chỉ gắn token cho dòng mới được insert.
- Các command có nguy cơ retry dùng idempotency key hoặc unique business reference phù hợp; worker xử lý at-least-once với deduplication.
- Background jobs quan trọng phải có durable storage, visibility, retry/backoff và dead-letter/recovery; không chỉ lưu work item trong bộ nhớ process.

## Hệ quả

Luồng stock và integration tests trên PostgreSQL thật được ưu tiên trước màn hình BOM nâng cao. Công nghệ queue và hệ thống job cụ thể có thể chốt trong P1 sau spike; không xây event sourcing toàn hệ thống.

Liên kết: [kiến trúc](../overview.md), [kiểm thử](../../testing/strategy.md).
