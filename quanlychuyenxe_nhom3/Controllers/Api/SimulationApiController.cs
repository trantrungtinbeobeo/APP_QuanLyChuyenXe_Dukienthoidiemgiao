using Microsoft.AspNetCore.Mvc;
using quanlychuyenxe_nhom3.DTOs.Simulation;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Controllers.Api;

/// <summary>
/// API Chế độ Demo (Simulation Mode) cho Web Admin chủ động bật/tắt Giờ cao điểm và các nút giao ùn tắc khi thuyết trình.
/// </summary>
[Route("api/simulation")]
public class SimulationApiController(ISimulationService simulationService) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetState(CancellationToken cancellationToken)
    {
        var state = await simulationService.GetStateAsync(cancellationToken);
        return Ok(new { success = true, data = state });
    }

    [HttpPatch("peak-hour")]
    public async Task<IActionResult> SetPeakHour(
        [FromBody] UpdatePeakHourRequest request,
        CancellationToken cancellationToken)
        => FromServiceResult(await simulationService.SetPeakHourAsync(request, cancellationToken));

    [HttpPatch("congestion-zones/{id:int}")]
    public async Task<IActionResult> UpdateCongestionZone(
        int id,
        [FromBody] UpdateCongestionZoneRequest request,
        CancellationToken cancellationToken)
        => FromServiceResult(await simulationService.UpdateCongestionZoneAsync(id, request, cancellationToken));

    [HttpPost("congestion-zones/{id:int}/toggle")]
    public async Task<IActionResult> ToggleCongestionZone(
        int id,
        CancellationToken cancellationToken)
        => FromServiceResult(await simulationService.ToggleCongestionZoneAsync(id, cancellationToken));

    [HttpPost("congestion-zones")]
    public async Task<IActionResult> CreateCongestionZone(
        [FromBody] CreateCongestionZoneRequest request,
        CancellationToken cancellationToken)
        => FromServiceResult(await simulationService.CreateCongestionZoneAsync(request, cancellationToken), isCreated: true);

    [HttpPost("reset")]
    public async Task<IActionResult> Reset(CancellationToken cancellationToken)
        => FromServiceResult(await simulationService.ResetSimulationAsync(cancellationToken));
}
