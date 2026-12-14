# Ma trận parity và kiểm kê API / nghiệp vụ

- **Baseline:** [InvenTree 1.7.6](../../UPSTREAM.md)
- **Snapshot:** 2026-12-14
- **Tình trạng:** **chưa khảo sát chi tiết**; mọi workflow trong phạm vi đang ở `Not assessed`; riêng plugin/Django admin được đánh dấu `Out of scope`. Đây là **danh mục vùng chức năng để bắt đầu**, không phải tuyên bố đã tồn tại chính xác các endpoint hoặc đã port.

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
| WF-12 | Migration, backup/restore, cutover | P0/P7 | Rehearsal logs + reconciliation | Not assessed |
| WF-13 | Python plugins/Django admin đầy đủ | Future | Scope review/extension plan | Out of scope |

## Endpoint contract inventory

P0 phải ghi **đường dẫn thực tế** từ API/router/frontend baseline, không điền các đường dẫn ước đoán. Khuyến nghị cấu trúc record sau:

| Case ID | Method + path | Client / use case | Role / precondition | Fixture path | Test path | Divergence / decision | Status |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `auth-bootstrap-01` | **Chưa capture** | React bootstrap | Chưa biết | — | — | — | Not assessed |
| `part-form-options-01` | **Chưa capture** | Create Part form | Chưa biết | — | — | — | Not assessed |
| `stock-transfer-01` | **Chưa capture** | Transfer Stock | Chưa biết | — | — | — | Not assessed |

Các dòng trên chỉ là **placeholder audit**, không phải test fixtures đã xác minh.

## Trạng thái chuẩn

- **Not assessed:** chưa kiểm kê/capture.
- **Captured:** đã có yêu cầu/hành vi upstream và nguồn versioned, chưa hoàn tất .NET.
- **Implementing:** backend .NET đang triển khai, test parity chưa đạt.
- **Verified:** contract + domain tests pass theo phạm vi, có PR/build evidence.
- **Accepted divergence:** khác biệt được chấp nhận, ghi lý do/phê duyệt/ảnh hưởng/test.
- **Out of scope:** ngoài phạm vi hiện tại; không trình bày là được hỗ trợ.

## Quy định cập nhật

Mỗi PR hoàn thành workflow phải cập nhật ít nhất: trạng thái, upstream source/fixture, .NET test location, permission cases, negative cases và nếu có accepted divergence. Không dùng phần trăm endpoint như thước đo duy nhất; kèm [roadmap gates](../roadmap.md) và [Definition of Done](../../CONTRIBUTING.md).
