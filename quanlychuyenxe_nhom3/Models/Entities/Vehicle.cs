using quanlychuyenxe_nhom3.Models.Enums;

namespace quanlychuyenxe_nhom3.Models.Entities;

public class Vehicle
{
    public int Id { get; set; }
    public string LicensePlate { get; set; } = string.Empty;
    public string VehicleType { get; set; } = string.Empty;
    public decimal PayloadCapacityTons { get; set; }
    public BotVehicleGroup BotVehicleGroup { get; set; }
    public LicenseClass RequiredLicenseClass { get; set; }
    public decimal FuelNormPer100Km { get; set; }
    public FuelType FuelType { get; set; } = FuelType.Diesel;
    public VehicleStatus Status { get; set; } = VehicleStatus.Available;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}
