# Contributing to MyInvenTree

**Trạng thái:** Quy ước cho các PR tiếp theo; P0 có CI kiểm tra baseline/fixtures/spike và Task 5 có .NET foundation build/test pipeline.

## Trước khi thay đổi

1. Đọc [thiết kế đã duyệt](docs/superpowers/specs/2026-12-14-port-strategy-design.md), [roadmap](docs/roadmap.md) và [UPSTREAM.md](UPSTREAM.md).
2. Chọn một **use case** hoặc quyết định độc lập, không cố port toàn module bằng một PR lớn.
3. Nếu liên quan API/UI, xem [contract rules](docs/compatibility/contracts.md) và [parity matrix](docs/compatibility/matrix.md).
4. Nếu thay đổi schema, stock/order/build hoặc migration, bổ sung test case theo [testing strategy](docs/testing/strategy.md).
5. Quyết định kiến trúc khác với ADR đã Accepted phải được đề xuất và review trong ADR mới trước khi code.

## PR checklist

- [ ] Mô tả mục tiêu, use case, upstream reference (tag + path hoặc test) và mức parity mong muốn.
- [ ] Ghi rõ scope/ngoài scope, ảnh hưởng DB/API/UI/plugin và khả năng rollback.
- [ ] Tests fail trước khi fix với bug; tests pass sau thay đổi; có negative path, permission và concurrency nếu phù hợp.
- [ ] Không chứa dữ liệu production, token, mật khẩu, private keys hay file build lớn.
- [ ] Cập nhật fixtures/parity matrix khi thay contract hoặc hoàn tất use case.
- [ ] Dùng baseline có SHA, không so sánh ngẫu nhiên với phiên bản `latest`.
- [ ] Nếu copy upstream/frontend/assets: cập nhật attribution/license và kiểm tra dependencies.
- [ ] Cung cấp cách chạy test, kết quả, limitation còn lại và ảnh hưởng release gate.

## Definition of Done

Một PR hoàn tất nghiệp vụ phải qua validation, authorization, transaction boundaries và audit/traceability nếu có, có test ở đúng lớp và cập nhật documentation. Tham khảo [Definition of Done đầy đủ](docs/testing/strategy.md#6-definition-of-done-cho-một-use-case). Không đánh dấu `Verified` chỉ từ code review.

## Quy ước thiết kế

- Giữ domain độc lập API JSON/EF; HTTP adapter xử lý tương thích upstream.
- Inventory là chủ sở hữu tất cả stock mutations; các module khác gọi use case.
- Không thêm microservices/plugin host hoặc đổi framework UI nếu chưa có ADR.
- EF Core persistence dùng PostgreSQL integration tests cho constraint/concurrency; không dùng InMemory để khẳng định lock/transaction.
- Hạn chế “pure translation” 1:1 model Django. Port rule và outcome, tránh gắn nghiệp vụ vào controller.
- Commit nhỏ, tên dễ hiểu (ví dụ `docs: ...`, `feat(inventory): ...`, `test(compat): ...`).

## Các thư mục dự kiến

Mã nguồn .NET và frontend nằm trong `src/`; tests ở `tests/`; migrator dự kiến trong `tools/`, như mô tả ở [architecture overview](docs/architecture/overview.md). Task 5 tạo API/Core/Infrastructure và ba .NET test projects; xem [cách build/test](README.md#chạy-nền-tảng-net-p1-task-5).

## Báo lỗi tương thích

Để tái hiện: cung cấp source version, case ID, request/role/seed data được làm sạch, expected upstream, actual .NET, và ảnh hưởng nghiệp vụ. Không chia sẻ dữ liệu khách hàng hoặc access token trong GitHub issue công khai.

## Giấy phép

Repository dùng [MIT](LICENSE); ghi nguồn và nghĩa vụ thông báo khi sao chép upstream theo [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
