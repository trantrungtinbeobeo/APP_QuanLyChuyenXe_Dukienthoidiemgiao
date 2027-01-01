using Microsoft.AspNetCore.Mvc;
using quanlychuyenxe_nhom3.DTOs.Trips;
using quanlychuyenxe_nhom3.Models.Enums;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Controllers.Api;

[Route("api/trips")]
public class TripsApiController(ITripService tripService) : ApiControllerBase
{
    [HttpGet]
    public IActionResult GetAll([FromQuery] TripStatus? status)
    {
        var trips = tripService.GetAllTrips(status);
        return Ok(new { success = true, count = trips.Count, data = trips });
    }

    [HttpGet("{id:int}")]
    public IActionResult GetById(int id) => FromServiceResult(tripService.GetTripById(id));

    [HttpPost]
    public IActionResult Create([FromBody] CreateTripRequest request)
        => FromServiceResult(tripService.CreateTrip(request), isCreated: true);

    [HttpPost("{id:int}/assign")]
    public IActionResult Assign(int id, [FromBody] AssignTripRequest request)
        => FromServiceResult(tripService.AssignVehicleAndDriver(id, request));

    [HttpPatch("{id:int}/status")]
    public IActionResult UpdateStatus(int id, [FromBody] UpdateTripStatusRequest request)
        => FromServiceResult(tripService.UpdateTripStatus(id, request));
}
