using System.Net;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using quanlychuyenxe_nhom3.Data;
using quanlychuyenxe_nhom3.Hubs;
using quanlychuyenxe_nhom3.Options;
using quanlychuyenxe_nhom3.Services;
using quanlychuyenxe_nhom3.Services.Implementations;
using quanlychuyenxe_nhom3.Services.Interfaces;

var builder = WebApplication.CreateBuilder(args);

// Cho phép nạp thêm file cấu hình bí mật riêng của máy (không bao giờ đẩy lên GitHub)
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);

// Add services to the container.
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

// Mở CORS chuẩn cho Flutter App, Flutter Web và Web Admin (hỗ trợ cả SignalR ở Issue #2)
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        policy
            .SetIsOriginAllowed(_ => true)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

// Cấu hình PostgreSQL (EF Core)
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

// Cấu hình OSRM Routing miễn phí + Cache 2 lớp (RAM tự xóa theo TTL -> PostgreSQL)
builder.Services.Configure<RoutingOptions>(builder.Configuration.GetSection(RoutingOptions.SectionName));
builder.Services.AddSingleton<RouteMemoryCache>();
builder.Services.AddSingleton<MapTileMemoryCache>();
builder.Services.AddHttpClient<IRoutingService, OsrmRoutingService>(client =>
{
    client.DefaultRequestHeaders.UserAgent.ParseAdd("QuanLyChuyenXeNhom3/1.0");
}).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
{
    AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
    PooledConnectionLifetime = TimeSpan.FromMinutes(5)
});
builder.Services.AddHttpClient("TomTomProxy", client =>
{
    client.Timeout = TimeSpan.FromSeconds(8);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("QuanLyChuyenXeNhom3/1.0");
}).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
{
    AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
    PooledConnectionLifetime = TimeSpan.FromMinutes(5),
    MaxConnectionsPerServer = 16
});

// SignalR Realtime Tracking (đẩy tọa độ & Live ETA về Web Admin và Flutter App)
builder.Services.AddSignalR()
    .AddJsonProtocol(options =>
    {
        options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

// Các dịch vụ lõi 100% PostgreSQL (Tài xế, Xe, Chuyến, Đơn hàng nguyên liệu cà phê, Simulation Mode, Live ETA & GPS Tracking)
builder.Services.AddScoped<IVehicleService, PostgresVehicleService>();
builder.Services.AddScoped<IDriverService, PostgresDriverService>();
builder.Services.AddScoped<ITripService, PostgresTripService>();
builder.Services.AddScoped<ISimulationService, PostgresSimulationService>();
builder.Services.AddScoped<ILiveEtaService, LiveEtaService>();
builder.Services.AddScoped<IFleetDemoBoardService, FleetDemoBoardService>();
builder.Services.AddScoped<IWarehousePortalService, WarehousePortalService>();
builder.Services.AddScoped<ITripGpsService, PostgresTripGpsService>();

// Các dịch vụ phụ trợ tính phí BOT / nhiên liệu / ETA offline
builder.Services.AddSingleton<InMemoryFleetStore>();
builder.Services.AddScoped<IEtaCalculationService, EtaCalculationService>();
builder.Services.AddScoped<ITollService, InMemoryTollService>();
builder.Services.AddScoped<IFuelExpenseService, InMemoryFuelExpenseService>();

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

// Tự động seed dữ liệu mẫu chuỗi quán cà phê TP.HCM an toàn khi PostgreSQL đã sẵn sàng
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DbSeeder");
    await DbSeeder.SeedAsync(db, logger);
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Bật CORS trước HTTPS redirection để Flutter Web (http://localhost:5296) và điện thoại LAN không bị lỗi CORS preflight 307
app.UseCors("AllowFrontend");

if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        if (app.Environment.IsDevelopment())
        {
            ctx.Context.Response.Headers.CacheControl = "no-cache, no-store, must-revalidate";
            ctx.Context.Response.Headers.Pragma = "no-cache";
            ctx.Context.Response.Headers.Expires = "0";
        }
    }
});

app.UseAuthorization();

app.MapGet("/", () => Results.Redirect("/tracking"));
app.MapGet("/tracking", (IWebHostEnvironment env) =>
{
    var filePath = Path.Combine(env.ContentRootPath, "wwwroot", "tracking", "index.html");
    return Results.File(filePath, "text/html; charset=utf-8");
});

app.MapHub<TrackingHub>("/hubs/tracking");
app.MapControllers();

app.Run();
