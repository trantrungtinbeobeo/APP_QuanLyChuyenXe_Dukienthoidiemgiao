using quanlychuyenxe_nhom3.Models.Enums;

namespace quanlychuyenxe_nhom3.Models.Entities;

/// <summary>
/// Bảng đơn hàng giao vận (tách riêng với Trip).
/// Một chuyến xe (Trip) có thể gom nhiều ShipmentOrder theo thứ tự dừng StopSequence.
/// </summary>
public class ShipmentOrder
{
    public int Id { get; set; }
    public string OrderCode { get; set; } = string.Empty;

    /// <summary>
    /// Khóa ngoại tới chuyến xe khi đơn đã được gom chuyến (null nếu đang chờ điều phối).
    /// </summary>
    public int? TripId { get; set; }

    /// <summary>
    /// Thứ tự điểm dừng trong chuyến (1, 2, 3, 4...). Null khi chưa gom chuyến.
    /// </summary>
    public int? StopSequence { get; set; }

    /// <summary>
    /// Quận/Huyện giao hàng (bắt buộc để lọc & gom đơn theo khu vực).
    /// </summary>
    public int DistrictId { get; set; }

    /// <summary>
    /// Mã phường/xã (tùy chọn).
    /// </summary>
    public string? WardCode { get; set; }

    public string CustomerName { get; set; } = string.Empty;
    public string CustomerPhone { get; set; } = string.Empty;
    public string DeliveryAddress { get; set; } = string.Empty;

    /// <summary>
    /// Tọa độ thực tế điểm giao hàng để gọi Routing API và tính quãng đường thật.
    /// </summary>
    public double DeliveryLat { get; set; }
    public double DeliveryLng { get; set; }

    public string CargoDescription { get; set; } = string.Empty;
    public decimal CargoWeightKg { get; set; }
    public OrderStatus Status { get; set; } = OrderStatus.Pending;

    /// <summary>
    /// Thời điểm dự kiến xe tới điểm dừng của đơn hàng này.
    /// </summary>
    public DateTimeOffset? EstimatedArrivalAtStopUtc { get; set; }

    public DateTimeOffset? DeliveredAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public District? District { get; set; }
    public Trip? Trip { get; set; }
}
