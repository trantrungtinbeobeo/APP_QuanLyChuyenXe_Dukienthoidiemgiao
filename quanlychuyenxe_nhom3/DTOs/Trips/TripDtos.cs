using System.ComponentModel.DataAnnotations;
using quanlychuyenxe_nhom3.Models.Enums;

namespace quanlychuyenxe_nhom3.DTOs.Trips;

public class CreateTripRequest
{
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

    [Required(ErrorMessage = "Tên khách hàng là bắt buộc.")]
    [StringLength(150)]
    public string CustomerName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Số điện thoại khách hàng là bắt buộc.")]
    [StringLength(20)]
    public string CustomerPhone { get; set; } = string.Empty;

    [Required(ErrorMessage = "Địa chỉ giao hàng là bắt buộc.")]
    [StringLength(250)]
    public string DeliveryAddress { get; set; } = string.Empty;

    public double DeliveryLat { get; set; }
    public double DeliveryLng { get; set; }

    [Required]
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
    public string OriginAddress { get; set; } = string.Empty;
    public string DestinationAddress { get; set; } = string.Empty;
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
    public TripStatus Status { get; set; }
    public string? Notes { get; set; }
    public TripAssignmentResponse? ActiveAssignment { get; set; }
    public List<OrderResponse> Orders { get; set; } = [];
    public decimal TotalCargoWeightKg { get; set; }
}
