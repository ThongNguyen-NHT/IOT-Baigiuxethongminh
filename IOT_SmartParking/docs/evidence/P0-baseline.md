# P0 baseline — 2026-11-29

## Lệnh và đầu ra thực tế

- `dotnet build backend/SmartParking.Api.csproj` — lần chạy đầu thất bại vì file apphost bị khóa. Đã xác minh PID 29736 chạy đúng `backend/bin/Debug/net8.0/SmartParking.Api.exe`, dừng tiến trình dự án rồi chạy lại: **Build succeeded, 0 Warning(s), 0 Error(s), 2.70 s**.
- `dotnet test test/SmartParking.Tests/SmartParking.Tests.csproj` — **Passed 51, Failed 0, Skipped 3, Total 54, 4 s**. Các test SQL bị skip vì biến `SMARTPARKING_SQLSERVER_TEST` chưa được đặt.
- `pio run` — **6 succeeded in 00:01:06.814**: `gate` 12.391 s, `row_e` 10.845 s, `row_a` 11.273 s, `row_b` 9.933 s, `row_c` 10.688 s, `row_d` 11.683 s.
- `sqlcmd -S '.\SQLEXPRESS' -E -b -i QL_BAIGIUXE_IOT.sql` — chạy **2 lần liên tiếp**, cả hai exit code 0; mỗi lần báo 40 vị trí, 6 thiết bị và 4 tài khoản seed.
- `sqlcmd -S '.\SQLEXPRESS' -E -b -i QL_BAIGIUXE_IOT_TEST.sql` — chạy **2 lần liên tiếp**, cả hai exit code 0; mỗi lần báo 40 vị trí, 6 thiết bị và 4 tài khoản seed.

## Ghi chú

- SQL Server Express `MSSQL$SQLEXPRESS` đang chạy. `sqlcmd` sandbox ban đầu gặp lỗi TLS (`Encryption not supported on the client`); lệnh được chạy lại ở quyền được duyệt.
- Không khởi động Wokwi trong baseline. Không có tuyên bố nào rằng Wokwi đã chạy.
- Lệnh PlatformIO cũng build lại firmware. Bản Wokwi đã đồng bộ trước đó trong `wokwi/gate/` và `wokwi/row_e/`.
