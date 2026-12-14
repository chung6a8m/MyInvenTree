# Chiến lược chuyển dữ liệu Django → MyInvenTree

> **Trạng thái:** D-01 greenfield đã được owner phê duyệt ngày 2026-12-14 ([Owner approval record, 2026-12-14](https://github.com/chung6a8m/MyInvenTree/pull/4#issuecomment-7700660609)); [P0 source gate G05 PASS](../mvp-scope.md#5-datasource-inventory-và-quyết-định-migration). Không có production data hiện hữu cần nhập trong MVP; synthetic test data và PostgreSQL riêng. Task 4 kiểm kê nhóm model upstream ở mức source, không khảo sát instance thực. Các mục extraction/import/cutover bên dưới là chiến lược dự phòng nếu existing-source được đưa vào scope qua change request; khi đó reopen D-01, làm read-only inventory đã scrub và re-estimate. Schema migration/backup/restore vẫn bắt buộc cho greenfield. Không coi SQLite CI là nguồn production.

## 1. Nguyên tắc

1. **Database đích PostgreSQL/EF Core 10 riêng**; schema do MyInvenTree quản lý, không buộc giống Django.
2. **Không dual-write** trực tiếp vào database production giữa hai backend trong lộ trình mặc định.
3. Migration là quy trình độc lập có dry-run, restart/resume, idempotency, audit trail, validation và reconciliation.
4. Mọi nhóm dữ liệu phải ghi mapping và quy tắc chuyển đổi rõ; không chỉ đếm số row.
5. Không để migration phát sinh nghiệp vụ mới: hạn chế/bỏ qua notification, webhook, invoice, event/workflow không phù hợp khi nạp lịch sử.
6. Cutover phải có backup, rehearsal và kế hoạch chuyển tiếp; rollback sau khi hệ mới đã ghi dữ liệu phải xử lý các giao dịch mới.

## 2. Khảo sát nguồn khi có existing-source

P0 đã chốt greenfield; checklist dưới đây chỉ áp dụng nếu phát sinh source thực. Thu thập:
- Phiên bản/schema Django và RDBMS nguồn (PostgreSQL/MySQL/SQLite/khác), timezone, encoding.
- Số lượng, kích thước dữ liệu và attachments; bậc sâu location/part hierarchy.
- Users/groups/roles, auth backend, tokens, plugin model/field, custom status, reporting template.
- Stock/serial/batch/history, PO/SO/build đang mở, quantity/units/decimal, externally referenced IDs.
- Downtime/RPO/RTO cho cutover, backup/restore/quyền truy cập vào source.

Không kết luận migration đơn giản cho tới khi khảo sát các FK và customizations.

## 3. Pipeline đề xuất

```text
Read-only source snapshot
  -> versioned extraction / inventory
  -> mapping & normalization
  -> preflight validate (dry-run)
  -> staged import in dependency order
  -> domain reconciliation + attachment checks
  -> error report / repair and rerun
  -> rehearsal sign-off
```

Một `MyInvenTree.Migrator` (tool dự kiến) chứa model mapping và import commands riêng. Dùng mapping table giữa upstream keys và target IDs, transaction theo batch hợp lý và checkpoints. Retry cùng input không tạo thêm records hoặc stock movements; unique references và key mapping phải cưỡng chế được.

### Thứ tự phụ thuộc dự kiến

1. Settings cần cho import, users/owners/roles mapping, status/units.
2. Categories/parts/parameters, companies và supplier/manufacturer link.
3. Stock locations và cây quan hệ; stock items, serial/batch, attachment metadata.
4. BOM, các quan hệ linh kiện/outputs, orders và trạng thái liên quan.
5. Allocations, stock histories/audits, transactional links và files.
6. Index rebuild, checks và reconciliation.

**Đây không phải thứ tự migration cuối cùng**: phải quyết định từ FK graph thực tế của phiên bản nguồn; có thể cần staged import và deferred constraints.

## 4. Các nhóm dữ liệu rủi ro cao

| Nhóm | Nguy cơ | Biện pháp |
| --- | --- | --- |
| IDs/foreign keys | Mất link stock–order–build | Versioned mapping, FK validation, reconciliation qua graph |
| Decimal/units/currency | Làm tròn làm sai tồn/BOM/giá | `decimal` với precision/scale được chốt, test conversion |
| Serial/batch | Trùng serial, mất split/merge trace | Unique rules theo baseline, graph checks |
| User/password/token | Format/hasher/session không tương thích | Kế hoạch tái thiết lập mật khẩu/token hoặc phương án chuyển được chứng minh; **không giả định copy hash là đủ** |
| Attachment | Mất file/quyền truy cập | Checksum/hash, file manifest, ACL và broken-link audit |
| History/timestamp | Mất timezone, thứ tự hoặc actor | UTC normalization có rules, preserve raw reference |
| Open orders/build | Sai trạng thái/remaining/allocation | Reconcile trạng thái và tổng lượng liên quan |
| Plugins/custom models | Schema mở rộng không có đích | Phân loại convert/replace/out-of-scope trước sign-off |

## 5. Reconciliation bắt buộc

Báo cáo phải có (theo phạm vi import):

- Record counts theo entity kèm rejected/skipped/merged và lý do; zero orphan FK.
- On-hand / available / allocated theo Part/location/status/batch/serial, không chỉ tổng mọi kho.
- Uniqueness serial và liên kết cha-con stock, location.
- PO ordered/received/outstanding; Sales ordered/allocated/shipped; Build plan/allocated/consumed/outputs.
- Lịch sử stock và actor/timestamp, file manifest + checksum/size.
- Không có duplicate stock movement sau retry; không có business event ngoài dự kiến.

Mọi sai khác phải được report cùng severity. **Không chấp nhận silently dropping** records hoặc “tự cộng bù” lượng thiếu.

## 6. Cutover và phục hồi

1. Chạy rehearsal production-like nhiều lần, ký xác nhận scope/reconciliation.
2. Chuẩn bị backup nguồn/đích và kiểm chứng restore; ghi RPO/RTO chấp nhận.
3. Chốt window ngừng ghi source; lưu snapshot final và mốc thời gian.
4. Import delta (nếu có thiết kế), chạy final reconciliation, smoke tests và kiểm tra permissions.
5. Chuyển traffic/clients; theo dõi báo cáo lỗi, API, job và integrity.
6. Nếu lỗi: đánh giá **forward-fix** hoặc rollback theo dữ liệu mới đã ghi. Chỉ phục hồi source cũ sau khi MyInvenTree nhận giao dịch sẽ **mất các giao dịch đó** nếu không có quy trình chuyển ngược/phục hồi tương ứng.

Rollback plan phải nêu ai quyết định, deadline decision, dữ liệu phát sinh cần xuất/đối soát và thủ tục truyền đạt tới người dùng. Không gọi snapshot DB là rollback hoàn chỉnh sau cutover.

## 7. Tiêu chí hoàn tất migration

- Tất cả mapping tài liệu hóa; errors không âm thầm.
- Chạy import hai lần trên cùng snapshot tạo kết quả nghiệp vụ tương đương (idempotent).
- Reconciliation theo từng dimension đạt ngưỡng đã ký; mặc định không chấp nhận mất dữ liệu trong scope.
- Restore đã test, không chỉ tạo backup.
- Người dùng đại diện ký UAT cho kho, mua, sản xuất/bán trong scope.
- Bằng chứng rehearsal, thời gian chạy và runbook được lưu liên kết trong release issue/PR.

Liên kết: [ADR-0002](../architecture/adr/0002-compatibility-boundary-and-database.md), [testing](../testing/strategy.md), [roadmap](../roadmap.md).
