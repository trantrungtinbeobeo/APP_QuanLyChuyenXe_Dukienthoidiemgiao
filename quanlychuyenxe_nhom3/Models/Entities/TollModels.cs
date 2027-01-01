using quanlychuyenxe_nhom3.Models.Enums;

namespace quanlychuyenxe_nhom3.Models.Entities;

public class TollStation
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string RouteName { get; set; } = string.Empty;
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public double GeofenceRadiusMeters { get; set; } = 150;
    public bool IsActive { get; set; } = true;
}

public class TollFeeRate
{
    public int Id { get; set; }
    public int TollStationId { get; set; }
    public BotVehicleGroup BotVehicleGroup { get; set; }
    public decimal FeeAmountVnd { get; set; }
    public DateOnly EffectiveFrom { get; set; }
}

public class TollRecord
{
    public int Id { get; set; }
    public int TripId { get; set; }
    public int VehicleId { get; set; }
    public int TollStationId { get; set; }
    public DateTimeOffset PassedAt { get; set; }
    public decimal FeeAmountVnd { get; set; }
    public TollDetectionMethod DetectionMethod { get; set; } = TollDetectionMethod.DriverManual;

    /// <summary>
    /// Idempotency key sinh từ điện thoại để chống ghi đúp khi đồng bộ lại từ SQLite offline.
    /// </summary>
    public Guid ClientEventId { get; set; } = Guid.NewGuid();
}
