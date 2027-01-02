using System.ComponentModel.DataAnnotations;
using quanlychuyenxe_nhom3.Models.Enums;

namespace quanlychuyenxe_nhom3.DTOs.Tolls;

public class RecordTollPassRequest
{
    [Required]
    public int TripId { get; set; }

    [Required]
    public int TollStationId { get; set; }

    public DateTimeOffset? PassedAt { get; set; }

    public TollDetectionMethod DetectionMethod { get; set; } = TollDetectionMethod.DriverManual;

    /// <summary>
    /// Idempotency key từ Mobile App (tùy chọn khi test qua API, hệ thống tự sinh nếu bỏ trống).
    /// </summary>
    public Guid? ClientEventId { get; set; }
}

public class CheckGeofenceTollRequest
{
    [Required]
    public int TripId { get; set; }

    [Range(-90, 90)]
    public double Latitude { get; set; }

    [Range(-180, 180)]
    public double Longitude { get; set; }

    public DateTimeOffset? RecordedAt { get; set; }
    public Guid? ClientEventId { get; set; }
}

public class TollFeeRateResponse
{
    public BotVehicleGroup BotVehicleGroup { get; set; }
    public decimal FeeAmountVnd { get; set; }
}

public class TollStationResponse
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string RouteName { get; set; } = string.Empty;
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public double GeofenceRadiusMeters { get; set; }
    public bool IsActive { get; set; }
    public List<TollFeeRateResponse> FeeRates { get; set; } = [];
}

public class TollRecordResponse
{
    public int Id { get; set; }
    public int TripId { get; set; }
    public string TripCode { get; set; } = string.Empty;
    public int VehicleId { get; set; }
    public string LicensePlate { get; set; } = string.Empty;
    public int TollStationId { get; set; }
    public string TollStationName { get; set; } = string.Empty;
    public DateTimeOffset PassedAt { get; set; }
    public decimal FeeAmountVnd { get; set; }
    public TollDetectionMethod DetectionMethod { get; set; }
    public Guid ClientEventId { get; set; }
}

public class TollSummaryItem
{
    public int ReferenceId { get; set; }
    public string Label { get; set; } = string.Empty;
    public int PassCount { get; set; }
    public decimal TotalFeeVnd { get; set; }
}

public class TollSummaryReportResponse
{
    public int? Year { get; set; }
    public int? Month { get; set; }
    public int TotalPassCount { get; set; }
    public decimal GrandTotalFeeVnd { get; set; }
    public List<TollSummaryItem> ByVehicle { get; set; } = [];
    public List<TollSummaryItem> ByTrip { get; set; } = [];
}
