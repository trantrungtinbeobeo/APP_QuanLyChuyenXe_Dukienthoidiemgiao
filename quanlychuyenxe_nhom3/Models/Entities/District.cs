namespace quanlychuyenxe_nhom3.Models.Entities;

/// <summary>
/// Danh mục Quận/Huyện phục vụ lọc đơn và gom 2-4 đơn cùng hướng vào 1 chuyến xe.
/// </summary>
public class District
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string City { get; set; } = "TP. Hồ Chí Minh";

    /// <summary>
    /// Nhóm hướng tuyến (VD: East, Center, South, West, North) để gợi ý gom đơn cùng hướng.
    /// </summary>
    public string DirectionZone { get; set; } = "Center";

    public double CenterLat { get; set; }
    public double CenterLng { get; set; }
}
