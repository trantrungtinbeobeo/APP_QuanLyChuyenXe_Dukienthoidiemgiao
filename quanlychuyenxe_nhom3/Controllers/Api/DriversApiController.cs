using Microsoft.AspNetCore.Mvc;
using quanlychuyenxe_nhom3.DTOs.Drivers;
using quanlychuyenxe_nhom3.Models.Enums;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Controllers.Api;

[Route("api/drivers")]
public class DriversApiController(IDriverService driverService) : ApiControllerBase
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
    public IActionResult Create([FromBody] CreateDriverRequest request)
        => FromServiceResult(driverService.Create(request), isCreated: true);

    [HttpPatch("{id:int}/status")]
    public IActionResult UpdateStatus(int id, [FromBody] UpdateDriverStatusRequest request)
        => FromServiceResult(driverService.UpdateStatus(id, request.Status));
}
