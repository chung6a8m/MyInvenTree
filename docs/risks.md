# Risk register — MyInvenTree

**Khởi tạo/cập nhật Task 4:** 2026-12-14. Mức ban đầu giữ để truy vết. Bảng cập nhật dưới đây dựa trên Tasks 1–3 và source audit giới hạn; chưa có khảo sát instance production hay staffing, không giả định rủi ro đã đóng.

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

## Đánh giá lại sau Tasks 1–3 (Task 4)

| ID | Residual risk / status | Evidence, mitigation và owner role đề xuất | Gate |
| --- | --- | --- | --- |
| R-01 | High / giảm một phần | 11/11 capture và 13/13 spike PASS; Vite OPTIONS 204 đã xử lý. Auxiliary stubs/real GET/config/settings/metadata provider chưa parity. API/frontend implementer capture trước code, E2E thật | P1 |
| R-02 | Critical / open | Inventory owner thiết kế transaction và concurrency/retry tests, không có test .NET production | P3–P6 |
| R-03 | High nếu existing source / P0 blocker resolved | Owner duyệt D-01 greenfield; không có production import hiện hữu. Schema migration/backup/restore vẫn bắt buộc; nếu source phát sinh, reopen G05 và thực hiện inventory/mapping/reconciliation | P1/P3/P7 |
| R-04 | High / open | Manufacturing owner capture tracked-output rule và golden tests | P5 |
| R-05 | High / P0 blocker resolved, scope risk open | Owner duyệt browser-only, plugin/client exclusions. Pinned mixins/builtin groups không đồng nghĩa runtime compatibility; change request nếu integration phát sinh | P1/P7 |
| R-06 | High / open | P1 metadata prototype không phải full CRUD; delivery owner yêu cầu WF-03 vertical slice P2, scope theo gate | P1–P3 |
| R-07 | Medium / monitored | Pinned SHA/CI PASS; không auto-upgrade; implementer repeat baseline checks | Mọi phase |
| R-08 | High / open | Task 6 durable outbox skeleton với unique ID, retry/consumer evidence sau đó | P1/P3 |
| R-09 | Critical / open | ADR-0004 + negative smoke support direction nhưng chưa actual cookie attrs/TLS/TTL/durable auth/identity-bound CSRF/media ACL. Security/API owner có mandatory P1 tests; không downgrade Critical | P1–P7 |
| R-10 | High / P0 blocker resolved, planning risk open | Owner duyệt 54–89 ED cơ sở, 69–112 ED có contingency và một engineer planning basis; actual capacity, QA/UAT, calendar chưa cam kết. Re-estimate từng gate | P1–P7 |
| R-11 | High / sign-off blocker resolved | [Owner approval record, 2026-12-14](https://github.com/chung6a8m/MyInvenTree/pull/4#issuecomment-7700660609); G04–G07 PASS, P1 chỉ bắt đầu từ main sau khi [PR #4](https://github.com/chung6a8m/MyInvenTree/pull/4) qua review/CI/merge. Review lại nếu scope/data/assumptions thay đổi | P0/P1 |

Owner role ở bảng là vai trò đề xuất, chưa phân công người cụ thể. P0 decision blockers R-03/R-05/R-10/R-11 đã được giải quyết bằng sign-off; residual risks và mandatory tests không bị đóng/waive chỉ vì gate PASS. Xem [MVP scope/gate](mvp-scope.md) cho decision record. R-01 giảm vì feasibility có bằng chứng, không đóng. Không có thay đổi parity hoặc waiver bảo mật.

## Cập nhật review Task 9 (15/12/2026)

[Evidence và dispositions T9-D01–D08](compatibility/task9-review.md#final-round-3-technical-review--2026-12-15-utc07), code `e42afab`: 36/36 .NET + 8/8 browser per profile, real PostgreSQL/HTTPS; 87/87 status entries và 14/14 required browser HTTP outcomes. Scope review kỹ thuật PASS có điều kiện, chưa owner sign-off/P1 exit.

- R-01: giảm trong selected P1 flow (bootstrap/auth/metadata/render/dependent); vẫn mở với P2 Catalog/filter/write và các client ngoài scope, giữ pin/capture.
- R-09: có production security tests và real browser TLS, persisted sessions, revoke/TTL/CSRF/permission; giữ Critical cho domain/attachment/role lifecycle. Provisioning, session cleanup/revocation khi đổi password/disable, distributed limiting và trusted proxy chưa phải production-ready; không waive.
- R-05/R-06: explicit metadata-only UI, unsupported features không bật; thay bằng vertical slice thật trong P2, không mở plugin/label print ngoài scope.
- R-08: durable schema/backup smoke có evidence; consumer/dispatch/idempotency vẫn mở.
- R-10/R-11: actual capacity/QA/UAT chưa xác nhận; P1 owner sign-off cho khác biệt và process limitation đang chờ, không coi là phê duyệt độc lập. Không đổi sizing giả định hoặc tự đóng gate.

## P1 exit — accepted scope (15/12/2026)

Owner accepted T9-D01–D08 and [PR #9 merged](https://github.com/chung6a8m/MyInvenTree/pull/9); [P1 gate](mvp-scope.md#8-p1-exit-gate--task-9) PASS. R-11 P1 owner decision resolved; historical RED limitation expressly accepted. R-01 and R-09 reduced for selected P1 browser/auth/metadata behaviors only, not closed for P2–P7. Operational and domain risks, dependency/license release review, actual staffing/QA/UAT and outbox dispatch remain open as recorded above. No production-readiness declaration, estimate change, or implementation of P2.

## Task 11 closeout — 2026-12-15

[Scoped Category acceptance](compatibility/task11-closeout.md) effective upon PR #11 merge. R-01/R-09 reduced for the selected Category tree/CRUD/visibility/CSRF/creator-grant and reader browser journey only; retain remaining P2/P3–P7 security/contract risk. Tree/account/grant locking and reference constraints have real PostgreSQL concurrency tests, not an independent load test or a proof for all future writers. R-06 Category vertical slice achieved, remaining WF-03 Part/Parameters and other workflows open. R-10 actual effort/capacity/QA/UAT still unmeasured. Existing GitHub Actions Node 20 deprecation warning is nonblocking maintenance; review supported actions separately without changing reviewed executable. No risk waiver or P2 exit.
