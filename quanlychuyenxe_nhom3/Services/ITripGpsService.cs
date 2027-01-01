using quanlychuyenxe_nhom3.DTOs.Common;
using quanlychuyenxe_nhom3.DTOs.Trips;

namespace quanlychuyenxe_nhom3.Services;

public interface ITripGpsService
{
    Task<ServiceResult<GpsBatchSyncResponseDto>> SyncBatchAsync(
        int tripId,
        GpsBatchSyncRequestDto request,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<IReadOnlyList<TripGpsLogResponseDto>>> GetTripGpsLogsAsync(
        int tripId,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<TripRoutePlanResponseDto>> GetRoutePlanAsync(
        int tripId,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<TripTrackingSummaryResponseDto>> GetTrackingSummaryAsync(
        int tripId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TrackingTripListItemDto>> GetTrackingTripsAsync(
        CancellationToken cancellationToken = default);
}
