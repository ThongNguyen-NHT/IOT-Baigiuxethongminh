using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Data.SqlClient;
using Microsoft.IdentityModel.Tokens;
using SmartParking.Api.Configuration;
using SmartParking.Api.Data;
using SmartParking.Api.Hubs;
using SmartParking.Api.Services;

// 1. Cấu hình cơ bản
var builder = WebApplication.CreateBuilder(args);

// Cấu hình kết nối và khóa Demo
string connStr = builder.Configuration.GetConnectionString("SmartParkingConnection")
    ?? "Server=.\\SQLEXPRESS;Database=QL_BAIGIUXE_IOT;Trusted_Connection=True;TrustServerCertificate=True;";
string jwtKey = builder.Configuration["Jwt:Key"]
    ?? "SmartParkingDemoSecretKeyForCourseProject2026!";
string jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "SmartParking.Api";
string jwtAudience = builder.Configuration["Jwt:Audience"] ?? "SmartParking.Dashboard";

// 2. Controllers & SignalR
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new UtcDateTimeJsonConverter());
        options.JsonSerializerOptions.Converters.Add(new NullableUtcDateTimeJsonConverter());
    });
builder.Services.AddSignalR()
    .AddJsonProtocol(options =>
    {
        options.PayloadSerializerOptions.Converters.Add(new UtcDateTimeJsonConverter());
        options.PayloadSerializerOptions.Converters.Add(new NullableUtcDateTimeJsonConverter());
    });

// 3. TimeProvider voi TimeScale & Time Travel
builder.Services.AddSingleton<ScaledTimeProvider>();
builder.Services.AddSingleton<TimeProvider>(sp => sp.GetRequiredService<ScaledTimeProvider>());

// 4. Configuration options
builder.Services.Configure<JwtSettings>(
    builder.Configuration.GetSection("Jwt"));
builder.Services.Configure<MqttSettings>(
    builder.Configuration.GetSection("MqttSettings"));
builder.Services.Configure<ParkingPolicySettings>(
    builder.Configuration.GetSection("ParkingPolicy"));

var jwtSettings = new JwtSettings
{
    Key = jwtKey,
    Issuer = jwtIssuer,
    Audience = jwtAudience,
    ExpiryMinutes = int.TryParse(builder.Configuration["Jwt:ExpiryMinutes"], out int exp) ? exp : 120
};

var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.Key));

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = signingKey,
            ValidateIssuer = true,
            ValidIssuer = jwtSettings.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtSettings.Audience,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

// 5. Database DbContext
builder.Services.AddDbContext<SmartParkingDbContext>(options =>
{
    options.UseSqlServer(connStr);
});

// 6. Nghiep vu Services
builder.Services.AddScoped<ParkingOrderService>();
builder.Services.AddScoped<GateService>();
builder.Services.AddSingleton<IParkingNotificationService, ParkingNotificationService>();

// 7. Background Workers & MQTT Publisher
builder.Services.AddSingleton<ParkingTimeoutWorker>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<ParkingTimeoutWorker>());
builder.Services.AddSingleton<MqttBackgroundService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<MqttBackgroundService>());
builder.Services.AddSingleton<IMqttPublisher>(sp => sp.GetRequiredService<MqttBackgroundService>());

// 8. Swagger
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// 9. CORS Policy linh hoat cho phep cau hinh
builder.Services.AddCors(options =>
{
    options.AddPolicy("DashboardPolicy", policy =>
    {
        policy.SetIsOriginAllowed(origin => true)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

var app = builder.Build();

// Global Exception Handler - trả về JSON dễ hiểu thay vì 500 trắng
app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (Exception ex)
    {
        var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("GlobalExceptionHandler");
        logger.LogError(ex, "Unhandled exception while processing {Method} {Path}", context.Request.Method, context.Request.Path);

        if (!context.Response.HasStarted)
        {
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            context.Response.ContentType = "application/json; charset=utf-8";
            var sqlException = GetSqlException(ex);
            bool schemaError = sqlException?.Number is 207 or 208;
            bool constraintError = sqlException?.Number == 547;
            int statusCode = schemaError ? StatusCodes.Status503ServiceUnavailable
                : constraintError ? StatusCodes.Status409Conflict
                : StatusCodes.Status500InternalServerError;
            var errorResponse = new
            {
                success = false,
                statusCode,
                code = schemaError ? "DATABASE_SCHEMA_MISMATCH"
                    : constraintError ? "DATABASE_CONSTRAINT_CONFLICT" : "INTERNAL_ERROR",
                message = schemaError
                    ? "Cơ sở dữ liệu chưa đúng phiên bản với ứng dụng. Hãy chạy lại QL_BAIGIUXE_IOT.sql rồi tải lại trang."
                    : constraintError
                        ? "Dữ liệu không phù hợp với quy tắc hiện tại. Hãy đồng bộ lại và thử lại."
                        : "Hệ thống gặp lỗi khi xử lý yêu cầu. Vui lòng thử lại hoặc báo nhân viên quản trị.",
                path = context.Request.Path.Value,
                timestamp = DateTime.UtcNow,
                traceId = context.TraceIdentifier
            };
            context.Response.StatusCode = statusCode;
            await context.Response.WriteAsync(System.Text.Json.JsonSerializer.Serialize(errorResponse));
        }
    }
});

// Kiểm tra schema CSDL so với models khi khởi động
using (var startupScope = app.Services.CreateScope())
{
    var startupDb = startupScope.ServiceProvider.GetRequiredService<SmartParkingDbContext>();
    var startupLogger = startupScope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    if (startupDb.Database.IsSqlServer())
    {
        DatabaseSchemaValidator.ValidateSqlServer(startupDb, startupLogger);
    }
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

// Phục vụ trực tiếp giao diện Web từ thư mục dashboard/ (http://localhost:5137)
var dashboardDir = Path.GetFullPath(Path.Combine(app.Environment.ContentRootPath, "..", "dashboard"));
if (!Directory.Exists(dashboardDir))
{
    dashboardDir = Path.Combine(app.Environment.ContentRootPath, "dashboard");
}

if (Directory.Exists(dashboardDir))
{
    var fileProvider = new PhysicalFileProvider(dashboardDir);
    app.UseDefaultFiles(new DefaultFilesOptions
    {
        FileProvider = fileProvider
    });
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = fileProvider,
        RequestPath = ""
    });
}

app.UseCors("DashboardPolicy");

app.UseAuthentication();
app.UseAuthorization();

app.MapHub<ParkingHub>("/hub/parking").AllowAnonymous();
app.MapControllers();

app.Run();

static SqlException? GetSqlException(Exception exception)
{
    for (Exception? current = exception; current != null; current = current.InnerException)
    {
        if (current is SqlException sqlException)
            return sqlException;
    }

    return null;
}
