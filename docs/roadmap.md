# Lộ trình MyInvenTree (P0–P7)

- **Ngày lập:** 2026-12-14
- **Phương án:** React giữ nguyên giai đoạn đầu, ASP.NET Core 10 modular monolith.
- **Baseline:** [InvenTree 1.7.6](../UPSTREAM.md).
- **Tình trạng (Task 4):** P0 Tasks 1–3 đã merge; owner đã duyệt bốn quyết định Task 4 ngày 2026-12-14. **P0 exit PASS (7/7)** tại Task 4; [PR #4](https://github.com/chung6a8m/MyInvenTree/pull/4) là gate tích hợp trước P1; P1–P7 chưa bắt đầu tại snapshot này. Xem [MVP scope và gate](mvp-scope.md).
- **Nguyên tắc:** hoàn thành luồng nghiệp vụ có test, không dựa trên % model/endpoint đã viết.

Bảng P1–P3 dùng sizing cập nhật Task 4: engineering days (ED) cho một engineer, chưa gồm 25% dự phòng; không phải lịch cam kết. P0 và P4–P7 giữ tham chiếu ban đầu theo giả định hai backend .NET, một full-stack, QA và chuyên gia nghiệp vụ bán thời gian; không cộng trực tiếp hai hệ đơn vị. Owner đã duyệt planning basis một engineer và re-estimate P1–P3; actual capacity/QA/UAT vẫn cần xác nhận khi lập kế hoạch thực thi, re-estimate mỗi gate.

| Phase | Mục tiêu | Kết quả kiểm tra được | Thời lượng tham chiếu |
| --- | --- | --- | --- |
| **P0** Baseline + discovery | Pin upstream, inventory API/use cases, chụp contract, spike React/backend | Scope MVP và parity matrix được rà soát; spike nạp app/auth/form; xác định dữ liệu và integration bắt buộc | **1–2 tuần** |
| **P1** Platform foundation | API, auth, settings, EF/PostgreSQL, CI, React bootstrap, permission, vận hành dev | Build/test/deploy lặp lại, login và form mẫu hoạt động trên backend .NET | **14–24 ED** |
| **P2** Catalog/Companies | Part/category/parameter, company/supplier/manufacturer, attachment | Create/update/search Part và đối tác qua UI, metadata + quyền + migrations + tests | **15–25 ED** |
| **P3** Inventory | Location/stock item, nhận/điều chỉnh/chuyển, split/merge theo scope, serial/batch, lịch sử, barcode | Test atomicity/concurrency/traceability/permissions + stock reconciliation; pilot giới hạn | **25–40 ED** |
| **P4** Purchasing | Purchase order, nhận một phần/nhiều lần, liên kết stock | Receipt tạo một lần, remaining đúng, retry an toàn, audit đầy đủ | **2–4 tuần** |
| **P5** Manufacturing | BOM, build, allocate, consume, outputs, traceability | Tracked/untracked component → output đúng, build partial, không double consume | **4–6 tuần** |
| **P6** Sales | Sales order, allocation, shipment, returns theo scope | Giao từng phần và return đúng tồn/trạng thái, không oversubscription | **2–3 tuần** |
| **P7** Production readiness | Security, tải, reports/labels thiết yếu, migration rehearsal, backup/restore, cutover | UAT, restore và rollback/forward-fix runbook, reconciliation, smoke tests | **3–5 tuần** |

**Re-estimate P1–P3:** 54–89 ED cơ sở, 69–112 ED sau dự phòng 25% (làm tròn từng phase), tương đương 13.8–22.4 tuần với một người làm 5 ED/tuần, chưa có QA/UAT độc lập hay production import. P1 18–30, P2 19–32, P3 32–50 ED sau dự phòng. Chi tiết work packages/assumptions trong [MVP scope §6](mvp-scope.md#6-re-estimate-p1p3). Ước lượng lịch 6–10 tháng và pilot 3–4 tháng trước P0 là tham chiếu theo team giả định cũ, không phải lịch hiện hành; chưa có tổng calendar estimate P0–P7 mới. P4–P7 re-size sau discovery, không suy ra bằng cách chia tuyến tính số người.

## P0 — Việc phải làm đầu tiên

1. Khóa release + commit và môi trường upstream; ghi fingerprint/schema/version.
2. Kiểm kê các route/field/error/bootstrap mà frontend sử dụng; 11 fixture P0 chứng minh login → Part form metadata, chưa capture Part save (P2).
3. Liệt kê use case kho/mua/sản xuất/bán theo tác động và mức rủi ro; xác định test baseline.
4. Kiểm tra nguồn dữ liệu cần migration (nếu có), số lượng và customizations/plugins.
5. Spike kỹ thuật đã chứng minh same-origin cookie/session/CSRF và `OPTIONS` transport; token clients không thuộc scope mặc định.
6. Chốt MVP scope, non-goals, measurable acceptance, confidence và ước lượng mới.

**Gate P0: PASS (7/7) — 2026-12-14.** Baseline, 11 fixtures, spike 13/13 và ADR-0004 đã đạt ở mức P0; owner sign-off scope/client/plugin, D-01 greenfield và sizing đã ghi nhận. [G01–G07 và sign-off record](mvp-scope.md#7-p0-exit-gate--kết-quả-kiểm-tra), [Owner approval record, 2026-12-14](https://github.com/chung6a8m/MyInvenTree/pull/4#issuecomment-7700660609). Chỉ bắt đầu P1/Task 5 từ main sau review/CI/merge PR #4. Production auth/metadata/capture gaps thuộc P1 acceptance, không được coi là Verified.

## P1 — Nền tảng tối thiểu

- Repo có solution .NET 10, unit/integration/contract test harness và môi trường PostgreSQL test.
- CI chạy trên PR, test report rõ, lint/format/security cơ bản; không yêu cầu dashboard vận hành quá sớm.
- Login/logout + bootstrap + permission check + errors + `OPTIONS` cho form mẫu đã xác minh.
- Database migrations độc lập; shared transaction strategy và audit/outbox skeleton nếu cần cho luồng đầu tiên.
- Logging/health checks/secrets, Docker Compose dev và tài liệu local run.

**Gate P1:** setup clean, app khởi động ổn định và luồng React đã chọn thực sự dùng API .NET; không chỉ UI mock hoặc controller CRUD. Toàn bộ mandatory acceptance tại [MVP scope §2/§4](mvp-scope.md) phải PASS (11 fixtures hiện có + capture bổ sung, production security/contract tests, PostgreSQL migration/restore, real browser E2E và build profiles); P0 evidence không thay thế P1 tests.

**Tình trạng Task 9 (15/12/2026):** [PR #9](https://github.com/chung6a8m/MyInvenTree/pull/9) round 3 GREEN trên code `e42afab`; 36/36 .NET + 8/8 Chromium + 4/4 sanitizer per Debug/Release, đối chiếu 51 settings / 87 status / 22 HTTP probes. [Review T9-D01–D08](compatibility/task9-review.md#final-round-3-technical-review--2026-12-15-utc07) PASS kỹ thuật có điều kiện; chờ owner chấp thuận các khác biệt và gap RED lịch sử trước P1 exit. Không promote parity, chưa bắt đầu P2. Sizing P2/P3 vẫn là provisional planning basis; không suy ra tốc độ thực tế từ ngày CI.

**P1 exit = PASS (scoped foundation; 2026-12-15 UTC+07).** Owner accepted T9-D01–D08 and explicitly authorized merge/closure ([approval record](https://github.com/chung6a8m/MyInvenTree/pull/9#issuecomment-7720202436)); [PR #9](https://github.com/chung6a8m/MyInvenTree/pull/9) merged into main at [`d2e1503`](https://github.com/chung6a8m/MyInvenTree/commit/d2e1503f08387a274010429764b7098232740036). Reviewed executable code `e42afab41a661c8ee13324a51bb48514bc51a3bb` had all round-3 workflows PASS: 36/36 .NET, 8/8 real Chromium, 4/4 sanitizer per Debug/Release, 11/11 strict fixture validation, 14/14 required HTTP outcomes, 87/87 status entries, reviewed settings and diagnostic differences. WF-01 and WF-02 are Verified for their approved P1 scope with documented Accepted divergences, not whole-upstream wire parity. No historical RED evidence is fabricated (T9-D08 accepted). No Catalog writes, Inventory, label printing or production-readiness claim; P2 planning is next, P2 implementation has not started.

## P2–P3 — Pilot quản lý kho

**Task 10 closeout (15/12/2026):** [PR #10](https://github.com/chung6a8m/MyInvenTree/pull/10), [review/closeout](compatibility/task10-closeout.md) và [kế hoạch P2 đã duyệt](superpowers/plans/2026-12-15-p2-catalog-companies.md). Scope 157 discovery observations và D-P2-01–05 đã được owner chấp thuận; closure có hiệu lực khi PR merge. **Effort còn lại Task 11–17: 18–27 ED cơ sở, 23–34 ED có dự phòng 25%**, thay thế estimate P2 lịch sử trong bảng ở trên cho phần việc còn lại, không cộng estimate Task 10 như actual. Đây là snapshot tại Task 10; P2 exit vẫn OPEN; P3 chưa re-estimate mới.

**Task 11 closeout (15/12/2026):** [PR #11](https://github.com/chung6a8m/MyInvenTree/pull/11), [evidence/handoff](compatibility/task11-closeout.md). Scoped Category slice technical PASS trên `000e48b`: 5/5 PR workflows, 50/50 .NET và 10/10 real Chromium mỗi profile, 14/14 dedicated Category tests mỗi profile (subset). Owner đã cho phép merge/closeout; hiệu lực khi PR merge vào main. WF-03 mới hoàn thành slice Category; Task 12 Part CRUD chưa bắt đầu. Không re-estimate dựa trên ngày CI: phần allocation còn lại Task 12–17 là 15–23 ED cơ sở, 19–29 ED với 25% contingency, chỉ là phép tính từ approved Task 10 breakdown. P2 exit OPEN.

**Task 12 closeout (15/12/2026):** [PR #12](https://github.com/chung6a8m/MyInvenTree/pull/12), [evidence/handoff](compatibility/task12-closeout.md). Scoped Part slice technical PASS trên `fef0bcb`: 7/7 PR workflows, 66/66 .NET và 11/11 real Chromium mỗi profile, 16/16 dedicated Part tests (subset); owner authorized conditional closeout/merge, hiệu lực khi PR merge. WF-03 có Category và Part slices; Parameters còn mở. Task 13–17 còn 12–19 ED, 15–24 ED có dự phòng 25%, chỉ là phép tính từ approved allocation; không phải actual. P2 exit OPEN.

P2 phải chứng minh một **vertical slice** hoàn chỉnh trên Part, không chỉ tạo bảng. P3 ưu tiên invariant stock trước mở rộng UI: nhận, chuyển, điều chỉnh; kiểm chứng permission, concurrent requests, serial/batch trace và lỗi rollback. Những tính năng chưa port phải bị vô hiệu hóa/ghi rõ khi pilot.

**Gate pilot sau P3:** dữ liệu và quyền đúng, concurrency/retry đã kiểm thử, lịch sử có thể đối soát, backup/restore rehearsal, người dùng kho có thể dùng các luồng đã duyệt.

## P4–P6 — Gắn quy trình liên module

Mỗi phase có acceptance tiêu biểu:

- **P4:** PO partially received, over-receipt bị chặn theo rule đã xác nhận, duplicate receipt không sinh hai movements.
- **P5:** allocate BOM theo loại tracked/untracked, partial completion, component-output link còn sau hoàn thành.
- **P6:** partial shipment, reservation không vượt tồn, return cập nhật lịch sử/trạng thái đúng.

Chi tiết ngoại lệ phải được capture và quản lý trong [parity matrix](compatibility/matrix.md).

## P7 — Release gate

- Greenfield (D-01): schema migrations, backup/restore và production-readiness rehearsal bắt buộc. Nếu existing-source được đưa vào scope qua change request, thêm migration dry-run và production-like import rehearsal có reconciliation và báo cáo sai lệch.
- Backup **và restore** được diễn tập; xử lý phát sinh sau cutover đã có quy trình.
- Security/access checks, perf test trên workload đã đo, failure/retry/long-running jobs.
- UAT theo từng vai trò; tài liệu vận hành, monitoring, incident response và cutover.
- Không có lỗi mở mức nghiêm trọng liên quan integrity/authorization; toàn bộ `Verified` có test.

## Chỉ số theo dõi

| Metric | Định nghĩa |
| --- | --- |
| Verified use cases | Số use case có acceptance + tests / tổng use case thuộc scope MVP |
| API parity | Số contract fixture passing / số fixture required cho client chọn |
| Integrity | Số invariant failure trong concurrency/retry tests và rehearsal (mục tiêu 0) |
| Migration reconciliation | Chênh lệch sau import theo record/quantity/traceability (mục tiêu 0 với các dimension trong scope) |
| Operational readiness | Số check mandatory đã pass / tổng check cho release |

**Không dùng tổng số API routes hoặc % source files được port như metric duy nhất.**

## Ranh giới version và mở rộng

Sau P7, backlog riêng cho plugin Python, mobile/third-party clients, reporting nâng cao, HA/multi-tenant và parity của module ngoài MVP. Cập nhật baseline upstream theo một change request có contract regression tests, không tự merge `master` vào sản phẩm .NET.

Xem [risk register](risks.md), [kiến trúc](architecture/overview.md), [test strategy](testing/strategy.md), [migration](migration/strategy.md) và [P0–P1 plan](superpowers/plans/2026-12-14-p0-p1-foundations.md).
