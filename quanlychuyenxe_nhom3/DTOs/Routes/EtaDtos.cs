using System.ComponentModel.DataAnnotations;
using quanlychuyenxe_nhom3.Models.Enums;

namespace quanlychuyenxe_nhom3.DTOs.Routes;

public class EtaEstimateRequest
{
    [Range(0.5, 5000, ErrorMessage = "Quãng đường phải từ 0.5 đến 5000 km.")]
    public decimal DistanceKm { get; set; }

    public DateTimeOffset DepartureTime { get; set; } = DateTimeOffset.Now;

    /// <summary>
    /// Vận tốc trung bình cơ sở của xe tải (km/h). Mặc định 42 km/h cho tuyến hỗn hợp.
    /// </summary>
    [Range(15, 90)]
    public decimal BaseAverageSpeedKmh { get; set; } = 42m;

    public bool IsHighway { get; set; }
}

public class EtaEstimateResult
{
    public decimal DistanceKm { get; set; }
    public DateTimeOffset DepartureTime { get; set; }
    public DateTimeOffset EstimatedArrivalTime { get; set; }
    public int BaseDurationMinutes { get; set; }
    public int EstimatedDurationMinutes { get; set; }
    public decimal CongestionFactor { get; set; }
    public string PeakPeriodLabel { get; set; } = string.Empty;
    public EtaCalculationSource Source { get; set; }
    public string Explanation { get; set; } = string.Empty;
}

public class RouteComparisonRequest
{
    [Required]
    public string OriginArea { get; set; } = string.Empty;

    [Required]
    public string DestinationArea { get; set; } = string.Empty;

    [Required]
    public int VehicleId { get; set; }

    public DateTimeOffset DepartureTime { get; set; } = DateTimeOffset.Now;
}

public class RouteSuggestionItem
{
    public int RouteTemplateId { get; set; }
    public string RouteName { get; set; } = string.Empty;
    public bool IsHighway { get; set; }
    public decimal DistanceKm { get; set; }
    public EtaEstimateResult Eta { get; set; } = new();
    public int TollStationCount { get; set; }
    public decimal EstimatedTollCostVnd { get; set; }
    public decimal EstimatedFuelCostVnd { get; set; }
    public decimal TotalEstimatedCostVnd { get; set; }
    public bool IsRecommended { get; set; }
    public string RecommendationReason { get; set; } = string.Empty;
}
