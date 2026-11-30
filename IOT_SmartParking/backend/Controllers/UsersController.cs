using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SmartParking.Api.Data;
using SmartParking.Api.Dtos;
using SmartParking.Api.Models;
using SmartParking.Api.Services;

namespace SmartParking.Api.Controllers;

[ApiController]
[Route("api/users")]
[Authorize(Roles = "Admin")]
public class UsersController : ControllerBase
{
    private readonly SmartParkingDbContext _db;

    public UsersController(SmartParkingDbContext db)
    {
        _db = db;
    }

    /// <summary>
    /// Lấy danh sách toàn bộ tài khoản người dùng
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> GetUsers([FromQuery] string? role = null, [FromQuery] string? search = null)
    {
        var query = _db.TaiKhoans
            .AsNoTracking()
            .Include(u => u.DonDatChos)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(role) && role.Trim().ToUpperInvariant() != "ALL")
        {
            string r = role.Trim();
            query = query.Where(u => u.VaiTro.ToUpper() == r.ToUpper());
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            string s = search.Trim().ToLower();
            query = query.Where(u =>
                u.TenDangNhap.ToLower().Contains(s) ||
                u.HoTen.ToLower().Contains(s) ||
                (u.SoDienThoai != null && u.SoDienThoai.Contains(s)) ||
                (u.Email != null && u.Email.ToLower().Contains(s)));
        }

        var users = await query
            .OrderByDescending(u => u.NgayTao)
            .Select(u => new
            {
                u.MaTaiKhoan,
                u.TenDangNhap,
                u.HoTen,
                u.VaiTro,
                u.SoDienThoai,
                u.Email,
                u.TrangThai,
                u.NgayTao,
                tongDonDat = u.DonDatChos.Count
            })
            .ToListAsync();

        return Ok(users);
    }

    /// <summary>
    /// Tạo tài khoản mới (Nhân viên, Quản trị viên, hoặc Khách hàng)
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> CreateUser([FromBody] CreateUserRequest request)
    {
        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage);
            return BadRequest(new { message = string.Join("; ", errors) });
        }

        string username = request.TenDangNhap.Trim();
        if (await _db.TaiKhoans.AnyAsync(u => u.TenDangNhap == username))
        {
            return BadRequest(new { message = $"Tên đăng nhập '{username}' đã tồn tại." });
        }

        string role = request.VaiTro.Trim();
        if (role != "Admin" && role != "Staff" && role != "Customer")
        {
            return BadRequest(new { message = "Vai trò không hợp lệ. Chỉ chấp nhận Admin, Staff hoặc Customer." });
        }

        var newUser = new TaiKhoan
        {
            TenDangNhap = username,
            MatKhauHash = PasswordSecurity.HashPassword(request.MatKhau),
            HoTen = request.HoTen.Trim(),
            VaiTro = role,
            SoDienThoai = request.SoDienThoai?.Trim(),
            Email = request.Email?.Trim(),
            TrangThai = "ACTIVE",
            NgayTao = DateTime.UtcNow
        };

        _db.TaiKhoans.Add(newUser);
        await _db.SaveChangesAsync();

        return Ok(new
        {
            success = true,
            message = $"Đã tạo tài khoản {username} ({role}) thành công.",
            user = new
            {
                newUser.MaTaiKhoan,
                newUser.TenDangNhap,
                newUser.HoTen,
                newUser.VaiTro,
                newUser.TrangThai
            }
        });
    }

    /// <summary>
    /// Khóa hoặc mở khóa tài khoản
    /// </summary>
    [HttpPut("{id}/status")]
    public async Task<IActionResult> UpdateStatus(int id, [FromBody] UpdateUserStatusRequest request)
    {
        var user = await _db.TaiKhoans.FindAsync(id);
        if (user == null)
        {
            return NotFound(new { message = "Không tìm thấy người dùng." });
        }

        string? currentUserIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (int.TryParse(currentUserIdStr, out int currentUserId) && currentUserId == id)
        {
            return BadRequest(new { message = "Bạn không thể tự khóa tài khoản quản trị của chính mình." });
        }

        string status = request.TrangThai.Trim().ToUpperInvariant();
        if (status != "ACTIVE" && status != "LOCKED")
        {
            return BadRequest(new { message = "Trạng thái không hợp lệ. Chỉ chấp nhận ACTIVE hoặc LOCKED." });
        }

        user.TrangThai = status;
        await _db.SaveChangesAsync();

        return Ok(new
        {
            success = true,
            message = $"Đã cập nhật trạng thái tài khoản {user.TenDangNhap} sang {status}.",
            userId = user.MaTaiKhoan,
            trangThai = user.TrangThai
        });
    }

    /// <summary>
    /// Đặt lại mật khẩu cho tài khoản
    /// </summary>
    [HttpPost("{id}/reset-password")]
    public async Task<IActionResult> ResetPassword(int id, [FromBody] ResetPasswordRequest request)
    {
        var user = await _db.TaiKhoans.FindAsync(id);
        if (user == null)
        {
            return NotFound(new { message = "Không tìm thấy người dùng." });
        }

        user.MatKhauHash = PasswordSecurity.HashPassword(request.MatKhauMoi);
        await _db.SaveChangesAsync();

        return Ok(new
        {
            success = true,
            message = $"Đã đặt lại mật khẩu cho tài khoản {user.TenDangNhap} thành công."
        });
    }
}
