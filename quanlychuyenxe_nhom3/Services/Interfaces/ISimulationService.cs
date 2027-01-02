using quanlychuyenxe_nhom3.DTOs.Common;
using quanlychuyenxe_nhom3.DTOs.Simulation;

namespace quanlychuyenxe_nhom3.Services.Interfaces;

public interface ISimulationService
{
    Task<SimulationStateResponse> GetStateAsync(CancellationToken cancellationToken = default);

    Task<ServiceResult<SimulationStateResponse>> SetPeakHourAsync(
        UpdatePeakHourRequest request,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<CongestionZoneResponse>> UpdateCongestionZoneAsync(
        int zoneId,
        UpdateCongestionZoneRequest request,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<CongestionZoneResponse>> ToggleCongestionZoneAsync(
        int zoneId,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<CongestionZoneResponse>> CreateCongestionZoneAsync(
        CreateCongestionZoneRequest request,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<SimulationStateResponse>> ResetSimulationAsync(
        CancellationToken cancellationToken = default);
}
