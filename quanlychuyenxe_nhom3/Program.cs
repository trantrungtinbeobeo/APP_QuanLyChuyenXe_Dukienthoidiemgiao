using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using quanlychuyenxe_nhom3.Data;
using quanlychuyenxe_nhom3.Options;
using quanlychuyenxe_nhom3.Services;
using quanlychuyenxe_nhom3.Services.Implementations;
using quanlychuyenxe_nhom3.Services.Interfaces;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

// Kho dữ liệu tạm In-Memory cho Tuần 1 (Tuần 2 sẽ thay bằng PostgreSQL DbContext)
builder.Services.AddSingleton<InMemoryFleetStore>();

// Tầng nghiệp vụ tách lớp (dùng chung cho cả REST API Mobile và MVC Views sau này)
builder.Services.AddScoped<IVehicleService, InMemoryVehicleService>();
builder.Services.AddScoped<IDriverService, InMemoryDriverService>();
builder.Services.AddScoped<IEtaCalculationService, EtaCalculationService>();
builder.Services.AddScoped<ITollService, InMemoryTollService>();
builder.Services.AddScoped<IFuelExpenseService, InMemoryFuelExpenseService>();
builder.Services.AddScoped<ITripService, InMemoryTripService>();

// Cấu hình PostgreSQL (EF Core), dịch vụ GPS và dịch vụ OSRM Routing + Cache 2 lớp
builder.Services.Configure<RoutingOptions>(builder.Configuration.GetSection(RoutingOptions.SectionName));
builder.Services.AddSingleton<RouteMemoryCache>();
builder.Services.AddHttpClient<IRoutingService, OsrmRoutingService>(client =>
{
    client.DefaultRequestHeaders.UserAgent.ParseAdd("QuanLyChuyenXeNhom3/1.0");
});

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));
builder.Services.AddScoped<ITripGpsService, PostgresTripGpsService>();

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

// Tự động seed dữ liệu mẫu TP.HCM an toàn khi PostgreSQL đã sẵn sàng (không làm sập app nếu chưa chạy migration)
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

app.UseHttpsRedirection();

app.UseStaticFiles();

app.UseAuthorization();

app.MapGet("/", () => Results.Redirect("/tracking"));
app.MapGet("/tracking", (IWebHostEnvironment env) =>
{
    var filePath = Path.Combine(env.ContentRootPath, "wwwroot", "tracking", "index.html");
    return Results.File(filePath, "text/html; charset=utf-8");
});

app.MapControllers();

app.Run();
