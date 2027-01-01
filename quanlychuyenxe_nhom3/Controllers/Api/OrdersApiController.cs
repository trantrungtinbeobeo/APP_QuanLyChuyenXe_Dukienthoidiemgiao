using Microsoft.AspNetCore.Mvc;
using quanlychuyenxe_nhom3.DTOs.Trips;
using quanlychuyenxe_nhom3.Models.Enums;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Controllers.Api;

[Route("api/orders")]
public class OrdersApiController(ITripService tripService) : ApiControllerBase
{
    /// <summary>
    /// Danh sách Quận/Huyện kèm số đơn nguyên liệu cà phê đang chờ gom (Pending) để Web Admin lọc theo khu vực.
    /// </summary>
    [HttpGet("districts")]
    public async Task<IActionResult> GetDistricts(CancellationToken cancellationToken)
    {
        var districts = await tripService.GetAllDistrictsAsync(cancellationToken);
        return Ok(new { success = true, count = districts.Count, data = districts });
    }

    /// <summary>
    /// Lọc đơn hàng theo chuyến, trạng thái, quận/huyện (districtId), hướng tuyến (directionZone) hoặc đơn chưa gom chuyến.
    /// </summary>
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

    /// <summary>
    /// Lấy danh sách đơn hàng thuộc các chuyến được phân công cho một tài xế cụ thể.
    /// </summary>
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
        => FromServiceResult(await tripService.CreateOrderAsync(request, cancellationToken), isCreated: true);

    [HttpPatch("{id:int}/status")]
    public async Task<IActionResult> UpdateStatus(
        int id,
        [FromBody] UpdateOrderStatusRequest request,
        CancellationToken cancellationToken)
        => FromServiceResult(await tripService.UpdateOrderStatusAsync(id, request.Status, cancellationToken));
}
