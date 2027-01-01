using Microsoft.AspNetCore.Mvc;
using quanlychuyenxe_nhom3.DTOs.Tracking;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Controllers.Api;

/// <summary>
/// REST API hỗ trợ gửi GPS Live Ping (kèm broadcast SignalR) và lấy snapshot Live ETA hiện tại.
/// Dùng song song với SignalR Hub (/hubs/tracking) cho Flutter App, Mock GPS và kiểm thử nhanh.
/// </summary>
[Route("api/tracking")]
public class LiveTrackingApiController(ILiveEtaService liveEtaService) : ApiControllerBase
{
    /// <summary>
    /// Gửi tọa độ GPS định kỳ 5-10s (tripId, lat, lng, currentSpeed, timestamp).
    /// Backend tự tính Live ETA (EMA + Deadband >= 60s + kiểm tra lệch tuyến > 50m) và đẩy real-time qua SignalR.
    /// </summary>
    [HttpPost("live-ping")]
    public async Task<IActionResult> SendLivePing(
        [FromBody] GpsPingRequest request,
        CancellationToken cancellationToken)
        => FromServiceResult(await liveEtaService.ProcessGpsPingAsync(request, cancellationToken));

    /// <summary>
    /// Lấy trạng thái Live Tracking & Live ETA gần nhất của chuyến xe (khi Web Admin hoặc App vừa mở).
    /// </summary>
    [HttpGet("trips/{tripId:int}/live-state")]
    public async Task<IActionResult> GetLiveState(
        int tripId,
        CancellationToken cancellationToken)
        => FromServiceResult(await liveEtaService.GetLatestLiveStateAsync(tripId, cancellationToken));
}
