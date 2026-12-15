# ADR-0004: Cookie session, CSRF và OPTIONS cho React baseline

- **Trạng thái:** Accepted — hướng giao thức P0 đã được kiểm chứng bằng spike; [PR #3](https://github.com/chung6a8m/MyInvenTree/pull/3) đã merge ngày 2026-12-14 (không phải xác nhận production).
- **Ngày:** 2026-12-14
- **Liên quan:** [ADR-0002](0002-compatibility-boundary-and-database.md), [P0 spike findings](../../compatibility/p0-spike-findings.md).

## Bối cảnh và bằng chứng

Pinned React `App.tsx` cấu hình Axios withCredentials/withXSRFToken, cookie `csrftoken` và header `X-CSRFToken`. `auth.tsx` gọi session GET trước login nếu thiếu CSRF, POST login, GET `/auth/`, DELETE session khi logout. `UserState.tsx` lấy `/api/user/me/?roles=true` và dựa vào authenticated state + user.pk. Fixture Task 2 đã xác nhận 200 login/session, 401 anonymous/logout/revoked; OPTIONS permission 403.

`extractAvailableFields` map PATCH → PUT; `OptionsApiForm` đọc `actions[method]`; `DependentField` gửi current form values trong OPTIONS body, đọc POST metadata, reset child. Đây là yêu cầu giao tiếp, không phải cấu trúc domain.

## Quyết định (hướng triển khai P1)

- Browser deployment mặc định same origin: SPA + API chung origin qua reverse proxy hoặc host .NET. Giữ public URL, status và JSON shape đã capture; không yêu cầu JWT hoặc sửa frontend để đổi protocol. Token-based clients cần scope/capture riêng.
- Cookie session opaque, có trạng thái server-side, rotate sau login, thu hồi khi logout và kiểm tra expiry. P1 dùng ASP.NET Core Identity/authentication adapter với session store bền vững hoặc lựa chọn được review, không dùng dictionary của spike.
- `sessionid`: HttpOnly, path phù hợp, Secure trên HTTPS; `csrftoken`: đọc được từ JS để gửi `X-CSRFToken`. Spike thử SameSite=Lax, HTTP loopback (Secure=false). Đây là lựa chọn triển khai, không phải exact upstream Set-Cookie parity. Pinned settings cho phép cookie SameSite configurable và Secure theo DEBUG/None/config. Cần capture attributes và test HTTPS, rotation, expiry, CSRF theo policy P1.
- Unsafe methods: validate CSRF và origin, deny by default. Dùng ASP.NET Core antiforgery hoặc cơ chế tương đương có ràng buộc session/identity, không copy double-submit sơ khai của spike. OPTIONS read-only phải auth/permission check, body không được ghi state. Không mở CORS wildcard, không kết hợp wildcard + credentials; cross-origin/SSO/MFA là scope riêng. Không disable upstream MFA.
- DTO/metadata provider ở compatibility boundary: endpoint, method, actor, object và form state là input; output giữ `actions.POST`, `actions.PUT`, `actions.GET`, nested fields, required/read_only/default/choices/depends_on. Không dùng dữ liệu fixture replay làm production serializer. Unknown fields/actions/methods fail closed, permission backend độc lập.
- Cung cấp server info và cấu hình `INVENTREE_SETTINGS`, auth config, `/auth/`, user-me/roles, settings, status, icons theo contract bổ sung. Không trả private settings hoặc giả mạo capability.

## Hệ quả / exit criteria

Đã xác nhận same-origin password-session feasibility và metadata transport trong spike. [Run 49290434451](https://github.com/chung6a8m/MyInvenTree/actions/runs/49290434451) trên code commit `6e9182a8d5af0bd5a60ff48b73c2e1871cd8465d` PASS 13/13 nhóm smoke, strict fixture gate 11/11; [Run 49290434436](https://github.com/chung6a8m/MyInvenTree/actions/runs/49290434436) PASS. React login và logout thật, OptionsApiForm create/edit, DependentField và đối chiếu OPTIONS trực tiếp/qua proxy đều đạt. Vite 7.3.7 CORS middleware từng chặn application OPTIONS với 204; tắt riêng middleware trong same-origin loopback harness giải quyết lỗi, không nới CSRF/authorization. Các response bootstrap bổ sung vẫn là stub và full Part navigation/CRUD không nằm trong bằng chứng. Chỉ P1 mới kiểm chứng implementation thật, DB/session durability, anti-CSRF, permission, browser end-to-end đầy đủ. MFA/SSO, password reset, API token, plugin/label print, cross-origin và actual Part CRUD ngoài spike. Các điều kiện P1 chưa được kiểm chứng: cookie attributes thực tế upstream, production HTTPS, expiry theo TTL, session store, antiforgery gắn identity, capture bổ sung auth/config/settings/profile/status/icons, full selected browser journey. Task 4 chốt phạm vi và ước lượng trước P1. Không nâng parity thành Verified. ADR này được chốt về kỹ thuật trên PR branch; PR #3 đã merge. Scope client/plugin được owner duyệt ở Task 4 ([record](../../mvp-scope.md#7-p0-exit-gate--kết-quả-kiểm-tra)); không coi đây là GitHub review độc lập hoặc production parity.

CI P0 dùng PowerShell và .NET 10; build profile Debug/Release, RID linux-x64 duy nhất, framework-dependent. Không publish artifact production từ spike.
## P1 implementation acceptance — 2026-12-15 UTC+07

The real Kestrel HTTPS + PostgreSQL + pinned React implementation passed the scoped browser/security/metadata checks on `e42afab41a661c8ee13324a51bb48514bc51a3bb`; the [owner accepted T9-D01–D08](https://github.com/chung6a8m/MyInvenTree/pull/9#issuecomment-7720202436) and [PR #9](https://github.com/chung6a8m/MyInvenTree/pull/9) merged. This confirms the ADR's selected same-origin password-session and read-only metadata direction for P1, including explicitly approved narrower wire/capability/settings projections and stronger session-bound CSRF. See [accepted Task 9 evidence](../../compatibility/task9-review.md#owner-acceptance-and-p1-exit--2026-12-15-utc07). No protocol change to JWT, cross-origin, MFA/SSO or token client support. No broad Django/admin/stock/label parity or production readiness implied. Reopen the decision if additional client/security requirements are introduced.
