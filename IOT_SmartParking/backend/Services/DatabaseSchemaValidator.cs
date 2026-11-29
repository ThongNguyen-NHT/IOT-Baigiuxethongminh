using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SmartParking.Api.Data;

namespace SmartParking.Api.Services;

public static class DatabaseSchemaValidator
{
    private static readonly Dictionary<string, string[]> RequiredSchema = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ThietBi"] = new[] { "MaThietBi", "Loai", "HangO", "TrangThai", "LaThietBiAo", "LanCapNhat" },
        ["ViTriDoXe"] = new[] { "MaViTri", "Hang", "Cot", "LaViTriAo", "TrangThai", "KhoangCachCM" },
        ["TaiKhoan"] = new[] { "MaTaiKhoan", "TenDangNhap", "MatKhauHash", "VaiTro", "TrangThai" },
        ["DonDatCho"] = new[] { "MaDon", "MaTaiKhoan", "TrangThai", "TongTien" },
        ["DonDatChoViTri"] = new[] { "MaDon", "MaViTri", "BienSo" },
        ["DuongDanDen"] = new[] { "MaViTri", "DanhSachLed" },
        ["NhatKyHeThong"] = new[] { "MaNhatKy", "MucDo", "ThongDiep" },
        ["NhatKyQuetMa"] = new[] { "MaNhatKy", "EntryCode", "KetQua" },
        ["MaVaoCong"] = new[] { "EntryCode", "MaDon" },
        ["ThanhToan"] = new[] { "MaThanhToan", "MaDon" },
        ["MaTienMat"] = new[] { "CashCode", "MaDon" },
        ["LichSuCamBien"] = new[] { "MaLichSu", "MaViTri" }
    };

    public static void ValidateSqlServer(SmartParkingDbContext db, ILogger logger)
    {
        try
        {
            var conn = db.Database.GetDbConnection();
            if (conn.State != ConnectionState.Open)
            {
                conn.Open();
            }

            var existingColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT TABLE_NAME, COLUMN_NAME FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = 'dbo'";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    string table = reader.GetString(0);
                    string column = reader.GetString(1);
                    existingColumns.Add($"{table}.{column}");
                }
            }

            var missing = new List<string>();
            foreach (var kvp in RequiredSchema)
            {
                string table = kvp.Key;
                foreach (var col in kvp.Value)
                {
                    string fullKey = $"{table}.{col}";
                    if (!existingColumns.Contains(fullKey))
                    {
                        missing.Add(fullKey);
                    }
                }
            }

            if (missing.Count > 0)
            {
                logger.LogCritical("================================================================================");
                logger.LogCritical("CRITICAL DATABASE SCHEMA MISMATCH DETECTED!");
                logger.LogCritical("Missing tables/columns in SQL Server: {MissingDetails}", string.Join(", ", missing));
                logger.LogCritical("To fix this, please run the idempotent database setup script:");
                logger.LogCritical("  sqlcmd -S .\\SQLEXPRESS -d QL_BAIGIUXE_IOT -i QL_BAIGIUXE_IOT.sql");
                logger.LogCritical("================================================================================");
            }
            else
            {
                logger.LogInformation("Database schema validation succeeded. All required tables and columns are present.");
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not complete database schema validation at startup. Will proceed.");
        }
    }
}
