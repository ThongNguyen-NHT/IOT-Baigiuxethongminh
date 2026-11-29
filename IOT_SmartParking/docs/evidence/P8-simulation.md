# P8 — Mô phỏng bãi xe 2D

- Tạo `dashboard/simulation.html`: SVG nhìn từ trên, 40 ô, làn xe, 8 cảm biến giữa và 7 vạch hàng E, màu theo trạng thái API.
- Tải `/api/slots`, `/api/boundaries`, `/api/demo/devices`; SignalR nghe SlotUpdated, BoundaryUpdated, DeviceUpdated, AlertCreated; đồng hồ theo `/api/system/time`.
- Các thao tác demo dùng API hiện có và báo lỗi xung đột nếu hàng E đang do Wokwi điều khiển. Có nút mẫu xe lấn vạch/người trên vạch/hai xe/xóa, nhật ký và tải CSV.
- Liên kết mô phỏng 2D thêm trên admin, staff, customer, demo, gate, hardware.
- Audit follow-up: thêm link từ index; vẽ làn di chuyển, barie vào/ra, LCD cổng, CP1/CP2 và badge trạng thái board; boundary chuyển màu khi có vật; hành trình xe vào/rời E3 chạy bằng `requestAnimationFrame` và cập nhật ô qua API.
- Hành trình kiểm tra trước `isWokwiLive` của `esp32_row_e`; khi board Wokwi đang online thì dừng và yêu cầu dùng thanh trượt thật.
- Luồng xe tại cổng: một xe chờ ở cổng; khách có thể mở trang `customer.html` để đăng ký vị trí, hoặc chọn đơn đã có, chụp/chọn ảnh QR trên điện thoại hay nhập EntryCode cùng biển số. Khi mã hợp lệ, API mở barie; người vận hành ghi nhận xe qua barie, CP1, CP2 và xe chạy tới ô được trả về từ API. Ghi nhận gate/checkpoint dùng DemoMode hoặc token Staff/Admin; không tự ghi trạng thái cảm biến/ô.
- Kiểm tra: `dotnet build backend/SmartParking.Api.csproj -p:UseAppHost=false -p:OutputPath=bin\verify\ -v minimal` thành công, 0 warning/error; `dotnet test ...` 68 passed, 5 SQL skipped; script inline qua `node --check`.
- Kiểm tra bổ sung: inline JS sau cập nhật qua `node --check`; `GET /simulation.html` và `/index.html` trên listener 5137 trả HTTP 200; link mô phỏng xuất hiện trên cả 7 trang dashboard.
- Giới hạn: chưa kiểm thử UI thật bằng trình duyệt hoặc responsive 360px. Luồng đặt chỗ mở trang customer, còn luồng scan/checkpoint đã nối API; camera QR tùy hỗ trợ `BarcodeDetector` của trình duyệt và có fallback nhập mã.
