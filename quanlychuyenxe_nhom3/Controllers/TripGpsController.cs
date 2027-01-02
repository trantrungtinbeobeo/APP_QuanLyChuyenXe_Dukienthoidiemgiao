using Microsoft.AspNetCore.Mvc;
using quanlychuyenxe_nhom3.DTOs.Common;
using quanlychuyenxe_nhom3.DTOs.Trips;
using quanlychuyenxe_nhom3.Services;

namespace quanlychuyenxe_nhom3.Controllers;

[ApiController]
[Route("api/trips/{tripId:int}")]
public class TripGpsController(ITripGpsService tripGpsService) : ControllerBase
{
    [HttpGet("/api/tracking/trips")]
    [ProducesResponseType(typeof(IReadOnlyList<TrackingTripListItemDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetTrackingTrips(CancellationToken cancellationToken)
    {
        var trips = await tripGpsService.GetTrackingTripsAsync(cancellationToken);
        return Ok(trips);
    }

    [HttpPost("gps-logs/batch")]
    [ProducesResponseType(typeof(GpsBatchSyncResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> SyncGpsLogsBatch(
        int tripId,
        [FromBody] GpsBatchSyncRequestDto? request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BadRequest(new { success = false, message = "Payload JSON không hợp lệ." });
        }

        var result = await tripGpsService.SyncBatchAsync(tripId, request, cancellationToken);
        return ToActionResult(result);
    }

    [HttpGet("gps-logs")]
    [ProducesResponseType(typeof(IReadOnlyList<TripGpsLogResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetTripGpsLogs(
        int tripId,
        CancellationToken cancellationToken)
    {
        var result = await tripGpsService.GetTripGpsLogsAsync(tripId, cancellationToken);
        return ToActionResult(result);
    }

    [HttpGet("route-plan")]
    [ProducesResponseType(typeof(TripRoutePlanResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetRoutePlan(
        int tripId,
        CancellationToken cancellationToken)
    {
        var result = await tripGpsService.GetRoutePlanAsync(tripId, cancellationToken);
        return ToActionResult(result);
    }

    [HttpGet("tracking-summary")]
    [ProducesResponseType(typeof(TripTrackingSummaryResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetTrackingSummary(
        int tripId,
        CancellationToken cancellationToken)
    {
        var result = await tripGpsService.GetTrackingSummaryAsync(tripId, cancellationToken);
        return ToActionResult(result);
    }

    private IActionResult ToActionResult<T>(ServiceResult<T> result)
    {
        if (result.IsSuccess)
        {
            return Ok(result.Data);
        }

        var errorBody = new { success = false, message = result.Message };
        return result.ErrorType switch
        {
            ServiceErrorType.NotFound => NotFound(errorBody),
            ServiceErrorType.Conflict => Conflict(errorBody),
            _ => BadRequest(errorBody)
        };
    }
}
