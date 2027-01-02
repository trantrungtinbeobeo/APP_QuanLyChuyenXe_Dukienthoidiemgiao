using System.ComponentModel.DataAnnotations;

namespace quanlychuyenxe_nhom3.DTOs.Trips;

public class GpsLogItemDto
{
    [Required(ErrorMessage = "ClientLogId là bắt buộc.")]
    [StringLength(64, MinimumLength = 1, ErrorMessage = "ClientLogId phải từ 1 đến 64 ký tự.")]
    public string ClientLogId { get; set; } = string.Empty;

    [Range(-90.0, 90.0, ErrorMessage = "Latitude phải nằm trong khoảng [-90, 90].")]
    public double Latitude { get; set; }

    [Range(-180.0, 180.0, ErrorMessage = "Longitude phải nằm trong khoảng [-180, 180].")]
    public double Longitude { get; set; }

    [Range(0.0, 300.0, ErrorMessage = "SpeedKmh phải nằm trong khoảng [0, 300].")]
    public double SpeedKmh { get; set; }

    [Range(0.0, 10000.0, ErrorMessage = "AccuracyM phải >= 0.")]
    public double AccuracyM { get; set; }

    public bool IsOfflineLog { get; set; }

    [Required(ErrorMessage = "SignalState là bắt buộc.")]
    [MaxLength(32)]
    public string SignalState { get; set; } = "OK";

    [Required]
    public DateTime RecordedAtUtc { get; set; }
}

public class GpsBatchSyncRequestDto
{
    [Required(ErrorMessage = "Danh sách Logs là bắt buộc.")]
    public List<GpsLogItemDto> Logs { get; set; } = [];
}

public class GpsBatchSyncResponseDto
{
    public int ReceivedCount { get; set; }
    public int InsertedCount { get; set; }
    public int DuplicateSkippedCount { get; set; }
    public List<string> SyncedClientLogIds { get; set; } = [];
}

public class TripGpsLogResponseDto
{
    public long Id { get; set; }
    public string ClientLogId { get; set; } = string.Empty;
    public int TripId { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public double SpeedKmh { get; set; }
    public double AccuracyM { get; set; }
    public bool IsOfflineLog { get; set; }
    public string SignalState { get; set; } = "OK";
    public DateTime RecordedAtUtc { get; set; }
    public DateTime SyncedAtUtc { get; set; }
}

public class RoutePointDto
{
    public double Lat { get; set; }
    public double Lng { get; set; }
    public string? RoadName { get; set; }
    public bool IsMajorRoad { get; set; }

    /// <summary>
    /// Mức độ đông đúc thực tế từ TomTom Traffic Routing: RED (kẹt nặng) | ORANGE (đông xe) | null (thông thoáng).
    /// </summary>
    public string? LiveTrafficLevel { get; set; }
}

public class TripRoutePlanResponseDto
{
    // Giữ nguyên 100% các trường cũ cho app Android Java
    public int TripId { get; set; }
    public double OriginLat { get; set; }
    public double OriginLng { get; set; }
    public double DestLat { get; set; }
    public double DestLng { get; set; }
    public decimal EstimatedDistanceKm { get; set; }
    public List<RoutePointDto> PolylinePoints { get; set; } = [];

    // Trường nghiệp vụ mở rộng
    public string TripCode { get; set; } = string.Empty;
    public string OriginName { get; set; } = string.Empty;
    public string DestName { get; set; } = string.Empty;
    public string DriverName { get; set; } = string.Empty;
    public string VehiclePlate { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int EstimatedDurationMinutes { get; set; }
}

public class TripTrackingSummaryResponseDto
{
    public int TripId { get; set; }
    public string TripCode { get; set; } = string.Empty;
    public string OriginName { get; set; } = string.Empty;
    public string DestName { get; set; } = string.Empty;
    public string DriverName { get; set; } = string.Empty;
    public string VehiclePlate { get; set; } = string.Empty;
    public string TripStatus { get; set; } = string.Empty;

    /// <summary>
    /// Trạng thái giám sát tín hiệu hiện tại: ONLINE | OFFLINE_SYNCED | TUNNEL_WARNING
    /// </summary>
    public string TrackingStatus { get; set; } = "ONLINE";

    public int TotalGpsPoints { get; set; }
    public int OfflineGpsPoints { get; set; }
    public int TunnelWarningCount { get; set; }

    public double? LatestLatitude { get; set; }
    public double? LatestLongitude { get; set; }
    public DateTime? LatestRecordedAtUtc { get; set; }
    public string? LatestSignalState { get; set; }

    public double CurrentSpeedKmh { get; set; }
    public double AverageSpeedKmh { get; set; }
    public double EffectiveSpeedForEtaKmh { get; set; }

    public double TraveledDistanceKm { get; set; }
    public double PlannedDistanceKm { get; set; }
    public double RemainingDistanceKm { get; set; }
    public double CompletionPercent { get; set; }

    public int EstimatedRemainingMinutes { get; set; }
    public DateTime EstimatedArrivalUtc { get; set; }
}

public class TrackingTripListItemDto
{
    public int TripId { get; set; }
    public string TripCode { get; set; } = string.Empty;
    public string OriginName { get; set; } = string.Empty;
    public string DestName { get; set; } = string.Empty;
    public string DriverName { get; set; } = string.Empty;
    public string VehiclePlate { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public decimal PlannedDistanceKm { get; set; }
    public int GpsLogCount { get; set; }
    public DateTimeOffset PlannedDepartureTime { get; set; }
}
