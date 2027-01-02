using System.ComponentModel.DataAnnotations;
using quanlychuyenxe_nhom3.DTOs.Routes;
using quanlychuyenxe_nhom3.DTOs.Trips;

namespace quanlychuyenxe_nhom3.DTOs.Tracking;

public class FleetVehicleSnapshotDto
{
    public int DriverId { get; set; }
    public string DriverName { get; set; } = string.Empty;
    public string DriverPhone { get; set; } = string.Empty;
    public int? VehicleId { get; set; }
    public string VehiclePlate { get; set; } = string.Empty;
    public string VehicleType { get; set; } = string.Empty;

    public int? ActiveTripId { get; set; }
    public string? ActiveTripCode { get; set; }

    /// <summary>
    /// IDLE_AT_DEPOT (đang đứng ở kho chờ đơn) | READY_AT_DEPOT (có đơn, chờ bấm bắt đầu) | IN_TRANSIT (đang giao hàng).
    /// </summary>
    public string State { get; set; } = "IDLE_AT_DEPOT";

    public double CurrentLat { get; set; }
    public double CurrentLng { get; set; }
    public double CurrentSpeedKmh { get; set; }
    public string? DestinationBranchName { get; set; }
    public int PendingOrderCount { get; set; }
    public DateTimeOffset? EstimatedArrivalUtc { get; set; }
    public int EstimatedRemainingMinutes { get; set; }
    public string? TrafficAdvisoryMessage { get; set; }
    public List<OrderResponse> Orders { get; set; } = [];
}

public class FleetBoardSnapshotDto
{
    public double DepotLat { get; set; }
    public double DepotLng { get; set; }
    public string DepotAddress { get; set; } = string.Empty;
    public bool IsPeakHour { get; set; }
    public bool IsJamAheadActive { get; set; }
    public List<FleetVehicleSnapshotDto> Fleet { get; set; } = [];
    public List<BranchOptionDto> Branches { get; set; } = [];
}

public class BranchOptionDto
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string BranchTitle { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public double Lat { get; set; }
    public double Lng { get; set; }
}

public class StartDriverTripRequest
{
    [Range(-90.0, 90.0)]
    public double DepotLat { get; set; }

    [Range(-180.0, 180.0)]
    public double DepotLng { get; set; }

    [StringLength(250)]
    public string? DepotAddress { get; set; }
}

/// <summary>
/// Ghim bất kỳ tọa độ đích nào trên bản đồ để tìm đường ngắn nhất từ Kho hiện tại và chạy mô phỏng realtime ngay.
/// </summary>
public class StartDriverToPinRequest
{
    [Range(-90.0, 90.0)]
    public double DepotLat { get; set; }

    [Range(-180.0, 180.0)]
    public double DepotLng { get; set; }

    [StringLength(250)]
    public string? DepotAddress { get; set; }

    [Range(-90.0, 90.0)]
    public double DestLat { get; set; }

    [Range(-180.0, 180.0)]
    public double DestLng { get; set; }

    [StringLength(200)]
    public string? DestLabel { get; set; }

    /// <summary>
    /// Nếu true (khi người dùng bấm nút Làm mới giao thông trên bản đồ), bỏ qua RAM cache để đọc lưu lượng thực tế mới nhất.
    /// </summary>
    public bool ForceRefresh { get; set; }
}

public class StartDriverTripResponse
{
    public TripDetailResponse Trip { get; set; } = null!;
    public ComputedRouteResult? Route { get; set; }
}

/// <summary>
/// Giai đoạn 1: Xem trước lộ trình & ước tính thời gian chuẩn lưu lượng thực tế TRƯỚC khi xe xuất phát (chưa bật EMA).
/// </summary>
public class PreviewDriverRouteRequest
{
    [Range(-90.0, 90.0)]
    public double DepotLat { get; set; }

    [Range(-180.0, 180.0)]
    public double DepotLng { get; set; }

    [StringLength(250)]
    public string? DepotAddress { get; set; }

    /// <summary>
    /// Nếu có truyền tọa độ đích (từ bước ghim điểm trên bản đồ) sẽ lưu đích tạm cho chuyến chờ xuất phát.
    /// Nếu bỏ trống sẽ lấy theo danh sách đơn hàng hiện có của tài xế.
    /// </summary>
    [Range(-90.0, 90.0)]
    public double? DestLat { get; set; }

    [Range(-180.0, 180.0)]
    public double? DestLng { get; set; }

    [StringLength(200)]
    public string? DestLabel { get; set; }

    /// <summary>
    /// Nếu true (khi người dùng bấm nút Làm mới giao thông trên bản đồ), bỏ qua RAM cache để đọc lưu lượng thực tế mới nhất.
    /// </summary>
    public bool ForceRefresh { get; set; }
}

public class PreviewDriverRouteResponse
{
    public int DriverId { get; set; }
    public string DriverName { get; set; } = string.Empty;
    public string VehiclePlate { get; set; } = string.Empty;
    public string DestinationLabel { get; set; } = string.Empty;
    public double DestinationLat { get; set; }
    public double DestinationLng { get; set; }
    public double DistanceKm { get; set; }
    public int EstimatedDurationMinutes { get; set; }
    public int TrafficDelayMinutes { get; set; }
    public DateTimeOffset EstimatedArrivalUtc { get; set; }
    public string Provider { get; set; } = string.Empty;
    public ComputedRouteResult Route { get; set; } = null!;
}

/// <summary>
/// Tạo đơn hàng trực tiếp từ bước quét ML Kit (hoặc nút demo kho) gắn thẳng vào tài khoản tài xế.
/// </summary>
public class QuickPushBranchOrderRequest
{
    [Required]
    [Range(1, int.MaxValue)]
    public int DriverId { get; set; }

    /// <summary>
    /// Mã 1 trong 3 chi nhánh: Q9 | Q1 | Q12.
    /// </summary>
    [Required]
    [StringLength(16)]
    public string BranchCode { get; set; } = "Q9";

    [StringLength(200)]
    public string? CargoDescription { get; set; }

    [StringLength(150)]
    public string? CustomerName { get; set; }

    [StringLength(250)]
    public string? DeliveryAddress { get; set; }

    [StringLength(20)]
    public string? CustomerPhone { get; set; }

    [Range(5, 5000)]
    public decimal CargoWeightKg { get; set; } = 180m;

    public double? DepotLat { get; set; }
    public double? DepotLng { get; set; }
}

public class ToggleJamAheadRequest
{
    [Required]
    [Range(1, int.MaxValue)]
    public int TripId { get; set; }

    public bool Enable { get; set; }
}
