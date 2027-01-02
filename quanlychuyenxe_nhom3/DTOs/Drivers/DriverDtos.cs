using System.ComponentModel.DataAnnotations;
using quanlychuyenxe_nhom3.Models.Enums;

namespace quanlychuyenxe_nhom3.DTOs.Drivers;

public class CreateDriverRequest
{
    [Required(ErrorMessage = "Họ tên tài xế là bắt buộc.")]
    [StringLength(120, MinimumLength = 2)]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Số điện thoại là bắt buộc.")]
    [StringLength(20, MinimumLength = 9)]
    public string Phone { get; set; } = string.Empty;

    [Required(ErrorMessage = "Số GPLX là bắt buộc.")]
    [StringLength(30, MinimumLength = 6)]
    public string LicenseNumber { get; set; } = string.Empty;

    [Required]
    public LicenseClass LicenseClass { get; set; }

    [Required]
    public DateOnly LicenseExpiryDate { get; set; }
}

public class UpdateDriverStatusRequest
{
    [Required]
    public DriverStatus Status { get; set; }
}

public class DriverResponse
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string LicenseNumber { get; set; } = string.Empty;
    public LicenseClass LicenseClass { get; set; }
    public DateOnly LicenseExpiryDate { get; set; }
    public bool IsLicenseExpired { get; set; }
    public DriverStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
