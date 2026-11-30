# P3 — Ứng dụng khách

- Đã kiểm tra source `dashboard/customer.html`, booking/payment controllers and DTOs: đặt chỗ một hoặc nhiều ô bằng `DanhSachViTri`, chọn gói 1h/2h/4h, biển số theo từng xe, bảng ô khả dụng, payment transfer/cash, vé EntryCode QR, hướng dẫn đèn, hủy/traffic jam, danh sách và chi tiết lịch sử.
- Thanh toán thành công nay mở trực tiếp vé tương ứng và cuộn tới QR/EntryCode, để khách đưa mã ra camera barie.
- Cải tiến trong P3: chọn tối đa 3 ô trong dashboard và nhập biển số riêng, lưu gợi ý biển số bằng localStorage, lọc lịch sử theo trạng thái, hiển thị lý do ô không chọn được trong tooltip.
- PWA service worker lưu app shell `/customer.html`, stylesheet, script và manifest; cache các tài nguyên cùng origin sau khi tải; hiển thị banner offline. Không có test trình duyệt hoặc kiểm tra thiết bị 360 px trong lượt này.
- `dotnet build backend/SmartParking.Api.csproj -p:UseAppHost=false -p:OutputPath=bin\verify\ -v minimal`: succeeded, 0 warnings, 0 errors.
- `dotnet test test/SmartParking.Tests/SmartParking.Tests.csproj -p:UseAppHost=false -p:OutputPath=bin\verify\ -v minimal`: 51 passed, 0 failed, 4 skipped (SQL integration not configured for this run).
