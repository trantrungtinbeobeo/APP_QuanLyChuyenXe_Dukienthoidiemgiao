using quanlychuyenxe_nhom3.DTOs.Common;
using quanlychuyenxe_nhom3.DTOs.Fuel;

namespace quanlychuyenxe_nhom3.Services.Interfaces;

public interface IFuelExpenseService
{
    IReadOnlyList<FuelPriceResponse> GetCurrentFuelPrices();
    ServiceResult<FuelPriceResponse> UpdateFuelPrice(UpdateFuelPriceRequest request);
    ServiceResult<TripCostSummaryResponse> CalculateOrUpdateTripExpense(CalculateFuelExpenseRequest request);
    ServiceResult<TripCostSummaryResponse> GetTripCostSummary(int tripId);
    IReadOnlyList<TripCostSummaryResponse> GetAllTripCostSummaries();
}
