using quanlychuyenxe_nhom3.Models.Enums;

namespace quanlychuyenxe_nhom3.Models.Entities;

public class FuelPriceConfig
{
    public int Id { get; set; }
    public FuelType FuelType { get; set; }
    public decimal PricePerLiterVnd { get; set; }
    public DateOnly EffectiveFrom { get; set; }
}

public class FuelExpense
{
    public int Id { get; set; }
    public int TripId { get; set; }
    public int VehicleId { get; set; }
    public decimal PlannedDistanceKm { get; set; }
    public decimal ActualDistanceKm { get; set; }
    public decimal FuelNormPer100Km { get; set; }
    public decimal UnitFuelPriceVnd { get; set; }
    public decimal EstimatedFuelCostVnd { get; set; }
    public decimal ActualFuelCostVnd { get; set; }
    public decimal ExtraCostVnd { get; set; }
    public string? ExtraCostNote { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
