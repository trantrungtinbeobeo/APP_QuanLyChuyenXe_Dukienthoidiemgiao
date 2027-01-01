using Microsoft.AspNetCore.Mvc;
using quanlychuyenxe_nhom3.DTOs.Vehicles;
using quanlychuyenxe_nhom3.Models.Enums;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Controllers.Api;

[Route("api/vehicles")]
public class VehiclesApiController(IVehicleService vehicleService) : ApiControllerBase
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
    public IActionResult Create([FromBody] CreateVehicleRequest request)
        => FromServiceResult(vehicleService.Create(request), isCreated: true);

    [HttpPatch("{id:int}/status")]
    public IActionResult UpdateStatus(int id, [FromBody] UpdateVehicleStatusRequest request)
        => FromServiceResult(vehicleService.UpdateStatus(id, request.Status));
}
