# P6 — Nhân viên và quản trị

Đã kiểm tra mã hiện có và xác nhận các trang/tính năng sau.

- `dashboard/staff.html`: hàng đợi ưu tiên, đơn chờ thu tiền mặt và cấp CashCode, xe trong bãi/quá giờ, mở khóa EntryCode, xử lý hết ô/kẹt xe, cảnh báo realtime.
- `dashboard/admin.html`: danh sách đơn lọc và chi tiết, biểu đồ SVG doanh thu/lấp đầy, xuất CSV, tài khoản, cảnh báo, thiết bị/barie, bảo trì và hiệu chuẩn ô.
- P7 thêm điều khiển hiệu chuẩn baseline 10 mẫu trong admin.
- Build API: 0 warning, 0 error. Test sau tích hợp P8 chưa thay đổi backend: 68 passed, 5 SQL skipped trong lượt không connection string; SQL thật ở P7 đạt 73/73.
- Giới hạn: chưa chạy kiểm thử trực quan trên trình duyệt/điện thoại.
