using quanlychuyenxe_nhom3.DTOs.Common;
using quanlychuyenxe_nhom3.DTOs.Routes;
using quanlychuyenxe_nhom3.DTOs.Warehouse;

namespace quanlychuyenxe_nhom3.Services.Interfaces;

public interface IWarehousePortalService
{
    Task<DailyScheduleResponse> GetDailyScheduleAsync(
        DateOnly? dateVn,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<OrderPrintDetailDto>> GetOrderPrintDetailAsync(
        int orderId,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<OcrScanPushResponse>> ProcessOcrScanPushAsync(
        OcrScanPushRequest request,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ActiveDriverRouteSummaryDto>> GetAllActiveDriverRoutesAsync(
        CancellationToken cancellationToken = default);
}

public class ActiveDriverRouteSummaryDto
{
    public int DriverId { get; set; }
    public string DriverName { get; set; } = string.Empty;
    public string VehiclePlate { get; set; } = string.Empty;
    public int TripId { get; set; }
    public string TripCode { get; set; } = string.Empty;
    public string DestinationBranchName { get; set; } = string.Empty;
    public ComputedRouteResult Route { get; set; } = null!;
}
