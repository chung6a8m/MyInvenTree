# ADR-0001: Giữ React, thay backend bằng modular monolith .NET

- **Trạng thái:** Accepted
- **Ngày:** 2026-12-14
- **Phạm vi:** phiên bản khởi đầu của MyInvenTree

## Bối cảnh

InvenTree upstream dùng Django/DRF backend và React frontend. MyInvenTree bắt đầu từ repository trống, mục tiêu chính là port backend sang ASP.NET Core 10. Viết lại cả frontend và backend làm tăng hai nhóm rủi ro cùng lúc.

## Các lựa chọn

- **A — Giữ React, thay backend .NET:** tận dụng UI, có thể kiểm chứng theo API; phải tái hiện metadata, auth và bootstrap mà UI dùng.
- **B — Viết lại React thành Blazor:** đồng nhất stack nhưng tăng phạm vi và khó so sánh hành vi.
- **C — Chạy Django/.NET song song:** phù hợp một số chuyển đổi liên tục nhưng tăng chi phí auth, đồng bộ và giao dịch xuyên hệ thống.

## Quyết định

Chọn **A**. Backend dùng **ASP.NET Core 10 dạng modular monolith**. Frontend React được giữ ở baseline 1.7.6 trước khi tối ưu giao diện. Một API process là điểm vào chung; module có ranh giới nghiệp vụ rõ, chạy trên cùng database transaction khi cần.

## Hệ quả

- Ưu tiên contract compatibility, không chỉ CRUD.
- Tránh chia microservices hoặc viết lại giao diện trong MVP.
- Plugin Python và Django admin không tự động tương thích.
- Có thể thay đổi UI về sau khi backend và hành vi nghiệp vụ đã được xác nhận.

Liên kết: [thiết kế](../../superpowers/specs/2026-12-14-port-strategy-design.md), [kiến trúc](../overview.md).
