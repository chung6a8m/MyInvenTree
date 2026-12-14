# Quy ước contract và mức tương thích InvenTree API

- **Baseline tham chiếu:** [1.7.6 / pinned SHA](../../UPSTREAM.md)
- **Trạng thái:** 11/11 case P0 đã thu thập fixture upstream thực và review; chưa chạy đối chiếu .NET. Xem [fixture inventory](../../tests/Compatibility/Fixtures/README.md).
- **Phạm vi:** endpoint/features mà React baseline và client được duyệt sử dụng; không mặc định toàn bộ upstream API.

## 1. Định nghĩa

- **Functional parity:** cùng tiền điều kiện/quyền/dữ liệu, hai hệ thống tạo cùng state nghiệp vụ cuối, trừ khác biệt được chấp nhận.
- **Wire/API parity:** route, HTTP verb, auth, parameters, headers/status codes, field shape, pagination, metadata, media và lỗi nhất quán theo những contract đã chọn.
- **Database parity:** **không bắt buộc**; thay bằng migration mapping và reconciliation.
- **Plugin parity:** **không suy ra** từ API parity. Python plugins/Django admin cần scope và phương án riêng.
- **Verified:** có bằng chứng fixture/test qua hệ thống đối chiếu và MyInvenTree, không chỉ code review hoặc build thành công.

## 2. Vì sao metadata quan trọng

Frontend React của baseline có form dựng động từ API: trong `src/frontend/src/components/forms/ApiForm.tsx` gọi `api.options(url)`; các dependent field cũng có thể gửi current form values để nhận field definitions cập nhật. Do đó không chỉ implement GET/POST/PATCH; phải capture và kiểm tra **OPTIONS**.

Đối với từng endpoint cần ghi:
- Allowed methods; options theo POST/PUT/PATCH hoặc method client thực sử dụng.
- `required`, `read_only`, `default`, `label`, `help_text`, `choices`, nullable, validator/limits, nested/related fields theo thực tế.
- Xử lý dependent fields khi thay đổi parent values, các method-specific fields.
- Permissions/capability hints và field visibility nếu có; không tự cho rằng chỉ từ OPTIONS là đủ authorization.

Nếu frontend có cơ chế bootstrap settings, permission hay plugin UI, kiểm kê chúng riêng trước khi chuyển route.

## 3. Capture specification

Mỗi fixture lưu **ít nhất**:

| Trường | Nội dung |
| --- | --- |
| `upstream_tag` / `upstream_sha` | `1.7.6` / pinned commit |
| `case_id` | ID ổn định, ví dụ `part-create-options-admin` (tên test, **không phải** API path) |
| `role` / `preconditions` | User role/permission, trạng thái dữ liệu/feature flags |
| `request` | Method, full relative URL/query, headers quan trọng, body |
| `expected` | HTTP status, header có ý nghĩa, body đã scrub các trường không ổn định |
| `domain_assertions` | Mô tả state change/reconciliation nếu request có tác dụng ghi |
| `source` / `captured_at` | Upstream environment/commit và thời điểm capture |
| `review` | Người rà soát, link test hoặc issue, khác biệt được chấp nhận |

Template khung (không phải contract đã thu thập):

```json
{
  "case_id": "<stable-test-id>",
  "upstream": {
    "tag": "1.7.6",
    "sha": "0a803ef22a736a479439a73d4776ed26abb59924"
  },
  "source": "<baseline-environment-id>",
  "captured_at": "<ISO-8601-timestamp>",
  "role": "<role-name>",
  "preconditions": "<fixture-id>",
  "request": {
    "method": "<HTTP-verb>",
    "url": "<captured-relative-url>",
    "headers": {},
    "body": null
  },
  "expected": {
    "status": 200,
    "headers": {},
    "body": {}
  },
  "domain_assertions": [],
  "review": {
    "status": "Not assessed",
    "notes": ""
  }
}
```

**Quan trọng:** template chứa placeholders và status ví dụ để hướng dẫn định dạng; không được nhập vào bộ test như fixture kết quả có thật.

## 4. Chiều kích cần so sánh

**HTTP/routing:** route, trailing slash, method, redirects, API version, auth headers/cookies/CSRF, CORS phù hợp kiểu triển khai.

**Collection:** cấu trúc response list, count/results, page/limit/offset, filter/search/sort, ordering ổn định, query parameters, empty/missing values.

**Fields:** snake_case/casing chính xác, `null` vs thiếu field, numeric decimal representation, timestamps/timezone, enums/status codes, nested relationships, IDs và URLs.

**Validation/error:** HTTP status, field-level errors, non-field errors, missing/locked/forbidden objects, exceptions, duplicate/invalid serial, invalid transition. Không trả HTTP 500 cho lỗi người dùng đã được upstream mô tả.

**Security:** anonymous/authenticated, object-level permission, role conflicts, prohibited actions. Frontend disable button không thay server-side authorization.

**Media:** upload/download, content types, attachment URLs, protected access, filenames, large file limits (sau khi đo/capture).

**Async:** effects của job/events cần so sánh theo trạng thái cuối hoặc sự kiện công khai; không dựa trên timing không ổn định.

## 5. Kiểm thử đối chiếu

1. Dựng hai hệ thống **cách ly** với dữ liệu tiền điều kiện tương đương.
2. Capture request và expected upstream theo snapshot cố định.
3. Gửi request tương ứng vào backend .NET; so sánh status và canonical JSON, trừ trường volatile đã liệt kê rõ.
4. Với thao tác ghi, query cả hai để so trạng thái cuối và lịch sử. Không bỏ qua thay đổi quantity/permission/status/traceability dưới danh nghĩa “volatile”.
5. Test negative cases, concurrency/idempotency/permission song song với happy paths.
6. Chỉ nâng trạng thái [ma trận](matrix.md) thành `Verified` khi test trong CI pass và có reference review.
7. Nếu khác biệt cố ý: ghi `Accepted divergence`, lý do, client ảnh hưởng, người phê duyệt và test đảm bảo khác biệt ổn định.

Dữ liệu nhạy cảm phải được anonymize/scrub; không đưa credentials/tokens thực hoặc dữ liệu production vào Git.

## 6. Danh sách hành trình client ưu tiên

1. App bootstrap, login/logout, permission và open form.
2. Create/search/update Part và supplier info.
3. Receive/transfer/adjust stock và xem stock history.
4. Receive purchase order một phần và chống retry trùng.
5. Allocate/consume/finish build và truy vết components.
6. Allocate/ship/return sales order trong phạm vi.

Chỉ chọn route thực sự cần sau khi instrument frontend và audit code. Không tự suy diễn path như `/api/v1/...` nếu chưa đối chiếu baseline.

## 7. Thay đổi contract

- Fixture và code thay đổi trong cùng PR; reviewer thấy diff contract rõ.
- Không overwrite fixture upstream để hợp thức hóa kết quả .NET.
- Baseline upgrade là PR/ADR riêng và cần chạy regression suite.
- Nếu chấp nhận khác biệt, cập nhật tài liệu, test và người chịu trách nhiệm phê duyệt.

Xem [testing strategy](../testing/strategy.md) và [roadmap](../roadmap.md).
