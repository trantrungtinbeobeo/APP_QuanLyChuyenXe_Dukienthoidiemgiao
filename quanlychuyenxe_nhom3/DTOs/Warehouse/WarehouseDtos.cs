using System.ComponentModel.DataAnnotations;
using quanlychuyenxe_nhom3.Models.Enums;

namespace quanlychuyenxe_nhom3.DTOs.Warehouse;

public class LoginRequest
{
    [Required(ErrorMessage = "Vui lòng nhập tài khoản.")]
    public string Username { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập mật khẩu.")]
    public string Password { get; set; } = string.Empty;

    /// <summary>
    /// Nền tảng đăng nhập: "Web" (chỉ cho Quản lý kho) | "Mobile" (cho cả 4 Tài xế và Quản lý kho quét OCR).
    /// </summary>
    public string ClientPlatform { get; set; } = "Web";
}

public class LoginResponse
{
    public string Username { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// "WarehouseManager" | "Driver"
    /// </summary>
    public string Role { get; set; } = string.Empty;

    public int? DriverId { get; set; }
    public string? VehiclePlate { get; set; }
    public List<string> AllowedModules { get; set; } = [];
    public DateTimeOffset LoggedInAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public class DemoAccountInfoDto
{
    public string Username { get; set; } = string.Empty;
    public string PasswordHint { get; set; } = "123456";
    public string DisplayName { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public int? DriverId { get; set; }
    public string? VehiclePlate { get; set; }
    public string Note { get; set; } = string.Empty;
}

public class UpdateDriverRequest
{
    [Required]
    [StringLength(120, MinimumLength = 2)]
    public string FullName { get; set; } = string.Empty;

    [Required]
    [StringLength(20, MinimumLength = 9)]
    public string Phone { get; set; } = string.Empty;

    [Required]
    [StringLength(30, MinimumLength = 6)]
    public string LicenseNumber { get; set; } = string.Empty;

    public LicenseClass LicenseClass { get; set; }
    public DateOnly LicenseExpiryDate { get; set; }
    public DriverStatus Status { get; set; }
}

public class UpdateVehicleRequest
{
    [Required]
    [StringLength(20, MinimumLength = 6)]
    public string LicensePlate { get; set; } = string.Empty;

    [Required]
    [StringLength(100)]
    public string VehicleType { get; set; } = string.Empty;

    [Range(0.5, 60)]
    public decimal PayloadCapacityTons { get; set; }

    [Range(3, 80)]
    public decimal FuelNormPer100Km { get; set; }

    public FuelType FuelType { get; set; }
    public VehicleStatus Status { get; set; }
}

public class UpdateOrderRequest
{
    public int? DistrictId { get; set; }

    [Required]
    [StringLength(150)]
    public string CustomerName { get; set; } = string.Empty;

    [Required]
    [StringLength(20)]
    public string CustomerPhone { get; set; } = string.Empty;

    [Required]
    [StringLength(250)]
    public string DeliveryAddress { get; set; } = string.Empty;

    public double? DeliveryLat { get; set; }
    public double? DeliveryLng { get; set; }

    [Required]
    [StringLength(200)]
    public string CargoDescription { get; set; } = string.Empty;

    [Range(1, 50000)]
    public decimal CargoWeightKg { get; set; }

    public OrderStatus Status { get; set; }
}

public class OcrScanPushRequest
{
    /// <summary>
    /// Chuỗi văn bản thô quét được từ ML Kit (QR hoặc OCR nhãn giấy dán thùng).
    /// VD: "Tai xe Hung - Quan 9 - 25kg hat Arabica, 10 thung sua"
    /// </summary>
    [StringLength(1000)]
    public string? RawText { get; set; }

    public int? DriverId { get; set; }

    /// <summary>
    /// Q9 | Q1 | Q12 (tùy chọn nếu RawText đã chứa tên quận/chi nhánh).
    /// </summary>
    [StringLength(16)]
    public string? BranchCode { get; set; }

    [StringLength(200)]
    public string? CargoDescription { get; set; }

    [StringLength(150)]
    public string? CustomerName { get; set; }

    [StringLength(250)]
    public string? DeliveryAddress { get; set; }

    [StringLength(20)]
    public string? CustomerPhone { get; set; }

    [Range(1, 5000)]
    public decimal? CargoWeightKg { get; set; }

    public double? DepotLat { get; set; }
    public double? DepotLng { get; set; }

    public string? ScannedBy { get; set; }
}

public class OcrScanPushResponse
{
    public int OrderId { get; set; }
    public string OrderCode { get; set; } = string.Empty;
    public int DriverId { get; set; }
    public string DriverName { get; set; } = string.Empty;
    public string VehiclePlate { get; set; } = string.Empty;
    public string BranchCode { get; set; } = string.Empty;
    public string BranchName { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string DeliveryAddress { get; set; } = string.Empty;
    public string CustomerPhone { get; set; } = string.Empty;
    public string CargoDescription { get; set; } = string.Empty;
    public decimal CargoWeightKg { get; set; }
    public DateTimeOffset RecordedAtUtc { get; set; }
    public string RecordedDateVn { get; set; } = string.Empty;
    public string RecordedTimeVn { get; set; } = string.Empty;
    public string ParsedSummary { get; set; } = string.Empty;
}

public class DailyScheduleOrderItemDto
{
    public int OrderId { get; set; }
    public string OrderCode { get; set; } = string.Empty;
    public int? TripId { get; set; }
    public string? TripCode { get; set; }
    public int? StopSequence { get; set; }
    public int? DriverId { get; set; }
    public string DriverName { get; set; } = "Chưa phân công";
    public string VehiclePlate { get; set; } = "--";
    public string BranchCode { get; set; } = string.Empty;
    public string DistrictName { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string DeliveryAddress { get; set; } = string.Empty;
    public string CargoDescription { get; set; } = string.Empty;
    public decimal CargoWeightKg { get; set; }
    public string Status { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? EstimatedArrivalAtStopUtc { get; set; }
    public DateTimeOffset? DeliveredAtUtc { get; set; }
}

public class DailyScheduleDriverRowDto
{
    public int DriverId { get; set; }
    public string DriverName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string VehiclePlate { get; set; } = string.Empty;
    public string LiveState { get; set; } = "IDLE_AT_DEPOT";
    public int TotalOrdersToday { get; set; }
    public int DeliveredToday { get; set; }
    public int InTransitToday { get; set; }
    public int WaitingToday { get; set; }
    public string? ActiveBranchName { get; set; }
    public DateTimeOffset? LatestEtaUtc { get; set; }
}

public class DailyScheduleResponse
{
    public string DateVn { get; set; } = string.Empty;
    public int TotalOrders { get; set; }
    public int WaitingOrders { get; set; }
    public int InTransitOrders { get; set; }
    public int DeliveredOrders { get; set; }
    public int ActiveDriversCount { get; set; }
    public List<DailyScheduleDriverRowDto> Drivers { get; set; } = [];
    public List<DailyScheduleOrderItemDto> Orders { get; set; } = [];
}

public class OrderPrintDetailDto
{
    public int OrderId { get; set; }
    public string OrderCode { get; set; } = string.Empty;
    public string TripCode { get; set; } = "--";
    public string Status { get; set; } = string.Empty;
    public string PrintedAtVn { get; set; } = string.Empty;
    public string CreatedAtVn { get; set; } = string.Empty;
    public string? EstimatedArrivalVn { get; set; }
    public string? DeliveredAtVn { get; set; }

    public string DepotName { get; set; } = "Kho Tổng Nguyên Liệu Cà Phê CaféFleet";
    public string DepotAddress { get; set; } = string.Empty;

    public string CustomerName { get; set; } = string.Empty;
    public string CustomerPhone { get; set; } = string.Empty;
    public string DistrictName { get; set; } = string.Empty;
    public string DeliveryAddress { get; set; } = string.Empty;

    public string DriverName { get; set; } = "Chưa phân công";
    public string DriverPhone { get; set; } = "--";
    public string VehiclePlate { get; set; } = "--";
    public string VehicleType { get; set; } = "--";

    public string CargoDescription { get; set; } = string.Empty;
    public decimal CargoWeightKg { get; set; }
    public int? StopSequence { get; set; }

    /// <summary>
    /// Nội dung chuẩn để in nhãn/QR dán lên thùng hàng cho ML Kit quét lại dễ dàng.
    /// </summary>
    public string LabelTextForMlKit { get; set; } = string.Empty;
}
