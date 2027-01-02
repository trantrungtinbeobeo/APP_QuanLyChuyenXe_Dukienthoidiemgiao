using System.ComponentModel.DataAnnotations;
using quanlychuyenxe_nhom3.DTOs.Routes;

namespace quanlychuyenxe_nhom3.DTOs.Tracking;

/// <summary>
/// Payload tọa độ GPS định kỳ 5-10 giây gửi từ Flutter App (hoặc Mock GPS) qua SignalR / REST API.
/// </summary>
public class GpsPingRequest
{
    [Required]
    [Range(1, int.MaxValue)]
    public int TripId { get; set; }

    [Range(-90.0, 90.0)]
    public double Lat { get; set; }

    [Range(-180.0, 180.0)]
    public double Lng { get; set; }

    /// <summary>
    /// Vận tốc tức thời của xe (km/h).
    /// </summary>
    [Range(0.0, 200.0)]
    public double CurrentSpeed { get; set; }

    /// <summary>
    /// Thời điểm ghi nhận GPS (UTC). Nếu bỏ trống Backend tự lấy UTC hiện tại.
    /// </summary>
    public DateTimeOffset? Timestamp { get; set; }

    /// <summary>
    /// Sai số GPS tính bằng mét (tùy chọn, mặc định 8m).
    /// </summary>
    [Range(0.0, 10000.0)]
    public double AccuracyM { get; set; } = 8.0;

    /// <summary>
    /// Trạng thái tín hiệu: OK | SIGNAL_LOST_TUNNEL.
    /// </summary>
    [MaxLength(32)]
    public string SignalState { get; set; } = "OK";

    /// <summary>
    /// Khóa chống trùng (tùy chọn; Backend tự sinh nếu client không truyền).
    /// </summary>
    [MaxLength(64)]
    public string? ClientLogId { get; set; }

    /// <summary>
    /// Góc hướng di chuyển (độ, 0-360) để xoay icon xe trên bản đồ (tùy chọn).
    /// </summary>
    public double? HeadingDegrees { get; set; }
}

public class NextStopEtaDto
{
    public int OrderId { get; set; }
    public string OrderCode { get; set; } = string.Empty;
    public int? StopSequence { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string DeliveryAddress { get; set; } = string.Empty;
    public double DeliveryLat { get; set; }
    public double DeliveryLng { get; set; }
    public double RemainingDistanceMeters { get; set; }
    public DateTimeOffset EstimatedArrivalUtc { get; set; }
}

/// <summary>
/// Gói tin trạng thái Live Tracking & Live ETA (kiểu Xanh SM) đẩy real-time qua SignalR tới Web Admin và Flutter App.
/// </summary>
public class LiveTrackingUpdateDto
{
    public int TripId { get; set; }
    public string TripCode { get; set; } = string.Empty;
    public string TripStatus { get; set; } = string.Empty;
    public string DriverName { get; set; } = string.Empty;
    public string VehiclePlate { get; set; } = string.Empty;

    // Vị trí & vận tốc làm mượt EMA
    public double Lat { get; set; }
    public double Lng { get; set; }
    public double? HeadingDegrees { get; set; }
    public double RawSpeedKmh { get; set; }
    public double SmoothedSpeedKmh { get; set; }
    public string SignalState { get; set; } = "OK";
    public DateTimeOffset TimestampUtc { get; set; }

    // Tiến độ dọc theo Polyline
    public double TotalDistanceMeters { get; set; }
    public double RemainingDistanceMeters { get; set; }
    public double RemainingDistanceKm { get; set; }
    public double CompletionPercent { get; set; }

    // Live ETA & Deadband (>= 60 giây)
    public DateTimeOffset ComputedEtaUtc { get; set; }
    public DateTimeOffset BroadcastEtaUtc { get; set; }
    public bool EtaUpdatedOnUi { get; set; }
    public int EtaDeltaSeconds { get; set; }
    public int EstimatedRemainingMinutes { get; set; }
    public int DelayMinutes { get; set; }

    /// <summary>
    /// Thông báo nhẹ kiểu Xanh SM khi bị kẹt xe (VD: "Đường phía trước hơi đông, +4 phút").
    /// </summary>
    public string? TrafficAdvisoryMessage { get; set; }

    /// <summary>
    /// Trạng thái giao thông hiện tại: GREEN | ORANGE | RED.
    /// </summary>
    public string TrafficLevel { get; set; } = "GREEN";

    public bool IsPeakHour { get; set; }
    public string? ActiveCongestionZone { get; set; }

    // Kiểm tra lệch tuyến (> 50m) & tự động định tuyến lại OSRM
    public double DistanceFromRouteMeters { get; set; }
    public bool IsOffRoute { get; set; }
    public bool WasRerouted { get; set; }
    public int RerouteCount { get; set; }

    /// <summary>
    /// Khi WasRerouted = true, gửi kèm luôn tuyến đường mới để Frontend vẽ lại Polyline ngay lập tức.
    /// </summary>
    public ComputedRouteResult? UpdatedRoute { get; set; }

    /// <summary>
    /// Điểm giao quán cà phê kế tiếp theo thứ tự StopSequence.
    /// </summary>
    public NextStopEtaDto? NextStop { get; set; }
}
