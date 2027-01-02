using quanlychuyenxe_nhom3.DTOs.Common;
using quanlychuyenxe_nhom3.DTOs.Simulation;
using quanlychuyenxe_nhom3.DTOs.Tracking;
using quanlychuyenxe_nhom3.DTOs.Trips;

namespace quanlychuyenxe_nhom3.Services.Interfaces;

public interface IFleetDemoBoardService
{
    Task<FleetBoardSnapshotDto> GetFleetSnapshotAsync(
        double? depotLat,
        double? depotLng,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<PreviewDriverRouteResponse>> PreviewDriverRouteAsync(
        int driverId,
        PreviewDriverRouteRequest request,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<StartDriverTripResponse>> StartDriverTripFromDepotAsync(
        int driverId,
        StartDriverTripRequest request,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<StartDriverTripResponse>> StartDriverToPinnedLocationAsync(
        int driverId,
        StartDriverToPinRequest request,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<OrderResponse>> PushOrderToDriverAsync(
        QuickPushBranchOrderRequest request,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<SimulationStateResponse>> ToggleJamAheadOnTripAsync(
        ToggleJamAheadRequest request,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<string>> ResetDriverTripToDepotAsync(
        int driverId,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<string>> ResetAllFleetToDepotAsync(
        CancellationToken cancellationToken = default);
}
