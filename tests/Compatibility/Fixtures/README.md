# P0 — Contract fixtures

Baseline: InvenTree 1.7.6 @ 0a803ef22a736a479439a73d4776ed26abb59924.

**Capture status: pending.** Không có fixture kết quả thật nào tại thời điểm tạo bộ công cụ này. Test synthetic chỉ tồn tại trong temp dir của unit tests; không dùng làm bằng chứng parity.

## Quy trình thu thập

1. Clone/checkout baseline theo [UPSTREAM.md](../../../UPSTREAM.md), chạy `bash scripts/verify-upstream.sh` và kiểm tra worktree sạch. Dùng database, media, user và dữ liệu tổng hợp cách ly; không dùng production. Chạy backend và React theo [hướng dẫn tại pinned source](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/CONTRIBUTING.md). Giữ local loopback; không bật truy cập Internet.
2. Trong browser DevTools Network, ghi request/response thực của từng case dưới đây, export HAR with content vào thư mục ignored `.upstream/` (giới hạn quyền truy cập; HAR có thể chứa secret). Dùng HAR riêng cho mỗi role/tiền điều kiện. Không upload HAR hoặc đưa vào CI artifacts.
3. Chọn index (zero-based) của exchange phù hợp, chạy từ repo root (Node 22):
   ```sh
   node scripts/import-contract-har.mjs .upstream/capture.har 0 auth-bootstrap-01 anonymous 'clean isolated database; en locale' p0-local-run-001
   ```
   Importer chỉ nhận JSON hoặc response rỗng có nội dung HAR; không tự suy đoán response. Nếu browser bỏ body, export lại hoặc capture thủ công theo schema. Candidate nằm ở `.upstream/contract-candidates/<group>/<case-id>.json`, không overwrite. Source ID là định danh môi trường capture, không chứa hostname riêng, credentials hay user data. Kiểm tra server thực sự chạy từ checkout đã xác minh — kiểm tra SHA của clone không tự xác minh runtime.
4. Review candidate với exchange gốc: kiểm tra role, preconditions, status, method, query, header, body và domain assertions (login/logout/session state); bổ sung review.reviewer, review.notes (source/reproduction, redaction, volatile values, accepted differences), review.status = Captured. Importer redact các key credential đã biết; phải kiểm tra thủ công cả token dạng lạ, user/email, URLs nội bộ, IDs/timestamps, cookie flags và header bị bỏ. Giữ semantic fields, không bỏ quantity/permission/status. Các thay thế phải được ghi lại. Nếu cần thêm header có ý nghĩa, capture thủ công; không commit cookie values. Không dùng dấu placeholder cho response chưa quan sát.
5. Copy **chỉ** candidate đã review vào `boot-auth/` hoặc `part-form/` với tên case ID. Xóa raw HAR an toàn sau review. Chạy validator strict; cập nhật từng dòng matrix khi có fixture review và link evidence. Không đánh dấu Verified cho .NET trước khi có test parity.

## Case IDs (kế hoạch, không phải dữ liệu đã capture)

| ID | Method / audit route | Tiền điều kiện |
|---|---|---|
| auth-bootstrap-01 | GET /api/ | Anonymous server info |
| auth-session-anonymous-01 | GET, audit React | Anonymous session state |
| auth-login-01 | POST, audit React/allauth | Synthetic valid account, session + CSRF if used |
| auth-session-01 | GET, audit React/allauth | Authenticated session state |
| auth-roles-01 | GET /api/user/me/roles/ | Authenticated role permissions |
| auth-logout-01 | DELETE, verify React/allauth | Active session; verify next session state |
| auth-expired-01 | GET, audit React/allauth | Expired/revoked session |
| part-form-options-01 | OPTIONS /api/part/ | Role with Part add permission |
| part-form-edit-options-01 | OPTIONS, Part detail route | Existing synthetic Part, edit role |
| part-form-dependent-01 | OPTIONS, audit frontend | Changed parent/form state, preserve full query and body |
| part-form-permission-01 | OPTIONS, audit frontend | Restricted role; capture actual missing action or error |

Routes fixed only where pinned router confirms them. Other routes/methods (including assumed logout DELETE and dependent OPTIONS) are proposed capture expectations; adjust case inventory in the same PR if audit proves a different actual wire method. If dependent fields use another request, record exact request and justify change; do not manufacture OPTIONS body.

Audit sources:
- [Root API router](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/InvenTree/urls.py)
- [User router](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/users/api.py)
- [Part API and router](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/part/api.py)
- [PartOptionsAPITest](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/part/test_api.py#L673) — source audit, not live response.
- [ApiForm.tsx](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/frontend/src/components/forms/ApiForm.tsx#L85-L106)

## Validation

```sh
node --test tests/scripts/verify-contract-fixtures.test.mjs
node scripts/verify-contract-fixtures.mjs --allow-pending
node scripts/verify-contract-fixtures.mjs
```

Strict mode requires all case IDs; pending mode only relaxes missing cases and **does not** relax baseline, structure, review or credential validation. No fixture exists until a real capture is reviewed. Credential fields may be null or exactly `[REDACTED]`; authorization/cookie values must be redacted. The checker is defense-in-depth, not a complete secret scanner and not proof of genuine runtime provenance. Strict completeness CI intentionally fails while any case is missing. See [contracts](../../../docs/compatibility/contracts.md) and [matrix](../../../docs/compatibility/matrix.md).
