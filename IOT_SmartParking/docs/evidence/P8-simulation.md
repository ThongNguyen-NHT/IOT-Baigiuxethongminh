# P8 — Mô phỏng bãi xe 2D

- Tạo `dashboard/simulation.html`: SVG nhìn từ trên, 40 ô, làn xe, 8 cảm biến giữa và 7 vạch hàng E, màu theo trạng thái API.
- Tải `/api/slots`, `/api/boundaries`, `/api/demo/devices`; SignalR nghe SlotUpdated, BoundaryUpdated, DeviceUpdated, AlertCreated; đồng hồ theo `/api/system/time`.
- Các thao tác demo dùng API hiện có và báo lỗi xung đột nếu hàng E đang do Wokwi điều khiển. Có nút mẫu xe lấn vạch/người trên vạch/hai xe/xóa, nhật ký và tải CSV.
- Liên kết mô phỏng 2D thêm trên admin, staff, customer, demo, gate, hardware.
- Audit follow-up: thêm link từ index; vẽ làn di chuyển, barie vào/ra, LCD cổng, CP1/CP2 và badge trạng thái board; boundary chuyển màu khi có vật; hành trình xe vào/rời E3 chạy bằng `requestAnimationFrame` và cập nhật ô qua API.
- Hành trình kiểm tra trước `isWokwiLive` của `esp32_row_e`; khi board Wokwi đang online thì dừng và yêu cầu dùng thanh trượt thật.
- Kiểm tra: `dotnet build backend/SmartParking.Api.csproj -p:UseAppHost=false -p:OutputPath=bin\verify\ -v minimal` thành công, 0 warning/error; `dotnet test ...` 68 passed, 5 SQL skipped; script inline qua `node --check`.
- Kiểm tra bổ sung: inline JS sau cập nhật qua `node --check`; `GET /simulation.html` và `/index.html` trên listener 5137 trả HTTP 200; link mô phỏng xuất hiện trên cả 7 trang dashboard.
- Giới hạn: chưa kiểm thử UI thật bằng trình duyệt; Computer Use không thể xác định URL tab Edge. Hành trình đặt chỗ/scan/quét mã/checkpoint có xác thực đơn chưa được nối thành quy trình đầy đủ trong sơ đồ.
- Audit tiếp theo: endpoint API mới xác nhận `/api/demo/devices` trả 200 ở cấu hình `DemoMode=false`; hành trình đơn thật vẫn cần thiết kế theo quyền Staff/Admin và chỉ bật các thao tác demo khi `DemoMode=true`.
