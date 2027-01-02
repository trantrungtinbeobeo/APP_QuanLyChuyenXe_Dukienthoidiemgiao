using quanlychuyenxe_nhom3.Models.Enums;

namespace quanlychuyenxe_nhom3.Models.Entities;

/// <summary>
/// Trạng thái chế độ Demo (Simulation Mode) trên Backend để chủ động bật/tắt Giờ cao điểm khi thuyết trình.
/// </summary>
public class SimulationConfig
{
    public int Id { get; set; } = 1;

    /// <summary>
    /// Cờ giả lập giờ cao điểm trên toàn hệ thống.
    /// </summary>
    public bool IsPeakHour { get; set; }

    /// <summary>
    /// Hệ số tốc độ khi bật giờ cao điểm (VD: 0.65 nghĩa là tốc độ giảm còn 65%, thời gian tăng ~1.54 lần).
    /// </summary>
    public decimal PeakHourSpeedMultiplier { get; set; } = 0.65m;

    /// <summary>
    /// Vận tốc mặc định khi đi qua vùng nghẽn nếu chưa cấu hình riêng (km/h).
    /// </summary>
    public double DefaultCongestionSpeedKmh { get; set; } = 10.0;

    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public string? UpdatedBy { get; set; }
}

/// <summary>
/// Danh sách nút giao / điểm đen ùn tắc thực tế để Admin bật/tắt mô phỏng kẹt xe theo đoạn đường.
/// </summary>
public class CongestionZone
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int? DistrictId { get; set; }

    public double Latitude { get; set; }
    public double Longitude { get; set; }

    /// <summary>
    /// Bán kính ảnh hưởng dọc theo tuyến đường tính bằng mét (VD: 500m).
    /// </summary>
    public double RadiusMeters { get; set; } = 500.0;

    public CongestionSeverity Severity { get; set; } = CongestionSeverity.Heavy;

    /// <summary>
    /// Vận tốc trung bình khi xe chạy xuyên qua nút giao đang nghẽn (km/h).
    /// </summary>
    public double CongestionSpeedKmh { get; set; } = 10.0;

    /// <summary>
    /// Bật/tắt tình trạng kẹt xe tại nút giao này phục vụ Simulation Mode.
    /// </summary>
    public bool IsActive { get; set; }

    public string? Description { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    public District? District { get; set; }
}
