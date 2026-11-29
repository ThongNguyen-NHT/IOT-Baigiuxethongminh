# P2 — Tài khoản và đăng nhập

- API hiện có đăng ký khách (tạo role Customer và trả JWT), đăng nhập, `/me`, đổi mật khẩu; xác thực khóa tài khoản trước khi phát token.
- Trang `index.html` có form đăng ký/đăng nhập, 4 tài khoản đăng nhập nhanh được bật theo `DemoMode`, lưu phiên đăng nhập, điều hướng role, đăng xuất và đổi mật khẩu.
- Sửa lỗi seed `customer02`: trước đây dùng cùng PBKDF2 hash với `customer01` dù README và đăng nhập nhanh khai báo mật khẩu khác. Hai SQL setup scripts nay seed đúng hash và cập nhật DB hiện hữu chỉ khi hash đang bằng giá trị lỗi đã biết.
- Trang khách sau khi API xác nhận thanh toán chuyển thẳng tới vé của đúng đơn, hiện QR/EntryCode để quét tại barie; có thông báo fallback nếu mã chưa được phát hành hoặc CDN QR không tải được.
- Trang `admin.html` có danh sách/tìm kiếm/lọc, tạo Staff/Admin/Customer, khóa/mở khóa và đặt lại mật khẩu. API cấm admin tự khóa mình.
- Test hiện hữu `Test37_Authentication_Registration_UserManagement` bao phủ luồng đăng ký/đăng nhập/đổi mật khẩu và quản lý người dùng.
- Kiểm tra sau bổ sung giao diện: `dotnet build ...` thành công, 0 warnings/errors; `dotnet test ...` 51 passed, 0 failed, 4 SQL tests skipped.

## Giới hạn xác minh

Không thực hiện thao tác trực tiếp trên trình duyệt trong lượt này; xác minh dựa trên code và test backend. Các thông tin đăng nhập demo giữ nguyên theo seed và README.
