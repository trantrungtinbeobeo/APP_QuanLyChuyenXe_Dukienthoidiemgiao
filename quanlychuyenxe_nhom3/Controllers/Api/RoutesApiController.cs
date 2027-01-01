using Microsoft.AspNetCore.Mvc;
using quanlychuyenxe_nhom3.DTOs.Routes;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Controllers.Api;

[Route("api/routes")]
public class RoutesApiController(
    IEtaCalculationService etaService,
    IRoutingService routingService) : ApiControllerBase
{
    [HttpGet("peak-rules")]
    public IActionResult GetPeakRules()
    {
        var rules = etaService.GetPeakRules();
        return Ok(new { success = true, count = rules.Count, data = rules });
    }

    [HttpPost("eta-offline")]
    public IActionResult EstimateOffline([FromBody] EtaEstimateRequest request)
    {
        var result = etaService.EstimateOffline(request);
        return Ok(new { success = true, data = result });
    }

    [HttpPost("compare-offline")]
    public IActionResult CompareOffline([FromBody] RouteComparisonRequest request)
        => FromServiceResult(etaService.CompareRoutesOffline(request));

    /// <summary>
    /// Xem trước tuyến đường thực tế qua OSRM miễn phí (có RAM cache tự xóa & tô màu ùn tắc theo Simulation Mode).
    /// </summary>
    [HttpPost("osrm-preview")]
    public async Task<IActionResult> PreviewOsrmRoute(
        [FromBody] OsrmRoutePreviewRequest request,
        CancellationToken cancellationToken)
    {
        var route = await routingService.GetRouteAsync(request.Waypoints, request.ForceRefresh, cancellationToken);
        return Ok(new { success = true, data = route });
    }

    /// <summary>
    /// Hút (snap) tọa độ GPS về đúng mặt đường gần nhất bằng OSRM Nearest Service và trả về tên đường thật.
    /// </summary>
    [HttpGet("nearest-road")]
    public async Task<IActionResult> SnapToNearestRoad(
        [FromQuery] double lat,
        [FromQuery] double lng,
        CancellationToken cancellationToken = default)
    {
        var snapped = await routingService.SnapToNearestRoadAsync(lat, lng, cancellationToken);
        return Ok(new { success = true, data = snapped });
    }

    /// <summary>
    /// Lấy tuyến đường đã cache (Lớp 1 RAM -> Lớp 2 PostgreSQL) của một chuyến xe, hoặc ép gọi lại OSRM nếu forceReroute = true.
    /// </summary>
    [HttpGet("trips/{tripId:int}/cached")]
    public async Task<IActionResult> GetTripCachedRoute(
        int tripId,
        [FromQuery] bool forceReroute = false,
        CancellationToken cancellationToken = default)
    {
        var result = await routingService.GetOrCacheTripRouteAsync(tripId, forceReroute, cancellationToken);
        return FromServiceResult(result);
    }
}
