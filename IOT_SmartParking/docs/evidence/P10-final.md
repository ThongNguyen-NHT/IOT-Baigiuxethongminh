# P10 — kiểm tra cuối

Thực thi 2026-11-29:

- API `dotnet build` sau P8: build thành công, 0 warning, 0 error.
- Test mặc định sau P8: 68 passed, 0 failed, 5 skipped (SQL integration không cấu hình connection string).
- SQL Server thật `QL_BAIGIUXE_IOT_TEST` sau P7: 73 passed, 0 failed, 0 skipped.
- PIO sau firmware P7: gate,row_e,row_a,row_b,row_c,row_d đều SUCCESS, tổng 6 succeeded. Firmware gate và row_e đã được chép vào thư mục Wokwi.
- Simulator build: 0 warning, 0 error.
- Vừa chạy lại mỗi SQL script hai lần liên tiếp (4 lượt tổng), exit 0; mỗi DB có 40 ô, 15 bảng và 4 tài khoản seed.
- API startup bằng cấu hình máy bình thường không hoàn tất trong sandbox: SQL báo `The instance of SQL Server you attempted to connect to requires encryption but this machine does not support it.` Thử override connection string qua environment; tiếp tục thử `Encrypt=False`; khi chạy không elevated nhận `Failed to generate SSPI context`, sau đó logger EventLog báo `Access is denied`. Không đánh dấu startup sạch.
- Không chạy Simulator scenarios qua MQTT broker public ở lượt cuối để tránh ghi trạng thái vào broker/thiết bị dùng chung. Không chạy Wokwi.
- Hai output API `backend/bin/Debug/net8.0/SmartParking.Api.dll` và `.exe` còn modified do PID 32436 giữ khóa; thử `git restore` trả `unable to unlink old ... Invalid argument`. Không stage artifact generated.
- Danh sách nội dung và các thao tác thủ công còn lại ở `docs/BAO-CAO-CUOI.md`.
