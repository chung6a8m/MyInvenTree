# Ma trận parity và kiểm kê API / nghiệp vụ

- **Baseline:** [InvenTree 1.7.6](../../UPSTREAM.md)
- **Snapshot:** 2026-12-14
- **Tình trạng:** đã audit một phần source và lập danh mục P0; 11/11 endpoint cases đã live capture và review. Mọi workflow trong phạm vi vẫn ở `Not assessed`; riêng plugin/Django admin được đánh dấu `Out of scope`. Đây là **danh mục vùng chức năng để bắt đầu**, không phải tuyên bố đã tồn tại chính xác các endpoint hoặc đã port.

**Task 4 scope approved:** [MVP scope](../mvp-scope.md) quy định MUST/SHOULD/OUT-OF-SCOPE theo workflow ID; [Owner approval record, 2026-12-14](https://github.com/chung6a8m/MyInvenTree/pull/4#issuecomment-7700660609) xác nhận scope/client/plugin, greenfield và sizing. P0 exit PASS (7/7) tại Task 4; chỉ bắt đầu P1 từ main sau khi [PR #4](https://github.com/chung6a8m/MyInvenTree/pull/4) qua review/CI và merge. Scope priority không phải parity status. Giữ nguyên tất cả các trạng thái dưới đây.

## Workflow parity

| ID | Luồng/vùng chức năng | Phase | Chứng cứ cần thu thập | Trạng thái |
| --- | --- | --- | --- | --- |
| WF-01 | App bootstrap, auth, permissions, settings | P0/P1 | Captured API + frontend E2E | Not assessed |
| WF-02 | Dynamic forms / OPTIONS / dependent fields | P0/P1 | Method-specific metadata fixtures | Not assessed |
| WF-03 | Part/category/parameter | P2 | CRUD/search/filter/validation/permission tests | Not assessed |
| WF-04 | Company/supplier/manufacturer part | P2 | API, relation, pricing validation tests | Not assessed |
| WF-05 | Location hierarchy và stock state | P3 | Hierarchy/restriction/permission tests | Not assessed |
| WF-06 | Receive/adjust/transfer/split stock | P3 | Movement, rollback, traceability tests | Not assessed |
| WF-07 | Serial/batch, allocate và concurrent stock | P3 | Uniqueness, race, availability tests | Not assessed |
| WF-08 | Purchase order → partial receipt | P4 | Remaining quantity, retry, stock reconciliation | Not assessed |
| WF-09 | BOM/build allocation/consumption/output | P5 | Tracked vs untracked, component-output trace tests | Not assessed |
| WF-10 | Sales order → partial shipment/returns | P6 | Stock/fulfillment/status transitions | Not assessed |
| WF-11 | Attachment, barcode, report/label thiết yếu | P2/P3/P7 | Media auth, output, scan and print tests | Not assessed |
| WF-12 | Migration, backup/restore, cutover | P0/P3/P7 | D-01 greenfield source decision; pilot restore test; schema/backup/restore and release rehearsal; import/reconciliation only if existing-source approved | Not assessed |
| WF-13 | Python plugins/Django admin đầy đủ | Future | Scope review/extension plan | Out of scope |

## Endpoint contract inventory

P0 phải ghi **đường dẫn thực tế** từ API/router/frontend baseline, không điền các đường dẫn ước đoán. Khuyến nghị cấu trúc record sau:

| Case ID | Method + path | Client / use case | Role / precondition | Fixture path | Test path | Divergence / decision | Status |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `auth-bootstrap-01` | GET `/api/` (source audit) | React bootstrap | Anonymous | [fixture](../../tests/Compatibility/Fixtures/boot-auth/auth-bootstrap-01.json) | [BootstrapContractTests](../../tests/Compatibility/BootstrapContractTests.cs) | [Run 49237968573](https://github.com/chung6a8m/MyInvenTree/actions/runs/49237968573) | Captured |
| `auth-session-anonymous-01` | GET `/api/auth/v1/auth/session` (source audit) | Anonymous session | Anonymous | [fixture](../../tests/Compatibility/Fixtures/boot-auth/auth-session-anonymous-01.json) | — | [Run 49237968573](https://github.com/chung6a8m/MyInvenTree/actions/runs/49237968573) | Captured |
| `auth-login-01` | POST `/api/auth/v1/auth/login` | Login | Synthetic valid user + profile + CSRF | [fixture](../../tests/Compatibility/Fixtures/boot-auth/auth-login-01.json) | — | 200; password auth; [Run 49245352637](https://github.com/chung6a8m/MyInvenTree/actions/runs/49245352637) | Captured |
| `auth-session-01` | GET `/api/auth/v1/auth/session` | Session | Authenticated | [fixture](../../tests/Compatibility/Fixtures/boot-auth/auth-session-01.json) | — | 200 after successful HTTP login; password method; [Run 49245352637](https://github.com/chung6a8m/MyInvenTree/actions/runs/49245352637) | Captured |
| `auth-roles-01` | GET `/api/user/me/roles/` | Roles | Authenticated seeded superuser | [fixture](../../tests/Compatibility/Fixtures/boot-auth/auth-roles-01.json) | — | 200; 12 roles and 116 permission-model keys; [Run 49244682946](https://github.com/chung6a8m/MyInvenTree/actions/runs/49244682946) | Captured |
| `auth-logout-01` | DELETE `/api/auth/v1/auth/session` | Logout | Active session | [fixture](../../tests/Compatibility/Fixtures/boot-auth/auth-logout-01.json) | — | 401; anonymous after logout; [Run 49243609669](https://github.com/chung6a8m/MyInvenTree/actions/runs/49243609669) | Captured |
| `auth-expired-01` | GET `/api/auth/v1/auth/session` | Revoked session replay (TTL expiry chưa capture) | Prior session revoked | [fixture](../../tests/Compatibility/Fixtures/boot-auth/auth-expired-01.json) | — | 401; prior session revoked; [Run 49243609669](https://github.com/chung6a8m/MyInvenTree/actions/runs/49243609669) | Captured |
| `part-form-options-01` | OPTIONS `/api/part/` | Create Part form | Part add role | [fixture](../../tests/Compatibility/Fixtures/part-form/part-form-options-01.json) | [OptionsMetadataContractTests](../../tests/Compatibility/OptionsMetadataContractTests.cs) | 200; POST/PUT/GET metadata; [Run 49243609669](https://github.com/chung6a8m/MyInvenTree/actions/runs/49243609669) | Captured |
| `part-form-edit-options-01` | OPTIONS `/api/part/1/` | Edit Part | Existing synthetic Part | [fixture](../../tests/Compatibility/Fixtures/part-form/part-form-edit-options-01.json) | [OptionsMetadataContractTests](../../tests/Compatibility/OptionsMetadataContractTests.cs) | 200; PUT/GET metadata; [Run 49243609669](https://github.com/chung6a8m/MyInvenTree/actions/runs/49243609669) | Captured |
| `part-form-dependent-01` | OPTIONS `/api/label/print/` | Representative server-dependent metadata in Part label form, not Part create/edit | Two upstream test machines; changed selection; no actual print | [fixture](../../tests/Compatibility/Fixtures/part-form/part-form-dependent-01.json) | [OptionsMetadataContractTests](../../tests/Compatibility/OptionsMetadataContractTests.cs) | Both 200; label default 12 → 24; [Run 49245135824](https://github.com/chung6a8m/MyInvenTree/actions/runs/49245135824); no P1 label scope expansion | Captured |
| `part-form-permission-01` | OPTIONS `/api/part/` | Restricted Part form | Restricted role | [fixture](../../tests/Compatibility/Fixtures/part-form/part-form-permission-01.json) | [OptionsMetadataContractTests](../../tests/Compatibility/OptionsMetadataContractTests.cs) | 403; restricted role; [Run 49243609669](https://github.com/chung6a8m/MyInvenTree/actions/runs/49243609669) | Captured |
| `stock-transfer-01` | **Chưa capture** | Transfer Stock | Chưa biết | — | — | — | Not assessed |

11/11 case P0 `Captured` có fixture upstream chạy thật, từ nhiều lần capture cách ly. Login/session được capture theo luồng login HTTP thành công; roles, logout/revocation và Part OPTIONS còn lại có precondition seeded Django session theo từng fixture. Part detail 200 có chứng cứ Run 49243609669; Run 49245352637 sau login thật lại trả 401 ở Part detail. [Run 49253933389](https://github.com/chung6a8m/MyInvenTree/actions/runs/49253933389) xác định session row bị xóa trong collection OPTIONS; login thật lần hai và React bootstrap/OPTIONS đều 200. Source audit chỉ ra lazy initialization của LOGIN_ENFORCE_MFA gọi hook kết thúc UserSession; harness khởi tạo đúng default trước khi có session. [Run 49259734249](https://github.com/chung6a8m/MyInvenTree/actions/runs/49259734249) xác nhận full live capture PASS (11/11 candidate IDs; cùng session login thật đi qua roles, Part collection/detail OPTIONS và React bootstrap đều 200; logout/revocation 401 đúng contract). [Run 49259734149](https://github.com/chung6a8m/MyInvenTree/actions/runs/49259734149) xác nhận strict gate 11/11, pending 0, 19/19 JS tests. 4/4 Python tests trong live workflow PASS. Giữ nguyên các fixture gốc và provenance từng case. Part create/edit có dependency category/default_location ở client; representative server-dependent OPTIONS lấy từ Part label form. Xem [case inventory, capture và validator](../../tests/Compatibility/Fixtures/README.md). Chưa có .NET production parity hay full browser E2E; workflow vẫn `Not assessed`. Xem P0 feasibility spike bên dưới. Strict fixture validation được theo dõi riêng trong CI.

## P0 Task 3 — React feasibility spike

[Acceptance, source audit, works/fails/unknown và CI runbook](p0-spike-findings.md). Prototype ASP.NET Core chỉ đọc fixture và dùng session tổng hợp, không có database/domain. Các test trình duyệt dùng React pinned và form component thực. [Run 49290434451](https://github.com/chung6a8m/MyInvenTree/actions/runs/49290434451) (code commit `6e9182a8d5af0bd5a60ff48b73c2e1871cd8465d`) PASS 13/13 smoke, 11/11 strict fixtures; [Run 49290434436](https://github.com/chung6a8m/MyInvenTree/actions/runs/49290434436) PASS. [Test harness](../../spikes/frontend-compat/p0-smoke.mjs) kiểm tra login/logout thật, cookie/CSRF/401/403, create/edit OPTIONS và dependent OPTIONS body; direct/proxy status + JSON tương đương. [ADR-0004 (Accepted — P0 protocol direction, PR #3 merged)](../architecture/adr/0004-p0-react-cookie-and-options-spike.md). Đây là evidence feasibility, không phải production parity: giữ WF-01/WF-02 `Not assessed` và 11 endpoint cases `Captured`; không thay fixture, không Verified. Auxiliary bootstrap routes là mock; full Part workflow, actual cookie attributes, TTL, TLS và production auth/metadata provider chưa kiểm chứng.

## P0 Task 4 — Mandatory contract gate cho P1

- Required current fixture set: 7 boot-auth + 4 part-form = 11 captured IDs trong bảng trên, không đổi nội dung/provenance. Strict gate hiện 11/11; .NET production tests chưa có, nên không tính 11/11 là parity PASS.
- Required follow-up (chưa capture): cookie attributes/TTL/CSRF/error cases; auth config, auth check, combined user-me roles, settings/status/icons và unknown startup routes; Part detail GET và negative metadata contexts/methods. Capture từ pinned upstream/browser trước endpoint implementation; chưa gán case ID/path khi chưa audit/capture. Tất cả required fixtures (11 + bổ sung) và negative tests phải PASS cho P1 gate; auth-expired-01 chỉ chứng minh revoked replay, TTL cần riêng.
- P1 WF-01/WF-02 chỉ password-session/bootstrap/open/read metadata form, dependent OPTIONS representative; không Part save, label printing hoặc full CRUD. P2 WF-03/WF-04 capture CRUD/search/filter/validation/permissions, P3 WF-05–07 capture stock rules (stock-transfer-01 còn Not assessed). Xem [scope acceptance](../mvp-scope.md#2-phạm-vi-đề-xuất-và-điều-kiện-nghiệm-thu) và [mandatory capture backlog](../mvp-scope.md#4-quyết-định-authmetadata-và-contract-gate).
- Không promote Verified/Accepted divergence hoặc đánh dấu workflow đã port từ Task 4. Owner đã duyệt React browser-only và exclusions trước P1; client/plugin mới ngoài scope cần change request và review.

## Trạng thái chuẩn

- **Not assessed:** chưa kiểm kê/capture.
- **Captured:** đã có yêu cầu/hành vi upstream và nguồn versioned, chưa hoàn tất .NET.
- **Implementing:** backend .NET đang triển khai, test parity chưa đạt.
- **Verified:** contract + domain tests pass theo phạm vi, có PR/build evidence.
- **Accepted divergence:** khác biệt được chấp nhận, ghi lý do/phê duyệt/ảnh hưởng/test.
- **Out of scope:** ngoài phạm vi hiện tại; không trình bày là được hỗ trợ.

## Quy định cập nhật

Mỗi PR hoàn thành workflow phải cập nhật ít nhất: trạng thái, upstream source/fixture, .NET test location, permission cases, negative cases và nếu có accepted divergence. Không dùng phần trăm endpoint như thước đo duy nhất; kèm [roadmap gates](../roadmap.md) và [Definition of Done](../../CONTRIBUTING.md).

## P1 Task 7 — Auth foundation review evidence (2026-12-15 UTC+07)

[PR #7](https://github.com/chung6a8m/MyInvenTree/pull/7), reviewed code `7138bf0debca8cc07e8f2fae1c7e1085460b40ac`: 9/9 review findings fixed and CI verified. [Foundation CI 49352566326](https://github.com/chung6a8m/MyInvenTree/actions/runs/49352566326) passed 32/32 .NET tests in each Debug/Release profile, zero skipped; [capture 49352566411](https://github.com/chung6a8m/MyInvenTree/actions/runs/49352566411) passed 32/32 HTTP and 32/32 HTTPS probes (including persisted TTL expiry and authenticated-login conflict/retained session); [baseline 49352566318](https://github.com/chung6a8m/MyInvenTree/actions/runs/49352566318) PASS. Owner directed integration of the tested backend foundation. See [Task 7 capture and final review evidence](task7-auth-capture.md).

This is implementation/test evidence, not a new canonical fixture inventory or approval of parity differences. WF-01/WF-02 remain `Not assessed`; the existing 11 endpoint cases remain `Captured`. Outstanding: supplemental capture redactions/contract differences, real .NET browser/TLS, bootstrap/metadata work in Task 8 and full selected React E2E/P1 acceptance in Task 9. No Task 8 endpoint or fixture change in PR #7.

## P1 Task 8 — compatibility implementation and review gate

[Task 8 capture, implementation evidence and proposed divergences](task8-capture.md), [Draft PR #8](https://github.com/chung6a8m/MyInvenTree/pull/8). Supplemental live captures [49357752881](https://github.com/chung6a8m/MyInvenTree/actions/runs/49357752881), [49358201743](https://github.com/chung6a8m/MyInvenTree/actions/runs/49358201743) passed; 47 reviewed candidate observations, no replacement or addition to canonical fixtures. RED/GREEN public bootstrap [49357752665](https://github.com/chung6a8m/MyInvenTree/actions/runs/49357752665) / [49358201669](https://github.com/chung6a8m/MyInvenTree/actions/runs/49358201669). [49364181951](https://github.com/chung6a8m/MyInvenTree/actions/runs/49364181951) passed Debug/Release on `af528e1`: all four form fixtures exercised, full 64/60 field schemas compared recursively, persisted Part detail read and object-scoped permissions, dependent choices and no mutation, authenticated global/user settings and status, disabled trace. Pinned icon catalogue and actual static assets added at `13864b4`; [49364753558](https://github.com/chung6a8m/MyInvenTree/actions/runs/49364753558) PASS on the code commit: 35/35 per Debug/Release profile, zero failures/skips; actual catalogue/asset tests included.

Implementation is not full parity: selected read-only settings/defaults, explicit object grants, JSON-only metadata, actual HTTP Allow, no business mutation endpoints, disabled capabilities and browser acceptance remain as documented proposed divergences/gates. WF-01/WF-02 remain `Not assessed`; all 11 existing endpoint cases remain `Captured` pending acceptance. No unapproved status promotion.

**Task 8 review round 2 (2026-12-15 UTC+07):** Round 1 CI at `6f459dc` passed [foundation](https://github.com/chung6a8m/MyInvenTree/actions/runs/49367246548) (35/35 per Debug/Release, no failures/skips), [capture](https://github.com/chung6a8m/MyInvenTree/actions/runs/49367246545) and [baseline](https://github.com/chung6a8m/MyInvenTree/actions/runs/49367246581). Reviewed 52 supplemental observations (artifact 16796353238, independently verified SHA-256); all three root OPTIONS 200. Round 2 implements public root OPTIONS, currency choice metadata and expands negative/boundary and numeric status comparisons; new CI pending. See [Task 8 review round 2](task8-capture.md#pr-8-review-round-2--2026-12-15-utc07). No parity status or acceptance decision changed.

**Task 8 final technical review (2026-12-15 UTC+07):** On reviewed code `4ab972a13d9f579ff7b8ebb2d4134aec892b7bbd`, [baseline 49369376774](https://github.com/chung6a8m/MyInvenTree/actions/runs/49369376774), [foundation 49369376776](https://github.com/chung6a8m/MyInvenTree/actions/runs/49369376776) and [capture 49369376778](https://github.com/chung6a8m/MyInvenTree/actions/runs/49369376778) all PASS; 36/36 each Debug/Release, no failed/skipped. F01–F10 fixed and CI-verified. Independently verified SHA-256 and inspected artifact 16799721054 (55 unique observations; 52 previous cases stable after generated-pk/login-time normalization, three new root context cases); root OPTIONS implemented and verified. See [final capture and technical dispositions T8-D01–D06](task8-capture.md#final-capture-verification-and-technical-integration-disposition--2026-12-15-utc07) for bounded integration decisions, evidence and mandatory P1 carry-forward. This passes the scoped Task 8 backend technical review, not P1 or owner approval/merge. Missing independent historical RED evidence, required supplemental value/HTTP negotiation comparisons and selected actual React/TLS acceptance remain explicit; no mandatory test waived. WF-01/WF-02 remain `Not assessed`; all 11 canonical cases remain `Captured`. No `Verified`/`Accepted divergence` promotion or new fixture inventory. Draft retained pending owner integration decision.
