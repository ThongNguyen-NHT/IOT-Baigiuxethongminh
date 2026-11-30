# Báo cáo cuối — IoT Smart Parking

## Trang và chức năng

- `index.html`: đăng ký/đăng nhập, điều hướng theo vai trò, demo login khi DemoMode.
- `customer.html`: đặt chỗ nhiều xe, thanh toán demo/tiền mặt, vé, lịch sử, gia hạn/kẹt xe và PWA offline shell.
- `gate.html`: kiosk cổng vào/ra, scan, xác nhận xe qua sau khi scan hợp lệ, trạng thái barie.
- `staff.html`: ưu tiên nghiệp vụ, thu tiền mặt/CashCode, xe trong bãi, OVERSTAY, mở khóa và cảnh báo.
- `admin.html`: 40 ô, đơn/tài khoản/thiết bị/alert/barie, biểu đồ SVG/CSV, bảo trì, hiệu chuẩn cảm biến.
- `hardware.html`: mô phỏng 6 board và thao tác ô; tránh ghi đè hàng E khi Wokwi đang online.
- `demo.html`: kịch bản nghiệp vụ tổng hợp và reset demo.
- `simulation.html`: sơ đồ SVG 40 ô, trạng thái API/SignalR, cảm biến giữa/vạch hàng E, kịch bản thử, log CSV.

## Thay đổi theo giai đoạn

- P0: `docs/PROGRESS.md`, `docs/evidence/P0-baseline.md` ghi baseline thật.
- P1: API schema validation, MQTT/resync/logging, time offset, simulator và test.
- P2: đăng ký, đổi mật khẩu, quản lý tài khoản; `docs/evidence/P2-accounts.md`.
- P3: customer nhiều xe, lịch sử, offline shell; `docs/evidence/P3-customer.md`.
- P4: kiosk `gate.html`; `docs/evidence/P4-gate.md`.
- P5: `hardware.html` và khóa điều khiển ô E; `docs/evidence/P5-hardware.md`.
- P7: Overhead baseline/calibration, 15 sensor row E, boundary MQTT/API/SignalR, simulator; firmware được build và copy đến hai thư mục Wokwi; `docs/evidence/P7-sensors.md`.
- P6/P8: thao tác staff/admin và `simulation.html`; `docs/evidence/P6-operations.md`, `P8-simulation.md`.
- P9: checklist, báo cáo kỹ thuật và hướng dẫn chạy được liên kết trong README.

## Tình huống, test, demo

| Tình huống | Test chính | Demo |
|---|---|---|
| Ngưỡng Overhead/Horizontal, baseline | `OverheadSensorTests` theories | Wokwi slider / hardware |
| Boundary stable/resolved và trạng thái hợp lệ | `BoundaryStateOverhead_UpdatesTwoSlotsAndResolvesFromCenterSensors` (SQL) | simulation hoặc slider hàng E |
| Hiệu chuẩn 10 mẫu/dung sai | `OverheadSensorTests` calibration tests | Admin → Hiệu chuẩn |
| Không ghi đè Wokwi | `HardwareSimulation_GuardsRowEOnlyWhileWokwiIsOnline` | Hardware/Simulation |
| Quản lý tài khoản và đơn | `Test37_Authentication_Registration_UserManagement` và tests booking | index/customer/admin |
| Cổng, thời gian, MQTT | tests trong suite hiện có | gate + Wokwi/Simulator |

Lượt SQL tích hợp mới nhất sau mapping precision baseline: 74 passed, 0 failed, 0 skipped. Lượt mặc định trước đó: 68 passed, 5 SQL skipped.

## Phần mô phỏng

Board A–D, ALPR, QR/chuyển khoản và thao tác xe là mô phỏng; broker HiveMQ là public. Hàng E firmware và mạch Wokwi đã chuẩn bị nhưng Wokwi chưa chạy trong phiên này. Trang simulation 2D hiện có luồng chọn đăng ký vị trí hoặc quét EntryCode/biển số, xác nhận qua barie, qua checkpoint và đi tới ô đã đặt; giao diện này chưa được xác minh bằng browser E2E.

## Năm rủi ro còn lại

1. Đỗ lấn ngang không thể xác nhận với cảm biến treo giữa ô; boundary demo chỉ áp dụng hàng E.
2. HC-SR04 bị nhiễu bởi bề mặt nghiêng, vật mềm, môi trường và crosstalk 15 cảm biến.
3. Mạng MQTT public không đảm bảo riêng tư/availability và có thể có retained telemetry ngoài demo.
4. Dashboard chưa được chạy browser E2E hoặc kiểm tra thật ở màn hình 360px.
5. API verify mới đã qua schema validation, kết nối MQTT và trả HTTP 200 cho bốn endpoint chính bằng DB test. Lượt chạy trong sandbox bị giới hạn bởi SSPI/EventLog; lượt xác minh ngoài sandbox hoàn tất.

## Việc người dùng cần làm tay

Từ PowerShell trong `E:\IOT\IOTCODE\IOT_SmartParking`:

1. Dừng API đang chạy trong cửa sổ của chính nó, sau đó khởi động: `dotnet run --project backend/SmartParking.Api.csproj`. Nếu cổng bận, xác nhận PID thuộc `backend\bin\Debug\net8.0\SmartParking.Api.exe`; không tắt tiến trình khác.
2. Mở `wokwi/gate` và `wokwi/row_e`; Stop rồi Start từng mô phỏng để nạp firmware bin mới. Mở Serial Monitor kiểm tra MQTT online/snapshot.
3. Mở `http://localhost:5137/demo.html`, đăng nhập demo và chọn “Đặt lại dữ liệu demo”.
4. Chạy từng bước trong `docs/KIEM-THU-THU-CONG.md`; kéo 8 cảm biến giữa ô và 7 cảm biến ranh giới trong row_e theo `docs/wokwi-test.md`.
5. Nếu `dotnet run` báo 5137 bận, kiểm tra PID trước. Nếu sqlcmd không tìm instance, dùng `sqlcmd -S ".\SQLEXPRESS" -E -b -i QL_BAIGIUXE_IOT.sql`. Nếu Wokwi báo sai đường dẫn, mở thư mục `wokwi/gate` hoặc `wokwi/row_e` có `wokwi.toml`, không mở root. Firmware cũ thì Stop/Start lại và xác minh ngày/tệp bin. Retained cũ thì dùng lệnh hướng dẫn `dotnet run --project tools/SmartParking.Simulator -- clear-retained` (chạy trong thư mục repo). Nếu SignalR ngắt, tải lại trang sau khi xác nhận backend và MQTT online.

Lệnh kiểm thử: `dotnet build backend/SmartParking.Api.csproj`; `dotnet test test/SmartParking.Tests/SmartParking.Tests.csproj`; `pio run` (6 env); SQL tích hợp: đặt `SMARTPARKING_SQLSERVER_TEST` tới DB `QL_BAIGIUXE_IOT_TEST` rồi chạy `dotnet test`.
