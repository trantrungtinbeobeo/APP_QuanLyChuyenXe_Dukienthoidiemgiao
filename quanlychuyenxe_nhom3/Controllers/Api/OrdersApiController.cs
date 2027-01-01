using Microsoft.AspNetCore.Mvc;
using quanlychuyenxe_nhom3.DTOs.Trips;
using quanlychuyenxe_nhom3.Models.Enums;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Controllers.Api;

[Route("api/orders")]
public class OrdersApiController(ITripService tripService) : ApiControllerBase
{
    [HttpGet]
    public IActionResult GetAll([FromQuery] int? tripId, [FromQuery] OrderStatus? status)
    {
        var orders = tripService.GetAllOrders(tripId, status);
        return Ok(new { success = true, count = orders.Count, data = orders });
    }

    [HttpPost]
    public IActionResult Create([FromBody] CreateOrderRequest request)
        => FromServiceResult(tripService.CreateOrder(request), isCreated: true);

    [HttpPatch("{id:int}/status")]
    public IActionResult UpdateStatus(int id, [FromBody] UpdateOrderStatusRequest request)
        => FromServiceResult(tripService.UpdateOrderStatus(id, request.Status));
}
