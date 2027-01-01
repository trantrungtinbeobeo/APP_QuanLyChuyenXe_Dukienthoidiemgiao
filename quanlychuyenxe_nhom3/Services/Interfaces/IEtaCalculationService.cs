using quanlychuyenxe_nhom3.DTOs.Common;
using quanlychuyenxe_nhom3.DTOs.Routes;
using quanlychuyenxe_nhom3.Models.Entities;

namespace quanlychuyenxe_nhom3.Services.Interfaces;

public interface IEtaCalculationService
{
    /// <summary>
    /// Tính dự kiến thời gian giao hàng bằng phương án Fallback Offline theo khung giờ cao điểm.
    /// </summary>
    EtaEstimateResult EstimateOffline(EtaEstimateRequest request);

    /// <summary>
    /// Tính ETA từ tuyến mẫu nội bộ kèm hệ số ùn tắc khung giờ cao điểm.
    /// </summary>
    EtaEstimateResult EstimateFromTemplate(RouteTemplate template, DateTimeOffset departureTime);

    /// <summary>
    /// So sánh các tuyến mẫu (quãng đường, ETA giờ cao điểm, phí BOT, tiền dầu) và gợi ý tuyến tối ưu (chạy offline).
    /// </summary>
    ServiceResult<IReadOnlyList<RouteSuggestionItem>> CompareRoutesOffline(RouteComparisonRequest request);

    IReadOnlyList<TrafficPeakRule> GetPeakRules();
}
