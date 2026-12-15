# Phạm vi MVP và P0 exit gate — MyInvenTree

- **Ngày đánh giá:** 2026-12-14.
- **Trạng thái hiện hành (15/12/2026):** Approved — P0 exit **PASS (7/7)** tại Task 4; P1 exit **PASS (scoped foundation)** tại Task 9 sau owner sign-off và PR #9 merge. Xem mục 7 (P0) và mục 8 (P1).
- **Baseline:** InvenTree `1.7.6` @ `0a803ef22a736a479439a73d4776ed26abb59924`; MyInvenTree main đầu vào `95955c5a3b88b800a93ff1831e5cfee90b480e0d`.
- **Quyết định đã duyệt ở cấp kiến trúc:** giữ React, ASP.NET Core 10 modular monolith, PostgreSQL/EF Core 10, schema riêng, Inventory sở hữu stock mutation.
- Phạm vi chi tiết, D-01 và giả định sizing đã được người dùng dự án phê duyệt ngày 2026-12-14 qua ChatGPT; [Owner approval record, 2026-12-14](https://github.com/chung6a8m/MyInvenTree/pull/4#issuecomment-7700660609) là bản ghi lại theo yêu cầu, không phải chữ ký/review độc lập trên GitHub. Nguồn: [design](superpowers/specs/2026-12-14-port-strategy-design.md), [implementation plan](superpowers/plans/2026-12-14-p0-p1-foundations.md), [matrix](compatibility/matrix.md).

## 1. Bằng chứng P0

| Task | Bằng chứng | Kết luận |
| --- | --- | --- |
| 1 | [PR #1](https://github.com/chung6a8m/MyInvenTree/pull/1), [baseline CI](https://github.com/chung6a8m/MyInvenTree/actions/runs/49235479735) | PASS, pinned checkout và negative cases |
| 2 | [PR #2](https://github.com/chung6a8m/MyInvenTree/pull/2), [strict fixtures](https://github.com/chung6a8m/MyInvenTree/actions/runs/49259734149), [live capture](https://github.com/chung6a8m/MyInvenTree/actions/runs/49259734249) | PASS, 11/11 cases, pending 0, 19/19 JS và 4/4 Python tests theo plan; real session lifecycle |
| 3 | [PR #3](https://github.com/chung6a8m/MyInvenTree/pull/3), [spike CI](https://github.com/chung6a8m/MyInvenTree/actions/runs/49290434451), [baseline CI](https://github.com/chung6a8m/MyInvenTree/actions/runs/49290434436) | PASS, Release/linux-x64, 13/13 Chromium smoke groups, strict 11/11, no failures |

PR #1–#3 đều đã merge vào main. Các CI run trên được kiểm tra trạng thái completed/success trong Task 4. Spike fixture-backed không có production DB/auth/domain, phụ thuộc auxiliary stubs; chưa test full Part CRUD, actual label printing, live cookie attributes, TTL expiry, HTTPS hay Debug profile. Xem [findings](compatibility/p0-spike-findings.md) và [ADR-0004](architecture/adr/0004-p0-react-cookie-and-options-spike.md). Không nâng workflow parity thành Verified.

## 2. Phạm vi đề xuất và điều kiện nghiệm thu

Phạm vi đề xuất dưới đây đã được owner phê duyệt theo record mục 7; giữ nguyên workflow IDs, mức ưu tiên và acceptance, không coi scope approval là kết quả test.

MUST = bắt buộc trước gate tương ứng; SHOULD = ưu tiên sau MUST, chỉ đưa vào release nếu có test/capacity; OUT-OF-SCOPE = không cam kết ở MVP. **Pilot P3 không đồng nghĩa MVP nghiệp vụ cốt lõi P7.** Cột metric là tiêu chí phải đạt, không phải kết quả đã đo. Mỗi dòng MUST phải có acceptance tests, upstream reference/fixture, quyền và negative paths; không có lỗi integrity/authorization nghiêm trọng còn mở.

| Workflow | Mức / gate | Luồng tối thiểu | Acceptance bắt buộc (đã duyệt) |
| --- | --- | --- | --- |
| WF-01 | MUST P1 | React pinned load, password login/logout, bootstrap, current actor/roles, settings tối thiểu | 100% required auth/bootstrap contracts PASS, anonymous/revoked/expired 401, thiếu quyền 403 theo captured behavior; invalid CSRF bị từ chối; logout replay fail; secure-cookie/rotation/TTL/persisted-session tests, browser không dùng network mock |
| WF-02 | MUST P1 | Create/edit Part form metadata và representative dependent metadata | Method-specific POST/PUT/GET metadata đúng, PATCH → PUT, context thay đổi trả child metadata đúng; read-only OPTIONS không mutate state, quyền 401/403, browser render field và edit value; không đồng nghĩa Part write/label print |
| WF-03 | MUST P2 | Part/category/parameters: create/read/update/search/filter/pagination, validation, lifecycle cần thiết | Browser create/update/search dùng DB thật; validation lỗi theo field, permissions và relationships; contract + integration + E2E PASS cho mọi luồng đã chọn |
| WF-04 | MUST P2 | Company, supplier/manufacturer part và liên kết tới Part | CRUD/search/link theo role; invalid/missing FK bị từ chối; supplier pricing tối thiểu nếu cần cho P4 |
| WF-05 | MUST P3 | Stock location hierarchy, stock item, trạng thái/khả dụng | Cây hợp lệ, không cycle/orphan; role/location/state restrictions; quantities đối soát đúng |
| WF-06 | MUST P3 | Nhập thủ công, điều chỉnh, chuyển, split/merge trong trường hợp đã xác nhận; lịch sử | Từng mutation atomic với history, rollback không để lại partial movement, retry không tạo movement trùng, serial/batch trace không mất; merge cases chưa capture phải giới hạn rõ |
| WF-07 | MUST P3 | Serial/batch, allocation primitive, cạnh tranh tồn kho | Concurrent reserve 7+7 với tồn 10 không thể thành công cả hai; 0 oversubscription, serial uniqueness theo captured rules, on-hand/available/allocated đối soát riêng |
| WF-08 | MUST P4 | Purchase order, line, partial/repeated receipt | Remaining + stock/history chính xác, over-receipt theo rule đã capture, replay không double receipt |
| WF-09 | MUST P5 | BOM, build, tracked/untracked allocation/consumption/output, partial completion | Trace component → output bảo toàn, không double consume, rollback đúng, số lượng và trạng thái đối soát |
| WF-10 | MUST P6 | Sales order, allocation, partial shipment, return trong scope | Không overship/oversubscribe; retry không double ship; return khớp stock, trạng thái và trace |
| WF-11 | MUST P2/P3; SHOULD P7 nếu chưa có nhu cầu | Attachment thiết yếu (P2); barcode cơ bản (P3); report/label template/print đã chọn (P7) | Attachment ACL, denied download, checksum/size; scan nhận diện đúng; nếu chọn report/label, output golden và quyền in PASS; không suy từ OPTIONS rằng đã in được |
| WF-12 | MUST P0/P3/P7 có điều kiện | Quyết định nguồn P0; backup/restore cho pilot; rehearsal/migrator/cutover nếu có source | P0 xác nhận greenfield hay migration; pilot restore test; nếu migrate: dry-run, rerun, 0 orphan FK, 0 chênh lệch ngoài exception đã duyệt, file checksum; UAT và rollback/forward-fix runbook trước release |
| WF-13 | OUT-OF-SCOPE | Python plugin framework, Django admin đầy đủ | Không quảng cáo tương thích; nếu nhu cầu mới thì change request/ADR + test trước khi đưa vào scope |

P1 còn MUST: Tasks 5–6 clean .NET 10 solution/health, PostgreSQL thật migrate hai lần, duplicate outbox ID bị từ chối, không in-memory thay integration DB; Task 9 CI build/test và reproducible dev setup, license/attribution, PowerShell Debug/Release và Linux x64 theo yêu cầu đã ghi trong plan. Debug selectable chưa có chứng cứ chạy; yêu cầu CI chạy profile đã chọn, Release tối thiểu, bổ sung Debug verification trước P1 gate. 100% mandatory tests của phase PASS; test skip phải được review, không tính PASS. Đo số use cases Verified/required và contract PASS/required trên đúng denominator, không dùng 11/11 capture làm tỷ lệ .NET parity.

SHOULD sau MUST: thêm filters/search conveniences, supplier pricing/contacts mở rộng, nonessential templates/printing, inventory UI refinements, ops observability nâng cao. Chỉ đẩy vào MUST nếu nghiệp vụ xác nhận. OUT-OF-SCOPE mặc định: viết lại UI, full plugin framework/Django admin, full parity upstream, advanced reports, mobile/third-party SDK/API token clients, MFA/SSO/OIDC/SCIM, mail/reset/invitation flows ngoài password-session pilot, cross-origin deployment, HA/multi-tenant và dual-write. Những chức năng không hỗ trợ phải hiển thị/disable rõ và từ chối server-side, không fake success hoặc expose capabilities chưa có. MFA/SSO exclusion không được hiểu là vô hiệu hóa chính sách bảo mật của instance thực; nếu bắt buộc thì block scope cho tới khi thiết kế/capture lại.

## 3. Audit client và plugin

Audit giới hạn theo pinned source và Tasks 2–3; không có inventory instance thật hoặc danh sách người dùng/ứng dụng tích hợp.

| Nhóm | Nguồn / quan sát | Quyết định scope đã duyệt |
| --- | --- | --- |
| Browser React | [App/auth/forms source audit](compatibility/p0-spike-findings.md); 13/13 smoke groups | MUST, same-origin pinned React, không sửa contract để thuận C# |
| API clients/mobile/automation | [upstream URL router](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/InvenTree/urls.py) có browser auth, DRF auth, OIDC, SCIM, API groups; không chứng minh đang có client dùng | Không cam kết token/mobile/external integration trong MVP mặc định; owner đã duyệt browser-only và danh sách loại trừ |
| Python plugins | [plugin mixins](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/plugin/mixins/__init__.py), [builtin groups](https://github.com/inventree/InvenTree/tree/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/plugin/builtin): barcode, events, exporter, integration, labels, suppliers | Không chạy plugin Python; đánh giá từng capability, giữ barcode cơ bản/attachment theo WF-11, label dependent OPTIONS chỉ dùng chứng minh metadata |
| Plugin data/config | [PluginConfig, PluginSetting, PluginUserSetting](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/plugin/models.py) | Không tự import/khôi phục secret; cần inventory plugin version, custom data, business dependency và convert/replace/exclude decision nếu có |

Owner đã duyệt React same-origin browser/password-session và các loại trừ MVP trong mục 2–3; không có tích hợp ngoài phạm vi nào được chỉ định là bắt buộc. Đây là quyết định scope, không phải audit một instance hoặc khẳng định plugin/client bên thứ ba không tồn tại. Nếu phát sinh tích hợp bắt buộc, mở change request, cập nhật workflow/contract/security/effort và review lại gate bị ảnh hưởng.

## 4. Quyết định auth/metadata và contract gate

**Đạt ở mức quyết định kỹ thuật P0**: sử dụng ADR-0004 đã merge; same-origin browser, opaque server-side session rotate/revoke/expiry, ASP.NET Core Identity/auth adapter và durable store được review, `sessionid` HttpOnly/Secure trên HTTPS, `csrftoken` readable + `X-CSRFToken`, session/identity-bound antiforgery cho unsafe methods, deny-by-default. Không chọn JWT thay browser protocol. CORS không wildcard+credentials. OPTIONS read-only, endpoint/method/actor/object/context input; method-specific nested metadata qua adapter, unknown action không được cấp quyền. P1 phải capture thực tế và test, không copy spike dictionary hoặc replay fixture làm production provider.

### Required captured fixtures — tất cả 11 case, P1

| Nhóm | Case IDs (trong [fixture inventory](../tests/Compatibility/Fixtures/README.md)) | Gate |
| --- | --- | --- |
| Bootstrap/session | `auth-bootstrap-01`, `auth-session-anonymous-01`, `auth-login-01`, `auth-session-01`, `auth-roles-01`, `auth-logout-01`, `auth-expired-01` | Task 7–9; expired fixture là revoked replay, TTL riêng |
| Forms/permission | `part-form-options-01`, `part-form-edit-options-01`, `part-form-dependent-01`, `part-form-permission-01` | Task 8–9; dependent case là label metadata only, không mở label print |

Strict fixture validator phải giữ 11/11 captured, pending 0, không chứa credential. Tất cả 11 phải có production contract tests P1. Đây là denominator **hiện tại**, chưa đầy đủ toàn bộ P1. Các hạng mục capture bổ sung dưới đây MUST trước khi implement endpoint tương ứng/đánh Verified; chỉ đặt case ID và URL sau source audit/capture, không thêm fixture placeholder vào strict inventory.

| Capture/test còn thiếu | Task | Điều kiện |
| --- | --- | --- |
| Actual upstream session/CSRF Set-Cookie attributes, login invalid password, CSRF missing/invalid, anonymous/forbidden; TTL hết hạn thật khác replay | 7 | Live isolated capture (scrub values, giữ attributes); TLS, rotation, revoke, expiry, durability, deny tests trên .NET |
| React auth config, `/auth/`, combined `/api/user/me/?roles=true`, global/user settings, status/icons và startup requests còn unknown | 7–9 | Capture đúng route và shape từ pinned source/browser; không dùng stub làm acceptance; xác định required vs optional, không expose private settings |
| Detail GET dùng cho edit, metadata negative contexts/unknown fields, methods và field dependency | 8 | Capture và kiểm tra role/object, method/body; test no side effects; capture errors trước adapter |
| Full selected React journey (actual app login → selected form → logout), negative browser paths | 9 | Test browser với .NET API thật, không mock response; P1 chỉ open/read/metadata form, không claim save/CRUD |
| Part create/update/read/search/filter/pagination, validation errors, company/attachment; stock movement/serial/allocation concurrency | P2/P3 | Capture trước implementation tương ứng, test DB/domain/browser; không tự điền URL stock-transfer-01 |

Nếu capture mới phát hiện protocol incompatible, reopen ADR-0004/gate hoặc review explicit divergence; không tự bỏ mandatory tests.

## 5. Data/source inventory và quyết định migration

**Kết quả xác định nguồn:** owner xác nhận greenfield, không có dữ liệu production hiện hữu cần nhập trong MVP. CI chỉ dùng SQLite cách ly, dữ liệu synthetic; không đại diện database người dùng. Repository đích chưa có production schema .NET. Quyết định dựa trên phê duyệt của owner, không phải kiểm kê một instance thực.

Source-level inventory (không phải row count, schema dump hoặc FK graph thực tế):

| Nhóm | Pinned source | Cần thu thập nếu có instance |
| --- | --- | --- |
| Catalog | [PartCategory, Part, BomItem](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/part/models.py) | IDs, hierarchy, parameters, BOM/substitutes, constraints |
| Companies | [Company, ManufacturerPart, SupplierPart, SupplierPriceBreak](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/company/models.py) | External IDs, relations, pricing/units |
| Inventory | [StockLocation, StockItem](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/stock/models.py) | Quantity precision, serial/batch, status, history, allocations, hierarchy |
| Orders/build | [Purchase/Sales/Return/Transfer order models](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/order/models.py), [Build/BuildLine/BuildItem](https://github.com/inventree/InvenTree/blob/0a803ef22a736a479439a73d4776ed26abb59924/src/backend/InvenTree/build/models.py) | Open order/build, received/remaining/consumed/shipped, trace links |
| Identity/settings/media/plugin | Router và plugin audit ở mục 3; [migration strategy](migration/strategy.md) | Users/roles, auth backend, metadata/files/size/hash/ACL, custom models, reports; không lấy raw passwords/tokens |

**D-01 — APPROVED (2026-12-14):** greenfield, synthetic baseline data cho dev/test, PostgreSQL .NET riêng; không có production import hiện hữu trong MVP và không dual-write. Không yêu cầu rehearsal import từ instance không tồn tại; vẫn bắt buộc backup/restore và schema migration tests. Nếu có existing source, cần read-only inventory được làm sạch: version/schema/RDBMS/timezone/encoding, counts per entity, FK/customization graph, volume/attachment manifest, auth reset/token strategy, plugin list, downtime/RPO/RTO và owner. Không commit dữ liệu/secret; chỉ ghi aggregate/redacted evidence. Nếu phát sinh existing-source sau sign-off, mở lại D-01/G05 qua change request, ghi mapping plan và re-estimate trước khi cam kết migration; full import/rehearsal thuộc P2+ và P7 nếu được đưa vào scope. Tham chiếu [strategy](migration/strategy.md).

## 6. Re-estimate P1–P3

Đơn vị: engineering days (ED, 1 người có kinh nghiệm .NET/full-stack, 5 ngày làm việc/tuần); giả định làm tuần tự, không gồm QA/UAT độc lập, review wait, production migration, MFA/SSO/token clients hoặc plugin-specific extensions. Nguồn Task 7–9: [spike findings](compatibility/p0-spike-findings.md#p1-effort-inputs-provisional-not-a-delivery-commitment); phần khác là sizing từ phạm vi đề xuất, không phải đo năng suất. Owner chấp thuận giả định lập kế hoạch một engineer và sizing P1–P3, không phải xác nhận lịch làm việc, người được phân công hoặc cam kết capacity thực tế; P2/P3 confidence low.

| Phase / package | Base ED | Giả định |
| --- | ---: | --- |
| P1 Task 5 solution/host/test harness | 1–2 | Clean build, health endpoint test |
| P1 Task 6 PostgreSQL/EF/outbox | 3–5 | Real DB container, migrations/retry/constraints |
| P1 Task 7 auth/permission/CSRF | 3–5 | Durable password sessions, capture/security tests |
| P1 Task 8 bootstrap/metadata | 4–7 | Capture auxiliary routes, typed provider |
| P1 Task 9 React/CI | 3–5 | Pinned assets, real browser tests, Linux dev/CI |
| **P1 subtotal** | **14–24** | No full CRUD |
| P2 Part/category/parameters slice | 7–11 | Capture, CRUD/search/validation/UI |
| P2 companies/supplier/manufacturer | 4–7 | Relationships/pricing scope |
| P2 attachment/media + integration | 4–7 | ACL, test, regression |
| **P2 subtotal** | **15–25** | No production import |
| P3 location/item/state | 5–8 | Rules, permissions, actual API/UI |
| P3 stock mutations/history | 8–13 | Receive/adjust/transfer/split/merge scoped |
| P3 serial/batch/allocation | 7–11 | Concurrency, traceability, rollback/retry |
| P3 barcode/pilot integration/restore | 5–8 | End-to-end, backup/restore, no production UAT wait |
| **P3 subtotal** | **25–40** | High-risk inventory invariants |

| Phase | Base ED | +25% contingency, round up each phase | 1 engineer, equivalent weeks |
| --- | ---: | ---: | ---: |
| P1 | 14–24 | 18–30 | 3.6–6.0 |
| P2 | 15–25 | 19–32 | 3.8–6.4 |
| P3 | 25–40 | 32–50 | 6.4–10.0 |
| **P1–P3** | **54–89** | **69–112** | **13.8–22.4** |

Khoảng trên là effort tuần tự với dự phòng, không phải delivery date; không chia tuyến tính theo số người do dependency. P1 sizing dựa trên spike thật nhưng các capture/security gaps còn mở; P2/P3 cần re-size sau capture/gate P1/P2. P4–P7 giữ estimate cũ theo giả định team khác, chưa cộng với bảng ED mới. Nếu có migration, bắt buộc thêm work package sau inventory; nếu cần MFA/plugin/client thêm scope và re-estimate. Giả định 5 ED/tuần đã được duyệt để quy đổi effort; nhân sự thực tế, available ED/tuần, QA/UAT và lịch giao hàng cần được xác nhận khi lập kế hoạch thực thi, re-estimate từng gate. Không phải blocker P0 theo phạm vi sizing đã duyệt.

## 7. P0 exit gate — kết quả kiểm tra

| Gate | Status | Bằng chứng/điều kiện mở |
| --- | --- | --- |
| G01 Reproducible pinned baseline | PASS | PR #1 và baseline CI |
| G02 11 required P0 captured fixtures + scrub/validator | PASS | PR #2, strict/live CI 11/11 |
| G03 React feasibility + quyết định auth/metadata | PASS (P0 only) | PR #3, ADR-0004, spike 13/13; P1 capture backlog mục 4 mandatory |
| G04 MVP MUST/SHOULD/OUT-OF-SCOPE + mandatory client/plugin inventory | PASS | Owner phê duyệt mục 2–3, React browser-only và danh sách loại trừ; không mở rộng scope |
| G05 Data source determination | PASS | Owner xác nhận D-01 greenfield, không có production data cần import; backup/restore và schema migrations vẫn bắt buộc |
| G06 Revised P1–P3 effort + capacity | PASS (planning basis) | Owner chấp thuận sizing mục 6, một engineer/5 ED mỗi tuần theo giả định; không đồng nghĩa lịch cam kết hoặc đã bố trí QA/UAT |
| G07 Owner sign-off & evidence | PASS | Owner phê duyệt cả bốn quyết định và yêu cầu recheck P0; [Owner approval record, 2026-12-14](https://github.com/chung6a8m/MyInvenTree/pull/4#issuecomment-7700660609); không phải GitHub review độc lập |

**P0 exit = PASS (7/7) — 2026-12-14.** Task 4 scope/decision gate được đánh giá lại trên PR #4 theo phê duyệt của owner. Baseline CI trên commit đề xuất đã PASS: [push run 49295432417](https://github.com/chung6a8m/MyInvenTree/actions/runs/49295432417), [PR run 49295530645](https://github.com/chung6a8m/MyInvenTree/actions/runs/49295530645). Các implementation gaps là acceptance của P1, không ngụy trang thành Verified. Chỉ bắt đầu Task 5–9 từ main sau khi PR #4 qua review/CI và merge; không tự merge hoặc khởi động P1 từ sign-off này. Không đổi 11 fixtures, workflow parity hoặc tạo accepted divergence.

### Owner sign-off record (đã duyệt)

- **Ngày:** 2026-12-14.
- **Người duyệt:** người dùng/chủ dự án MyInvenTree trong ChatGPT; phê duyệt được ghi lại theo yêu cầu tại [Owner approval record, 2026-12-14](https://github.com/chung6a8m/MyInvenTree/pull/4#issuecomment-7700660609). Không giả định có chữ ký hoặc review GitHub độc lập.
- **Phạm vi tài liệu được duyệt:** bản PR #4 commit `a53e5afc3b009f99d7d7031f13eb9ab91155dfb4`, bốn quyết định được trình ở cuối báo cáo Task 4.

- [x] Quyết định 1 — Chấp thuận scope MUST/SHOULD/OUT-OF-SCOPE tại mục 2; ưu tiên nghiệp vụ cốt lõi.
- [x] Quyết định 2 — React same-origin; chưa hỗ trợ Python plugin, mobile, API token clients, MFA/SSO và các mục ngoài scope đã ghi. Không nới bảo mật hoặc bỏ mandatory P1 capture/tests.
- [x] Quyết định 3 — **Greenfield, không có dữ liệu production hiện hữu cần migration**; dùng synthetic test data, PostgreSQL riêng; D-01 Approved.
- [x] Quyết định 4 — Tạm lấy một engineer .NET/full-stack và sizing P1–P3 mục 6; 54–89 ED cơ sở, 69–112 ED có dự phòng. QA/UAT, actual capacity và calendar không được cam kết.

Bốn quyết định A–D trong approval record đã được phê duyệt; yêu cầu kiểm tra lại exit gate được thực hiện riêng tại mục 7, kết quả 7/7 PASS. Không diễn giải yêu cầu này thành lệnh merge hoặc approval riêng trên GitHub. Nếu scope, data source hoặc capacity assumptions thay đổi, review lại quyết định/gate liên quan. Không yêu cầu secret, DB dump hoặc credential công khai.

## 8. P1 exit gate — Task 9

**P1 exit = PASS (scoped foundation; 2026-12-15 UTC+07).** Owner accepted T9-D01–D08 and explicitly authorized merge/closure ([approval record](https://github.com/chung6a8m/MyInvenTree/pull/9#issuecomment-7720202436)); [PR #9](https://github.com/chung6a8m/MyInvenTree/pull/9) merged into main at [`d2e1503`](https://github.com/chung6a8m/MyInvenTree/commit/d2e1503f08387a274010429764b7098232740036). Reviewed executable code `e42afab41a661c8ee13324a51bb48514bc51a3bb` had all round-3 workflows PASS: 36/36 .NET, 8/8 real Chromium, 4/4 sanitizer per Debug/Release, 11/11 strict fixture validation, 14/14 required HTTP outcomes, 87/87 status entries, reviewed settings and diagnostic differences. WF-01 and WF-02 are Verified for their approved P1 scope with documented Accepted divergences, not whole-upstream wire parity. No historical RED evidence is fabricated (T9-D08 accepted). No Catalog writes, Inventory, label printing or production-readiness claim; P2 planning is next, P2 implementation has not started.

| Gate | Status | Evidence |
| --- | --- | --- |
| P1-01 Pinned source and fixtures | PASS | Exact upstream 1.7.6/SHA; 11/11 canonical fixture validator, original files retained, reproducible import with original license/lockfile |
| P1-02 .NET foundation and durability | PASS | Clean Debug/Release builds; real PostgreSQL migration twice, unique outbox ID, restore smoke; Task 5–6 and round-3 foundation [49438515574](https://github.com/chung6a8m/MyInvenTree/actions/runs/49438515574) |
| P1-03 Security and current actor | PASS | Real persisted sessions, TLS cookie/rotation/TTL/revoke/CSRF/permission and negative tests, approved T9-D03/D07 |
| P1-04 Browser and metadata | PASS | 8/8 actual Chromium per profile, real .NET/PostgreSQL/HTTPS, persisted edit, dependent 12mm→24mm, no save/print, no skipped/flaky tests |
| P1-05 Contract and supplemental evidence | PASS with accepted divergences | 11/11 canonical IDs production test mapped; 14/14 required HTTP outcomes, 87/87 status entries, 51 settings reviewed, optional/diagnostic differences disposition; 64 auth + 55 compatibility + 23 discovery observations separately tracked |
| P1-06 Dev/CI/reproducibility and notices | PASS | PowerShell Linux x64 Debug/Release, Compose, [development runbook](development.md), [notices](../THIRD_PARTY_NOTICES.md) |
| P1-07 Owner acceptance and integration | PASS | T9-D01–D08 explicitly accepted; historical RED gap accepted without fabricating evidence; [owner record](https://github.com/chung6a8m/MyInvenTree/pull/9#issuecomment-7720202436); [PR #9 merged](https://github.com/chung6a8m/MyInvenTree/pull/9) |

All seven gate categories above are satisfied for the approved P1 scope. 2/2 mandatory P1 workflows WF-01/WF-02 Verified with accepted differences; 11 endpoint cases Accepted divergence, not full wire parity. Historical evidence gap and remaining production-readiness risks are documented and not waived by the gate. See [final review and decision detail](compatibility/task9-review.md#owner-acceptance-and-p1-exit--2026-12-15-utc07). P2/P3 sizing from §6 remains provisional and must be reassessed with actual capacity and next discovery; P2 plan precedes code.
