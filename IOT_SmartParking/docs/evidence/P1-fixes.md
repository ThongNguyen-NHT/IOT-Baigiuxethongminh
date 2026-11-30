# P1 — Sửa lỗi đang tồn tại

## Kết quả xác minh thực tế

- API chạy tại `http://localhost:5137`; đăng nhập demo admin thành công. `GET /api/devices` trả HTTP 200 với 6 board; `GET /api/slots` trả 40 ô.
- Khởi động API xác nhận: `Database schema validation succeeded. All EF-mapped tables and columns are present.`
- Script `QL_BAIGIUXE_IOT.sql` và `QL_BAIGIUXE_IOT_TEST.sql` chạy lại được sau khi bổ sung ba bảng đang được EF/API sử dụng. Chạy thử SQL Server thật hai lượt cho từng script sau khi sửa khóa ngoại `MaViTri`; các lượt kết thúc thành công.
- SQL integration tests trên `QL_BAIGIUXE_IOT_TEST`: 55 passed, 0 failed, 0 skipped.
- Chạy test không cấu hình SQL: 51 passed, 0 failed, 4 skipped.
- Build API: 0 warnings, 0 errors.
- Simulator scenario 5 đã gửi E1 các giá trị 30, 60, 75, 150, 200, -1, NaN đến HiveMQ. Backend phát summary khi trạng thái đổi; giá trị lỗi không làm phát sinh trạng thái ngoài 9 giá trị cho phép. Broker công cộng đồng thời có telemetry retained đang hoạt động (201.7 cm), nên DB tiếp tục được board ghi đè sau scenario; lượt này không dùng kết quả DB cuối cùng để kết luận từng mẫu đã được giữ nguyên.
- MQTT subscribe một lần trong ConnectedAsync; retry dùng 1, 2, 5, 10, 30 giây. Thiết bị không đăng ký bị bỏ qua. Publish message ở mức Debug; summary/reload chỉ phát khi trạng thái ô đổi.
- Không khởi chạy hoặc thao tác Wokwi.

## File chính đã sửa

- `backend/Program.cs`, `backend/Services/DatabaseSchemaValidator.cs`, `backend/Services/MqttBackgroundService.cs`
- `backend/Models/ChiTietViTriDo.cs`, `QL_BAIGIUXE_IOT.sql`, `QL_BAIGIUXE_IOT_TEST.sql`
- `test/SmartParking.Tests/OverheadSensorTests.cs`, `tools/SmartParking.Simulator/Program.cs`
- `docs/PROGRESS.md`

## Lệnh kiểm tra

```text
dotnet build backend/SmartParking.Api.csproj -p:UseAppHost=false -p:OutputPath=bin\verify\ -v minimal
Build succeeded. 0 Warning(s), 0 Error(s).

dotnet test test/SmartParking.Tests/SmartParking.Tests.csproj -p:UseAppHost=false -p:OutputPath=bin\verify\ -v minimal
Passed: 51, Failed: 0, Skipped: 4, Total: 55.
```

SQL integration run with `SMARTPARKING_SQLSERVER_TEST` set to `QL_BAIGIUXE_IOT_TEST`: 55 passed, 0 failed, 0 skipped.
