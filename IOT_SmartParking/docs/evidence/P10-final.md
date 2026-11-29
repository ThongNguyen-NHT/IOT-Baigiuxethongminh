# P10 — kiểm tra cuối

Thực thi 2026-11-29:

- API `dotnet build` sau P8: build thành công, 0 warning, 0 error.
- Test mặc định sau P8: 68 passed, 0 failed, 5 skipped (SQL integration không cấu hình connection string).
- SQL Server thật `QL_BAIGIUXE_IOT_TEST` sau P7: 73 passed, 0 failed, 0 skipped.
- PIO sau firmware P7: gate,row_e,row_a,row_b,row_c,row_d đều SUCCESS, tổng 6 succeeded. Firmware gate và row_e đã được chép vào thư mục Wokwi.
- Simulator build: 0 warning, 0 error.
- Vừa chạy lại mỗi SQL script hai lần liên tiếp (4 lượt tổng), exit 0; mỗi DB có 40 ô, 15 bảng và 4 tài khoản seed.
- API startup bằng cấu hình máy bình thường không hoàn tất trong sandbox: SQL báo `The instance of SQL Server you attempted to connect to requires encryption but this machine does not support it.` Thử override connection string qua environment; tiếp tục thử `Encrypt=False`; khi chạy không elevated nhận `Failed to generate SSPI context`, sau đó logger EventLog báo `Access is denied`. Không đánh dấu startup sạch.
- Lượt elevated với DB `QL_BAIGIUXE_IOT_TEST`, `Encrypt=False`, cổng 5149 đã qua `Database schema validation succeeded` và Kestrel báo listening. MQTT sau đó log `fail` khi publish resync trong lúc broker ngắt kết nối. API PID 32436 cùng repo đang giữ cổng 5137 và có thể dùng cùng MQTT ClientId; đây là nguyên nhân khả dĩ của việc broker kick client. Dừng tiến trình kiểm thử tạm, không dừng PID 32436. `/api/slots` trên listener 5137 trả HTTP 200 từ tiến trình đang chạy; đó là binary cũ trước P7 nên không tính là kiểm tra API mới.
- Simulator lần đầu trong sandbox chạy scenario 6 ở OFFLINE MODE, không tính là gửi MQTT. Sau khi được cấp quyền mạng, scenario 6, scenario 2 (E1/E2 OCCUPIED, summary OVERLAP=0) và scenario 3 chạy thành công qua `broker.hivemq.com:1883`. Scenario 3 gửi `esp32_row_e` OFFLINE rồi ONLINE, yêu cầu resync và snapshot; log nhận phản hồi state/summary và retained boundary từ board. Gửi `state E3 250` sau đó để giải phóng ô do test tạo.
- Wokwi chưa chạy.
- Hai output API `backend/bin/Debug/net8.0/SmartParking.Api.dll` và `.exe` còn modified do PID 32436 giữ khóa; thử `git restore` trả `unable to unlink old ... Invalid argument`. Không stage artifact generated.
- Danh sách nội dung và các thao tác thủ công còn lại ở `docs/BAO-CAO-CUOI.md`.
