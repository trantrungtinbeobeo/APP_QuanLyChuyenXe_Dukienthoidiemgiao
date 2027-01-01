using quanlychuyenxe_nhom3.Models.Enums;

namespace quanlychuyenxe_nhom3.Models.Entities;

public class Trip
{
    public int Id { get; set; }
    public string TripCode { get; set; } = string.Empty;

    /// <summary>
    /// Khu vực (Quận/Huyện) chính của chuyến xe sau khi gom đơn.
    /// </summary>
    public int? PrimaryDistrictId { get; set; }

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
    public decimal CongestionFactor { get; set; } = 1.0m;
    public int EstimatedDurationMinutes { get; set; }
    public EtaCalculationSource EtaSource { get; set; } = EtaCalculationSource.OfflinePeakHourFallback;
    public string? SelectedRouteName { get; set; }

    // --- Route Cache (Lớp 2 lưu bền vững trong PostgreSQL, chỉ gọi OSRM 1 lần khi TripStarted hoặc khi lệch tuyến > 50m) ---
    public string? CachedPolylineJson { get; set; }
    public double? BaseDistanceMeters { get; set; }
    public int? BaseDurationSeconds { get; set; }
    public string? RouteProvider { get; set; }
    public DateTimeOffset? RouteCachedAtUtc { get; set; }
    public int RouteRerouteCount { get; set; }

    // --- Trạng thái Live ETA (EMA + Deadband 60s) ---
    public double? SmoothedSpeedKmh { get; set; }
    public DateTimeOffset? LastBroadcastEtaUtc { get; set; }
    public int LastDelayMinutes { get; set; }
    public string? TrafficAdvisoryMessage { get; set; }

    public TripStatus Status { get; set; } = TripStatus.Scheduled;
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public District? PrimaryDistrict { get; set; }
    public ICollection<ShipmentOrder> Orders { get; set; } = new List<ShipmentOrder>();
}
