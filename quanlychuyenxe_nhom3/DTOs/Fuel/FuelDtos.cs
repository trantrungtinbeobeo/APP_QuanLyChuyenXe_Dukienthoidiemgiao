using System.ComponentModel.DataAnnotations;
using quanlychuyenxe_nhom3.Models.Enums;

namespace quanlychuyenxe_nhom3.DTOs.Fuel;

public class CalculateFuelExpenseRequest
{
    [Required]
    public int TripId { get; set; }

    [Range(0.1, 5000, ErrorMessage = "Quãng đường thực tế phải từ 0.1 đến 5000 km.")]
    public decimal? ActualDistanceKm { get; set; }

    [Range(0, 100_000_000, ErrorMessage = "Chi phí phát sinh không hợp lệ.")]
    public decimal ExtraCostVnd { get; set; } = 0;

    [StringLength(300)]
    public string? ExtraCostNote { get; set; }
}

public class UpdateFuelPriceRequest
{
    [Required]
    public FuelType FuelType { get; set; }

    [Range(5000, 100000, ErrorMessage = "Đơn giá nhiên liệu phải từ 5,000 đến 100,000 VND/lít.")]
    public decimal PricePerLiterVnd { get; set; }
}

public class FuelPriceResponse
{
    public FuelType FuelType { get; set; }
    public decimal PricePerLiterVnd { get; set; }
    public DateOnly EffectiveFrom { get; set; }
}

public class TripCostSummaryResponse
{
    public int TripId { get; set; }
    public string TripCode { get; set; } = string.Empty;
    public int VehicleId { get; set; }
    public string LicensePlate { get; set; } = string.Empty;
    public FuelType FuelType { get; set; }

    public decimal PlannedDistanceKm { get; set; }
    public decimal ActualDistanceKm { get; set; }
    public decimal FuelNormPer100Km { get; set; }
    public decimal UnitFuelPriceVnd { get; set; }

    public decimal EstimatedFuelLiters { get; set; }
    public decimal ActualFuelLiters { get; set; }
    public decimal EstimatedFuelCostVnd { get; set; }
    public decimal ActualFuelCostVnd { get; set; }

    public int TollPassCount { get; set; }
    public decimal TotalTollCostVnd { get; set; }

    public decimal ExtraCostVnd { get; set; }
    public string? ExtraCostNote { get; set; }

    public decimal TotalTripCostVnd { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}
