using quanlychuyenxe_nhom3.Data;
using quanlychuyenxe_nhom3.DTOs.Common;
using quanlychuyenxe_nhom3.DTOs.Routes;
using quanlychuyenxe_nhom3.Models.Entities;
using quanlychuyenxe_nhom3.Models.Enums;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Services.Implementations;

/// <summary>
/// Service chuyên biệt tính thời gian giao hàng dự kiến (ETA) & so sánh tuyến đường.
/// Luôn hỗ trợ phương án Fallback Offline theo khung giờ cao điểm để demo ổn định khi chưa nối OSRM/mạng.
/// </summary>
public class EtaCalculationService(InMemoryFleetStore store) : IEtaCalculationService
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);

    public IReadOnlyList<TrafficPeakRule> GetPeakRules()
    {
        lock (store.SyncRoot)
        {
            return store.TrafficPeakRules.OrderBy(r => r.StartTime).ToList();
        }
    }

    public EtaEstimateResult EstimateOffline(EtaEstimateRequest request)
    {
        var effectiveSpeed = request.IsHighway
            ? Math.Max(request.BaseAverageSpeedKmh, 58m)
            : request.BaseAverageSpeedKmh;

        var baseMinutes = Math.Max(10, (int)Math.Ceiling((request.DistanceKm / effectiveSpeed) * 60m));
        return BuildEtaResult(
            distanceKm: request.DistanceKm,
            baseMinutes: baseMinutes,
            departureTime: request.DepartureTime,
            isHighway: request.IsHighway,
            source: EtaCalculationSource.OfflinePeakHourFallback);
    }

    public EtaEstimateResult EstimateFromTemplate(RouteTemplate template, DateTimeOffset departureTime)
    {
        return BuildEtaResult(
            distanceKm: template.DistanceKm,
            baseMinutes: template.BaseDurationMinutes,
            departureTime: departureTime,
            isHighway: template.IsHighway,
            source: EtaCalculationSource.RouteTemplateFallback);
    }

    public ServiceResult<IReadOnlyList<RouteSuggestionItem>> CompareRoutesOffline(RouteComparisonRequest request)
    {
        lock (store.SyncRoot)
        {
            var vehicle = store.Vehicles.FirstOrDefault(v => v.Id == request.VehicleId);
            if (vehicle is null)
            {
                return ServiceResult<IReadOnlyList<RouteSuggestionItem>>.NotFound(
                    $"Không tìm thấy xe tải có mã {request.VehicleId}.");
            }

            var origin = request.OriginArea.Trim();
            var destination = request.DestinationArea.Trim();

            var matchedTemplates = store.RouteTemplates
                .Where(r =>
                    r.OriginArea.Contains(origin, StringComparison.OrdinalIgnoreCase) &&
                    r.DestinationArea.Contains(destination, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (matchedTemplates.Count == 0)
            {
                return ServiceResult<IReadOnlyList<RouteSuggestionItem>>.NotFound(
                    $"Chưa có tuyến mẫu nội bộ cho hành trình '{origin}' -> '{destination}'. Bạn có thể dùng endpoint /api/routes/eta-offline để ước lượng theo số km.");
            }

            var fuelPrice = store.FuelPriceConfigs
                .Where(f => f.FuelType == vehicle.FuelType)
                .OrderByDescending(f => f.EffectiveFrom)
                .FirstOrDefault()?.PricePerLiterVnd ?? 20_850m;

            var suggestions = new List<RouteSuggestionItem>();
            foreach (var template in matchedTemplates)
            {
                var eta = EstimateFromTemplate(template, request.DepartureTime);

                decimal totalToll = 0m;
                foreach (var stationId in template.TollStationIds)
                {
                    var fee = store.TollFeeRates
                        .Where(r => r.TollStationId == stationId && r.BotVehicleGroup == vehicle.BotVehicleGroup)
                        .OrderByDescending(r => r.EffectiveFrom)
                        .FirstOrDefault()?.FeeAmountVnd ?? 0m;
                    totalToll += fee;
                }

                var estimatedFuelCost = Math.Round(
                    (template.DistanceKm / 100m) * vehicle.FuelNormPer100Km * fuelPrice,
                    0,
                    MidpointRounding.AwayFromZero);

                suggestions.Add(new RouteSuggestionItem
                {
                    RouteTemplateId = template.Id,
                    RouteName = template.RouteName,
                    IsHighway = template.IsHighway,
                    DistanceKm = template.DistanceKm,
                    Eta = eta,
                    TollStationCount = template.TollStationIds.Count,
                    EstimatedTollCostVnd = totalToll,
                    EstimatedFuelCostVnd = estimatedFuelCost,
                    TotalEstimatedCostVnd = totalToll + estimatedFuelCost
                });
            }

            // Chấm điểm kết hợp: ưu tiên tránh kẹt xe vào giờ cao điểm, đồng thời cân nhắc tổng chi phí
            var best = suggestions
                .OrderBy(s => ComputeWeightedScore(s))
                .First();

            best.IsRecommended = true;
            best.RecommendationReason = best.Eta.CongestionFactor > 1.2m
                ? $"Tối ưu nhất trong khung '{best.Eta.PeakPeriodLabel}': tiết kiệm thời gian kẹt xe ({best.Eta.EstimatedDurationMinutes} phút) với tổng chi phí {best.TotalEstimatedCostVnd:N0} VND."
                : $"Tối ưu cân bằng giữa tổng chi phí ({best.TotalEstimatedCostVnd:N0} VND) và thời gian di chuyển ({best.Eta.EstimatedDurationMinutes} phút).";

            foreach (var item in suggestions.Where(s => !s.IsRecommended))
            {
                item.RecommendationReason = item.TotalEstimatedCostVnd < best.TotalEstimatedCostVnd
                    ? $"Tiết kiệm chi phí hơn {(best.TotalEstimatedCostVnd - item.TotalEstimatedCostVnd):N0} VND nhưng thời gian dự kiến dài hơn."
                    : $"Thời gian/chi phí tổng hợp kém tối ưu hơn phương án đề xuất.";
            }

            return ServiceResult<IReadOnlyList<RouteSuggestionItem>>.Ok(
                suggestions.OrderByDescending(s => s.IsRecommended).ThenBy(s => s.Eta.EstimatedDurationMinutes).ToList(),
                "Đề xuất lộ trình thành công (chế độ Fallback Offline theo khung giờ cao điểm).");
        }
    }

    private EtaEstimateResult BuildEtaResult(
        decimal distanceKm,
        int baseMinutes,
        DateTimeOffset departureTime,
        bool isHighway,
        EtaCalculationSource source)
    {
        var vnDeparture = departureTime.ToOffset(VietnamOffset);
        var departureClock = TimeOnly.FromDateTime(vnDeparture.DateTime);

        TrafficPeakRule? matchedRule;
        lock (store.SyncRoot)
        {
            matchedRule = store.TrafficPeakRules.FirstOrDefault(r =>
                departureClock >= r.StartTime && departureClock <= r.EndTime);
        }

        var rawFactor = matchedRule?.CongestionMultiplier ?? 1.00m;
        // Đường cao tốc ít bị ảnh hưởng bởi giao cắt nội đô hơn quốc lộ/đường thường
        var effectiveFactor = isHighway && rawFactor > 1.00m
            ? Math.Round(1.00m + (rawFactor - 1.00m) * 0.55m, 2, MidpointRounding.AwayFromZero)
            : rawFactor;

        var estimatedMinutes = (int)Math.Ceiling(baseMinutes * effectiveFactor);
        var estimatedArrival = departureTime.AddMinutes(estimatedMinutes);
        var periodLabel = matchedRule?.Name ?? "Giờ thông thoáng";

        var explanation = matchedRule is null
            ? $"Xuất phát lúc {departureClock:HH:mm} (giờ VN) ngoài khung cao điểm, hệ số ùn tắc x{effectiveFactor:0.00}."
            : $"Xuất phát lúc {departureClock:HH:mm} (giờ VN) thuộc khung '{matchedRule.Name}'. Hệ số áp dụng x{effectiveFactor:0.00}" +
              (isHighway ? " (đã giảm nhẹ do đi tuyến cao tốc)." : ".");

        return new EtaEstimateResult
        {
            DistanceKm = distanceKm,
            DepartureTime = departureTime,
            EstimatedArrivalTime = estimatedArrival,
            BaseDurationMinutes = baseMinutes,
            EstimatedDurationMinutes = estimatedMinutes,
            CongestionFactor = effectiveFactor,
            PeakPeriodLabel = periodLabel,
            Source = source,
            Explanation = explanation
        };
    }

    private static decimal ComputeWeightedScore(RouteSuggestionItem item)
    {
        // Quy đổi mỗi phút chạy xe tải ~ 3,500 VND giá trị thời gian/cơ hội để cân bằng ETA và chi phí thực
        const decimal timeCostPerMinuteVnd = 3_500m;
        return item.TotalEstimatedCostVnd + (item.Eta.EstimatedDurationMinutes * timeCostPerMinuteVnd);
    }
}
