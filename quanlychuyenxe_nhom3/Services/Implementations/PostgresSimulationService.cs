using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using quanlychuyenxe_nhom3.Data;
using quanlychuyenxe_nhom3.DTOs.Common;
using quanlychuyenxe_nhom3.DTOs.Simulation;
using quanlychuyenxe_nhom3.Hubs;
using quanlychuyenxe_nhom3.Models.Entities;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Services.Implementations;

public class PostgresSimulationService(
    AppDbContext db,
    IHubContext<TrackingHub> hubContext) : ISimulationService
{
    public async Task<SimulationStateResponse> GetStateAsync(CancellationToken cancellationToken = default)
    {
        var config = await EnsureConfigAsync(cancellationToken);
        var zones = await db.CongestionZones
            .AsNoTracking()
            .Include(z => z.District)
            .OrderBy(z => z.Id)
            .ToListAsync(cancellationToken);

        return MapState(config, zones);
    }

    public async Task<ServiceResult<SimulationStateResponse>> SetPeakHourAsync(
        UpdatePeakHourRequest request,
        CancellationToken cancellationToken = default)
    {
        var config = await EnsureConfigAsync(cancellationToken);

        config.IsPeakHour = request.IsPeakHour;
        if (request.PeakHourSpeedMultiplier.HasValue)
        {
            config.PeakHourSpeedMultiplier = request.PeakHourSpeedMultiplier.Value;
        }
        config.UpdatedBy = string.IsNullOrWhiteSpace(request.UpdatedBy) ? "WebAdmin" : request.UpdatedBy.Trim();
        config.UpdatedAtUtc = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(cancellationToken);

        var state = await GetStateAsync(cancellationToken);
        await BroadcastSimulationChangedAsync(state, cancellationToken);

        var label = config.IsPeakHour ? "ĐÃ BẬT chế độ Giờ cao điểm" : "ĐÃ TẮT chế độ Giờ cao điểm";
        return ServiceResult<SimulationStateResponse>.Ok(state, $"{label} (hệ số vận tốc x{config.PeakHourSpeedMultiplier:0.00}).");
    }

    public async Task<ServiceResult<CongestionZoneResponse>> UpdateCongestionZoneAsync(
        int zoneId,
        UpdateCongestionZoneRequest request,
        CancellationToken cancellationToken = default)
    {
        var zone = await db.CongestionZones
            .Include(z => z.District)
            .FirstOrDefaultAsync(z => z.Id == zoneId, cancellationToken);

        if (zone is null)
        {
            return ServiceResult<CongestionZoneResponse>.NotFound($"Không tìm thấy điểm nghẽn có mã {zoneId}.");
        }

        if (request.IsActive.HasValue) zone.IsActive = request.IsActive.Value;
        if (request.Severity.HasValue) zone.Severity = request.Severity.Value;
        if (request.CongestionSpeedKmh.HasValue) zone.CongestionSpeedKmh = request.CongestionSpeedKmh.Value;
        if (request.RadiusMeters.HasValue) zone.RadiusMeters = request.RadiusMeters.Value;
        zone.UpdatedAtUtc = DateTimeOffset.UtcNow;

        await db.SaveChangesAsync(cancellationToken);
        await BroadcastSimulationChangedAsync(await GetStateAsync(cancellationToken), cancellationToken);

        var statusText = zone.IsActive ? "ĐANG NGHẼN" : "THÔNG THOÁNG";
        return ServiceResult<CongestionZoneResponse>.Ok(
            MapZone(zone),
            $"Cập nhật nút giao '{zone.Name}' sang trạng thái {statusText}.");
    }

    public async Task<ServiceResult<CongestionZoneResponse>> ToggleCongestionZoneAsync(
        int zoneId,
        CancellationToken cancellationToken = default)
    {
        var zone = await db.CongestionZones
            .Include(z => z.District)
            .FirstOrDefaultAsync(z => z.Id == zoneId, cancellationToken);

        if (zone is null)
        {
            return ServiceResult<CongestionZoneResponse>.NotFound($"Không tìm thấy điểm nghẽn có mã {zoneId}.");
        }

        zone.IsActive = !zone.IsActive;
        zone.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await BroadcastSimulationChangedAsync(await GetStateAsync(cancellationToken), cancellationToken);

        var statusText = zone.IsActive ? "ĐÃ BẬT kẹt xe" : "ĐÃ TẮT kẹt xe";
        return ServiceResult<CongestionZoneResponse>.Ok(
            MapZone(zone),
            $"{statusText} tại '{zone.Name}'.");
    }

    public async Task<ServiceResult<CongestionZoneResponse>> CreateCongestionZoneAsync(
        CreateCongestionZoneRequest request,
        CancellationToken cancellationToken = default)
    {
        var normalizedCode = request.Code.Trim().ToUpperInvariant();
        var exists = await db.CongestionZones
            .AsNoTracking()
            .AnyAsync(z => z.Code.ToUpper() == normalizedCode, cancellationToken);

        if (exists)
        {
            return ServiceResult<CongestionZoneResponse>.Conflict($"Mã nút giao '{normalizedCode}' đã tồn tại.");
        }

        if (request.DistrictId.HasValue)
        {
            var districtExists = await db.Districts.AsNoTracking().AnyAsync(d => d.Id == request.DistrictId.Value, cancellationToken);
            if (!districtExists)
            {
                return ServiceResult<CongestionZoneResponse>.NotFound($"Không tìm thấy Quận/Huyện có mã {request.DistrictId.Value}.");
            }
        }

        var zone = new CongestionZone
        {
            Code = normalizedCode,
            Name = request.Name.Trim(),
            DistrictId = request.DistrictId,
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            RadiusMeters = request.RadiusMeters,
            Severity = request.Severity,
            CongestionSpeedKmh = request.CongestionSpeedKmh,
            IsActive = request.IsActive,
            Description = request.Description?.Trim(),
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };

        db.CongestionZones.Add(zone);
        await db.SaveChangesAsync(cancellationToken);

        if (zone.DistrictId.HasValue)
        {
            await db.Entry(zone).Reference(z => z.District).LoadAsync(cancellationToken);
        }

        return ServiceResult<CongestionZoneResponse>.Ok(MapZone(zone), $"Đã thêm điểm nghẽn '{zone.Name}'.");
    }

    public async Task<ServiceResult<SimulationStateResponse>> ResetSimulationAsync(
        CancellationToken cancellationToken = default)
    {
        var config = await EnsureConfigAsync(cancellationToken);
        config.IsPeakHour = false;
        config.UpdatedAtUtc = DateTimeOffset.UtcNow;
        config.UpdatedBy = "Reset";

        var activeZones = await db.CongestionZones.Where(z => z.IsActive).ToListAsync(cancellationToken);
        foreach (var zone in activeZones)
        {
            zone.IsActive = false;
            zone.UpdatedAtUtc = DateTimeOffset.UtcNow;
        }

        await db.SaveChangesAsync(cancellationToken);

        var state = await GetStateAsync(cancellationToken);
        await BroadcastSimulationChangedAsync(state, cancellationToken);
        return ServiceResult<SimulationStateResponse>.Ok(state, "Đã đặt lại Simulation Mode về trạng thái giao thông thông thoáng.");
    }

    private async Task BroadcastSimulationChangedAsync(
        SimulationStateResponse state,
        CancellationToken cancellationToken)
    {
        await hubContext.Clients.All.SendAsync(
            TrackingHub.ReceiveSimulationChangedEvent,
            state,
            cancellationToken);
    }

    private async Task<SimulationConfig> EnsureConfigAsync(CancellationToken cancellationToken)
    {
        var config = await db.SimulationConfigs.OrderBy(c => c.Id).FirstOrDefaultAsync(cancellationToken);
        if (config is not null)
        {
            return config;
        }

        config = new SimulationConfig
        {
            Id = 1,
            IsPeakHour = false,
            PeakHourSpeedMultiplier = 0.65m,
            DefaultCongestionSpeedKmh = 10.0,
            UpdatedAtUtc = DateTimeOffset.UtcNow,
            UpdatedBy = "SystemInit"
        };
        db.SimulationConfigs.Add(config);
        await db.SaveChangesAsync(cancellationToken);
        return config;
    }

    private static SimulationStateResponse MapState(SimulationConfig config, List<CongestionZone> zones) => new()
    {
        IsPeakHour = config.IsPeakHour,
        PeakHourSpeedMultiplier = config.PeakHourSpeedMultiplier,
        DefaultCongestionSpeedKmh = config.DefaultCongestionSpeedKmh,
        ActiveCongestionZoneCount = zones.Count(z => z.IsActive),
        UpdatedAtUtc = config.UpdatedAtUtc,
        UpdatedBy = config.UpdatedBy,
        CongestionZones = zones.Select(MapZone).ToList()
    };

    private static CongestionZoneResponse MapZone(CongestionZone z) => new()
    {
        Id = z.Id,
        Code = z.Code,
        Name = z.Name,
        DistrictId = z.DistrictId,
        DistrictName = z.District?.Name,
        Latitude = z.Latitude,
        Longitude = z.Longitude,
        RadiusMeters = z.RadiusMeters,
        Severity = z.Severity,
        CongestionSpeedKmh = z.CongestionSpeedKmh,
        IsActive = z.IsActive,
        Description = z.Description,
        UpdatedAtUtc = z.UpdatedAtUtc
    };
}
