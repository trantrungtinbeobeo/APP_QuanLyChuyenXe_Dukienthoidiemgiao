using quanlychuyenxe_nhom3.Models.Enums;

namespace quanlychuyenxe_nhom3.Models.Entities;

public class Trip
{
    public int Id { get; set; }
    public string TripCode { get; set; } = string.Empty;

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

    public TripStatus Status { get; set; } = TripStatus.Scheduled;
    public string? Notes { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
