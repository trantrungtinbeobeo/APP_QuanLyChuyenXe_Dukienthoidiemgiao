using System.ComponentModel.DataAnnotations;
using quanlychuyenxe_nhom3.DTOs.Trips;

namespace quanlychuyenxe_nhom3.DTOs.Routes;

public class GeoCoordinate
{
    [Range(-90.0, 90.0)]
    public double Lat { get; set; }

    [Range(-180.0, 180.0)]
    public double Lng { get; set; }

    public string? Label { get; set; }
    public int? OrderId { get; set; }
    public int? StopSequence { get; set; }
}

public class RouteSegmentTrafficDto
{
    public int FromIndex { get; set; }
    public int ToIndex { get; set; }

    /// <summary>
    /// Mức độ giao thông của đoạn tuyến: GREEN (thông thoáng) | ORANGE (hơi đông) | RED (kẹt nặng).
    /// </summary>
    public string TrafficLevel { get; set; } = "GREEN";

    public string? CongestionZoneName { get; set; }
    public string? RoadName { get; set; }
    public bool IsMajorRoad { get; set; }
    public double DistanceMeters { get; set; }
    public int EstimatedSeconds { get; set; }
}

public class ComputedRouteResult
{
    public List<RoutePointDto> Polyline { get; set; } = [];
    public double TotalDistanceMeters { get; set; }
    public int BaseDurationSeconds { get; set; }
    public int EffectiveDurationSeconds { get; set; }
    public int DelaySeconds { get; set; }

    /// <summary>
    /// Nguồn tuyến đường: OSRM | Fallback.
    /// </summary>
    public string Provider { get; set; } = "OSRM";

    public bool FromMemoryCache { get; set; }
    public bool FromDatabaseCache { get; set; }
    public bool IsPeakHourApplied { get; set; }
    public DateTimeOffset CachedAtUtc { get; set; }

    public List<RouteSegmentTrafficDto> TrafficSegments { get; set; } = [];
    public List<string> ActiveCongestionZonesHit { get; set; } = [];
}

public class OsrmRoutePreviewRequest
{
    [Required]
    [MinLength(2, ErrorMessage = "Cần ít nhất 2 điểm tọa độ (điểm đi và điểm đến).")]
    public List<GeoCoordinate> Waypoints { get; set; } = [];

    public bool ForceRefresh { get; set; }
}

/// <summary>
/// Kết quả hút (snap) tọa độ GPS về đúng mặt đường gần nhất từ OSRM Nearest Service.
/// </summary>
public class SnappedPointDto
{
    public double OriginalLat { get; set; }
    public double OriginalLng { get; set; }
    public double SnappedLat { get; set; }
    public double SnappedLng { get; set; }
    public string RoadName { get; set; } = string.Empty;
    public double OffsetMeters { get; set; }
    public string Provider { get; set; } = "OSRM";
}
