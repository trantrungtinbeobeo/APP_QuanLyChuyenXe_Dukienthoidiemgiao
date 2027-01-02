using quanlychuyenxe_nhom3.DTOs.Common;
using quanlychuyenxe_nhom3.DTOs.Tracking;

namespace quanlychuyenxe_nhom3.Services.Interfaces;

public interface ILiveEtaService
{
    /// <summary>
    /// Xử lý tọa độ GPS gửi định kỳ 5-10s:
    /// 1. Lưu log GPS vào PostgreSQL.
    /// 2. Kiểm tra lệch tuyến > 50m -> gọi lại OSRM từ vị trí hiện tại.
    /// 3. Tính quãng đường còn lại dọc theo Polyline + áp dụng Simulation Mode phía trước.
    /// 4. Làm mượt vận tốc bằng EMA (0.7 * v_truoc + 0.3 * v_hien_tai, chặn dưới 5 km/h).
    /// 5. Áp dụng Deadband >= 60s chống nhảy số ETA & sinh thông báo nhẹ khi kẹt xe.
    /// 6. Đẩy sự kiện real-time qua SignalR cho cả Web Admin và Flutter App.
    /// </summary>
    Task<ServiceResult<LiveTrackingUpdateDto>> ProcessGpsPingAsync(
        GpsPingRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lấy snapshot Live Tracking hiện tại của một chuyến xe (dùng khi App/Web vừa mở lại trang).
    /// </summary>
    Task<ServiceResult<LiveTrackingUpdateDto>> GetLatestLiveStateAsync(
        int tripId,
        CancellationToken cancellationToken = default);
}
