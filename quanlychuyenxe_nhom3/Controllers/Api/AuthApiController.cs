using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using quanlychuyenxe_nhom3.Data;
using quanlychuyenxe_nhom3.DTOs.Warehouse;

namespace quanlychuyenxe_nhom3.Controllers.Api;

/// <summary>
/// API đăng nhập dùng chung cho cả Web Quản lý kho và Flutter App (4 tài xế + 1 quản lý kho quét OCR).
/// </summary>
[Route("api/auth")]
public class AuthApiController(AppDbContext db) : ApiControllerBase
{
    private const string DemoPassword = "123456";

    [HttpGet("demo-accounts")]
    public async Task<IActionResult> GetDemoAccounts(CancellationToken cancellationToken)
    {
        var drivers = await db.Drivers.AsNoTracking().OrderBy(d => d.Id).Take(4).ToListAsync(cancellationToken);
        var vehicles = await db.Vehicles.AsNoTracking().OrderBy(v => v.Id).Take(4).ToListAsync(cancellationToken);

        var accounts = new List<DemoAccountInfoDto>
        {
            new()
            {
                Username = "admin",
                PasswordHint = DemoPassword,
                DisplayName = "Quản lý Kho Tổng Cà Phê",
                Role = "WarehouseManager",
                Note = "Web: Toàn quyền (Bản đồ, Lịch biểu, In đơn, CRUD) • Mobile: Quét OCR đẩy đơn"
            }
        };

        for (int i = 0; i < drivers.Count; i++)
        {
            var d = drivers[i];
            var plate = i < vehicles.Count ? vehicles[i].LicensePlate : "Xe tải kho";
            accounts.Add(new DemoAccountInfoDto
            {
                Username = $"driver{i + 1}",
                PasswordHint = DemoPassword,
                DisplayName = d.FullName,
                Role = "Driver",
                DriverId = d.Id,
                VehiclePlate = plate,
                Note = $"App Flutter Tài xế: Xem đơn hôm nay & Bản đồ Live ETA ({plate})"
            });
        }

        return Ok(new { success = true, data = accounts });
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(
        [FromBody] LoginRequest request,
        CancellationToken cancellationToken)
    {
        var username = request.Username.Trim().ToLowerInvariant();
        var password = request.Password.Trim();
        var platform = string.IsNullOrWhiteSpace(request.ClientPlatform)
            ? "Web"
            : request.ClientPlatform.Trim();

        if (password != DemoPassword)
        {
            return Unauthorized(new { success = false, message = "Sai mật khẩu (mật khẩu demo mặc định là 123456)." });
        }

        // 1. Tài khoản Quản lý kho (đăng nhập được trên cả Web và Mobile OCR)
        if (username is "admin" or "quanlykho" or "manager")
        {
            var isMobile = platform.Equals("Mobile", StringComparison.OrdinalIgnoreCase);
            var res = new LoginResponse
            {
                Username = "admin",
                DisplayName = "Quản lý Kho Tổng Cà Phê",
                Role = "WarehouseManager",
                AllowedModules = isMobile
                    ? ["OCR_SCAN"]
                    : ["LIVE_MAP_ALL_ROUTES", "DAILY_SCHEDULE", "PRINT_ORDER", "CRUD_FLEET_ORDERS", "OCR_TEST"]
            };

            return Ok(new
            {
                success = true,
                message = isMobile
                    ? "Đăng nhập Quản lý kho (Chế độ quét OCR trên điện thoại) thành công."
                    : "Đăng nhập Quản lý kho (Web Portal) thành công.",
                data = res
            });
        }

        // 2. Tài khoản 4 Tài xế (driver1..driver4 hoặc SĐT tài xế)
        var drivers = await db.Drivers.AsNoTracking().OrderBy(d => d.Id).ToListAsync(cancellationToken);
        var vehicles = await db.Vehicles.AsNoTracking().OrderBy(v => v.Id).ToListAsync(cancellationToken);

        int matchedIdx = -1;
        if (username.StartsWith("driver") && int.TryParse(username["driver".Length..], out var num) && num >= 1 && num <= drivers.Count)
        {
            matchedIdx = num - 1;
        }
        else
        {
            matchedIdx = drivers.FindIndex(d => d.Phone.Equals(username, StringComparison.OrdinalIgnoreCase));
        }

        if (matchedIdx < 0)
        {
            return Unauthorized(new
            {
                success = false,
                message = "Không tìm thấy tài khoản. Dùng 'admin' (Quản lý kho) hoặc 'driver1'..'driver4' (Tài xế), mật khẩu '123456'."
            });
        }

        if (platform.Equals("Web", StringComparison.OrdinalIgnoreCase))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new
            {
                success = false,
                message = "Cổng Web chính chỉ dành cho tài khoản Quản lý kho ('admin'). Tài xế vui lòng đăng nhập trên ứng dụng Flutter!"
            });
        }

        var driver = drivers[matchedIdx];
        var vehiclePlate = matchedIdx < vehicles.Count ? vehicles[matchedIdx].LicensePlate : "Xe tải kho";

        return Ok(new
        {
            success = true,
            message = $"Đăng nhập tài xế {driver.FullName} thành công.",
            data = new LoginResponse
            {
                Username = $"driver{matchedIdx + 1}",
                DisplayName = driver.FullName,
                Role = "Driver",
                DriverId = driver.Id,
                VehiclePlate = vehiclePlate,
                AllowedModules = ["TODAY_ORDERS", "LIVE_MAP"]
            }
        });
    }
}
