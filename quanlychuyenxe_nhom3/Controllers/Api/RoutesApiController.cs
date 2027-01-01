using Microsoft.AspNetCore.Mvc;
using quanlychuyenxe_nhom3.DTOs.Routes;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Controllers.Api;

[Route("api/routes")]
public class RoutesApiController(IEtaCalculationService etaService) : ApiControllerBase
{
    [HttpGet("peak-rules")]
    public IActionResult GetPeakRules()
    {
        var rules = etaService.GetPeakRules();
        return Ok(new { success = true, count = rules.Count, data = rules });
    }

    [HttpPost("eta-offline")]
    public IActionResult EstimateOffline([FromBody] EtaEstimateRequest request)
    {
        var result = etaService.EstimateOffline(request);
        return Ok(new { success = true, data = result });
    }

    [HttpPost("compare-offline")]
    public IActionResult CompareOffline([FromBody] RouteComparisonRequest request)
        => FromServiceResult(etaService.CompareRoutesOffline(request));
}
