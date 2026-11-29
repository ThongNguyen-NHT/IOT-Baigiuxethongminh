# P5 — Phần cứng ảo

- `dashboard/hardware.html` hiển thị lưới 40 ô, khoảng cách và chiều cao ước tính theo `SensorMode`, điều khiển Xe vào ô/Xe rời ô/Bảo trì, cùng thao tác cắt điện/có điện lại cho sáu board.
- API chỉ cho trang hoạt động khi DemoMode bật. Board A–D hiển thị là ảo; endpoint `/api/demo/devices` bổ sung trạng thái Wokwi live trong phiên cho `esp32_row_e`.
- Endpoint thay đổi trạng thái ô trả HTTP 409 nếu hàng E đang do board Wokwi điều khiển. Test `HardwareSimulation_GuardsRowEOnlyWhileWokwiIsOnline` có bốn trường hợp.
- Build: 0 warnings/errors. Test: 55 passed, 0 failed, 4 SQL skipped (59 total). Inline JS qua `node --check`.
- Giao diện không được mở trong browser; thao tác Wokwi không được chạy.
