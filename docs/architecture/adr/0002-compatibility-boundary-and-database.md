# ADR-0002: API compatibility adapter và database đích độc lập

- **Trạng thái:** Accepted
- **Ngày:** 2026-12-14

## Bối cảnh

React upstream có thể cần các route, response shape, `OPTIONS` metadata, permission và thông tin bootstrap cụ thể. Schema Django chứa nhiều quy ước framework mà C# không nên sao chép nguyên.

## Quyết định

- Tách **API compatibility boundary** (routing, DTO, serializer, auth/session adapter, metadata, lỗi) khỏi application/domain.
- Chỉ cam kết hợp đồng đã kiểm kê và xác nhận cho client/use case trong phạm vi.
- Dùng **PostgreSQL riêng** với EF Core 10; schema mới do migration .NET sở hữu.
- Chuyển dữ liệu qua công cụ migration idempotent, có dry-run, đối soát và rehearsal; không cho Django và .NET cùng ghi vào production database.
- Bảo toàn public IDs/định dạng khi cần cho client hoặc dữ liệu ngoại vi; quyết định mapping sau khi kiểm kê.

## Hệ quả

Độ trung thực API phải được chứng minh bằng fixture và E2E, không bằng sự giống nhau của model. Có thêm chi phí migration nhưng giảm lệ thuộc schema Django và cho phép thiết kế domain đúng với .NET. Mọi `Accepted divergence` phải được ghi trong ma trận cùng bằng chứng.

Liên kết: [contract](../../compatibility/contracts.md), [migration](../../migration/strategy.md).
