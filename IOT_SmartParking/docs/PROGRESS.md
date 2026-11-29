# Tiến độ hoàn thiện đồ án Smart Parking

Cập nhật gần nhất: 2026-11-29

## Trạng thái các giai đoạn

- [x] P0 — Nền tảng và đo trạng thái hiện tại
- [x] P1 — Sửa lỗi đang tồn tại
- [x] P2 — Tài khoản và đăng nhập thật
- [x] P3 — Ứng dụng khách
- [x] P4 — Máy quét cổng
- [x] P5 — Phần cứng ảo
- [x] P7 — Cảm biến ranh giới hàng E
- [x] P6 — Nhân viên và quản trị
- [x] P8 — Mô phỏng 2D
- [x] P9 — Tài liệu
- [x] P10 — Kiểm tra cuối và báo cáo (có giới hạn môi trường nêu tại Bị chặn)

## Quyết định đã tự chọn

- Dùng nhánh `codex/hoan-thien`; không push.
- Giữ các thay đổi đã có trong workspace; chỉ sửa theo từng hạng mục, không xóa dữ liệu người dùng.
- Chế độ cảm biến mặc định là `Overhead`; không ghi `OVERLAP` suy đoán vào `ViTriDoXe.TrangThai`.
- Nếu thiếu GPIO cho đủ cảm biến ranh giới, ưu tiên phương án mô phỏng an toàn và ghi giới hạn phần cứng thay vì đổi chân hiện hữu.
- Không tuyên bố đã chạy Wokwi; việc chạy và thao tác thanh trượt sẽ nằm trong danh sách thao tác thủ công.

## Việc người dùng cần làm tay

- Chạy hai cửa sổ Wokwi và kiểm tra kéo cảm biến, đặc biệt 7 cảm biến ranh giới hàng E; xem `docs/wokwi-test.md`.
- Kiểm tra trực quan giao diện responsive và các hành trình nghiệp vụ trên trình duyệt; agent chỉ chạy build/test, không ghi nhận browser E2E.
- Xem `docs/BAO-CAO-CUOI.md` để có lệnh chạy và checklist thao tác đầy đủ.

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

- Baseline ban đầu bị sandbox chặn TLS/SQL; đã chạy lại các script và test cần mạng bằng quyền được duyệt. Các giới hạn còn lại được liệt kê bên dưới P10.

## Việc người dùng cần làm tay

- Chạy mô phỏng Wokwi trên VS Code/trình duyệt và kéo thanh trượt cảm biến; agent không thể điều khiển hoặc xác nhận Wokwi đã chạy.

### P1 — Hoàn tất

- API thực tế khởi động tại cổng 5137; đăng nhập admin và `GET /api/devices` trả 6 board, `GET /api/slots` trả 40 ô.
- Tìm ra validator cũ dùng tên bảng/cột sai; thay bằng so sánh toàn bộ ánh xạ EF. Bổ sung các bảng `PhuongTien`, `PhienGuiXe`, `ChiTietViTriDo` còn được API dùng vào cả hai script SQL. Đồng bộ độ dài khóa `MaViTri` với `ViTriDoXe`.
- API mới xác nhận schema chính: `Database schema validation succeeded. All EF-mapped tables and columns are present.`
- `QL_BAIGIUXE_IOT.sql` và `QL_BAIGIUXE_IOT_TEST.sql` đã chạy lại thành công sau sửa; mỗi DB có 15 bảng, 40 ô và 6 thiết bị.
- Test SQL thật: Passed 55, Failed 0, Skipped 0 (9 s) khi `SMARTPARKING_SQLSERVER_TEST` trỏ tới `QL_BAIGIUXE_IOT_TEST`.
- Simulator thêm scenario 5; chạy thật với HiveMQ gửi E1: 30, 60, 75, 150, 200, -1, NaN. MQTT phản hồi trạng thái/summary; API trả 40 ô. DB giữ trạng thái hợp lệ; kiểm tra `InvalidStatusCount=0`.
- API nhận telemetry retained cũ `distanceCm=201.7` từ broker khi khởi động; DB vì vậy có thể bị thiết bị đang hoạt động cập nhật ngay sau scenario. Hạn chế tác động dashboard/summary đã được áp dụng; kịch bản broker công cộng không cô lập được DB cuối cùng theo từng mẫu.
- `dotnet build backend/SmartParking.Api.csproj -p:UseAppHost=false -p:OutputPath=bin\\verify\\ -v minimal`: thành công, 0 warning, 0 error (3.01 s).
- `dotnet test test/SmartParking.Tests/SmartParking.Tests.csproj -p:UseAppHost=false -p:OutputPath=bin\\verify\\ -v minimal`: 51 passed, 0 failed, 4 skipped (SQL integration cần biến kết nối). Lượt test SQL thật ở trên: 55 passed, 0 failed, 0 skipped.
- Giảm log MQTT publish xuống Debug; chỉ phát bản tin cập nhật ô khi khoảng cách đổi ít nhất 1 cm hoặc trạng thái đổi; chỉ tải lại sơ đồ và phát summary khi trạng thái đổi. Giữ cập nhật khoảng cách trong DB mỗi bản tin.
- Đồng hồ `GET /api/system/time` trả `serverNowUtc` hậu tố Z và các trang index/admin/customer/staff đồng bộ mỗi 30 giây, cập nhật theo SignalR và có điều khiển reset thời gian trong demo. Trang `demo.html` đang có đồng hồ tua riêng.
- Evidence P1: `docs/evidence/P1-fixes.md`.

### P2 — Hoàn tất

- Trang `index.html` đã có đăng ký khách, đăng nhập, đăng xuất, điều hướng vai trò; nút đăng nhập nhanh được ẩn theo giá trị DemoMode từ `/api/system/time`.
- API có endpoint đổi mật khẩu; đã thêm thao tác đổi mật khẩu từ thẻ tài khoản đang đăng nhập.
- Admin đã có danh sách, tạo, khóa/mở khóa, đặt lại mật khẩu tài khoản; API ngăn tự khóa tài khoản hiện tại.
- Test `Test37_Authentication_Registration_UserManagement` bao phủ đăng ký, tài khoản trùng, đăng nhập, đổi mật khẩu và tạo/quản lý tài khoản admin.
- Xác minh P2: build 0 warning/error; test 51 passed, 0 failed, 4 SQL tests skipped (đã có lượt SQL test thật P1). Ghi nhận trong `docs/evidence/P2-accounts.md`.

### P3 — Hoàn tất

- `customer.html` có đặt chỗ, chọn gói 1h/2h/4h, chọn nhiều ô và nhập biển số từng xe (tối đa 3 xe), gợi ý biển số đã dùng, QR/tiền mặt (nút mô phỏng theo DemoMode), vé/QR entry, đồng hồ, dẫn đường, hủy đơn, kẹt xe, lịch sử lọc trạng thái và chính sách lỗi/kết thúc.
- PWA đăng ký service worker, cache app shell và nội dung tĩnh cùng origin; có banner báo offline. Giao diện CSS responsive hiện có; chưa kiểm tra trực quan trên thiết bị 360px.
- `dotnet build`: 0 warning/error. `dotnet test`: 51 passed, 0 failed, 4 SQL integration skipped (có lượt SQL thật ở P1).
- Evidence: `docs/evidence/P3-customer.md`.

### P4 — Hoàn tất

- Thêm `dashboard/gate.html`: tab cổng vào/ra, đăng nhập Staff/Admin ở vận hành; DemoMode cho phép kiosk mô phỏng không đăng nhập; chọn đơn khi có token, nhập EntryCode/biển số/mã đơn, gọi API scan thật/demo, hiển thị lý do, thao tác xác nhận xe qua cổng sau scan hợp lệ, đếm 60 giây, quay đầu, trạng thái barie và 10 lượt gần nhất trong phiên.
- Cổng ra cho phép xác nhận đã thu phí quá giờ khi Staff/Admin đăng nhập. Không tự gọi `pass` khi scan thất bại; thao tác xe qua cổng chỉ bật khi scan vào trả thành công.
- JavaScript `gate.html` qua `node --check`; build 0 warning/error; test 51 pass, 0 fail, 4 SQL skipped.
- Giới hạn: danh sách scan chỉ lưu trong phiên trình duyệt; không có camera/BarcodeDetector và không thử nghiệm UI end-to-end. Wokwi không chạy.
- Evidence: `docs/evidence/P4-gate.md`.

### P5 — Hoàn tất

- Thêm `dashboard/hardware.html`: 40 ô, đọc SensorMode/cự ly/chiều cao ước tính, chọn xe vào/rời/bảo trì, 6 board và nút cắt/cấp điện; DemoMode off thì khóa trang.
- `GET /api/demo/devices` trả tình trạng board cùng cờ Wokwi đang online trong phiên. `POST /api/demo/slot/state` trả HTTP 409 khi thao tác ô hàng E mà `esp32_row_e` đang online.
- Test `HardwareSimulation_GuardsRowEOnlyWhileWokwiIsOnline`: bốn tổ hợp E online/offline, A online, slot rỗng. Build 0 warning/error; test 55 pass, 4 SQL skipped. JS page qua `node --check`.
- Evidence: `docs/evidence/P5-hardware.md`.

### P7 — Hoàn tất

- SensorMode Overhead với baseline riêng từng ô, hiệu chuẩn 10 mẫu, dung sai 15 cm; Horizontal còn hỗ trợ.
- Hàng E firmware có 8 cảm biến giữa ô và 7 cảm biến vạch; ranh giới debounce 8 giây, retained state và snapshot. Cập nhật `wokwi/row_e/diagram.json`, firmware gate/row_e đã build và chép vào thư mục Wokwi.
- Backend xử lý trạng thái vạch, cảnh báo vật trên vạch/đỗ lấn nghi ngờ, cập nhật OVERLAP trong hai ô khi cảm biến vạch ổn định; chỉ dùng 9 trạng thái hợp lệ. Có API `/api/boundaries`, hiệu chuẩn ô/hàng và demo boundary.
- Simulator có lệnh `boundary` và scenario 6. Test mặc định: 68 passed, 0 failed, 5 SQL skipped; SQL Server thật `QL_BAIGIUXE_IOT_TEST`: 73 passed, 0 failed, 0 skipped.
- `dotnet build` API và simulator: 0 warning, 0 error. `pio run` đủ gate,row_a..row_e: 6 succeeded. Không chạy Wokwi.
- Quyết định: sensor boundary báo OVERLAP chính thức chỉ ở hàng E có phần cứng boundary; Overhead các hàng khác không suy luận OVERLAP từ khoảng cách.
- Evidence: `docs/evidence/P7-sensors.md`.

### P6 — Hoàn tất

- Đã xác minh staff có danh sách việc ưu tiên, thu tiền mặt/CashCode, xe trong bãi/quá giờ, mở khóa mã và cảnh báo; admin có đơn/tìm kiếm/chi tiết, biểu đồ SVG và CSV, thiết bị, barie, tài khoản, bảo trì và hiệu chuẩn.
- Evidence: `docs/evidence/P6-operations.md`. Chưa kiểm thử giao diện trên trình duyệt.

### P8 — Hoàn tất

- `simulation.html` có SVG 40 ô, làn, barie/LCD, CP1/CP2, 15 cảm biến hàng E, board badges, API + SignalR, giờ server, demo, nhật ký CSV. Xe vào/rời E3 chuyển động bằng requestAnimationFrame và cập nhật API; kiểm tra Wokwi row E online trước thao tác.
- Link mô phỏng hiện có trên cả 7 trang dashboard. JS qua `node --check`; `simulation.html` và `index.html` HTTP 200 trên listener 5137.
- Hành trình xác thực đơn, scan cổng, checkpoint và UI browser E2E vẫn chưa kiểm thử/hoàn tất.
- Evidence: `docs/evidence/P8-simulation.md`.

### P9 — Hoàn tất

- Có checklist 14 hành trình, kiểm thử simulation 2D, README/PROJECT_STRUCTURE cập nhật, báo cáo cuối và tài liệu vị trí cảm biến/giới hạn.
- Evidence/tài liệu: `docs/KIEM-THU-THU-CONG.md`, `docs/KIEM-THU-MO-PHONG-2D.md`, `docs/BAO-CAO-CUOI.md`.

### P10 — Audit cuối

- Build API 0 warning/error; default tests 68 passed/5 skipped; SQL thật 73 passed/0 failed; PIO 6/6; Simulator build 0 warning/error.
- Bốn lượt sqlcmd chạy thành công (main hai lần, test hai lần), mỗi DB 40 ô, 15 bảng, 4 tài khoản.
- API khởi động trên 5149 bị chặn khi SQL connection cần encryption không khả dụng trong sandbox; override Encrypt=False cho lỗi SSPI, logger EventLog tiếp tục báo Access denied. Không dùng log này để kết luận API start sạch.
- Simulator scenarios 2 (Overhead nghi ngờ), 3 (OFFLINE→ONLINE/resync đúng `esp32_row_e`) và 6 (E3/B34) đã chạy qua MQTT public; log nhận retained từ board và phản hồi trạng thái/summary. Sau đó gửi E3=250 để dọn trạng thái do scenario tạo. Không chạy Wokwi.
- Evidence: `docs/evidence/P10-final.md`.

## Bị chặn

- API startup sạch trong phiên agent: `dotnet run --no-build ... --urls http://127.0.0.1:5149` log `The instance of SQL Server you attempted to connect to requires encryption but this machine does not support it.`; thử override `ConnectionStrings__SmartParkingConnection` và thử tham số connection string `Encrypt=False`, lượt sau log `Failed to generate SSPI context`; logger Windows EventLog báo `Access is denied`. Cổng mặc định 5137 không có listener theo lần kiểm tra; file exe bị PID 32436 khóa nhưng không dừng vì không xác nhận tiến trình đang chiếm cổng 5137. Giữ các test SQL thật đạt 73/73 làm kiểm chứng DB thay thế.
- Lượt API elevated với DB test đã qua schema validation và báo listening `127.0.0.1:5149`, nhưng log `fail` khi MQTT publish vì broker ngắt client trong lúc resync. Có PID 32436 của API cùng repo đang chạy; nhiều khả năng hai tiến trình dùng cùng MQTT ClientId gây kick qua lại. Dừng lượt test và giữ API PID 32436 đang nghe 5137; vì vậy chưa thể xác nhận startup sạch không có `fail:`.
- Git restore output build thất bại cho `backend/bin/Debug/net8.0/SmartParking.Api.dll` và `.exe` với `unable to unlink old ... Invalid argument` do tiến trình đang giữ khóa; hai artifact generated này còn modified, không được stage. Các source/docs đã commit.
- Wokwi cần người dùng kiểm tra thủ công theo `docs/wokwi-test.md`; simulator MQTT scenario 2/3/6 đã chạy thật như ghi ở trên.
