# P7 — cảm biến overhead và ranh giới

Kiểm tra thực tế trong môi trường phát triển ngày 2026-11-29.

- `dotnet build backend/SmartParking.Api.csproj -p:UseAppHost=false -p:OutputPath=bin\verify\ -v minimal`: thành công, 0 warning, 0 error.
- `dotnet build tools/SmartParking.Simulator/SmartParking.Simulator.csproj -p:UseAppHost=false -p:OutputPath=bin\verify\ -v minimal`: thành công, 0 warning, 0 error.
- `dotnet test test/SmartParking.Tests/SmartParking.Tests.csproj -p:UseAppHost=false -p:OutputPath=bin\verify\ -v minimal`: 68 passed, 0 failed, 5 SQL integration tests skipped (không cấu hình connection string).
- Test SQL Server thật `QL_BAIGIUXE_IOT_TEST`: 73 passed, 0 failed, 0 skipped; bao gồm slot state nhiều cự ly/giá trị lỗi, ranh giới B78, và GET devices.
- `pio run` đủ sáu môi trường: gate, row_e, row_a, row_b, row_c, row_d đều SUCCESS; 6 succeeded.
- Đã chép `.pio/build/gate/firmware.{bin,elf}` vào `wokwi/gate/` và `.pio/build/row_e/firmware.{bin,elf}` vào `wokwi/row_e/`.
- `wokwi/row_e/diagram.json` được cập nhật có 7 cảm biến boundary mặc định 250 cm.

Wokwi chưa được chạy trong phiên này; cần Stop/Start mô phỏng để nạp firmware và xác minh kéo thanh trượt bằng tay.
