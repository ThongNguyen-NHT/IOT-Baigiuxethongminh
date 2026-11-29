# P8 — Mô phỏng bãi xe 2D

- Tạo `dashboard/simulation.html`: SVG nhìn từ trên, 40 ô, làn xe, 8 cảm biến giữa và 7 vạch hàng E, màu theo trạng thái API.
- Tải `/api/slots`, `/api/boundaries`, `/api/demo/devices`; SignalR nghe SlotUpdated, BoundaryUpdated, DeviceUpdated, AlertCreated; đồng hồ theo `/api/system/time`.
- Các thao tác demo dùng API hiện có và báo lỗi xung đột nếu hàng E đang do Wokwi điều khiển. Có nút mẫu xe lấn vạch/người trên vạch/hai xe/xóa, nhật ký và tải CSV.
- Liên kết mô phỏng 2D thêm trên admin, staff, customer, demo, gate, hardware.
- Kiểm tra: `dotnet build backend/SmartParking.Api.csproj -p:UseAppHost=false -p:OutputPath=bin\verify\ -v minimal` thành công, 0 warning/error; `dotnet test ...` 68 passed, 5 SQL skipped; script inline qua `node --check`.
- Giới hạn: chưa kiểm thử UI thật bằng trình duyệt; animation quy trình đặt chỗ/cổng chưa được triển khai như mô phỏng chuyển động liên tục.
