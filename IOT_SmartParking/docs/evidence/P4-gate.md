# P4 — Máy quét cổng

- Tạo `dashboard/gate.html` gọi các API hiện có trong `GateController` và `DemoController`.
- Chế độ bình thường yêu cầu đăng nhập Staff/Admin; DemoMode cho phép dùng kiosk công khai. Đơn có thể chọn từ API staff hoặc nhập mã đơn thủ công; cổng vào đọc EntryCode và biển số; cổng ra dùng mã đơn/biển số.
- Luồng vào chỉ hiện nút xác nhận qua barie sau khi API scan báo hợp lệ. Nút này gọi pass endpoint tương ứng; thất bại hiển thị lỗi và không ghi nhận pass. Có đồng hồ transit, hành động xe quay đầu và trạng thái barie.
- Quét ra có nút xác nhận thu phí khi API báo cần Staff và đã đăng nhập.
- Xác minh: trích JavaScript trang gate sang tệp tạm và `node --check` thành công; backend build 0 warnings/errors; test 51 passed, 0 failed, 4 SQL tests skipped.
- Không có kiểm tra trình duyệt, camera barcode, Wokwi hoặc luồng E2E ở giai đoạn này. Nhật ký 10 lượt lưu trong bộ nhớ trang đến khi đóng tab.
