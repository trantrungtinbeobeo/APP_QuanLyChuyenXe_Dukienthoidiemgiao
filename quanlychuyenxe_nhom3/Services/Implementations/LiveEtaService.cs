using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using quanlychuyenxe_nhom3.Data;
using quanlychuyenxe_nhom3.DTOs.Common;
using quanlychuyenxe_nhom3.DTOs.Routes;
using quanlychuyenxe_nhom3.DTOs.Tracking;
using quanlychuyenxe_nhom3.DTOs.Trips;
using quanlychuyenxe_nhom3.Hubs;
using quanlychuyenxe_nhom3.Models.Entities;
using quanlychuyenxe_nhom3.Models.Enums;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Services.Implementations;

/// <summary>
/// Động cơ tính Live ETA chuẩn Xanh SM:
/// - Quãng đường còn lại dọc theo Polyline (phép chiếu vuông góc lên đoạn đường gần nhất).
/// - Làm mượt vận tốc bằng EMA: v_smooth = 0.7 * v_truoc + 0.3 * v_hien_tai (chặn dưới 5 km/h).
/// - Chống nhảy số Deadband: chỉ đổi mốc ETA trên UI nếu chênh lệch >= 60 giây (hoặc khi vừa reroute).
/// - Tự động gọi lại OSRM Routing API nếu xe đi lệch tuyến > 50m.
/// - Kết hợp Simulation Mode (Giờ cao điểm & Nút giao nghẽn phía trước) và đẩy realtime qua SignalR.
/// </summary>
public class LiveEtaService(
    AppDbContext db,
    IRoutingService routingService,
    IHubContext<TrackingHub> hubContext,
    ILogger<LiveEtaService> logger) : ILiveEtaService
{
    private const double EmaPreviousWeight = 0.7;
    private const double EmaCurrentWeight = 0.3;
    private const double MinSpeedFloorKmh = 5.0;
    private const double MaxReasonableSpeedKmh = 120.0;
    private const double DeadbandSeconds = 60.0;
    private const double OffRouteThresholdMeters = 50.0;
    private const double RerouteCooldownSeconds = 15.0;
    private const double EarthRadiusMeters = 6_371_000.0;

    public async Task<ServiceResult<LiveTrackingUpdateDto>> ProcessGpsPingAsync(
        GpsPingRequest request,
        CancellationToken cancellationToken = default)
    {
        var trip = await db.Trips
            .Include(t => t.Orders)
            .FirstOrDefaultAsync(t => t.Id == request.TripId, cancellationToken);

        if (trip is null)
        {
            return ServiceResult<LiveTrackingUpdateDto>.NotFound(
                $"Không tìm thấy chuyến xe có mã {request.TripId} trong PostgreSQL.");
        }

        var pingTimeUtc = (request.Timestamp ?? DateTimeOffset.UtcNow).ToUniversalTime();
        var signalState = string.Equals(request.SignalState?.Trim(), "SIGNAL_LOST_TUNNEL", StringComparison.Ordinal)
            ? "SIGNAL_LOST_TUNNEL"
            : "OK";

        // 1. Ghi log GPS vào PostgreSQL (chống trùng theo ClientLogId nếu client truyền lên)
        var rawClientLogId = string.IsNullOrWhiteSpace(request.ClientLogId)
            ? $"live-{trip.Id}-{Guid.NewGuid():N}"
            : request.ClientLogId.Trim();
        var clientLogId = rawClientLogId.Length > 64 ? rawClientLogId[..64] : rawClientLogId;

        var logExists = await db.TripGpsLogs
            .AsNoTracking()
            .AnyAsync(g => g.ClientLogId == clientLogId, cancellationToken);

        if (!logExists)
        {
            db.TripGpsLogs.Add(new TripGpsLog
            {
                ClientLogId = clientLogId,
                TripId = trip.Id,
                Latitude = request.Lat,
                Longitude = request.Lng,
                SpeedKmh = Math.Clamp(request.CurrentSpeed, 0.0, MaxReasonableSpeedKmh),
                AccuracyM = Math.Max(0.0, request.AccuracyM),
                IsOfflineLog = false,
                SignalState = signalState,
                RecordedAtUtc = pingTimeUtc.UtcDateTime,
                SyncedAtUtc = DateTime.UtcNow
            });
        }

        // 2. Lấy tuyến đường đã cache (RAM -> PostgreSQL -> OSRM 1 lần)
        var routeRes = await routingService.GetOrCacheTripRouteAsync(trip.Id, forceReroute: false, cancellationToken);
        if (!routeRes.IsSuccess || routeRes.Data is null || routeRes.Data.Polyline.Count < 2)
        {
            return ServiceResult<LiveTrackingUpdateDto>.ValidationError("Không thể tải tuyến đường Polyline của chuyến xe.");
        }

        var currentRoute = routeRes.Data;

        // 3. Kiểm tra lệch tuyến > 50m -> tự động gọi lại OSRM từ vị trí GPS hiện tại
        var distanceFromRouteMeters = routingService.CalculateDistanceToPolylineMeters(
            request.Lat, request.Lng, currentRoute.Polyline);

        var isOffRoute = distanceFromRouteMeters > OffRouteThresholdMeters;
        var wasRerouted = false;
        ComputedRouteResult? updatedRoute = null;

        if (isOffRoute)
        {
            var canReroute = !trip.RouteCachedAtUtc.HasValue ||
                             (DateTimeOffset.UtcNow - trip.RouteCachedAtUtc.Value).TotalSeconds >= RerouteCooldownSeconds;

            if (canReroute)
            {
                logger.LogInformation(
                    "Chuyến {TripCode} lệch tuyến {Distance:F1}m (> 50m). Gọi lại OSRM từ ({Lat}, {Lng}).",
                    trip.TripCode, distanceFromRouteMeters, request.Lat, request.Lng);

                var rerouteRes = await routingService.RerouteFromCurrentPositionAsync(
                    trip.Id, request.Lat, request.Lng, cancellationToken);

                if (rerouteRes.IsSuccess && rerouteRes.Data is not null)
                {
                    currentRoute = rerouteRes.Data;
                    updatedRoute = currentRoute;
                    wasRerouted = true;
                    distanceFromRouteMeters = routingService.CalculateDistanceToPolylineMeters(
                        request.Lat, request.Lng, currentRoute.Polyline);

                    // Đồng bộ lại các trường Route* vừa được cập nhật trong DB
                    await db.Entry(trip).ReloadAsync(cancellationToken);
                }
            }
        }

        // 4. Đọc trạng thái Simulation Mode hiện hành (Giờ cao điểm & Nút giao nghẽn)
        var simConfig = await db.SimulationConfigs
            .AsNoTracking()
            .OrderBy(c => c.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var activeZones = await db.CongestionZones
            .AsNoTracking()
            .Where(z => z.IsActive)
            .ToListAsync(cancellationToken);

        var isPeakHour = simConfig?.IsPeakHour ?? false;
        var peakSpeedMultiplier = isPeakHour && simConfig is not null && simConfig.PeakHourSpeedMultiplier > 0.1m
            ? (double)simConfig.PeakHourSpeedMultiplier
            : 1.0;

        // 5. Làm mượt vận tốc bằng công thức EMA: v_smooth = 0.7 * v_truoc + 0.3 * v_hien_tai (chặn dưới 5 km/h)
        // Tốc độ cơ sở lấy từ tuyến đã hiệu chỉnh chuẩn xe tải đô thị Việt Nam (13 - 42 km/h)
        var baseSpeedKmh = currentRoute.BaseDurationSeconds > 0
            ? Math.Clamp((currentRoute.TotalDistanceMeters / currentRoute.BaseDurationSeconds) * 3.6, 13.0, 42.0)
            : 21.0;

        var rawSpeedKmh = Math.Clamp(request.CurrentSpeed, 0.0, MaxReasonableSpeedKmh);
        var previousSpeedKmh = trip.SmoothedSpeedKmh ?? baseSpeedKmh;
        var smoothedSpeedKmh = Math.Max(
            MinSpeedFloorKmh,
            (EmaPreviousWeight * previousSpeedKmh) + (EmaCurrentWeight * rawSpeedKmh));
        smoothedSpeedKmh = Math.Round(smoothedSpeedKmh, 2, MidpointRounding.AwayFromZero);

        // 6. Tính quãng đường còn lại dọc theo Polyline & thời gian còn lại có tính tới vùng kẹt phía trước
        var projection = ComputeRemainingAlongPolyline(
            request.Lat,
            request.Lng,
            currentRoute.Polyline,
            smoothedSpeedKmh,
            baseSpeedKmh,
            isPeakHour,
            peakSpeedMultiplier,
            activeZones);

        var totalDistanceMeters = Math.Max(currentRoute.TotalDistanceMeters, projection.RemainingDistanceMeters);
        var completionPercent = totalDistanceMeters > 1.0
            ? Math.Round(Math.Clamp(((totalDistanceMeters - projection.RemainingDistanceMeters) / totalDistanceMeters) * 100.0, 0.0, 100.0), 1)
            : 100.0;

        var computedRemainingSeconds = projection.RemainingDistanceMeters <= 30.0
            ? 0
            : (int)Math.Ceiling(projection.RemainingDurationSeconds);

        var computedEtaUtc = pingTimeUtc.AddSeconds(computedRemainingSeconds);

        // 7. Chống nhảy số (Deadband >= 60 giây)
        DateTimeOffset broadcastEtaUtc;
        bool etaUpdatedOnUi;
        int etaDeltaSeconds;

        if (!trip.LastBroadcastEtaUtc.HasValue || wasRerouted)
        {
            broadcastEtaUtc = computedEtaUtc;
            etaUpdatedOnUi = true;
            etaDeltaSeconds = trip.LastBroadcastEtaUtc.HasValue
                ? (int)Math.Round((computedEtaUtc - trip.LastBroadcastEtaUtc.Value).TotalSeconds)
                : 0;
        }
        else
        {
            var rawDelta = (computedEtaUtc - trip.LastBroadcastEtaUtc.Value).TotalSeconds;
            etaDeltaSeconds = (int)Math.Round(rawDelta);

            if (Math.Abs(rawDelta) >= DeadbandSeconds)
            {
                broadcastEtaUtc = computedEtaUtc;
                etaUpdatedOnUi = true;
            }
            else
            {
                // Nằm trong vùng Deadband (< 60s) -> giữ nguyên ETA cũ để giao diện không bị nhảy số liên tục
                broadcastEtaUtc = trip.LastBroadcastEtaUtc.Value;
                etaUpdatedOnUi = false;
            }
        }

        // 8. Tính độ trễ so với tốc độ cơ bản (Base) và sinh thông báo nhẹ kiểu Xanh SM
        var idealRemainingSeconds = projection.RemainingDistanceMeters / Math.Max(1.39, (baseSpeedKmh * 1000.0) / 3600.0);
        var delayMinutes = Math.Max(0, (int)Math.Round((computedRemainingSeconds - idealRemainingSeconds) / 60.0, MidpointRounding.AwayFromZero));

        var trafficLevel = DetermineTrafficLevel(smoothedSpeedKmh, projection.WorstAheadSeverity, isPeakHour, delayMinutes);
        var advisory = BuildTrafficAdvisory(wasRerouted, delayMinutes, smoothedSpeedKmh, isPeakHour, projection.PrimaryZoneAhead);

        // 9. Cập nhật trạng thái chuyến & ETA từng điểm dừng quán cà phê chưa giao trong PostgreSQL
        trip.SmoothedSpeedKmh = smoothedSpeedKmh;
        trip.EstimatedArrivalTime = broadcastEtaUtc;
        trip.LastBroadcastEtaUtc = broadcastEtaUtc;
        trip.LastDelayMinutes = delayMinutes;
        trip.TrafficAdvisoryMessage = advisory;
        trip.EstimatedDurationMinutes = Math.Max(0, (int)Math.Ceiling((broadcastEtaUtc - pingTimeUtc).TotalMinutes));
        trip.EtaSource = EtaCalculationSource.LiveGpsEma;

        if (trip.Status == TripStatus.Scheduled)
        {
            trip.Status = TripStatus.InProgress;
            trip.ActualDepartureTime ??= pingTimeUtc;
        }

        var nextStop = UpdateRemainingStopsEta(trip, request.Lat, request.Lng, smoothedSpeedKmh, pingTimeUtc, broadcastEtaUtc);

        await db.SaveChangesAsync(cancellationToken);

        var (driverName, vehiclePlate) = await GetDriverAndVehicleAsync(trip.Id, cancellationToken);

        // Nếu xe đang đi đúng tuyến (<= 50m), hút tọa độ hiển thị bám chặt lên mặt đường Polyline (chống nhiễu GPS bay vào nhà dân)
        var displayLat = (!isOffRoute && projection.SnappedLat.HasValue) ? projection.SnappedLat.Value : request.Lat;
        var displayLng = (!isOffRoute && projection.SnappedLng.HasValue) ? projection.SnappedLng.Value : request.Lng;

        var updateDto = new LiveTrackingUpdateDto
        {
            TripId = trip.Id,
            TripCode = trip.TripCode,
            TripStatus = trip.Status.ToString(),
            DriverName = driverName,
            VehiclePlate = vehiclePlate,
            Lat = Math.Round(displayLat, 6),
            Lng = Math.Round(displayLng, 6),
            HeadingDegrees = request.HeadingDegrees,
            RawSpeedKmh = Math.Round(rawSpeedKmh, 1),
            SmoothedSpeedKmh = Math.Round(smoothedSpeedKmh, 1),
            SignalState = signalState,
            TimestampUtc = pingTimeUtc,
            TotalDistanceMeters = Math.Round(totalDistanceMeters, 1),
            RemainingDistanceMeters = Math.Round(projection.RemainingDistanceMeters, 1),
            RemainingDistanceKm = Math.Round(projection.RemainingDistanceMeters / 1000.0, 2),
            CompletionPercent = completionPercent,
            ComputedEtaUtc = computedEtaUtc,
            BroadcastEtaUtc = broadcastEtaUtc,
            EtaUpdatedOnUi = etaUpdatedOnUi,
            EtaDeltaSeconds = etaDeltaSeconds,
            EstimatedRemainingMinutes = Math.Max(0, (int)Math.Ceiling((broadcastEtaUtc - pingTimeUtc).TotalMinutes)),
            DelayMinutes = delayMinutes,
            TrafficAdvisoryMessage = advisory,
            TrafficLevel = trafficLevel,
            IsPeakHour = isPeakHour,
            ActiveCongestionZone = projection.CurrentZoneName ?? projection.PrimaryZoneAhead,
            DistanceFromRouteMeters = Math.Round(distanceFromRouteMeters, 1),
            IsOffRoute = isOffRoute,
            WasRerouted = wasRerouted,
            RerouteCount = trip.RouteRerouteCount,
            UpdatedRoute = updatedRoute,
            NextStop = nextStop
        };

        // 10. Đẩy real-time qua SignalR tới cả nhóm chuyến (Flutter App) và Web Admin Dashboard
        await Task.WhenAll(
            hubContext.Clients.Group(TrackingHub.TripGroup(trip.Id))
                .SendAsync(TrackingHub.ReceiveLiveTrackingEvent, updateDto, cancellationToken),
            hubContext.Clients.Group(TrackingHub.AdminDashboardGroup)
                .SendAsync(TrackingHub.ReceiveLiveTrackingEvent, updateDto, cancellationToken));

        return ServiceResult<LiveTrackingUpdateDto>.Ok(
            updateDto,
            wasRerouted
                ? $"Xe lệch tuyến > 50m, đã định tuyến lại và cập nhật Live ETA."
                : etaUpdatedOnUi
                    ? $"Đã cập nhật Live ETA mới (chênh lệch {etaDeltaSeconds}s >= 60s)."
                    : $"Đã cập nhật vị trí GPS (giữ nguyên ETA trên UI theo Deadband < 60s).");
    }

    public async Task<ServiceResult<LiveTrackingUpdateDto>> GetLatestLiveStateAsync(
        int tripId,
        CancellationToken cancellationToken = default)
    {
        var trip = await db.Trips
            .AsNoTracking()
            .Include(t => t.Orders)
            .FirstOrDefaultAsync(t => t.Id == tripId, cancellationToken);

        if (trip is null)
        {
            return ServiceResult<LiveTrackingUpdateDto>.NotFound($"Không tìm thấy chuyến xe có mã {tripId}.");
        }

        var latestLog = await db.TripGpsLogs
            .AsNoTracking()
            .Where(g => g.TripId == tripId)
            .OrderByDescending(g => g.RecordedAtUtc)
            .ThenByDescending(g => g.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var routeRes = await routingService.GetOrCacheTripRouteAsync(tripId, forceReroute: false, cancellationToken);
        var route = routeRes.IsSuccess ? routeRes.Data : null;

        var lat = latestLog?.Latitude ?? trip.OriginLat;
        var lng = latestLog?.Longitude ?? trip.OriginLng;
        var rawSpeed = latestLog?.SpeedKmh ?? 0.0;
        var smoothedSpeed = trip.SmoothedSpeedKmh ?? (rawSpeed > 0 ? Math.Max(MinSpeedFloorKmh, rawSpeed) : 25.0);

        var simConfig = await db.SimulationConfigs.AsNoTracking().OrderBy(c => c.Id).FirstOrDefaultAsync(cancellationToken);
        var activeZones = await db.CongestionZones.AsNoTracking().Where(z => z.IsActive).ToListAsync(cancellationToken);
        var isPeakHour = simConfig?.IsPeakHour ?? false;
        var peakMult = isPeakHour && simConfig is not null && simConfig.PeakHourSpeedMultiplier > 0.1m
            ? (double)simConfig.PeakHourSpeedMultiplier
            : 1.0;

        double remainingMeters = (double)trip.PlannedDistanceKm * 1000.0;
        double totalMeters = route?.TotalDistanceMeters ?? remainingMeters;
        double distFromRoute = 0.0;
        string? activeZoneName = null;
        CongestionSeverity? worstSeverity = null;

        if (route is not null && route.Polyline.Count >= 2)
        {
            var baseSpeed = route.BaseDurationSeconds > 0
                ? Math.Clamp((route.TotalDistanceMeters / route.BaseDurationSeconds) * 3.6, 13.0, 42.0)
                : 21.0;
            var proj = ComputeRemainingAlongPolyline(lat, lng, route.Polyline, smoothedSpeed, baseSpeed, isPeakHour, peakMult, activeZones);
            remainingMeters = proj.RemainingDistanceMeters;
            distFromRoute = proj.DistanceFromRouteMeters;
            activeZoneName = proj.CurrentZoneName ?? proj.PrimaryZoneAhead;
            worstSeverity = proj.WorstAheadSeverity;
        }

        var nowUtc = DateTimeOffset.UtcNow;
        var broadcastEta = trip.LastBroadcastEtaUtc ?? trip.EstimatedArrivalTime;
        var (driverName, vehiclePlate) = await GetDriverAndVehicleAsync(trip.Id, cancellationToken);

        var pendingStop = trip.Orders
            .Where(o => o.Status is not (OrderStatus.Delivered or OrderStatus.Failed))
            .OrderBy(o => o.StopSequence ?? int.MaxValue)
            .ThenBy(o => o.Id)
            .FirstOrDefault();

        NextStopEtaDto? nextStopDto = null;
        if (pendingStop is not null)
        {
            var distToStopM = HaversineMeters(lat, lng, pendingStop.DeliveryLat, pendingStop.DeliveryLng) * 1.25;
            nextStopDto = new NextStopEtaDto
            {
                OrderId = pendingStop.Id,
                OrderCode = pendingStop.OrderCode,
                StopSequence = pendingStop.StopSequence,
                CustomerName = pendingStop.CustomerName,
                DeliveryAddress = pendingStop.DeliveryAddress,
                DeliveryLat = pendingStop.DeliveryLat,
                DeliveryLng = pendingStop.DeliveryLng,
                RemainingDistanceMeters = Math.Round(distToStopM, 1),
                EstimatedArrivalUtc = pendingStop.EstimatedArrivalAtStopUtc ?? broadcastEta
            };
        }

        var completion = totalMeters > 1.0
            ? Math.Round(Math.Clamp(((totalMeters - remainingMeters) / totalMeters) * 100.0, 0.0, 100.0), 1)
            : 0.0;

        var dto = new LiveTrackingUpdateDto
        {
            TripId = trip.Id,
            TripCode = trip.TripCode,
            TripStatus = trip.Status.ToString(),
            DriverName = driverName,
            VehiclePlate = vehiclePlate,
            Lat = lat,
            Lng = lng,
            RawSpeedKmh = Math.Round(rawSpeed, 1),
            SmoothedSpeedKmh = Math.Round(smoothedSpeed, 1),
            SignalState = latestLog?.SignalState ?? "OK",
            TimestampUtc = latestLog is not null
                ? new DateTimeOffset(DateTime.SpecifyKind(latestLog.RecordedAtUtc, DateTimeKind.Utc))
                : nowUtc,
            TotalDistanceMeters = Math.Round(totalMeters, 1),
            RemainingDistanceMeters = Math.Round(remainingMeters, 1),
            RemainingDistanceKm = Math.Round(remainingMeters / 1000.0, 2),
            CompletionPercent = completion,
            ComputedEtaUtc = broadcastEta,
            BroadcastEtaUtc = broadcastEta,
            EtaUpdatedOnUi = false,
            EtaDeltaSeconds = 0,
            EstimatedRemainingMinutes = Math.Max(0, (int)Math.Ceiling((broadcastEta - nowUtc).TotalMinutes)),
            DelayMinutes = trip.LastDelayMinutes,
            TrafficAdvisoryMessage = trip.TrafficAdvisoryMessage,
            TrafficLevel = DetermineTrafficLevel(smoothedSpeed, worstSeverity, isPeakHour, trip.LastDelayMinutes),
            IsPeakHour = isPeakHour,
            ActiveCongestionZone = activeZoneName,
            DistanceFromRouteMeters = Math.Round(distFromRoute, 1),
            IsOffRoute = distFromRoute > OffRouteThresholdMeters,
            WasRerouted = false,
            RerouteCount = trip.RouteRerouteCount,
            UpdatedRoute = route,
            NextStop = nextStopDto
        };

        return ServiceResult<LiveTrackingUpdateDto>.Ok(dto);
    }

    private async Task<(string DriverName, string VehiclePlate)> GetDriverAndVehicleAsync(
        int tripId,
        CancellationToken cancellationToken)
    {
        var assign = await db.TripAssignments
            .AsNoTracking()
            .Where(a => a.TripId == tripId && a.IsActive)
            .OrderByDescending(a => a.AssignedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (assign is null) return ("Chưa phân công", "Chưa gán xe");

        var driverName = await db.Drivers.AsNoTracking()
            .Where(d => d.Id == assign.DriverId)
            .Select(d => d.FullName)
            .FirstOrDefaultAsync(cancellationToken) ?? "Chưa phân công";

        var vehiclePlate = await db.Vehicles.AsNoTracking()
            .Where(v => v.Id == assign.VehicleId)
            .Select(v => v.LicensePlate)
            .FirstOrDefaultAsync(cancellationToken) ?? "Chưa gán xe";

        return (driverName, vehiclePlate);
    }

    private static NextStopEtaDto? UpdateRemainingStopsEta(
        Trip trip,
        double currentLat,
        double currentLng,
        double smoothedSpeedKmh,
        DateTimeOffset pingTimeUtc,
        DateTimeOffset tripBroadcastEtaUtc)
    {
        var pendingStops = trip.Orders
            .Where(o => o.Status is not (OrderStatus.Delivered or OrderStatus.Failed))
            .OrderBy(o => o.StopSequence ?? int.MaxValue)
            .ThenBy(o => o.Id)
            .ToList();

        if (pendingStops.Count == 0) return null;

        var totalSpanSeconds = Math.Max(0.0, (tripBroadcastEtaUtc - pingTimeUtc).TotalSeconds);
        var legDistances = new List<double>(pendingStops.Count);
        double cumulativeMeters = 0.0;
        double prevLat = currentLat;
        double prevLng = currentLng;

        foreach (var stop in pendingStops)
        {
            var legMeters = Math.Max(10.0, HaversineMeters(prevLat, prevLng, stop.DeliveryLat, stop.DeliveryLng) * 1.25);
            cumulativeMeters += legMeters;
            legDistances.Add(cumulativeMeters);
            prevLat = stop.DeliveryLat;
            prevLng = stop.DeliveryLng;
        }

        NextStopEtaDto? firstStop = null;

        for (int i = 0; i < pendingStops.Count; i++)
        {
            var stop = pendingStops[i];
            // Điểm dừng cuối cùng (hoặc khi chỉ có 1 điểm) dùng ĐÚNG tripBroadcastEtaUtc để Map & Lịch biểu khớp 100%!
            var etaAtStop = i == pendingStops.Count - 1
                ? tripBroadcastEtaUtc
                : pingTimeUtc.AddSeconds(Math.Ceiling(totalSpanSeconds * (legDistances[i] / Math.Max(1.0, cumulativeMeters))));

            stop.EstimatedArrivalAtStopUtc = etaAtStop;

            if (i == 0)
            {
                firstStop = new NextStopEtaDto
                {
                    OrderId = stop.Id,
                    OrderCode = stop.OrderCode,
                    StopSequence = stop.StopSequence,
                    CustomerName = stop.CustomerName,
                    DeliveryAddress = stop.DeliveryAddress,
                    DeliveryLat = stop.DeliveryLat,
                    DeliveryLng = stop.DeliveryLng,
                    RemainingDistanceMeters = Math.Round(legDistances[0], 1),
                    EstimatedArrivalUtc = etaAtStop
                };
            }
        }

        return firstStop;
    }

    private static PolylineProjectionResult ComputeRemainingAlongPolyline(
        double lat,
        double lng,
        IReadOnlyList<RoutePointDto> polyline,
        double smoothedSpeedKmh,
        double baseSpeedKmh,
        bool isPeakHour,
        double peakSpeedMultiplier,
        IReadOnlyList<CongestionZone> activeZones)
    {
        if (polyline.Count < 2)
        {
            return new PolylineProjectionResult(0, 0, 0, null, null, null, null, null);
        }

        // Tìm đoạn thẳng [i, i+1] gần vị trí GPS nhất bằng phép chiếu vuông góc
        int bestSegIdx = 0;
        double bestT = 0.0;
        double bestDistM = double.MaxValue;

        for (int i = 0; i < polyline.Count - 1; i++)
        {
            var (distM, t) = ProjectPointToSegment(
                lat, lng,
                polyline[i].Lat, polyline[i].Lng,
                polyline[i + 1].Lat, polyline[i + 1].Lng);

            if (distM < bestDistM)
            {
                bestDistM = distM;
                bestSegIdx = i;
                bestT = t;
            }
        }

        // Kiểm tra xe hiện tại có đang nằm trong vùng nghẽn nào không
        string? currentZoneName = null;
        foreach (var zone in activeZones)
        {
            if (HaversineMeters(lat, lng, zone.Latitude, zone.Longitude) <= zone.RadiusMeters)
            {
                currentZoneName = zone.Name;
                break;
            }
        }

        double remainingDistM = 0.0;
        double remainingSecs = 0.0;
        string? primaryZoneAhead = null;
        CongestionSeverity? worstSeverity = null;

        // Ngưỡng chân trời (1.5 km gần nhất): dùng 100% tốc độ EMA hiện tại;
        // Đoạn xa > 1.5 km: hòa trộn 35% EMA + 65% tốc độ cơ bản xe tải đô thị VN
        const double nearHorizonMeters = 1500.0;
        var farBlendedSpeedKmh = Math.Max(MinSpeedFloorKmh, (0.35 * smoothedSpeedKmh) + (0.65 * baseSpeedKmh));

        var peakExpectedSpeedKmh = isPeakHour
            ? Math.Max(MinSpeedFloorKmh, baseSpeedKmh * peakSpeedMultiplier)
            : double.MaxValue;

        var hasRoadMetadata = polyline.Any(p => p.IsMajorRoad || !string.IsNullOrWhiteSpace(p.RoadName));

        for (int i = bestSegIdx; i < polyline.Count - 1; i++)
        {
            var p1 = polyline[i];
            var p2 = polyline[i + 1];
            var fullSegLenM = HaversineMeters(p1.Lat, p1.Lng, p2.Lat, p2.Lng);

            double segLenM;
            double midLat;
            double midLng;

            if (i == bestSegIdx)
            {
                segLenM = (1.0 - bestT) * fullSegLenM;
                var projLat = p1.Lat + (p2.Lat - p1.Lat) * bestT;
                var projLng = p1.Lng + (p2.Lng - p1.Lng) * bestT;
                midLat = (projLat + p2.Lat) * 0.5;
                midLng = (projLng + p2.Lng) * 0.5;
            }
            else
            {
                segLenM = fullSegLenM;
                midLat = (p1.Lat + p2.Lat) * 0.5;
                midLng = (p1.Lng + p2.Lng) * 0.5;
            }

            if (segLenM < 0.1) continue;

            // Tốc độ hiệu dụng cho từng đoạn: đoạn gần dùng tốc độ EMA hiện tại, đoạn xa hòa trộn với tốc độ tuyến cơ bản.
            // Mật độ đông giờ cao điểm CHỈ áp dụng cho các đoạn ĐƯỜNG CHÍNH (Major Road), không áp lên hẻm/đường nhánh.
            var segIsMajor = !hasRoadMetadata || p1.IsMajorRoad || p2.IsMajorRoad;
            double baseSegSpeedKmh = remainingDistM < nearHorizonMeters
                ? smoothedSpeedKmh
                : farBlendedSpeedKmh;
            double segSpeedKmh = (isPeakHour && segIsMajor)
                ? Math.Min(baseSegSpeedKmh, peakExpectedSpeedKmh)
                : baseSegSpeedKmh;

            CongestionZone? matchedZone = null;
            foreach (var zone in activeZones)
            {
                if (HaversineMeters(midLat, midLng, zone.Latitude, zone.Longitude) <= zone.RadiusMeters)
                {
                    if (matchedZone is null || zone.Severity > matchedZone.Severity)
                    {
                        matchedZone = zone;
                    }
                }
            }

            if (matchedZone is not null)
            {
                primaryZoneAhead ??= matchedZone.Name;
                if (worstSeverity is null || matchedZone.Severity > worstSeverity.Value)
                {
                    worstSeverity = matchedZone.Severity;
                }

                segSpeedKmh = Math.Min(segSpeedKmh, Math.Max(MinSpeedFloorKmh, matchedZone.CongestionSpeedKmh));
            }

            segSpeedKmh = Math.Max(MinSpeedFloorKmh, segSpeedKmh);
            remainingDistM += segLenM;
            remainingSecs += segLenM / ((segSpeedKmh * 1000.0) / 3600.0);
        }

        var snappedLat = polyline[bestSegIdx].Lat + (polyline[bestSegIdx + 1].Lat - polyline[bestSegIdx].Lat) * bestT;
        var snappedLng = polyline[bestSegIdx].Lng + (polyline[bestSegIdx + 1].Lng - polyline[bestSegIdx].Lng) * bestT;

        return new PolylineProjectionResult(
            RemainingDistanceMeters: remainingDistM,
            RemainingDurationSeconds: remainingSecs,
            DistanceFromRouteMeters: bestDistM,
            CurrentZoneName: currentZoneName,
            PrimaryZoneAhead: primaryZoneAhead,
            WorstAheadSeverity: worstSeverity,
            SnappedLat: snappedLat,
            SnappedLng: snappedLng);
    }

    private static string DetermineTrafficLevel(
        double smoothedSpeedKmh,
        CongestionSeverity? worstAheadSeverity,
        bool isPeakHour,
        int delayMinutes)
    {
        if (worstAheadSeverity == CongestionSeverity.Heavy || smoothedSpeedKmh <= 10.0 || delayMinutes >= 6)
        {
            return "RED";
        }

        if (worstAheadSeverity == CongestionSeverity.Moderate || isPeakHour || smoothedSpeedKmh <= 18.0 || delayMinutes >= 2)
        {
            return "ORANGE";
        }

        return "GREEN";
    }

    private static string? BuildTrafficAdvisory(
        bool wasRerouted,
        int delayMinutes,
        double smoothedSpeedKmh,
        bool isPeakHour,
        string? primaryZoneAhead)
    {
        if (wasRerouted)
        {
            return delayMinutes >= 2
                ? $"Xe đã đổi lộ trình mới, đường hơi đông (+{delayMinutes} phút)"
                : "Xe đã chuyển sang lộ trình mới, đã cập nhật thời gian dự kiến";
        }

        if (!string.IsNullOrWhiteSpace(primaryZoneAhead))
        {
            return delayMinutes >= 1
                ? $"Đường qua {primaryZoneAhead} đang đông, +{delayMinutes} phút"
                : $"Phía trước có ùn tắc tại {primaryZoneAhead}";
        }

        if (delayMinutes >= 2)
        {
            return isPeakHour
                ? $"Đường giờ cao điểm hơi đông, +{delayMinutes} phút"
                : $"Đường phía trước hơi đông, +{delayMinutes} phút";
        }

        if (smoothedSpeedKmh <= 10.0)
        {
            return "Xe đang di chuyển chậm do mật độ giao thông cao";
        }

        return null;
    }

    private static (double DistanceMeters, double T) ProjectPointToSegment(
        double pLat, double pLng,
        double aLat, double aLng,
        double bLat, double bLng)
    {
        var refLatRad = ((aLat + bLat) * 0.5) * Math.PI / 180.0;
        var metersPerDegLat = 111_132.0;
        var metersPerDegLng = 111_320.0 * Math.Cos(refLatRad);

        var px = (pLng - aLng) * metersPerDegLng;
        var py = (pLat - aLat) * metersPerDegLat;
        var bx = (bLng - aLng) * metersPerDegLng;
        var by = (bLat - aLat) * metersPerDegLat;

        var segLenSq = bx * bx + by * by;
        if (segLenSq < 1e-6)
        {
            return (Math.Sqrt(px * px + py * py), 0.0);
        }

        var t = Math.Clamp((px * bx + py * by) / segLenSq, 0.0, 1.0);
        var dx = px - (t * bx);
        var dy = py - (t * by);
        return (Math.Sqrt(dx * dx + dy * dy), t);
    }

    private static double HaversineMeters(double lat1, double lon1, double lat2, double lon2)
    {
        static double ToRad(double deg) => deg * Math.PI / 180.0;
        var dLat = ToRad(lat2 - lat1);
        var dLon = ToRad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(ToRad(lat1)) * Math.Cos(ToRad(lat2)) *
                Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return EarthRadiusMeters * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    private sealed record PolylineProjectionResult(
        double RemainingDistanceMeters,
        double RemainingDurationSeconds,
        double DistanceFromRouteMeters,
        string? CurrentZoneName,
        string? PrimaryZoneAhead,
        CongestionSeverity? WorstAheadSeverity,
        double? SnappedLat,
        double? SnappedLng);
}
