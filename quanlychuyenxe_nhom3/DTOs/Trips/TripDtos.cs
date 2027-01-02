using System.ComponentModel.DataAnnotations;
using quanlychuyenxe_nhom3.DTOs.Routes;
using quanlychuyenxe_nhom3.Models.Enums;

namespace quanlychuyenxe_nhom3.DTOs.Trips;

public class DistrictResponse
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string DirectionZone { get; set; } = string.Empty;
    public double CenterLat { get; set; }
    public double CenterLng { get; set; }
    public int PendingOrderCount { get; set; }
}

public class CreateTripRequest
{
    public int? PrimaryDistrictId { get; set; }

    [Required(ErrorMessage = "Điểm xuất phát là bắt buộc.")]
    [StringLength(250)]
    public string OriginAddress { get; set; } = string.Empty;

    public double OriginLat { get; set; }
    public double OriginLng { get; set; }

    [Required(ErrorMessage = "Điểm đến là bắt buộc.")]
    [StringLength(250)]
    public string DestinationAddress { get; set; } = string.Empty;

    public double DestinationLat { get; set; }
    public double DestinationLng { get; set; }

    [Required]
    public DateTimeOffset PlannedDepartureTime { get; set; }

    [Range(0.5, 5000, ErrorMessage = "Quãng đường dự kiến phải từ 0.5 đến 5000 km.")]
    public decimal PlannedDistanceKm { get; set; }

    public bool IsHighway { get; set; }
    public string? SelectedRouteName { get; set; }
    public string? Notes { get; set; }

    /// <summary>
    /// Cho phép phân công ngay xe và tài xế khi tạo chuyến (tùy chọn).
    /// </summary>
    public int? VehicleId { get; set; }
    public int? DriverId { get; set; }
}

/// <summary>
/// Gom 2-4 đơn hàng nguyên liệu cà phê cùng khu vực/hướng thành 1 chuyến xe (Trip) theo thứ tự StopSequence.
/// </summary>
public class GroupOrdersIntoTripRequest
{
    [Required(ErrorMessage = "Vui lòng chọn danh sách đơn hàng cần gom.")]
    [MinLength(1, ErrorMessage = "Cần chọn ít nhất 1 đơn hàng (khuyến nghị 2-4 đơn cùng hướng).")]
    [MaxLength(6, ErrorMessage = "Một chuyến gom nội thành chỉ nên tối đa 6 đơn hàng.")]
    public List<int> OrderIds { get; set; } = [];

    /// <summary>
    /// Nếu bỏ trống sẽ mặc định xuất phát từ Kho Tổng Nguyên Liệu Cà Phê Thủ Đức.
    /// </summary>
    [StringLength(250)]
    public string? OriginAddress { get; set; }

    public double? OriginLat { get; set; }
    public double? OriginLng { get; set; }

    public DateTimeOffset? PlannedDepartureTime { get; set; }

    /// <summary>
    /// Gán ngay tài xế và xe tải khi gom chuyến (tùy chọn; bắt buộc nếu StartImmediately = true).
    /// </summary>
    public int? VehicleId { get; set; }
    public int? DriverId { get; set; }

    /// <summary>
    /// Tự động sắp xếp StopSequence theo thứ tự điểm dừng gần nhất tính từ kho (Nearest-Neighbor).
    /// </summary>
    public bool AutoOptimizeStopSequence { get; set; } = true;

    /// <summary>
    /// Nếu true, chuyển chuyến sang InProgress ngay lập tức và cache tuyến OSRM.
    /// </summary>
    public bool StartImmediately { get; set; }

    [StringLength(500)]
    public string? Notes { get; set; }
}

public class AssignTripRequest
{
    [Required]
    public int VehicleId { get; set; }

    [Required]
    public int DriverId { get; set; }
}

public class UpdateTripStatusRequest
{
    [Required]
    public TripStatus Status { get; set; }

    /// <summary>
    /// Quãng đường thực tế (km) khi hoàn thành chuyến (tùy chọn; nếu bỏ trống dùng PlannedDistanceKm).
    /// </summary>
    [Range(0.1, 5000)]
    public decimal? ActualDistanceKm { get; set; }
}

public class CreateOrderRequest
{
    public int? TripId { get; set; }
    public int? StopSequence { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Vui lòng chọn Quận/Huyện giao hàng (DistrictId).")]
    public int DistrictId { get; set; } = 1;

    [StringLength(20)]
    public string? WardCode { get; set; }

    [Required(ErrorMessage = "Tên chi nhánh / khách hàng là bắt buộc.")]
    [StringLength(150)]
    public string CustomerName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Số điện thoại liên hệ là bắt buộc.")]
    [StringLength(20)]
    public string CustomerPhone { get; set; } = string.Empty;

    [Required(ErrorMessage = "Địa chỉ giao hàng là bắt buộc.")]
    [StringLength(250)]
    public string DeliveryAddress { get; set; } = string.Empty;

    [Range(-90.0, 90.0)]
    public double DeliveryLat { get; set; }

    [Range(-180.0, 180.0)]
    public double DeliveryLng { get; set; }

    [Required(ErrorMessage = "Mô tả nguyên liệu/hàng hóa là bắt buộc.")]
    [StringLength(200)]
    public string CargoDescription { get; set; } = string.Empty;

    [Range(1, 50000, ErrorMessage = "Khối lượng hàng hóa phải từ 1 đến 50,000 kg.")]
    public decimal CargoWeightKg { get; set; }
}

public class UpdateOrderStatusRequest
{
    [Required]
    public OrderStatus Status { get; set; }
}

public class OrderResponse
{
    public int Id { get; set; }
    public string OrderCode { get; set; } = string.Empty;
    public int? TripId { get; set; }
    public int? StopSequence { get; set; }
    public int DistrictId { get; set; }
    public string? DistrictCode { get; set; }
    public string? DistrictName { get; set; }
    public string? DirectionZone { get; set; }
    public string? WardCode { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string CustomerPhone { get; set; } = string.Empty;
    public string DeliveryAddress { get; set; } = string.Empty;
    public double DeliveryLat { get; set; }
    public double DeliveryLng { get; set; }
    public string CargoDescription { get; set; } = string.Empty;
    public decimal CargoWeightKg { get; set; }
    public OrderStatus Status { get; set; }
    public DateTimeOffset? EstimatedArrivalAtStopUtc { get; set; }
    public DateTimeOffset? DeliveredAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class TripAssignmentResponse
{
    public int Id { get; set; }
    public int TripId { get; set; }
    public int VehicleId { get; set; }
    public string VehicleLicensePlate { get; set; } = string.Empty;
    public decimal VehiclePayloadTons { get; set; }
    public int DriverId { get; set; }
    public string DriverFullName { get; set; } = string.Empty;
    public LicenseClass DriverLicenseClass { get; set; }
    public DateTimeOffset ShiftStart { get; set; }
    public DateTimeOffset ShiftEnd { get; set; }
    public bool IsActive { get; set; }
}

public class TripDetailResponse
{
    public int Id { get; set; }
    public string TripCode { get; set; } = string.Empty;
    public int? PrimaryDistrictId { get; set; }
    public string? PrimaryDistrictName { get; set; }

    public string OriginAddress { get; set; } = string.Empty;
    public double OriginLat { get; set; }
    public double OriginLng { get; set; }

    public string DestinationAddress { get; set; } = string.Empty;
    public double DestinationLat { get; set; }
    public double DestinationLng { get; set; }

    public DateTimeOffset PlannedDepartureTime { get; set; }
    public DateTimeOffset? ActualDepartureTime { get; set; }
    public DateTimeOffset EstimatedArrivalTime { get; set; }
    public DateTimeOffset? ActualArrivalTime { get; set; }
    public decimal PlannedDistanceKm { get; set; }
    public decimal? ActualDistanceKm { get; set; }
    public decimal CongestionFactor { get; set; }
    public int EstimatedDurationMinutes { get; set; }
    public EtaCalculationSource EtaSource { get; set; }
    public string? SelectedRouteName { get; set; }

    // Route cache & Live ETA fields
    public double? BaseDistanceMeters { get; set; }
    public int? BaseDurationSeconds { get; set; }
    public string? RouteProvider { get; set; }
    public DateTimeOffset? RouteCachedAtUtc { get; set; }
    public int RouteRerouteCount { get; set; }
    public double? SmoothedSpeedKmh { get; set; }
    public DateTimeOffset? LastBroadcastEtaUtc { get; set; }
    public int LastDelayMinutes { get; set; }
    public string? TrafficAdvisoryMessage { get; set; }

    public TripStatus Status { get; set; }
    public string? Notes { get; set; }
    public TripAssignmentResponse? ActiveAssignment { get; set; }
    public List<OrderResponse> Orders { get; set; } = [];
    public decimal TotalCargoWeightKg { get; set; }

    /// <summary>
    /// Tuyến đường chi tiết kèm đoạn màu cảnh báo ùn tắc (có sẵn khi gom chuyến hoặc khi TripStarted).
    /// </summary>
    public ComputedRouteResult? CachedRoute { get; set; }
}
