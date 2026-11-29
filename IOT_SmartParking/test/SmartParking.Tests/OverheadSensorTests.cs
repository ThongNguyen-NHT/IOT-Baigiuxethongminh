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
    [Theory]
    [InlineData("E1", true, true)]
    [InlineData("E8", false, false)]
    [InlineData("A1", true, false)]
    [InlineData("", true, false)]
    public void HardwareSimulation_GuardsRowEOnlyWhileWokwiIsOnline(string slotId, bool rowEOnline, bool expectedBlocked)
    {
        Assert.Equal(expectedBlocked, DemoController.IsWokwiControlledSlot(slotId, rowEOnline));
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
        await (Task)handler.Invoke(service, new object[] { scope, "slot/E8/state", JsonSerializer.Serialize(new { distanceCm = 100 }) })!;

        var persistedSlot = await db.ViTriDoXes.AsNoTracking().SingleAsync(s => s.MaViTri == "E8");
        Assert.Equal("OCCUPIED", persistedSlot.TrangThai);
        Assert.Contains(persistedSlot.TrangThai, new[] { "FREE", "HELD", "BOOKED", "BOOKED_FUTURE", "GUIDING", "OCCUPIED", "OVERLAP", "UNKNOWN", "MAINTENANCE" });
        await transaction.RollbackAsync();
    }
}
