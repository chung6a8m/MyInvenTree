# Upstream baseline và quy trình theo dõi

**Nguồn:** [inventree/InvenTree](https://github.com/inventree/InvenTree)  
**Baseline ban đầu:** release `1.7.6` (phát hành 10/12/2026)  
**Pinned commit:** `0a803ef22a736a479439a73d4776ed26abb59924`  
**Ngày chốt:** 14/12/2026  
**Trạng thái:** đã chốt để phân tích và viết contract; chưa import hoặc chạy upstream trong MyInvenTree.

Link tham chiếu:
- [Release 1.7.6](https://github.com/inventree/InvenTree/releases/tag/1.7.6)
- [Source tại commit đã khóa](https://github.com/inventree/InvenTree/tree/0a803ef22a736a479439a73d4776ed26abb59924)
- [API documentation](https://docs.inventree.org/en/latest/api/)
- [Frontend source](https://github.com/inventree/InvenTree/tree/1.7.6/src/frontend)
- [Backend source](https://github.com/inventree/InvenTree/tree/1.7.6/src/backend/InvenTree)
- [MIT license](https://github.com/inventree/InvenTree/blob/1.7.6/LICENSE)

## Chính sách baseline

1. Không phát triển theo `master`/`latest` không cố định; dùng release và SHA ở trên làm nguồn đối chứng.
2. Mỗi contract fixture ghi đường dẫn, method, đầu vào, phiên bản upstream, điều kiện auth và kết quả. Dữ liệu nhạy cảm phải được loại bỏ trước khi commit.
3. Với mỗi nghiệp vụ được port, ghi rõ tham chiếu mã/test upstream và test mới tương ứng. Không giả định mọi định nghĩa Django đều ánh xạ 1:1.
4. Nếu frontend được sao chép, ghi lại SHA, đường dẫn và sửa đổi; bảo toàn thông báo bản quyền và giấy phép của upstream, kiểm tra dependency riêng.
5. Upgrade lên phiên bản upstream khác là thay đổi có kiểm soát: so sánh API/schema/business rules, chạy lại contract tests và migration rehearsal; lập ADR/PR riêng.
6. Không coi mức tương thích đã được kiểm chứng chỉ nhờ mã nguồn tương tự hoặc biên dịch thành công.

## Cách tái tạo baseline để nghiên cứu

Ví dụ máy phát triển đã có Git:

```bash
git clone https://github.com/inventree/InvenTree.git upstream-inventree
cd upstream-inventree
git checkout 1.7.6
git rev-parse HEAD
# Kỳ vọng: 0a803ef22a736a479439a73d4776ed26abb59924
```

Chạy baseline theo tài liệu upstream trong môi trường cách ly. Phiên bản backend, frontend, plugin, fixture và schema đều phải xuất phát từ cùng một snapshot, trừ khi ghi rõ ngoại lệ.

## Ghi nhận sai khác với upstream

Mỗi mục trong [ma trận tương thích](docs/compatibility/matrix.md) phải thuộc một trong các trạng thái: `Not assessed`, `Captured`, `Implementing`, `Verified`, `Accepted divergence` hoặc `Out of scope`. Chỉ chuyển `Verified` khi đã kiểm thử tự động với hai hệ thống hoặc tiêu chí tương đương được duyệt. `Accepted divergence` phải có lý do, tác động client và test bảo vệ.
