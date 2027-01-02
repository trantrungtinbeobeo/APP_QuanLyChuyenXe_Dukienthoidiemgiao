using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using quanlychuyenxe_nhom3.DTOs.Drivers;
using quanlychuyenxe_nhom3.DTOs.Warehouse;
using quanlychuyenxe_nhom3.Hubs;
using quanlychuyenxe_nhom3.Models.Enums;
using quanlychuyenxe_nhom3.Services.Implementations;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Controllers.Api;

[Route("api/drivers")]
public class DriversApiController(
    IDriverService driverService,
    IHubContext<TrackingHub> hubContext) : ApiControllerBase
{
    [HttpGet]
    public IActionResult GetAll([FromQuery] DriverStatus? status, [FromQuery] LicenseClass? minLicenseClass)
    {
        var drivers = driverService.GetAll(status, minLicenseClass);
        return Ok(new { success = true, count = drivers.Count, data = drivers });
    }

    [HttpGet("{id:int}")]
    public IActionResult GetById(int id) => FromServiceResult(driverService.GetById(id));

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateDriverRequest request, CancellationToken cancellationToken)
    {
        var res = driverService.Create(request);
        if (res.IsSuccess)
            await hubContext.Clients.All.SendAsync(FleetDemoBoardService.ReceiveDriverOrdersUpdatedEvent, new { action = "DRIVER_CHANGED" }, cancellationToken);
        return FromServiceResult(res, isCreated: true);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateDriverRequest request, CancellationToken cancellationToken)
    {
        var res = driverService.Update(id, request);
        if (res.IsSuccess)
            await hubContext.Clients.All.SendAsync(FleetDemoBoardService.ReceiveDriverOrdersUpdatedEvent, new { action = "DRIVER_CHANGED" }, cancellationToken);
        return FromServiceResult(res);
    }

    [HttpPatch("{id:int}/status")]
    public async Task<IActionResult> UpdateStatus(int id, [FromBody] UpdateDriverStatusRequest request, CancellationToken cancellationToken)
    {
        var res = driverService.UpdateStatus(id, request.Status);
        if (res.IsSuccess)
            await hubContext.Clients.All.SendAsync(FleetDemoBoardService.ReceiveDriverOrdersUpdatedEvent, new { action = "DRIVER_CHANGED" }, cancellationToken);
        return FromServiceResult(res);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var res = driverService.Delete(id);
        if (res.IsSuccess)
            await hubContext.Clients.All.SendAsync(FleetDemoBoardService.ReceiveDriverOrdersUpdatedEvent, new { action = "DRIVER_CHANGED" }, cancellationToken);
        return FromServiceResult(res);
    }
}
