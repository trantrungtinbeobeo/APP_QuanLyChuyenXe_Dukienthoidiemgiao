using Microsoft.AspNetCore.Mvc;
using quanlychuyenxe_nhom3.DTOs.Warehouse;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Controllers.Api;

/// <summary>
/// API dành cho Quản lý Kho (Web & App OCR): Lịch biểu hôm nay, In chi tiết đơn, Nhận quét OCR realtime, và Xem toàn bộ tuyến tài xế đang chạy.
/// </summary>
[Route("api/warehouse")]
public class WarehouseScheduleApiController(IWarehousePortalService warehousePortalService) : ApiControllerBase
{
    [HttpGet("daily-schedule")]
    public async Task<IActionResult> GetDailySchedule(
        [FromQuery] DateOnly? date,
        CancellationToken cancellationToken)
    {
        var data = await warehousePortalService.GetDailyScheduleAsync(date, cancellationToken);
        return Ok(new { success = true, data });
    }

    [HttpGet("orders/{orderId:int}/print-detail")]
    public async Task<IActionResult> GetOrderPrintDetail(
        int orderId,
        CancellationToken cancellationToken)
        => FromServiceResult(await warehousePortalService.GetOrderPrintDetailAsync(orderId, cancellationToken));

    /// <summary>
    /// Nhận văn bản/QR từ Google ML Kit (điện thoại Quản lý kho hoặc test Web) -> tự khớp tài xế + chi nhánh -> lưu PostgreSQL đúng ngày giờ thực -> đẩy SignalR realtime.
    /// </summary>
    [HttpPost("ocr-scan-push")]
    public async Task<IActionResult> OcrScanPush(
        [FromBody] OcrScanPushRequest request,
        CancellationToken cancellationToken)
        => FromServiceResult(await warehousePortalService.ProcessOcrScanPushAsync(request, cancellationToken), isCreated: true);

    /// <summary>
    /// Lấy toàn bộ tuyến đường của các tài xế đang chạy để Quản lý kho quan sát đa tuyến trên bản đồ Web.
    /// </summary>
    [HttpGet("active-routes")]
    public async Task<IActionResult> GetActiveRoutes(CancellationToken cancellationToken)
    {
        var routes = await warehousePortalService.GetAllActiveDriverRoutesAsync(cancellationToken);
        return Ok(new { success = true, count = routes.Count, data = routes });
    }
}
