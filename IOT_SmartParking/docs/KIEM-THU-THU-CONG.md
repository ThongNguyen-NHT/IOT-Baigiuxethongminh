# Checklist kiểm thử thủ công

Môi trường: API `http://localhost:5137`, SQL Server `.\SQLEXPRESS`, DemoMode bật để dùng các thao tác giả lập. Đăng nhập nhanh trên trang chính khi DemoMode bật. Mỗi mục cần tick sau khi tự quan sát kết quả.

1. [ ] Khách mới: `index.html` đăng ký/đăng nhập → `customer.html` đặt ô, chọn thời gian và gói → thanh toán mô phỏng → `gate.html` quét mã → xác nhận xe qua → dẫn đường/đỗ → xe rời và ra cổng. Mong đợi trạng thái đơn/ô đổi theo từng bước.
2. [ ] Tiền mặt: khách chọn tiền mặt → `staff.html` Thu tiền mặt → nhận CashCode → khách nhập mã → PAID.
3. [ ] Hai khách tranh một ô: mở hai phiên customer → đặt cùng ô/cùng thời gian. Chỉ một giao dịch thành công.
4. [ ] Không thanh toán: tạo đơn, không thanh toán, tua thời gian DemoMode qua hạn. Đơn EXPIRED, ô được giải phóng.
5. [ ] Đến muộn: không check-in qua hạn grace. Đơn NO_SHOW.
6. [ ] Quét mã nhưng không qua cổng: scan hợp lệ nhưng không bấm xe qua; sau GateTransitSec mã không được coi như xe đã vào.
7. [ ] Vào rồi quay ra: pass cổng, sau đó ra trước khi đỗ; đơn ABANDONED.
8. [ ] Kẹt xe: tạo lượt đang vào, dùng nút kẹt xe ở customer/staff hoặc checkpoint CP1/CP2; gia hạn theo policy.
9. [ ] Lấn vạch: ở `simulation.html` bật chế độ mô phỏng → “Xe lấn vạch E3|E4”; xem cảnh báo và ô vàng. Người trên vạch khi ô trống chỉ OBJECT_ON_LINE. Chỉ dùng demo API khi Wokwi row_e offline; nếu Wokwi online thì thao tác thanh trượt vật lý.
10. [ ] Quá giờ: tua thời gian khi xe đang đỗ → cổng ra báo phí; Staff xác nhận thu phạt.
11. [ ] Mất điện board: `hardware.html` cắt điện một board → các ô chuyển UNKNOWN; cấp điện lại → snapshot/resync.
12. [ ] Hủy đơn chưa thanh toán từ customer. Đơn CANCELLED, chỗ được giải phóng.
13. [ ] Khóa mã EntryCode nhiều lần ở kiosk → Staff mở khóa trong `staff.html`.
14. [ ] Admin: khóa tài khoản khác, thử tự khóa (bị từ chối), đặt ô MAINTENANCE rồi trả lại FREE; hiệu chuẩn khi ô FREE với 10 mẫu trong dung sai.

Wokwi: thao tác cảm biến theo `wokwi-test.md`; `hardware.html`/`simulation.html` dùng cho board ảo và khi hàng E Wokwi offline.
