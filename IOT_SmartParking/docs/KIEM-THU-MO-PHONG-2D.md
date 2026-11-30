# Kiểm thử mô phỏng 2D

1. Chạy API, mở `/simulation.html`; xác nhận 40 ô, trạng thái và sáu board được nạp.
2. Bật chế độ mô phỏng và thử các nút xe lấn vạch E3|E4, người trên vạch, hai xe sát vạch. Xem nhật ký, màu ô, trạng thái boundary và phản hồi API.
3. Khi Wokwi row_e đang ONLINE, demo API không được phép ghi đè hàng E; dùng thanh trượt trong Wokwi hoặc tắt board trước khi thử thao tác demo.
4. Kéo xe SVG trong chế độ mô phỏng để phát trạng thái demo; xem SignalR cập nhật và xuất nhật ký CSV.
5. Kiểm tra responsive bằng trình duyệt ở cửa sổ hẹp và đồng bộ lại sau reconnect.

Trang lấy dữ liệu từ API/SignalR thật. Chuyển động xe qua cổng/checkpoint và quy trình đặt chỗ không phải hoạt ảnh liên tục trong phiên hiện tại.
