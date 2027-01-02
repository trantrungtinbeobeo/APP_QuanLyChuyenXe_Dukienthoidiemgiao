using Microsoft.AspNetCore.Mvc;
using quanlychuyenxe_nhom3.DTOs.Tolls;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Controllers.Api;

[Route("api/tolls")]
public class TollsApiController(ITollService tollService) : ApiControllerBase
{
    [HttpGet("stations")]
    public IActionResult GetStations()
    {
        var stations = tollService.GetAllStations();
        return Ok(new { success = true, count = stations.Count, data = stations });
    }

    [HttpGet("records")]
    public IActionResult GetRecords([FromQuery] int? tripId, [FromQuery] int? vehicleId)
    {
        var records = tollService.GetRecords(tripId, vehicleId);
        return Ok(new { success = true, count = records.Count, data = records });
    }

    [HttpPost("records")]
    public IActionResult RecordTollPass([FromBody] RecordTollPassRequest request)
        => FromServiceResult(tollService.RecordTollPass(request), isCreated: true);

    [HttpPost("geofence-check")]
    public IActionResult CheckGeofence([FromBody] CheckGeofenceTollRequest request)
        => FromServiceResult(tollService.CheckGeofenceAndRecord(request));

    [HttpGet("summary")]
    public IActionResult GetSummary([FromQuery] int? year, [FromQuery] int? month)
    {
        var report = tollService.GetSummaryReport(year, month);
        return Ok(new { success = true, data = report });
    }
}
