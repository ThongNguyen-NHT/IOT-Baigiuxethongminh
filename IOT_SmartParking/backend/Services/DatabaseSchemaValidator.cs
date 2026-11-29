using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Logging;
using SmartParking.Api.Data;

namespace SmartParking.Api.Services;

public static class DatabaseSchemaValidator
{
    public static void ValidateSqlServer(SmartParkingDbContext db, ILogger logger)
    {
        try
        {
            var conn = db.Database.GetDbConnection();
            if (conn.State != ConnectionState.Open)
            {
                conn.Open();
            }

            var existingTables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var existingColumns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT TABLE_SCHEMA, TABLE_NAME, COLUMN_NAME FROM INFORMATION_SCHEMA.COLUMNS";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    string schema = reader.GetString(0);
                    string table = reader.GetString(1);
                    string column = reader.GetString(2);
                    existingTables.Add($"{schema}.{table}");
                    existingColumns.Add($"{schema}.{table}.{column}");
                }
            }

            var missing = new List<string>();
            foreach (var entity in db.Model.GetEntityTypes())
            {
                string? table = entity.GetTableName();
                if (table == null)
                    continue;

                string schema = entity.GetSchema() ?? "dbo";
                string tableKey = $"{schema}.{table}";
                if (!existingTables.Contains(tableKey))
                {
                    missing.Add($"{tableKey} (bảng)");
                    continue;
                }

                var storeObject = StoreObjectIdentifier.Table(table, schema);
                foreach (var property in entity.GetProperties())
                {
                    string? column = property.GetColumnName(storeObject);
                    if (column == null)
                        continue;

                    string columnKey = $"{schema}.{table}.{column}";
                    if (!existingColumns.Contains(columnKey))
                        missing.Add($"{tableKey}.{column}");
                }
            }

            if (missing.Count > 0)
            {
                logger.LogCritical("================================================================================");
                logger.LogCritical("CRITICAL DATABASE SCHEMA MISMATCH DETECTED!");
                logger.LogCritical("EF model tables/columns missing in SQL Server: {MissingDetails}", string.Join(", ", missing.Distinct(StringComparer.OrdinalIgnoreCase)));
                logger.LogCritical("To fix this, please run the idempotent database setup script:");
                logger.LogCritical("  sqlcmd -S .\\SQLEXPRESS -d QL_BAIGIUXE_IOT -i QL_BAIGIUXE_IOT.sql");
                logger.LogCritical("================================================================================");
            }
            else
            {
                logger.LogInformation("Database schema validation succeeded. All EF-mapped tables and columns are present.");
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not complete database schema validation at startup. Will proceed.");
        }
    }
}
