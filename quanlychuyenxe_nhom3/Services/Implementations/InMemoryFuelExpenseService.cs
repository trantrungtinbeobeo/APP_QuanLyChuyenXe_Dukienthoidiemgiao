using quanlychuyenxe_nhom3.Data;
using quanlychuyenxe_nhom3.DTOs.Common;
using quanlychuyenxe_nhom3.DTOs.Fuel;
using quanlychuyenxe_nhom3.Models.Entities;
using quanlychuyenxe_nhom3.Models.Enums;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Services.Implementations;

public class InMemoryFuelExpenseService(InMemoryFleetStore store) : IFuelExpenseService
{
    public IReadOnlyList<FuelPriceResponse> GetCurrentFuelPrices()
    {
        lock (store.SyncRoot)
        {
            return store.FuelPriceConfigs
                .GroupBy(p => p.FuelType)
                .Select(g => g.OrderByDescending(x => x.EffectiveFrom).ThenByDescending(x => x.Id).First())
                .Select(p => new FuelPriceResponse
                {
                    FuelType = p.FuelType,
                    PricePerLiterVnd = p.PricePerLiterVnd,
                    EffectiveFrom = p.EffectiveFrom
                })
                .ToList();
        }
    }

    public ServiceResult<FuelPriceResponse> UpdateFuelPrice(UpdateFuelPriceRequest request)
    {
        lock (store.SyncRoot)
        {
            var todayVn = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
            var config = new FuelPriceConfig
            {
                Id = store.NextFuelPriceId(),
                FuelType = request.FuelType,
                PricePerLiterVnd = request.PricePerLiterVnd,
                EffectiveFrom = todayVn
            };
            store.FuelPriceConfigs.Add(config);

            return ServiceResult<FuelPriceResponse>.Ok(
                new FuelPriceResponse
                {
                    FuelType = config.FuelType,
                    PricePerLiterVnd = config.PricePerLiterVnd,
                    EffectiveFrom = config.EffectiveFrom
                },
                $"Đã cập nhật đơn giá {config.FuelType} thành {config.PricePerLiterVnd:N0} VND/lít.");
        }
    }

    public ServiceResult<TripCostSummaryResponse> CalculateOrUpdateTripExpense(CalculateFuelExpenseRequest request)
    {
        lock (store.SyncRoot)
        {
            var trip = store.Trips.FirstOrDefault(t => t.Id == request.TripId);
            if (trip is null)
            {
                return ServiceResult<TripCostSummaryResponse>.NotFound($"Không tìm thấy chuyến đi có mã {request.TripId}.");
            }

            var assignment = store.TripAssignments.FirstOrDefault(a => a.TripId == trip.Id && a.IsActive)
                             ?? store.TripAssignments.Where(a => a.TripId == trip.Id).OrderByDescending(a => a.AssignedAt).FirstOrDefault();

            if (assignment is null)
            {
                return ServiceResult<TripCostSummaryResponse>.ValidationError(
                    $"Chuyến '{trip.TripCode}' chưa được phân công xe nên chưa có định mức tiêu hao nhiên liệu.");
            }

            var vehicle = store.Vehicles.FirstOrDefault(v => v.Id == assignment.VehicleId);
            if (vehicle is null)
            {
                return ServiceResult<TripCostSummaryResponse>.NotFound($"Không tìm thấy xe có mã {assignment.VehicleId}.");
            }

            var unitPrice = GetLatestFuelPrice(vehicle.FuelType);
            var actualDistance = request.ActualDistanceKm ?? trip.ActualDistanceKm ?? trip.PlannedDistanceKm;
            trip.ActualDistanceKm = actualDistance;

            var estimatedCost = CalculateFuelCostVnd(trip.PlannedDistanceKm, vehicle.FuelNormPer100Km, unitPrice);
            var actualCost = CalculateFuelCostVnd(actualDistance, vehicle.FuelNormPer100Km, unitPrice);

            var expense = store.FuelExpenses.FirstOrDefault(e => e.TripId == trip.Id);
            if (expense is null)
            {
                expense = new FuelExpense
                {
                    Id = store.NextFuelExpenseId(),
                    TripId = trip.Id,
                    VehicleId = vehicle.Id
                };
                store.FuelExpenses.Add(expense);
            }

            expense.VehicleId = vehicle.Id;
            expense.PlannedDistanceKm = trip.PlannedDistanceKm;
            expense.ActualDistanceKm = actualDistance;
            expense.FuelNormPer100Km = vehicle.FuelNormPer100Km;
            expense.UnitFuelPriceVnd = unitPrice;
            expense.EstimatedFuelCostVnd = estimatedCost;
            expense.ActualFuelCostVnd = actualCost;
            expense.ExtraCostVnd = request.ExtraCostVnd;
            expense.ExtraCostNote = request.ExtraCostNote?.Trim();
            expense.UpdatedAt = DateTimeOffset.UtcNow;

            return ServiceResult<TripCostSummaryResponse>.Ok(
                BuildCostSummary(trip, vehicle, expense),
                $"Đã tính và lưu tổng hợp chi phí cho chuyến '{trip.TripCode}'.");
        }
    }

    public ServiceResult<TripCostSummaryResponse> GetTripCostSummary(int tripId)
    {
        lock (store.SyncRoot)
        {
            var trip = store.Trips.FirstOrDefault(t => t.Id == tripId);
            if (trip is null)
            {
                return ServiceResult<TripCostSummaryResponse>.NotFound($"Không tìm thấy chuyến đi có mã {tripId}.");
            }

            var assignment = store.TripAssignments.FirstOrDefault(a => a.TripId == trip.Id && a.IsActive)
                             ?? store.TripAssignments.Where(a => a.TripId == trip.Id).OrderByDescending(a => a.AssignedAt).FirstOrDefault();

            if (assignment is null)
            {
                return ServiceResult<TripCostSummaryResponse>.ValidationError(
                    $"Chuyến '{trip.TripCode}' chưa có xe được phân công.");
            }

            var vehicle = store.Vehicles.FirstOrDefault(v => v.Id == assignment.VehicleId);
            if (vehicle is null)
            {
                return ServiceResult<TripCostSummaryResponse>.NotFound($"Không tìm thấy xe có mã {assignment.VehicleId}.");
            }

            var expense = store.FuelExpenses.FirstOrDefault(e => e.TripId == trip.Id)
                          ?? BuildProjectedExpense(trip, vehicle);

            return ServiceResult<TripCostSummaryResponse>.Ok(BuildCostSummary(trip, vehicle, expense));
        }
    }

    public IReadOnlyList<TripCostSummaryResponse> GetAllTripCostSummaries()
    {
        lock (store.SyncRoot)
        {
            var results = new List<TripCostSummaryResponse>();
            foreach (var trip in store.Trips.OrderByDescending(t => t.PlannedDepartureTime))
            {
                var assignment = store.TripAssignments.FirstOrDefault(a => a.TripId == trip.Id && a.IsActive)
                                 ?? store.TripAssignments.Where(a => a.TripId == trip.Id).OrderByDescending(a => a.AssignedAt).FirstOrDefault();
                if (assignment is null) continue;

                var vehicle = store.Vehicles.FirstOrDefault(v => v.Id == assignment.VehicleId);
                if (vehicle is null) continue;

                var expense = store.FuelExpenses.FirstOrDefault(e => e.TripId == trip.Id)
                              ?? BuildProjectedExpense(trip, vehicle);

                results.Add(BuildCostSummary(trip, vehicle, expense));
            }

            return results;
        }
    }

    private FuelExpense BuildProjectedExpense(Trip trip, Vehicle vehicle)
    {
        var unitPrice = GetLatestFuelPrice(vehicle.FuelType);
        var actualDistance = trip.ActualDistanceKm ?? trip.PlannedDistanceKm;

        return new FuelExpense
        {
            TripId = trip.Id,
            VehicleId = vehicle.Id,
            PlannedDistanceKm = trip.PlannedDistanceKm,
            ActualDistanceKm = actualDistance,
            FuelNormPer100Km = vehicle.FuelNormPer100Km,
            UnitFuelPriceVnd = unitPrice,
            EstimatedFuelCostVnd = CalculateFuelCostVnd(trip.PlannedDistanceKm, vehicle.FuelNormPer100Km, unitPrice),
            ActualFuelCostVnd = CalculateFuelCostVnd(actualDistance, vehicle.FuelNormPer100Km, unitPrice),
            ExtraCostVnd = 0m,
            UpdatedAt = DateTimeOffset.UtcNow
        };
    }

    private TripCostSummaryResponse BuildCostSummary(Trip trip, Vehicle vehicle, FuelExpense expense)
    {
        var tripTolls = store.TollRecords.Where(r => r.TripId == trip.Id).ToList();
        var totalTollCost = tripTolls.Sum(r => r.FeeAmountVnd);

        var estimatedLiters = Math.Round((expense.PlannedDistanceKm / 100m) * expense.FuelNormPer100Km, 2);
        var actualLiters = Math.Round((expense.ActualDistanceKm / 100m) * expense.FuelNormPer100Km, 2);

        return new TripCostSummaryResponse
        {
            TripId = trip.Id,
            TripCode = trip.TripCode,
            VehicleId = vehicle.Id,
            LicensePlate = vehicle.LicensePlate,
            FuelType = vehicle.FuelType,
            PlannedDistanceKm = expense.PlannedDistanceKm,
            ActualDistanceKm = expense.ActualDistanceKm,
            FuelNormPer100Km = expense.FuelNormPer100Km,
            UnitFuelPriceVnd = expense.UnitFuelPriceVnd,
            EstimatedFuelLiters = estimatedLiters,
            ActualFuelLiters = actualLiters,
            EstimatedFuelCostVnd = expense.EstimatedFuelCostVnd,
            ActualFuelCostVnd = expense.ActualFuelCostVnd,
            TollPassCount = tripTolls.Count,
            TotalTollCostVnd = totalTollCost,
            ExtraCostVnd = expense.ExtraCostVnd,
            ExtraCostNote = expense.ExtraCostNote,
            TotalTripCostVnd = expense.ActualFuelCostVnd + totalTollCost + expense.ExtraCostVnd,
            UpdatedAt = expense.UpdatedAt
        };
    }

    private decimal GetLatestFuelPrice(FuelType fuelType)
    {
        return store.FuelPriceConfigs
            .Where(p => p.FuelType == fuelType)
            .OrderByDescending(p => p.EffectiveFrom)
            .ThenByDescending(p => p.Id)
            .FirstOrDefault()?.PricePerLiterVnd ?? (fuelType == FuelType.Diesel ? 20_850m : 22_400m);
    }

    private static decimal CalculateFuelCostVnd(decimal distanceKm, decimal fuelNormPer100Km, decimal unitPriceVnd)
    {
        return Math.Round((distanceKm / 100m) * fuelNormPer100Km * unitPriceVnd, 0, MidpointRounding.AwayFromZero);
    }
}
