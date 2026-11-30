# P8 — Mô phỏng bãi xe 2D

- Tạo `dashboard/simulation.html`: SVG nhìn từ trên, 40 ô, làn xe, 8 cảm biến giữa và 7 vạch hàng E, màu theo trạng thái API.
- Tải `/api/slots`, `/api/boundaries`, `/api/demo/devices`; SignalR nghe SlotUpdated, BoundaryUpdated, DeviceUpdated, AlertCreated; đồng hồ theo `/api/system/time`.
- Các thao tác demo dùng API hiện có và báo lỗi xung đột nếu hàng E đang do Wokwi điều khiển. Có nút mẫu xe lấn vạch/người trên vạch/hai xe/xóa, nhật ký và tải CSV.
- Liên kết mô phỏng 2D thêm trên admin, staff, customer, demo, gate, hardware.
- Audit follow-up: thêm link từ index; vẽ làn di chuyển, barie vào/ra, LCD cổng, CP1/CP2 và badge trạng thái board; boundary chuyển màu khi có vật; hành trình xe vào/rời E3 chạy bằng `requestAnimationFrame` và cập nhật ô qua API.
- Hành trình kiểm tra trước `isWokwiLive` của `esp32_row_e`; khi board Wokwi đang online thì dừng và yêu cầu dùng thanh trượt thật.
- Luồng xe tại cổng: một xe chờ ở cổng; khách có thể mở trang `customer.html` để đăng ký vị trí, hoặc chọn đơn đã có, chụp/chọn ảnh QR trên điện thoại hay nhập EntryCode cùng biển số. Khi mã hợp lệ, API mở barie; người vận hành ghi nhận xe qua barie, CP1, CP2 và xe chạy tới ô được trả về từ API. Ghi nhận gate/checkpoint dùng DemoMode hoặc token Staff/Admin; không tự ghi trạng thái cảm biến/ô.
- Nếu `esp32_row_e` đang Wokwi live, giao diện khóa sẵn các kịch bản cảm biến và giải thích dùng slider/tắt board; backend guard vẫn là lớp bảo vệ cuối.
- Hành trình sau CP2 vẽ dải LED vàng theo đúng đường xe chạy; tại ô có lựa chọn mô phỏng đỗ đúng hoặc lệch. Sau khi cảm biến trung tâm xác nhận đỗ, backend bật GREEN 3 giây rồi gửi OFF.
- Danh sách xe đã tới ô được lưu trong localStorage của trình duyệt và còn sau khi tải lại trang (F5); có thể chọn xe trước để đưa xe về ô đó và đổi lựa chọn đỗ đúng/lệch khi demo nhiều xe.
- Khi Wokwi đang sở hữu hàng E, lựa chọn đỗ trong 2D dùng endpoint DemoMode để chuyển đơn sang PARKED và cập nhật vé/đồng hồ gói qua SignalR; endpoint chỉ đổi trạng thái ô trong DB, không sửa số đo hoặc gửi lệnh tới board. QR đã dùng được báo rõ là mã một lần và xe mới cần đơn/mã mới.
- Endpoint mô phỏng cập nhật trạng thái ô thành OCCUPIED hoặc OVERLAP để sơ đồ/bộ đếm phản ánh lựa chọn. Check-in cho phép từ T−5 phút; sự kiện GuidePathUpdated vẽ dải LED gạch nối từ cổng tới ô trên sơ đồ 2D.
- Đơn ENTERED không còn hết hạn tìm ô sau khi qua cổng; checkpoint và thao tác báo kẹt không gia hạn một hạn chót không còn áp dụng.
- Kiểm tra: `dotnet build backend/SmartParking.Api.csproj -p:UseAppHost=false -p:OutputPath=bin\verify\ -v minimal` thành công, 0 warning/error; `dotnet test ...` 68 passed, 5 SQL skipped; script inline qua `node --check`.
- Kiểm tra bổ sung: inline JS sau cập nhật qua `node --check`; `GET /simulation.html` và `/index.html` trên listener 5137 trả HTTP 200; link mô phỏng xuất hiện trên cả 7 trang dashboard.
- Giới hạn: chưa kiểm thử UI thật bằng trình duyệt hoặc responsive 360px. Luồng đặt chỗ mở trang customer, còn luồng scan/checkpoint đã nối API; camera QR tùy hỗ trợ `BarcodeDetector` của trình duyệt và có fallback nhập mã.
