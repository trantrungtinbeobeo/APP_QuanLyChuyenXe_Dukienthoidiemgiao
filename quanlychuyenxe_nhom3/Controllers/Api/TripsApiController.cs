using Microsoft.AspNetCore.Mvc;
using quanlychuyenxe_nhom3.DTOs.Trips;
using quanlychuyenxe_nhom3.Models.Enums;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Controllers.Api;

[Route("api/trips")]
public class TripsApiController(ITripService tripService) : ApiControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] TripStatus? status,
        [FromQuery] int? districtId,
        CancellationToken cancellationToken)
    {
        var trips = await tripService.GetAllTripsAsync(status, districtId, cancellationToken);
        return Ok(new { success = true, count = trips.Count, data = trips });
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(
        int id,
        [FromQuery] bool includeRoute = true,
        CancellationToken cancellationToken = default)
        => FromServiceResult(await tripService.GetTripByIdAsync(id, includeRoute, cancellationToken));

    [HttpPost]
    public async Task<IActionResult> Create(
        [FromBody] CreateTripRequest request,
        CancellationToken cancellationToken)
        => FromServiceResult(await tripService.CreateTripAsync(request, cancellationToken), isCreated: true);

    /// <summary>
    /// Gom 2-4 đơn hàng nguyên liệu cà phê cùng khu vực/hướng thành 1 Trip theo thứ tự StopSequence.
    /// </summary>
    [HttpPost("group-orders")]
    public async Task<IActionResult> GroupOrders(
        [FromBody] GroupOrdersIntoTripRequest request,
        CancellationToken cancellationToken)
        => FromServiceResult(await tripService.GroupOrdersIntoTripAsync(request, cancellationToken), isCreated: true);

    /// <summary>
    /// Bắt đầu chuyến (TripStarted): chuyển trạng thái sang InProgress và gọi OSRM 1 lần để cache Polyline + BaseDurationSeconds.
    /// </summary>
    [HttpPost("{id:int}/start")]
    public async Task<IActionResult> StartTrip(
        int id,
        CancellationToken cancellationToken)
        => FromServiceResult(await tripService.StartTripAsync(id, cancellationToken));

    [HttpPost("{id:int}/assign")]
    public async Task<IActionResult> Assign(
        int id,
        [FromBody] AssignTripRequest request,
        CancellationToken cancellationToken)
        => FromServiceResult(await tripService.AssignVehicleAndDriverAsync(id, request, cancellationToken));

    [HttpPatch("{id:int}/status")]
    public async Task<IActionResult> UpdateStatus(
        int id,
        [FromBody] UpdateTripStatusRequest request,
        CancellationToken cancellationToken)
        => FromServiceResult(await tripService.UpdateTripStatusAsync(id, request, cancellationToken));
}
