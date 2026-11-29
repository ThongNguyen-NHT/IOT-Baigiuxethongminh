using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SmartParking.Api.Configuration;
using SmartParking.Api.Controllers;
using SmartParking.Api.Data;
using SmartParking.Api.Models;
using SmartParking.Api.Services;
using Xunit;

namespace SmartParking.Tests;

[CollectionDefinition("SQL Server integration", DisableParallelization = true)]
public sealed class SqlServerIntegrationCollection { }

public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SMARTPARKING_SQLSERVER_TEST")))
            Skip = "Set SMARTPARKING_SQLSERVER_TEST to a disposable SQL Server database to run this integration test.";
    }
}

[Collection("SQL Server integration")]
public class OverheadSensorTests
{
    [Fact]
    public void SlotBaseline_UsesDecimalPrecisionAndScaleFromSqlSchema()
    {
        var options = new DbContextOptionsBuilder<SmartParkingDbContext>()
            .UseSqlServer("Server=(localdb)\\mssqllocaldb;Database=ModelOnly;Trusted_Connection=True")
            .Options;
        using var db = new SmartParkingDbContext(options);
        var property = db.Model.FindEntityType(typeof(ViTriDoXe))!
            .FindProperty(nameof(ViTriDoXe.BaselineCm))!;

        Assert.Equal(8, property.GetPrecision());
        Assert.Equal(2, property.GetScale());
    }

    [Theory]
    [InlineData("E1", true, true)]
    [InlineData("E8", false, false)]
    [InlineData("A1", true, false)]
    [InlineData("", true, false)]
    public void HardwareSimulation_GuardsRowEOnlyWhileWokwiIsOnline(string slotId, bool rowEOnline, bool expectedBlocked)
    {
        Assert.Equal(expectedBlocked, DemoController.IsWokwiControlledSlot(slotId, rowEOnline));
    }

    [Fact]
    public void Calibration_UsesTenStableSamplesAndMedian()
    {
        Assert.Equal(249.5, ViTriDoXeController.CalculateMedianBaseline(Enumerable.Range(245, 10).Select(x => (double)x).ToList()));
        Assert.Null(ViTriDoXeController.CalculateMedianBaseline(Enumerable.Range(0, 10).Select(x => 240.0 + x * 2).ToList()));
        Assert.Null(ViTriDoXeController.CalculateMedianBaseline(Enumerable.Repeat(250d, 9).ToList()));
    }

    [Theory]
    [InlineData(false, "FREE", "FREE", MqttBackgroundService.BoundaryOutcome.Clear)]
    [InlineData(true, "FREE", "FREE", MqttBackgroundService.BoundaryOutcome.ObjectOnLine)]
    [InlineData(true, "OCCUPIED", "FREE", MqttBackgroundService.BoundaryOutcome.Overlap)]
    [InlineData(true, "FREE", "OCCUPIED", MqttBackgroundService.BoundaryOutcome.Overlap)]
    [InlineData(true, "OCCUPIED", "OCCUPIED", MqttBackgroundService.BoundaryOutcome.Overlap)]
    [InlineData(true, "OVERLAP", "FREE", MqttBackgroundService.BoundaryOutcome.Overlap)]
    public void BoundaryDecisionTable_ClassifiesAllAdjacentSlotCombinations(bool hasObject, string left, string right, MqttBackgroundService.BoundaryOutcome expected)
    {
        Assert.Equal(expected, MqttBackgroundService.ClassifyBoundary(hasObject, left, right));
    }

    [SqlServerFact]
    public async Task DevicesController_GetDevices_ReturnsAllSixBoardsFromSqlServer()
    {
        string connectionString = Environment.GetEnvironmentVariable("SMARTPARKING_SQLSERVER_TEST")!;
        var dbOptions = new DbContextOptionsBuilder<SmartParkingDbContext>().UseSqlServer(connectionString).Options;
        await using var db = new SmartParkingDbContext(dbOptions);

        var result = await new DevicesController(db).GetDevices();
        var ok = Assert.IsType<OkObjectResult>(result);
        var devices = Assert.IsAssignableFrom<System.Collections.IEnumerable>(ok.Value).Cast<object>().ToList();

        Assert.Equal(6, devices.Count);
    }

    public static TheoryData<double, bool, string, string?> OverheadDistances => new()
    {
        { 250, true, "FREE", null },
        { 200, true, "FREE", "SLOT_OBJECT_DETECTED" },
        { 170, true, "FREE", "SLOT_OBJECT_DETECTED" },
        { 150, true, "OCCUPIED", null },
        { 100, true, "OCCUPIED", null },
        { 60, true, "OCCUPIED", null },
        { 10, true, "OCCUPIED", "SENSOR_HEIGHT_ANOMALY" },
        { 2, true, "OCCUPIED", "SENSOR_HEIGHT_ANOMALY" },
        { 0, false, "", null },
        { 400, true, "FREE", "SENSOR_DISTANCE_ANOMALY" },
        { -1, false, "", null },
        { double.NaN, false, "", null }
    };

    [Theory]
    [MemberData(nameof(OverheadDistances))]
    public void OverheadDistanceTable_UsesConfiguredHeightAndValidRange(double distance, bool valid, string expectedStatus, string? expectedAlert)
    {
        var result = SensorDistanceRules.Evaluate(new ParkingPolicySettings
        {
            SensorMode = "Overhead",
            SensorHeightCm = 250,
            MinObjectHeightCm = 80,
            EmptyDistanceToleranceCm = 10,
            MinValidDistanceCm = 2,
            MaxValidDistanceCm = 400,
            MinVehicleHeightCm = 100,
            MaxVehicleHeightCm = 230
        }, distance);

        Assert.Equal(valid, result.IsValid);
        Assert.Equal(expectedStatus, result.Status);
        Assert.Equal(expectedAlert, result.AlertType);
    }

    [Theory]
    [InlineData(230, 230, "FREE")]
    [InlineData(230, 120, "OCCUPIED")]
    [InlineData(250, 170, "FREE")]
    [InlineData(250, 150, "OCCUPIED")]
    [InlineData(270, 190, "FREE")]
    [InlineData(270, 170, "OCCUPIED")]
    public void OverheadClassification_UsesPerSlotBaseline(double baseline, double distance, string expected)
    {
        var result = SensorDistanceRules.Evaluate(new ParkingPolicySettings { SensorMode = "Overhead" }, distance, baseline);
        Assert.Equal(expected, result.Status);
    }

    [Theory]
    [InlineData(30, "OCCUPIED")]
    [InlineData(60, "PARTIAL")]
    [InlineData(150, "FREE")]
    public void HorizontalMode_PreservesLegacyClassification(double distance, string expectedStatus)
    {
        var result = SensorDistanceRules.Evaluate(new ParkingPolicySettings { SensorMode = "Horizontal" }, distance);
        Assert.True(result.IsValid);
        Assert.Equal(expectedStatus, result.Status);
    }

    [SqlServerFact]
    public async Task SlotStateOverhead_UsesSqlServerAndOnlyWritesAllowedStatuses()
    {
        string connectionString = Environment.GetEnvironmentVariable("SMARTPARKING_SQLSERVER_TEST")!;
        var dbOptions = new DbContextOptionsBuilder<SmartParkingDbContext>().UseSqlServer(connectionString).Options;
        await using var db = new SmartParkingDbContext(dbOptions);
        await db.Database.OpenConnectionAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();

        var slot = await db.ViTriDoXes.FindAsync("E8");
        Assert.NotNull(slot);
        slot.TrangThai = "FREE";
        slot.KhoangCachCm = 250m;
        slot.BaselineCm = null;
        await db.SaveChangesAsync();

        var services = new ServiceCollection();
        services.AddScoped(_ => db);
        services.AddLogging();
        var provider = services.BuildServiceProvider();
        var service = new MqttBackgroundService(
            NullLogger<MqttBackgroundService>.Instance,
            provider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new MqttSettings { TopicPrefix = "dacn-smartparking/lot1" }),
            new FakeOptionsMonitor<ParkingPolicySettings>(new ParkingPolicySettings { SensorMode = "Overhead" }));

        var handler = typeof(MqttBackgroundService).GetMethod("HandleSlotStateAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
        using var scope = provider.CreateScope();
        object[] payloads = { JsonSerializer.Serialize(new { distanceCm = 100 }), JsonSerializer.Serialize(new { distanceCm = 250 }), "{\"distanceCm\":-1}", "{\"distanceCm\":0}", "{\"distanceCm\":401}", "{\"distanceCm\":\"NaN\"}", "{}" };
        foreach (object payload in payloads)
        {
            await (Task)handler.Invoke(service, new object[] { scope, "slot/E8/state", payload })!;
            var persisted = await db.ViTriDoXes.AsNoTracking().SingleAsync(s => s.MaViTri == "E8");
            Assert.Contains(persisted.TrangThai, new[] { "FREE", "HELD", "BOOKED", "BOOKED_FUTURE", "GUIDING", "OCCUPIED", "OVERLAP", "UNKNOWN", "MAINTENANCE" });
        }
        await transaction.RollbackAsync();
    }

    [SqlServerFact]
    public async Task BoundaryStateOverhead_UpdatesTwoSlotsAndResolvesFromCenterSensors()
    {
        string connectionString = Environment.GetEnvironmentVariable("SMARTPARKING_SQLSERVER_TEST")!;
        var options = new DbContextOptionsBuilder<SmartParkingDbContext>().UseSqlServer(connectionString).Options;
        await using var db = new SmartParkingDbContext(options);
        await db.Database.OpenConnectionAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var left = await db.ViTriDoXes.FindAsync("E7");
        var right = await db.ViTriDoXes.FindAsync("E8");
        Assert.NotNull(left); Assert.NotNull(right);
        left.TrangThai = "OCCUPIED"; left.KhoangCachCm = 100m;
        right.TrangThai = "FREE"; right.KhoangCachCm = 250m;
        left.BaselineCm = null; right.BaselineCm = null;
        await db.SaveChangesAsync();

        var services = new ServiceCollection(); services.AddScoped(_ => db); services.AddLogging();
        var provider = services.BuildServiceProvider();
        var mqtt = new MqttBackgroundService(NullLogger<MqttBackgroundService>.Instance, provider.GetRequiredService<IServiceScopeFactory>(), Options.Create(new MqttSettings()), new FakeOptionsMonitor<ParkingPolicySettings>(new ParkingPolicySettings { SensorMode = "Overhead", BoundarySensorsEnabled = true }));
        var handler = typeof(MqttBackgroundService).GetMethod("HandleBoundaryStateAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
        using var scope = provider.CreateScope();
        MqttBackgroundService.ClearBoundaryStates();
        string occupied = JsonSerializer.Serialize(new { boundary = "B78", distanceCm = 120, hasObject = true, stableForMs = 8000 });
        await (Task)handler.Invoke(mqtt, new object[] { scope, "boundary/B78/state", occupied })!;
        Assert.Equal("OVERLAP", left.TrangThai);
        Assert.Equal("OVERLAP", right.TrangThai);
        string clear = JsonSerializer.Serialize(new { boundary = "B78", distanceCm = 250, hasObject = false, stableForMs = 8000 });
        await (Task)handler.Invoke(mqtt, new object[] { scope, "boundary/B78/state", clear })!;
        Assert.Equal("OCCUPIED", left.TrangThai);
        Assert.Equal("FREE", right.TrangThai);
        Assert.All(await db.ViTriDoXes.AsNoTracking().Select(s => s.TrangThai).ToListAsync(), status => Assert.Contains(status, new[] { "FREE", "HELD", "BOOKED", "BOOKED_FUTURE", "GUIDING", "OCCUPIED", "OVERLAP", "UNKNOWN", "MAINTENANCE" }));
        await transaction.RollbackAsync();
        MqttBackgroundService.ClearBoundaryStates();
    }
}
