namespace quanlychuyenxe_nhom3.Options;

public class RoutingOptions
{
    public const string SectionName = "Routing";

    /// <summary>
    /// API Key TomTom (Freemium miễn phí không cần thẻ Visa tại developer.tomtom.com).
    /// Khi điền key: tự động bật bản đồ TomTom, lớp giao thông thời gian thực VN và tính tuyến xe tải có lưu lượng thật.
    /// Khi để trống: tự động chạy nền OpenStreetMap + định tuyến OSRM hiệu chỉnh tốc độ xe tải đô thị Việt Nam.
    /// </summary>
    public string TomTomApiKey { get; set; } = string.Empty;

    /// <summary>
    /// Base URL API của TomTom.
    /// </summary>
    public string TomTomBaseUrl { get; set; } = "https://api.tomtom.com";

    /// <summary>
    /// Bật dữ liệu lưu lượng giao thông thời gian thực khi gọi TomTom Routing API.
    /// </summary>
    public bool EnableTomTomTraffic { get; set; } = true;

    /// <summary>
    /// Trọng lượng xe tải mặc định (kg) truyền vào chế độ travelMode=truck của TomTom.
    /// </summary>
    public int TruckWeightKg { get; set; } = 2500;

    /// <summary>
    /// Tốc độ tối đa xe tải nội đô (km/h) cho TomTom truck routing.
    /// </summary>
    public int TruckMaxSpeedKmh { get; set; } = 55;

    /// <summary>
    /// Base URL của OSRM public server (miễn phí, dự phòng khi chưa điền TomTomApiKey).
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
