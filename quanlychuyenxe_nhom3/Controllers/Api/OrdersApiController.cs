using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using quanlychuyenxe_nhom3.DTOs.Trips;
using quanlychuyenxe_nhom3.DTOs.Warehouse;
using quanlychuyenxe_nhom3.Hubs;
using quanlychuyenxe_nhom3.Models.Enums;
using quanlychuyenxe_nhom3.Services.Implementations;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Controllers.Api;

[Route("api/orders")]
public class OrdersApiController(
    ITripService tripService,
    IHubContext<TrackingHub> hubContext) : ApiControllerBase
{
    [HttpGet("districts")]
    public async Task<IActionResult> GetDistricts(CancellationToken cancellationToken)
    {
        var districts = await tripService.GetAllDistrictsAsync(cancellationToken);
        return Ok(new { success = true, count = districts.Count, data = districts });
    }

    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] int? tripId,
        [FromQuery] OrderStatus? status,
        [FromQuery] int? districtId,
        [FromQuery] string? directionZone,
        [FromQuery] bool? unassignedOnly,
        CancellationToken cancellationToken)
    {
        var orders = await tripService.GetAllOrdersAsync(tripId, status, districtId, directionZone, unassignedOnly, cancellationToken);
        return Ok(new { success = true, count = orders.Count, data = orders });
    }

    [HttpGet("driver/{driverId:int}")]
    public async Task<IActionResult> GetByDriver(
        int driverId,
        [FromQuery] OrderStatus? status,
        CancellationToken cancellationToken)
    {
        var orders = await tripService.GetOrdersByDriverAsync(driverId, status, cancellationToken);
        return Ok(new { success = true, count = orders.Count, data = orders });
    }

    [HttpPost]
    public async Task<IActionResult> Create(
        [FromBody] CreateOrderRequest request,
        CancellationToken cancellationToken)
    {
        var res = await tripService.CreateOrderAsync(request, cancellationToken);
        if (res.IsSuccess)
            await NotifyOrderChangedAsync(cancellationToken);
        return FromServiceResult(res, isCreated: true);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(
        int id,
        [FromBody] UpdateOrderRequest request,
        CancellationToken cancellationToken)
    {
        var res = await tripService.UpdateOrderAsync(id, request, cancellationToken);
        if (res.IsSuccess)
            await NotifyOrderChangedAsync(cancellationToken);
        return FromServiceResult(res);
    }

    [HttpPatch("{id:int}/status")]
    public async Task<IActionResult> UpdateStatus(
        int id,
        [FromBody] UpdateOrderStatusRequest request,
        CancellationToken cancellationToken)
    {
        var res = await tripService.UpdateOrderStatusAsync(id, request.Status, cancellationToken);
        if (res.IsSuccess)
            await NotifyOrderChangedAsync(cancellationToken);
        return FromServiceResult(res);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(
        int id,
        CancellationToken cancellationToken)
    {
        var res = await tripService.DeleteOrderAsync(id, cancellationToken);
        if (res.IsSuccess)
            await NotifyOrderChangedAsync(cancellationToken);
        return FromServiceResult(res);
    }

    private Task NotifyOrderChangedAsync(CancellationToken cancellationToken) =>
        Task.WhenAll(
            hubContext.Clients.All.SendAsync(FleetDemoBoardService.ReceiveDriverOrdersUpdatedEvent, new { action = "ORDER_CHANGED" }, cancellationToken),
            hubContext.Clients.All.SendAsync(WarehousePortalService.ReceiveScheduleUpdatedEvent, new { action = "ORDER_CHANGED" }, cancellationToken));
}
