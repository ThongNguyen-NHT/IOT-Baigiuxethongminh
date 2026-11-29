using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SmartParking.Api.Configuration;
using SmartParking.Api.Data;
using SmartParking.Api.Dtos;
using SmartParking.Api.Models;
using SmartParking.Api.Services;

namespace SmartParking.Api.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController : ControllerBase
{
    private readonly SmartParkingDbContext _db;
    private readonly JwtSettings _jwtSettings;

    public AuthController(
        SmartParkingDbContext db,
        IOptions<JwtSettings> jwtOptions)
    {
        _db = db;
        _jwtSettings = jwtOptions.Value;
    }

    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Password))
        {
            return BadRequest(new { message = "Vui lòng nhập tên đăng nhập và mật khẩu." });
        }

        string username = request.Username.Trim();

        var user = await _db.TaiKhoans
            .FirstOrDefaultAsync(u => u.TenDangNhap == username);

        if (user == null || !PasswordSecurity.VerifyPassword(request.Password, user.MatKhauHash))
        {
            return Unauthorized(new { message = "Tên đăng nhập hoặc mật khẩu không chính xác." });
        }

        if (user.TrangThai != "ACTIVE")
        {
            return StatusCode(403, new { message = "Tài khoản của bạn đã bị khóa." });
        }

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.MaTaiKhoan.ToString()),
            new Claim(ClaimTypes.NameIdentifier, user.MaTaiKhoan.ToString()),
            new Claim(ClaimTypes.Name, user.TenDangNhap),
            new Claim(ClaimTypes.Role, user.VaiTro),
            new Claim("HoTen", user.HoTen)
        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwtSettings.Key));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var expires = DateTime.UtcNow.AddMinutes(_jwtSettings.ExpiryMinutes);

        var token = new JwtSecurityToken(
            _jwtSettings.Issuer,
            _jwtSettings.Audience,
            claims,
            expires: expires,
            signingCredentials: credentials);

        return Ok(new
        {
            accessToken = new JwtSecurityTokenHandler().WriteToken(token),
            expiresAt = expires,
            username = user.TenDangNhap,
            role = user.VaiTro,
            hoTen = user.HoTen,
            user = new
            {
                maTaiKhoan = user.MaTaiKhoan,
                tenDangNhap = user.TenDangNhap,
                hoTen = user.HoTen,
                vaiTro = user.VaiTro
            }
        });
    }

    [HttpGet("me")]
    public async Task<IActionResult> GetCurrentUser()
    {
        string? userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(userIdStr, out int userId))
        {
            return Unauthorized();
        }

        var user = await _db.TaiKhoans
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.MaTaiKhoan == userId);

        if (user == null)
        {
            return NotFound(new { message = "Không tìm thấy thông tin tài khoản." });
        }

        return Ok(new
        {
            maTaiKhoan = user.MaTaiKhoan,
            tenDangNhap = user.TenDangNhap,
            hoTen = user.HoTen,
            vaiTro = user.VaiTro,
            soDienThoai = user.SoDienThoai,
            email = user.Email
        });
    }

    [AllowAnonymous]
    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request)
    {
        if (!ModelState.IsValid)
        {
            var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
            return BadRequest(new { message = string.Join("; ", errors) });
        }

        string username = request.TenDangNhap.Trim();
        string phone = request.SoDienThoai.Trim();

        if (await _db.TaiKhoans.AnyAsync(u => u.TenDangNhap == username))
        {
            return BadRequest(new { message = $"Tên đăng nhập '{username}' đã được sử dụng. Vui lòng chọn tên khác." });
        }

        if (!string.IsNullOrEmpty(phone) && await _db.TaiKhoans.AnyAsync(u => u.SoDienThoai == phone))
        {
            return BadRequest(new { message = $"Số điện thoại '{phone}' đã được đăng ký tài khoản khác." });
        }

        var newUser = new TaiKhoan
        {
            TenDangNhap = username,
            MatKhauHash = PasswordSecurity.HashPassword(request.MatKhau),
            HoTen = request.HoTen.Trim(),
            SoDienThoai = phone,
            Email = request.Email?.Trim(),
            VaiTro = "Customer",
            TrangThai = "ACTIVE",
            NgayTao = DateTime.UtcNow
        };

        _db.TaiKhoans.Add(newUser);
        await _db.SaveChangesAsync();

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, newUser.MaTaiKhoan.ToString()),
            new Claim(ClaimTypes.NameIdentifier, newUser.MaTaiKhoan.ToString()),
            new Claim(ClaimTypes.Name, newUser.TenDangNhap),
            new Claim(ClaimTypes.Role, newUser.VaiTro),
            new Claim("HoTen", newUser.HoTen)
        };

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwtSettings.Key));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var expires = DateTime.UtcNow.AddMinutes(_jwtSettings.ExpiryMinutes);

        var token = new JwtSecurityToken(
            _jwtSettings.Issuer,
            _jwtSettings.Audience,
            claims,
            expires: expires,
            signingCredentials: credentials);

        return Ok(new
        {
            success = true,
            message = "Đăng ký tài khoản thành công!",
            accessToken = new JwtSecurityTokenHandler().WriteToken(token),
            expiresAt = expires,
            username = newUser.TenDangNhap,
            role = newUser.VaiTro,
            hoTen = newUser.HoTen,
            user = new
            {
                maTaiKhoan = newUser.MaTaiKhoan,
                tenDangNhap = newUser.TenDangNhap,
                hoTen = newUser.HoTen,
                vaiTro = newUser.VaiTro,
                soDienThoai = newUser.SoDienThoai
            }
        });
    }

    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request)
    {
        string? userIdStr = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(userIdStr, out int userId))
        {
            return Unauthorized(new { message = "Phiên làm việc hết hạn." });
        }

        var user = await _db.TaiKhoans.FindAsync(userId);
        if (user == null)
        {
            return NotFound(new { message = "Không tìm thấy tài khoản." });
        }

        if (!PasswordSecurity.VerifyPassword(request.MatKhauCu, user.MatKhauHash))
        {
            return BadRequest(new { message = "Mật khẩu cũ không chính xác." });
        }

        user.MatKhauHash = PasswordSecurity.HashPassword(request.MatKhauMoi);
        await _db.SaveChangesAsync();

        return Ok(new { success = true, message = "Đổi mật khẩu thành công!" });
    }
}
