using System.ComponentModel.DataAnnotations;
using quanlychuyenxe_nhom3.Models.Enums;

namespace quanlychuyenxe_nhom3.DTOs.Vehicles;

public class CreateVehicleRequest
{
    [Required(ErrorMessage = "Biển số xe là bắt buộc.")]
    [StringLength(20, MinimumLength = 6)]
    public string LicensePlate { get; set; } = string.Empty;

    [Required(ErrorMessage = "Loại xe là bắt buộc.")]
    [StringLength(100)]
    public string VehicleType { get; set; } = string.Empty;

    [Range(0.5, 60, ErrorMessage = "Tải trọng xe phải từ 0.5 đến 60 tấn.")]
    public decimal PayloadCapacityTons { get; set; }

    public BotVehicleGroup? BotVehicleGroup { get; set; }

    public LicenseClass? RequiredLicenseClass { get; set; }

    [Range(3, 80, ErrorMessage = "Định mức tiêu hao phải từ 3 đến 80 lít/100km.")]
    public decimal FuelNormPer100Km { get; set; }

    public FuelType FuelType { get; set; } = FuelType.Diesel;
}

public class UpdateVehicleStatusRequest
{
    [Required]
    public VehicleStatus Status { get; set; }
}

public class VehicleResponse
{
    public int Id { get; set; }
    public string LicensePlate { get; set; } = string.Empty;
    public string VehicleType { get; set; } = string.Empty;
    public decimal PayloadCapacityTons { get; set; }
    public BotVehicleGroup BotVehicleGroup { get; set; }
    public LicenseClass RequiredLicenseClass { get; set; }
    public decimal FuelNormPer100Km { get; set; }
    public FuelType FuelType { get; set; }
    public VehicleStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
