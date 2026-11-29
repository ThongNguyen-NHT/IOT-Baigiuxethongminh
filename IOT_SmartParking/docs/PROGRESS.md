# Tiến độ hoàn thiện đồ án Smart Parking

Cập nhật gần nhất: 2026-11-29

## Trạng thái các giai đoạn

- [x] P0 — Nền tảng và đo trạng thái hiện tại
- [ ] P1 — Sửa lỗi đang tồn tại
- [ ] P2 — Tài khoản và đăng nhập thật
- [ ] P3 — Ứng dụng khách
- [ ] P4 — Máy quét cổng
- [ ] P5 — Phần cứng ảo
- [ ] P7 — Cảm biến ranh giới hàng E
- [ ] P6 — Nhân viên và quản trị
- [ ] P8 — Mô phỏng 2D
- [ ] P9 — Tài liệu
- [ ] P10 — Kiểm tra cuối và báo cáo

## Quyết định đã tự chọn

- Dùng nhánh `codex/hoan-thien`; không push.
- Giữ các thay đổi đã có trong workspace; chỉ sửa theo từng hạng mục, không xóa dữ liệu người dùng.
- Chế độ cảm biến mặc định là `Overhead`; không ghi `OVERLAP` suy đoán vào `ViTriDoXe.TrangThai`.
- Nếu thiếu GPIO cho đủ cảm biến ranh giới, ưu tiên phương án mô phỏng an toàn và ghi giới hạn phần cứng thay vì đổi chân hiện hữu.
- Không tuyên bố đã chạy Wokwi; việc chạy và thao tác thanh trượt sẽ nằm trong danh sách thao tác thủ công.

## Kết quả thực thi

### P0 — Đang chạy baseline

- Đã đọc hướng dẫn repository được cung cấp, `README.md`, `PROJECT_STRUCTURE.md` và các tài liệu trong `docs/`.
- Nhánh: `codex/hoan-thien`.
- `dotnet build backend/SmartParking.Api.csproj`: lần đầu lỗi `MSB3021` vì `SmartParking.Api.exe` đang bị tiến trình PID 29736 khóa. Đã xác minh executable nằm trong repo (`backend/bin/Debug/net8.0/SmartParking.Api.exe`), dừng đúng tiến trình dự án, chạy lại thành công: 0 warning, 0 error (2.70 s).
- `dotnet test test/SmartParking.Tests/SmartParking.Tests.csproj`: Passed 51, Failed 0, Skipped 3, Total 54 (4 s). Ba test SQL bị skip vì chưa đặt `SMARTPARKING_SQLSERVER_TEST`.
- `pio run`: 6 succeeded (`gate`, `row_e`, `row_a`, `row_b`, `row_c`, `row_d`), 1:06.814.
- `sqlcmd -S '.\\SQLEXPRESS' -E -b -i QL_BAIGIUXE_IOT.sql`: thành công hai lần liên tiếp; mỗi lần xác nhận 40 ô, 6 thiết bị, 4 tài khoản seed.
- `sqlcmd -S '.\\SQLEXPRESS' -E -b -i QL_BAIGIUXE_IOT_TEST.sql`: thành công hai lần liên tiếp; mỗi lần xác nhận 40 ô, 6 thiết bị, 4 tài khoản seed.
- `sqlcmd` trong sandbox ban đầu lỗi TLS; chạy lại ở quyền được duyệt và thành công. Không có dữ liệu ứng dụng bị xóa; các script cập nhật schema/seed.
- Evidence: `docs/evidence/P0-baseline.md`.

## Bị chặn

- Chưa có.

## Việc người dùng cần làm tay

- Chạy mô phỏng Wokwi trên VS Code/trình duyệt và kéo thanh trượt cảm biến; agent không thể điều khiển hoặc xác nhận Wokwi đã chạy.
