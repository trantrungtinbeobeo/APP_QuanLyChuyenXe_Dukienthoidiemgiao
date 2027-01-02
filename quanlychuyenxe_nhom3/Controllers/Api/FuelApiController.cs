using Microsoft.AspNetCore.Mvc;
using quanlychuyenxe_nhom3.DTOs.Fuel;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Controllers.Api;

[Route("api/fuel")]
public class FuelApiController(IFuelExpenseService fuelExpenseService) : ApiControllerBase
{
    [HttpGet("prices")]
    public IActionResult GetCurrentPrices()
    {
        var prices = fuelExpenseService.GetCurrentFuelPrices();
        return Ok(new { success = true, data = prices });
    }

    [HttpPut("prices")]
    public IActionResult UpdatePrice([FromBody] UpdateFuelPriceRequest request)
        => FromServiceResult(fuelExpenseService.UpdateFuelPrice(request));

    [HttpPost("calculate")]
    public IActionResult CalculateTripExpense([FromBody] CalculateFuelExpenseRequest request)
        => FromServiceResult(fuelExpenseService.CalculateOrUpdateTripExpense(request));

    [HttpGet("trips/{tripId:int}/summary")]
    public IActionResult GetTripSummary(int tripId)
        => FromServiceResult(fuelExpenseService.GetTripCostSummary(tripId));

    [HttpGet("trips/summaries")]
    public IActionResult GetAllTripSummaries()
    {
        var summaries = fuelExpenseService.GetAllTripCostSummaries();
        return Ok(new { success = true, count = summaries.Count, data = summaries });
    }
}
