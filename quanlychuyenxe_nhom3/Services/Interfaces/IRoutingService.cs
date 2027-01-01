using quanlychuyenxe_nhom3.DTOs.Common;
using quanlychuyenxe_nhom3.DTOs.Routes;
using quanlychuyenxe_nhom3.DTOs.Trips;

namespace quanlychuyenxe_nhom3.Services.Interfaces;

public interface IRoutingService
{
    /// <summary>
    /// Lấy tuyến đường thực tế qua chuỗi điểm dừng bằng OSRM miễn phí (có RAM cache tự xóa & Fallback khi mất mạng),
    /// đồng thời gắn màu cảnh báo ùn tắc theo Simulation Mode hiện tại.
    /// </summary>
    Task<ComputedRouteResult> GetRouteAsync(
        IReadOnlyList<GeoCoordinate> waypoints,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lấy tuyến đường của một chuyến xe từ Cache 2 lớp (RAM -> PostgreSQL).
    /// Chỉ gọi OSRM 1 lần khi bắt đầu chuyến (hoặc khi forceReroute = true do lệch tuyến > 50m).
    /// </summary>
    Task<ServiceResult<ComputedRouteResult>> GetOrCacheTripRouteAsync(
        int tripId,
        bool forceReroute = false,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Định tuyến lại từ tọa độ GPS hiện tại của xe qua các đơn chưa giao theo StopSequence (khi xe đi lệch tuyến > 50m).
    /// </summary>
    Task<ServiceResult<ComputedRouteResult>> RerouteFromCurrentPositionAsync(
        int tripId,
        double currentLat,
        double currentLng,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Xóa bản ghi tuyến đường của một chuyến khỏi RAM cache (khi cần làm mới).
    /// </summary>
    void InvalidateTripMemoryCache(int tripId);

    /// <summary>
    /// Xóa sạch toàn bộ RAM cache tuyến đường (dùng khi bấm Về Kho / Reset để không bị dính tuyến cũ).
    /// </summary>
    void ClearAllMemoryCache();

    /// <summary>
    /// Dùng OSRM Nearest Service để hút (snap) tọa độ GPS về đúng mặt đường bộ gần nhất và lấy tên đường thật.
    /// </summary>
    Task<SnappedPointDto> SnapToNearestRoadAsync(
        double lat,
        double lng,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Tính khoảng cách ngắn nhất (mét) từ vị trí GPS hiện tại tới Polyline (dùng kiểm tra lệch tuyến > 50m).
    /// </summary>
    double CalculateDistanceToPolylineMeters(double lat, double lng, IReadOnlyList<RoutePointDto> polyline);
}
