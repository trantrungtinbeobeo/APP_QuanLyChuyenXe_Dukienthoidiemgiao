using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using quanlychuyenxe_nhom3.DTOs.Vehicles;
using quanlychuyenxe_nhom3.DTOs.Warehouse;
using quanlychuyenxe_nhom3.Hubs;
using quanlychuyenxe_nhom3.Models.Enums;
using quanlychuyenxe_nhom3.Services.Implementations;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Controllers.Api;

[Route("api/vehicles")]
public class VehiclesApiController(
    IVehicleService vehicleService,
    IHubContext<TrackingHub> hubContext) : ApiControllerBase
{
    [HttpGet]
    public IActionResult GetAll([FromQuery] VehicleStatus? status)
    {
        var vehicles = vehicleService.GetAll(status);
        return Ok(new { success = true, count = vehicles.Count, data = vehicles });
    }

    [HttpGet("{id:int}")]
    public IActionResult GetById(int id) => FromServiceResult(vehicleService.GetById(id));

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateVehicleRequest request, CancellationToken cancellationToken)
    {
        var res = vehicleService.Create(request);
        if (res.IsSuccess)
            await hubContext.Clients.All.SendAsync(FleetDemoBoardService.ReceiveDriverOrdersUpdatedEvent, new { action = "VEHICLE_CHANGED" }, cancellationToken);
        return FromServiceResult(res, isCreated: true);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateVehicleRequest request, CancellationToken cancellationToken)
    {
        var res = vehicleService.Update(id, request);
        if (res.IsSuccess)
            await hubContext.Clients.All.SendAsync(FleetDemoBoardService.ReceiveDriverOrdersUpdatedEvent, new { action = "VEHICLE_CHANGED" }, cancellationToken);
        return FromServiceResult(res);
    }

    [HttpPatch("{id:int}/status")]
    public async Task<IActionResult> UpdateStatus(int id, [FromBody] UpdateVehicleStatusRequest request, CancellationToken cancellationToken)
    {
        var res = vehicleService.UpdateStatus(id, request.Status);
        if (res.IsSuccess)
            await hubContext.Clients.All.SendAsync(FleetDemoBoardService.ReceiveDriverOrdersUpdatedEvent, new { action = "VEHICLE_CHANGED" }, cancellationToken);
        return FromServiceResult(res);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var res = vehicleService.Delete(id);
        if (res.IsSuccess)
            await hubContext.Clients.All.SendAsync(FleetDemoBoardService.ReceiveDriverOrdersUpdatedEvent, new { action = "VEHICLE_CHANGED" }, cancellationToken);
        return FromServiceResult(res);
    }
}
