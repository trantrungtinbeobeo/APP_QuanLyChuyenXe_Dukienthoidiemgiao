using Microsoft.AspNetCore.Mvc;
using quanlychuyenxe_nhom3.DTOs.Tracking;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Controllers.Api;

/// <summary>
/// API tinh gọn phục vụ Bản đồ chung cho 4 tài khoản tài xế & 3 chi nhánh cà phê (Quận 9, Quận 1, Quận 12):
/// - Lấy vị trí cả 4 xe (đứng tại Kho hoặc đang chạy).
/// - Tài xế bấm Bắt đầu giao từ Vị trí hiện tại -> vẽ tuyến OSRM & tính Live ETA.
/// - Kho đẩy đơn (từ ML Kit hoặc Demo) trực tiếp vào tài khoản tài xế.
/// - Bật/tắt kẹt xe động ngay phía trước tuyến đang chạy.
/// </summary>
[Route("api/fleet-board")]
public class FleetBoardApiController(IFleetDemoBoardService fleetBoardService) : ApiControllerBase
{
    [HttpGet("snapshot")]
    public async Task<IActionResult> GetSnapshot(
        [FromQuery] double? depotLat,
        [FromQuery] double? depotLng,
        CancellationToken cancellationToken)
    {
        var data = await fleetBoardService.GetFleetSnapshotAsync(depotLat, depotLng, cancellationToken);
        return Ok(new { success = true, data });
    }

    [HttpPost("drivers/{driverId:int}/preview-route")]
    public async Task<IActionResult> PreviewDriverRoute(
        int driverId,
        [FromBody] PreviewDriverRouteRequest request,
        CancellationToken cancellationToken)
        => FromServiceResult(await fleetBoardService.PreviewDriverRouteAsync(driverId, request, cancellationToken));

    [HttpPost("drivers/{driverId:int}/start")]
    public async Task<IActionResult> StartDriverTrip(
        int driverId,
        [FromBody] StartDriverTripRequest request,
        CancellationToken cancellationToken)
        => FromServiceResult(await fleetBoardService.StartDriverTripFromDepotAsync(driverId, request, cancellationToken));

    [HttpPost("drivers/{driverId:int}/start-to-pin")]
    public async Task<IActionResult> StartDriverToPin(
        int driverId,
        [FromBody] StartDriverToPinRequest request,
        CancellationToken cancellationToken)
        => FromServiceResult(await fleetBoardService.StartDriverToPinnedLocationAsync(driverId, request, cancellationToken));

    [HttpPost("drivers/{driverId:int}/reset")]
    public async Task<IActionResult> ResetDriverTrip(
        int driverId,
        CancellationToken cancellationToken)
        => FromServiceResult(await fleetBoardService.ResetDriverTripToDepotAsync(driverId, cancellationToken));

    [HttpPost("reset-all")]
    public async Task<IActionResult> ResetAllFleet(CancellationToken cancellationToken)
        => FromServiceResult(await fleetBoardService.ResetAllFleetToDepotAsync(cancellationToken));

    [HttpPost("orders/push-to-driver")]
    public async Task<IActionResult> PushOrderToDriver(
        [FromBody] QuickPushBranchOrderRequest request,
        CancellationToken cancellationToken)
        => FromServiceResult(await fleetBoardService.PushOrderToDriverAsync(request, cancellationToken), isCreated: true);

    [HttpPost("simulation/jam-ahead")]
    public async Task<IActionResult> ToggleJamAhead(
        [FromBody] ToggleJamAheadRequest request,
        CancellationToken cancellationToken)
        => FromServiceResult(await fleetBoardService.ToggleJamAheadOnTripAsync(request, cancellationToken));
}
