using System.ComponentModel.DataAnnotations;

namespace SmartParking.Api.Dtos;

public sealed class LoginRequest
{
    [Required]
    public string Username { get; set; } = "";

    [Required]
    public string Password { get; set; } = "";
}

public sealed class RegisterRequest
{
    [Required]
    [MinLength(3)]
    [MaxLength(50)]
    public string TenDangNhap { get; set; } = "";

    [Required]
    [MinLength(6)]
    public string MatKhau { get; set; } = "";

    [Required]
    [MaxLength(100)]
    public string HoTen { get; set; } = "";

    [Required]
    [MaxLength(15)]
    public string SoDienThoai { get; set; } = "";

    [MaxLength(100)]
    public string? Email { get; set; }
}

public sealed class ChangePasswordRequest
{
    [Required]
    public string MatKhauCu { get; set; } = "";

    [Required]
    [MinLength(6)]
    public string MatKhauMoi { get; set; } = "";
}

public sealed class CreateUserRequest
{
    [Required]
    [MinLength(3)]
    [MaxLength(50)]
    public string TenDangNhap { get; set; } = "";

    [Required]
    [MinLength(6)]
    public string MatKhau { get; set; } = "";

    [Required]
    [MaxLength(100)]
    public string HoTen { get; set; } = "";

    [Required]
    public string VaiTro { get; set; } = "Staff"; // Staff, Admin, Customer

    [MaxLength(15)]
    public string? SoDienThoai { get; set; }

    [MaxLength(100)]
    public string? Email { get; set; }
}

public sealed class ResetPasswordRequest
{
    [Required]
    [MinLength(6)]
    public string MatKhauMoi { get; set; } = "";
}

public sealed class UpdateUserStatusRequest
{
    [Required]
    public string TrangThai { get; set; } = "ACTIVE"; // ACTIVE, LOCKED
}
