using Microsoft.AspNetCore.SignalR;
using quanlychuyenxe_nhom3.DTOs.Tracking;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Hubs;

/// <summary>
/// SignalR Hub phục vụ theo dõi xe thời gian thực (Realtime Tracking) giữa Flutter App (Tài xế/Khách) và Web Admin.
/// Endpoint: /hubs/tracking
/// </summary>
public class TrackingHub(
    ILiveEtaService liveEtaService,
    ILogger<TrackingHub> logger) : Hub
{
    public const string AdminDashboardGroup = "admin-dashboard";
    public const string ReceiveLiveTrackingEvent = "ReceiveLiveTrackingUpdate";
    public const string ReceiveSimulationChangedEvent = "ReceiveSimulationStateChanged";

    public static string TripGroup(int tripId) => $"trip-{tripId}";

    /// <summary>
    /// App Tài xế / Khách hoặc Web Admin đăng ký theo dõi trực tiếp 1 chuyến xe cụ thể.
    /// </summary>
    public async Task JoinTripGroup(int tripId)
    {
        var groupName = TripGroup(tripId);
        await Groups.AddToGroupAsync(Context.ConnectionId, groupName);
        logger.LogInformation("Client {ConnectionId} đã tham gia nhóm theo dõi {GroupName}.", Context.ConnectionId, groupName);
    }

    public async Task LeaveTripGroup(int tripId)
    {
        var groupName = TripGroup(tripId);
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, groupName);
    }

    /// <summary>
    /// Web Admin đăng ký nhận cập nhật trực tiếp của TẤT CẢ các chuyến xe đang chạy trên bản đồ tổng.
    /// </summary>
    public async Task JoinAdminDashboard()
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, AdminDashboardGroup);
        logger.LogInformation("Web Admin {ConnectionId} đã tham gia kênh {Group}.", Context.ConnectionId, AdminDashboardGroup);
    }

    public async Task LeaveAdminDashboard()
    {
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, AdminDashboardGroup);
    }

    /// <summary>
    /// Flutter App (hoặc Mock GPS) gửi tọa độ mỗi 5-10 giây lên Hub.
    /// Backend tự tính Live ETA (EMA + Deadband + lệch tuyến > 50m) và broadcast ngược lại cho Web Admin & App.
    /// </summary>
    public async Task<object> SendGpsUpdate(GpsPingRequest request)
    {
        if (request is null)
        {
            return new { success = false, message = "Payload GPS không hợp lệ." };
        }

        var result = await liveEtaService.ProcessGpsPingAsync(request, Context.ConnectionAborted);
        if (!result.IsSuccess)
        {
            return new { success = false, message = result.Message };
        }

        return new { success = true, message = result.Message, data = result.Data };
    }
}
