# Checkpoint công việc Smart Parking

Cập nhật: 2026-11-29. Nhánh: `codex/hoan-thien`. Chưa push. Mục tiêu P0–P10 vẫn đang mở; không coi là hoàn tất cho tới khi các phần còn thiếu bên dưới được xử lý hoặc xác nhận rõ là thao tác tay.

## Đã làm

- **P0:** baseline đã ghi tại `docs/evidence/P0-baseline.md`; đã chạy build/test/PIO và chạy mỗi script SQL hai lần.
- **P1:** sửa schema validation, MQTT/resync/logging và đồng bộ thời gian; có evidence `P1-fixes.md`.
- **P2:** đăng ký/đăng nhập/đổi mật khẩu và quản lý tài khoản; có `P2-accounts.md`.
- **P3:** trang customer hỗ trợ đặt nhiều xe, lịch sử và offline shell; có `P3-customer.md`.
- **P4:** kiosk cổng `dashboard/gate.html`; có `P4-gate.md`.
- **P5:** phần cứng ảo `dashboard/hardware.html`, guard không ghi đè row E khi Wokwi live; có `P5-hardware.md`.
- **P7:** overhead/baseline hiệu chuẩn, 15 cảm biến hàng E, boundary MQTT/API/SignalR và simulator; firmware đã build/copy vào Wokwi; có `P7-sensors.md`.
- **P6:** xác minh chức năng staff/admin hiện có; có `P6-operations.md`.
- **P8:** `dashboard/simulation.html`, 40 ô, cảm biến/vạch E, barie/LCD/checkpoint/board badges, SignalR/API, hành trình demo E3; link có trên 7 trang. Sửa thêm link trang chính và bảo vệ hành trình tránh thao tác khi Wokwi đang online.
- **P9:** checklist thủ công, checklist mô phỏng, README/PROJECT_STRUCTURE, tài liệu phần cứng và `docs/BAO-CAO-CUOI.md`.
- **P10:** evidence cuối ở `docs/evidence/P10-final.md`; simulator scenarios 2, 3, 6 đã thật sự kết nối HiveMQ, scenario 3 dùng `esp32_row_e`, sau đó gửi E3=250 cm.
- Các commit gần nhất: `f301fa0` (P8 follow-up), `f2b1688`, `524d50a`, `82fdb90`, `01430aa`, `63c73c4`, `991b2df`, `b0d0463`. Xem `git log --oneline` để lấy danh sách đầy đủ. Không có commit nào được push.

## Kết quả kiểm tra đã có

- API build: 0 warning/error trong lượt build verify trước khi thêm mapping precision baseline.
- Test: 68 passed, 5 SQL skipped; SQL Server `QL_BAIGIUXE_IOT_TEST`: 73 passed, 0 failed, 0 skipped trước test precision mới.
- PIO: 6/6 môi trường thành công; Simulator build thành công.
- SQL scripts: main hai lần, test hai lần; mỗi DB 40 ô, 15 bảng, 4 tài khoản.
- API binary cũ trên port 5137 trả `GET /api/slots` 200. API mới build sang `bin/verify` đã qua schema validation và nghe port 5149 khi chạy với DB test, nhưng lượt đầu dùng DLL cũ cho thấy `/api/demo/devices` và `/api/boundaries` 401. Nguyên nhân khả dĩ là binary `bin/Debug` cũ; cần xác minh lại bằng DLL build mới.
- P8 JS inline qua `node --check`; `/simulation.html` và `/index.html` trên port 5137 trả HTTP 200. Computer Use không xác định được URL Edge; chưa có visual/browser E2E.

## Việc đang làm dở khi checkpoint được ghi

- Bổ sung `BaselineCm.HasPrecision(8,2)` vào `backend/Data/SmartParkingDbContext.cs` vì lần chạy API DLL mới phát cảnh báo EF truncation.
- Thêm test metadata `SlotBaseline_UsesDecimalPrecisionAndScaleFromSqlSchema` trong `test/SmartParking.Tests/OverheadSensorTests.cs`.
- Đang chạy `dotnet test test/SmartParking.Tests/SmartParking.Tests.csproj -p:UseAppHost=false -p:OutputPath=bin\verify\ -v minimal`. Lấy kết quả từ terminal phiên hiện tại; nếu phiên mất, chạy lại.
- Các chỉnh sửa P8 gần nhất (index, simulation, progress, evidence) cần kiểm tra diff, hoàn tất test cú pháp và commit.

## Chưa làm / còn giới hạn

- Xác minh lại API build mới (`backend/bin/verify/SmartParking.Api.dll`) trên port 5149; kiểm tra `/api/slots`, `/api/system/time`, `/api/boundaries`, `/api/demo/devices`, bảo đảm không có `fail:`. Dùng DB test, MQTT prefix/client id riêng; dừng đúng tiến trình test sau kiểm tra.
- API PID cũ 32436 giữ port 5137 và khóa `backend/bin/Debug/net8.0/SmartParking.Api.dll/.exe`. Không dừng nếu chưa xác nhận chắc nó là tiến trình cần thay thế. Hai artifact này đang modified và không được stage.
- `dashboard/simulation.html` chưa nối quy trình có đơn thật: chọn đơn PAID, scan/EntryCode, pass, checkpoint, dẫn đường và vào ô; chưa có chuyển động vào/ra theo order.
- Chưa browser E2E/responsive 360px; Wokwi chưa chạy. Người dùng cần Stop/Start Wokwi gate và row_e, kéo 8 slider giữa ô và 7 slider boundary, xem Serial Monitor.
- Báo cáo còn 5 rủi ro chính và thao tác tay trong `docs/BAO-CAO-CUOI.md`; kiểm tra lại các nội dung có mâu thuẫn sau lần audit mới nhất.
- `docs/PROGRESS.md` có một vài ghi nhận lịch sử cũ; vừa sửa mâu thuẫn “chưa chạy simulator” nhưng nên rà toàn bộ để tách kết quả lịch sử với audit cuối.

## Tiếp tục từ đây

1. Nhận kết quả test phiên đang chạy; nếu đã kết thúc thì xác nhận handle, không khởi động trùng.
2. Xem `git status --short` và `git diff`; hoàn tất source/test/doc mới.
3. Build/test API; chạy SQL integration nếu cần; test PIO không cần chạy lại trừ khi firmware đổi.
4. Chạy DLL verify mới bằng DB test, MQTT topic prefix/client id riêng; xác nhận API và endpoint 200/đúng trạng thái, không `fail:`; dừng tiến trình test.
5. Commit các chỉnh sửa P8/P10 theo giai đoạn; tuyệt đối không stage `bin/`, `obj/`.
6. Cập nhật `docs/PROGRESS.md`, evidence và báo cáo cuối bằng kết quả thật. Chỉ kết thúc goal khi đủ yêu cầu hoặc blocker đã audit đạt ngưỡng.
