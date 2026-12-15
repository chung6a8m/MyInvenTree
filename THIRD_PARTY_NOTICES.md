# Third-party notices và provenance

MyInvenTree là dự án port dựa trên hành vi, tài liệu và (khi được lựa chọn) mã nguồn của [InvenTree](https://github.com/inventree/InvenTree). Upstream phát hành theo **MIT License**; bản gốc [LICENSE](https://github.com/inventree/InvenTree/blob/1.7.6/LICENSE) ghi bản quyền `Copyright (c) 2017 - InvenTree Developers`.

## Hiện trạng

Tại ngày 14/12/2026, repository ban đầu chỉ có tài liệu lập kế hoạch, **chưa import backend/frontend hay thư viện upstream**. Bảng sau là danh sách dự kiến quản lý, không phải một SBOM hoặc tuyên bố đã tích hợp:

| Nguồn | Phiên bản/baseline | Loại sử dụng dự kiến | Việc cần làm khi import |
| --- | --- | --- | --- |
| `inventree/InvenTree` | `1.7.6` @ `0a803ef22a736a479439a73d4776ed26abb59924` | Tham chiếu hành vi, API và có thể copy frontend | Giữ notice/LICENSE trong phần sao chép; nêu rõ thay đổi |
| React frontend và dependencies từ upstream | Theo baseline | Giữ frontend khi thay backend | Kiểm tra license từng dependency, lockfile và notices |
| .NET / EF Core / PostgreSQL và libraries khác | Chưa chọn phiên bản package cụ thể | Backend mới | Rà soát license, bản phát hành và quy định phân phối trước khi đưa vào |

## Quy định khi thêm mã nguồn hoặc asset bên thứ ba

- Xác định chính xác nguồn, commit/tag, đường dẫn, license và thay đổi so với upstream trong PR.
- Không loại bỏ header bản quyền của file gốc; lưu bản license/notice bắt buộc theo đúng điều kiện từng thành phần.
- Đối với hình ảnh, font, icon, plugin, template báo cáo, bản dịch và nội dung dữ liệu, **không mặc định** tất cả đều cùng license với backend.
- Cập nhật tài liệu này khi nhập code hoặc tài sản; chạy kiểm tra dependency/license trong quy trình release.
- Nếu chỉ dùng ý tưởng hoặc hợp đồng API mà không copy code, mô tả nguồn đối chiếu nhưng không tuyên bố sở hữu code upstream.

Tài liệu này không thay thế việc kiểm tra điều khoản license riêng của từng dependency.

## Task 8 — Tabler Icons compatibility assets

The icon catalogue and three webfont formats are prepared from the pinned InvenTree tree under `src/backend/InvenTree/InvenTree/static/tabler-icons/`, not generated from a capture or fetched at runtime. `scripts/import-task8-icons.sh` verifies the pinned commit and exact five Git blob hashes, including the original `LICENSE`. The assets remain outside source control in the ignored compatibility asset directory; build/publish includes the unmodified assets and the license. Tabler Icons is MIT licensed, copyright (c) 2020-2024 Paweł Kuna, as recorded in that original license. No plugin-supplied icon pack is enabled in P1.

## Task 9 — Pinned React build source and notices

The React source is reproducibly materialized by `scripts/import-task9-react.sh` from InvenTree 1.7.6 at commit `0a803ef22a736a479439a73d4776ed26abb59924`, using the exact `src/frontend` Git subtree, not a new dependency resolution or a copied working tree. It is staged under ignored `src/MyInvenTree.Web/.generated.*/src/frontend`. The original frontend LICENSE, upstream root LICENSE, lockfile, translations and public assets are retained; the output carries both LICENSE files, source provenance and the upstream Rollup-generated dependency notices. The two bootstrap images are taken unchanged from the same pinned commit. The only build overlay in this initial integration is `src/MyInvenTree.Web/task9.vite.config.ts` (same-origin bootstrap settings, base path and output directory; no dependency changes). Upstream source is materialized rather than vendored in Git; this is a proposed implementation choice pending review against Task 9 Step 2. Full redistribution/license and bundled asset audit remains a release requirement, not completed by this step.

Round 2: explicit generated-source P1 overlay (`scripts/apply-task9-overlays.py`, `src/MyInvenTree.Web/overlays/P1MetadataPage.tsx`): scoped route, form submit guard and representative initial OPTIONS context, hides unsupported Part action list. Exact pinned source anchors required; source checkout remains unchanged. Also imports original `blank_image.png` from the pinned static image tree. No dependency changes.

Round 2 follow-up: limit Part detail to persisted scalar fields, hide unsupported actions/panels, disable notification polling. Exact source anchors checked against the pinned commit; no dependency changes.
