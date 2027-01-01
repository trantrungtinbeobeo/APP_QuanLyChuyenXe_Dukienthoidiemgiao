namespace quanlychuyenxe_nhom3.Options;

public class RoutingOptions
{
    public const string SectionName = "Routing";

    /// <summary>
    /// Base URL của OSRM public server (miễn phí, không cần API Key/thẻ Visa).
    /// </summary>
    public string OsrmBaseUrl { get; set; } = "https://router.project-osrm.org";

    /// <summary>
    /// Thời gian chờ tối đa khi gọi OSRM trước khi chuyển sang Fallback nội bộ (giây).
    /// </summary>
    public int TimeoutSeconds { get; set; } = 6;

    /// <summary>
    /// Giới hạn tối đa số tuyến đường lưu trong RAM (SizeLimit).
    /// 200 tuyến chỉ chiếm khoảng 1-2 MB RAM và tự động dọn khi vượt ngưỡng.
    /// </summary>
    public int CacheSizeLimit { get; set; } = 200;

    /// <summary>
    /// Tự động xóa tuyến khỏi RAM nếu không được truy cập sau N phút (Sliding Expiration).
    /// </summary>
    public int CacheSlidingMinutes { get; set; } = 30;

    /// <summary>
    /// Thời gian sống tối đa trong RAM kể từ lúc nạp (Absolute Expiration).
    /// </summary>
    public int CacheAbsoluteMinutes { get; set; } = 120;
}
