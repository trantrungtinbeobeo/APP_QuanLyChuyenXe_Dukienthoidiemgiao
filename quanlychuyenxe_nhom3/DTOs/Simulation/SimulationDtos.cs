using System.ComponentModel.DataAnnotations;
using quanlychuyenxe_nhom3.Models.Enums;

namespace quanlychuyenxe_nhom3.DTOs.Simulation;

public class CongestionZoneResponse
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int? DistrictId { get; set; }
    public string? DistrictName { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public double RadiusMeters { get; set; }
    public CongestionSeverity Severity { get; set; }
    public double CongestionSpeedKmh { get; set; }
    public bool IsActive { get; set; }
    public string? Description { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}

public class SimulationStateResponse
{
    public bool IsPeakHour { get; set; }
    public decimal PeakHourSpeedMultiplier { get; set; }
    public double DefaultCongestionSpeedKmh { get; set; }
    public int ActiveCongestionZoneCount { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public string? UpdatedBy { get; set; }
    public List<CongestionZoneResponse> CongestionZones { get; set; } = [];
}

public class UpdatePeakHourRequest
{
    [Required]
    public bool IsPeakHour { get; set; }

    [Range(0.2, 1.0, ErrorMessage = "Hệ số tốc độ giờ cao điểm phải nằm trong khoảng 0.2 đến 1.0.")]
    public decimal? PeakHourSpeedMultiplier { get; set; }

    [StringLength(100)]
    public string? UpdatedBy { get; set; }
}

public class UpdateCongestionZoneRequest
{
    public bool? IsActive { get; set; }
    public CongestionSeverity? Severity { get; set; }

    [Range(5.0, 40.0, ErrorMessage = "Vận tốc kẹt xe phải từ 5 đến 40 km/h.")]
    public double? CongestionSpeedKmh { get; set; }

    [Range(100.0, 3000.0, ErrorMessage = "Bán kính ảnh hưởng phải từ 100 đến 3000 mét.")]
    public double? RadiusMeters { get; set; }
}

public class CreateCongestionZoneRequest
{
    [Required]
    [StringLength(32, MinimumLength = 2)]
    public string Code { get; set; } = string.Empty;

    [Required]
    [StringLength(150, MinimumLength = 3)]
    public string Name { get; set; } = string.Empty;

    public int? DistrictId { get; set; }

    [Range(-90.0, 90.0)]
    public double Latitude { get; set; }

    [Range(-180.0, 180.0)]
    public double Longitude { get; set; }

    [Range(100.0, 3000.0)]
    public double RadiusMeters { get; set; } = 500.0;

    public CongestionSeverity Severity { get; set; } = CongestionSeverity.Heavy;

    [Range(5.0, 40.0)]
    public double CongestionSpeedKmh { get; set; } = 10.0;

    public bool IsActive { get; set; } = true;

    [StringLength(300)]
    public string? Description { get; set; }
}
