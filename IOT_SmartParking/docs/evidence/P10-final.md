# P10 — kiểm tra cuối

Thực thi 2026-11-29:

- API `dotnet build` sau P8: build thành công, 0 warning, 0 error.
- Test mặc định sau P8: 68 passed, 0 failed, 5 skipped (SQL integration không cấu hình connection string).
- Sau khi thêm metadata precision cho `BaselineCm`, test với `SMARTPARKING_SQLSERVER_TEST` trỏ tới `QL_BAIGIUXE_IOT_TEST`: 74 passed, 0 failed, 0 skipped.
- SQL Server thật `QL_BAIGIUXE_IOT_TEST` sau P7: 73 passed, 0 failed, 0 skipped.
- PIO sau firmware P7: gate,row_e,row_a,row_b,row_c,row_d đều SUCCESS, tổng 6 succeeded. Firmware gate và row_e đã được chép vào thư mục Wokwi.
- Simulator build: 0 warning, 0 error.
- Vừa chạy lại mỗi SQL script hai lần liên tiếp (4 lượt tổng), exit 0; mỗi DB có 40 ô, 15 bảng và 4 tài khoản seed.
- API verify mới chạy ngoài sandbox với DB test, `Encrypt=False`, cổng 5149 và MQTT client/topic riêng: schema validation thành công, MQTT kết nối HiveMQ và subscribe đủ 7 topic. `/api/slots`, `/api/system/time`, `/api/boundaries`, `/api/demo/devices` đều trả HTTP 200; `/api/slots` trả 40 ô, E3=250 cm; `/api/boundaries` trả danh sách rỗng trong DB test. Dừng tiến trình kiểm thử sau khi xác minh. Lượt chạy trong sandbox thất bại ở SSPI context và EventLog Access denied; đây là giới hạn quyền môi trường, không phải kết quả của lượt verify ngoài sandbox.
- Simulator lần đầu trong sandbox chạy scenario 6 ở OFFLINE MODE, không tính là gửi MQTT. Sau khi được cấp quyền mạng, scenario 6, scenario 2 (E1/E2 OCCUPIED, summary OVERLAP=0) và scenario 3 chạy thành công qua `broker.hivemq.com:1883`. Scenario 3 gửi `esp32_row_e` OFFLINE rồi ONLINE, yêu cầu resync và snapshot; log nhận phản hồi state/summary và retained boundary từ board. Gửi `state E3 250` sau đó để giải phóng ô do test tạo.
- Wokwi chưa chạy.
- Các output `bin/` và `obj/` thay đổi bởi build/test; không stage artifact generated.
- Danh sách nội dung và các thao tác thủ công còn lại ở `docs/BAO-CAO-CUOI.md`.
