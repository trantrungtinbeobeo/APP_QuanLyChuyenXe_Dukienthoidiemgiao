using Microsoft.EntityFrameworkCore;
using quanlychuyenxe_nhom3.Data;
using quanlychuyenxe_nhom3.DTOs.Common;
using quanlychuyenxe_nhom3.DTOs.Trips;
using quanlychuyenxe_nhom3.Models.Entities;

namespace quanlychuyenxe_nhom3.Services;

public class PostgresTripGpsService(AppDbContext db) : ITripGpsService
{
    private const int MaxBatchSize = 200;
    private const double EarthRadiusKm = 6371.0;
    private const double MinSpeedThresholdKmh = 10.0;
    private const double FallbackFloorSpeedKmh = 25.0;

    private static readonly HashSet<string> AllowedSignalStates = new(StringComparer.Ordinal)
    {
        "OK",
        "SIGNAL_LOST_TUNNEL"
    };

    public async Task<ServiceResult<GpsBatchSyncResponseDto>> SyncBatchAsync(
        int tripId,
        GpsBatchSyncRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var tripExists = await db.Trips
            .AsNoTracking()
            .AnyAsync(t => t.Id == tripId, cancellationToken);

        if (!tripExists)
        {
            return ServiceResult<GpsBatchSyncResponseDto>.NotFound(
                $"Không tìm thấy chuyến xe có mã {tripId} trong PostgreSQL.");
        }

        if (request.Logs is null || request.Logs.Count == 0)
        {
            return ServiceResult<GpsBatchSyncResponseDto>.ValidationError(
                "Danh sách tọa độ GPS (logs) không được để trống.");
        }

        if (request.Logs.Count > MaxBatchSize)
        {
            return ServiceResult<GpsBatchSyncResponseDto>.ValidationError(
                $"Mỗi lần đồng bộ chỉ chấp nhận tối đa {MaxBatchSize} điểm GPS (hiện gửi {request.Logs.Count} điểm).");
        }

        // Validate toàn bộ điểm trong lô trước khi ghi DB và khử trùng ClientLogId trong chính request
        var uniqueItemsByClientId = new Dictionary<string, GpsLogItemDto>(StringComparer.Ordinal);
        var orderedUniqueIds = new List<string>(request.Logs.Count);

        for (int i = 0; i < request.Logs.Count; i++)
        {
            var item = request.Logs[i];
            if (item is null)
            {
                return ServiceResult<GpsBatchSyncResponseDto>.ValidationError(
                    $"Phần tử logs[{i}] không hợp lệ (null).");
            }

            var clientLogId = item.ClientLogId?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(clientLogId) || clientLogId.Length > 64)
            {
                return ServiceResult<GpsBatchSyncResponseDto>.ValidationError(
                    $"logs[{i}].clientLogId không được để trống và tối đa 64 ký tự.");
            }

            if (double.IsNaN(item.Latitude) || double.IsInfinity(item.Latitude) || item.Latitude < -90.0 || item.Latitude > 90.0)
            {
                return ServiceResult<GpsBatchSyncResponseDto>.ValidationError(
                    $"logs[{i}].latitude phải nằm trong khoảng [-90, 90].");
            }

            if (double.IsNaN(item.Longitude) || double.IsInfinity(item.Longitude) || item.Longitude < -180.0 || item.Longitude > 180.0)
            {
                return ServiceResult<GpsBatchSyncResponseDto>.ValidationError(
                    $"logs[{i}].longitude phải nằm trong khoảng [-180, 180].");
            }

            if (double.IsNaN(item.SpeedKmh) || double.IsInfinity(item.SpeedKmh) || item.SpeedKmh < 0.0)
            {
                return ServiceResult<GpsBatchSyncResponseDto>.ValidationError(
                    $"logs[{i}].speedKmh phải lớn hơn hoặc bằng 0.");
            }

            if (double.IsNaN(item.AccuracyM) || double.IsInfinity(item.AccuracyM) || item.AccuracyM < 0.0)
            {
                return ServiceResult<GpsBatchSyncResponseDto>.ValidationError(
                    $"logs[{i}].accuracyM phải lớn hơn hoặc bằng 0.");
            }

            var signalState = string.IsNullOrWhiteSpace(item.SignalState) ? "OK" : item.SignalState.Trim();
            if (!AllowedSignalStates.Contains(signalState))
            {
                return ServiceResult<GpsBatchSyncResponseDto>.ValidationError(
                    $"logs[{i}].signalState chỉ chấp nhận 'OK' hoặc 'SIGNAL_LOST_TUNNEL' (giá trị nhận được: '{item.SignalState}').");
            }

            if (item.RecordedAtUtc == default)
            {
                return ServiceResult<GpsBatchSyncResponseDto>.ValidationError(
                    $"logs[{i}].recordedAtUtc không hợp lệ.");
            }

            if (!uniqueItemsByClientId.ContainsKey(clientLogId))
            {
                uniqueItemsByClientId[clientLogId] = new GpsLogItemDto
                {
                    ClientLogId = clientLogId,
                    Latitude = item.Latitude,
                    Longitude = item.Longitude,
                    SpeedKmh = item.SpeedKmh,
                    AccuracyM = item.AccuracyM,
                    IsOfflineLog = item.IsOfflineLog,
                    SignalState = signalState,
                    RecordedAtUtc = NormalizeToUtc(item.RecordedAtUtc)
                };
                orderedUniqueIds.Add(clientLogId);
            }
        }

        // Kiểm tra các ClientLogId đã tồn tại trong PostgreSQL để đảm bảo idempotent 100%
        var existingClientLogIds = await db.TripGpsLogs
            .AsNoTracking()
            .Where(x => orderedUniqueIds.Contains(x.ClientLogId))
            .Select(x => x.ClientLogId)
            .ToListAsync(cancellationToken);

        var existingSet = new HashSet<string>(existingClientLogIds, StringComparer.Ordinal);
        var syncedAtUtc = DateTime.UtcNow;

        var newEntities = new List<TripGpsLog>();
        foreach (var id in orderedUniqueIds)
        {
            if (existingSet.Contains(id))
            {
                continue;
            }

            var dto = uniqueItemsByClientId[id];
            newEntities.Add(new TripGpsLog
            {
                ClientLogId = dto.ClientLogId,
                TripId = tripId,
                Latitude = dto.Latitude,
                Longitude = dto.Longitude,
                SpeedKmh = dto.SpeedKmh,
                AccuracyM = dto.AccuracyM,
                IsOfflineLog = dto.IsOfflineLog,
                SignalState = dto.SignalState,
                RecordedAtUtc = dto.RecordedAtUtc,
                SyncedAtUtc = syncedAtUtc
            });
        }

        if (newEntities.Count > 0)
        {
            await db.TripGpsLogs.AddRangeAsync(newEntities, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        }

        var response = new GpsBatchSyncResponseDto
        {
            ReceivedCount = request.Logs.Count,
            InsertedCount = newEntities.Count,
            DuplicateSkippedCount = request.Logs.Count - newEntities.Count,
            SyncedClientLogIds = orderedUniqueIds
        };

        return ServiceResult<GpsBatchSyncResponseDto>.Ok(
            response,
            $"Đồng bộ thành công: nhận {response.ReceivedCount}, thêm mới {response.InsertedCount}, bỏ qua trùng {response.DuplicateSkippedCount}.");
    }

    public async Task<ServiceResult<IReadOnlyList<TripGpsLogResponseDto>>> GetTripGpsLogsAsync(
        int tripId,
        CancellationToken cancellationToken = default)
    {
        var tripExists = await db.Trips
            .AsNoTracking()
            .AnyAsync(t => t.Id == tripId, cancellationToken);

        if (!tripExists)
        {
            return ServiceResult<IReadOnlyList<TripGpsLogResponseDto>>.NotFound(
                $"Không tìm thấy chuyến xe có mã {tripId} trong PostgreSQL.");
        }

        var logs = await db.TripGpsLogs
            .AsNoTracking()
            .Where(x => x.TripId == tripId)
            .OrderBy(x => x.RecordedAtUtc)
            .ThenBy(x => x.Id)
            .Select(x => new TripGpsLogResponseDto
            {
                Id = x.Id,
                ClientLogId = x.ClientLogId,
                TripId = x.TripId,
                Latitude = x.Latitude,
                Longitude = x.Longitude,
                SpeedKmh = x.SpeedKmh,
                AccuracyM = x.AccuracyM,
                IsOfflineLog = x.IsOfflineLog,
                SignalState = x.SignalState,
                RecordedAtUtc = x.RecordedAtUtc,
                SyncedAtUtc = x.SyncedAtUtc
            })
            .ToListAsync(cancellationToken);

        return ServiceResult<IReadOnlyList<TripGpsLogResponseDto>>.Ok(logs);
    }

    public async Task<ServiceResult<TripRoutePlanResponseDto>> GetRoutePlanAsync(
        int tripId,
        CancellationToken cancellationToken = default)
    {
        var trip = await db.Trips
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == tripId, cancellationToken);

        if (trip is null)
        {
            return ServiceResult<TripRoutePlanResponseDto>.NotFound(
                $"Không tìm thấy chuyến xe có mã {tripId} trong PostgreSQL.");
        }

        var (driverName, vehiclePlate) = await GetAssignedDriverAndVehicleAsync(trip.Id, cancellationToken);
        var polylinePoints = HcmcRoutePolylines.GetPolylineForTrip(trip);

        var plan = new TripRoutePlanResponseDto
        {
            TripId = trip.Id,
            OriginLat = trip.OriginLat,
            OriginLng = trip.OriginLng,
            DestLat = trip.DestinationLat,
            DestLng = trip.DestinationLng,
            EstimatedDistanceKm = trip.PlannedDistanceKm,
            PolylinePoints = polylinePoints,
            TripCode = trip.TripCode,
            OriginName = trip.OriginAddress,
            DestName = trip.DestinationAddress,
            DriverName = driverName,
            VehiclePlate = vehiclePlate,
            Status = trip.Status.ToString(),
            EstimatedDurationMinutes = trip.EstimatedDurationMinutes
        };

        return ServiceResult<TripRoutePlanResponseDto>.Ok(plan);
    }

    public async Task<ServiceResult<TripTrackingSummaryResponseDto>> GetTrackingSummaryAsync(
        int tripId,
        CancellationToken cancellationToken = default)
    {
        var trip = await db.Trips
            .AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == tripId, cancellationToken);

        if (trip is null)
        {
            return ServiceResult<TripTrackingSummaryResponseDto>.NotFound(
                $"Không tìm thấy chuyến xe có mã {tripId} trong PostgreSQL.");
        }

        var (driverName, vehiclePlate) = await GetAssignedDriverAndVehicleAsync(trip.Id, cancellationToken);
        var polylinePoints = HcmcRoutePolylines.GetPolylineForTrip(trip);

        var logs = await db.TripGpsLogs
            .AsNoTracking()
            .Where(x => x.TripId == tripId)
            .OrderBy(x => x.RecordedAtUtc)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);

        var totalPoints = logs.Count;
        var offlinePoints = logs.Count(x => x.IsOfflineLog);
        var tunnelCount = logs.Count(x => x.SignalState == "SIGNAL_LOST_TUNNEL");

        var latest = logs.LastOrDefault();
        var trackingStatus = latest switch
        {
            null => "ONLINE",
            { SignalState: "SIGNAL_LOST_TUNNEL" } => "TUNNEL_WARNING",
            { IsOfflineLog: true } => "OFFLINE_SYNCED",
            _ => "ONLINE"
        };

        // Quãng đường đã đi (Haversine cộng dồn theo chuỗi trip_gps_logs)
        double traveledKm = 0.0;
        for (int i = 1; i < logs.Count; i++)
        {
            traveledKm += HaversineKm(
                logs[i - 1].Latitude, logs[i - 1].Longitude,
                logs[i].Latitude, logs[i].Longitude);
        }

        double plannedKm = (double)trip.PlannedDistanceKm;
        double remainingKm;
        if (latest is null)
        {
            remainingKm = plannedKm;
        }
        else
        {
            // Ưu tiên tính quãng đường còn lại dọc theo tuyến đường thật tới điểm đích
            remainingKm = EstimateRemainingAlongRouteKm(latest.Latitude, latest.Longitude, polylinePoints);
        }

        traveledKm = Math.Round(traveledKm, 2, MidpointRounding.AwayFromZero);
        remainingKm = Math.Round(Math.Max(0.0, remainingKm), 2, MidpointRounding.AwayFromZero);

        double completionPercent = 0.0;
        if (latest is not null)
        {
            var denom = traveledKm + remainingKm;
            completionPercent = denom > 0.001
                ? Math.Round(Math.Clamp((traveledKm / denom) * 100.0, 0.0, 100.0), 1, MidpointRounding.AwayFromZero)
                : 100.0;
        }

        var currentSpeed = latest is not null ? Math.Round(latest.SpeedKmh, 1, MidpointRounding.AwayFromZero) : 0.0;
        var avgSpeed = logs.Count > 0
            ? Math.Round(logs.Average(x => x.SpeedKmh), 1, MidpointRounding.AwayFromZero)
            : 0.0;

        // Vận tốc tính ETA thực tế: nếu vận tốc TB < 10 km/h (dừng/kẹt xe/chưa có log) -> dùng vận tốc sàn 25 km/h
        var effectiveSpeed = avgSpeed < MinSpeedThresholdKmh ? FallbackFloorSpeedKmh : avgSpeed;
        var estimatedRemainingMinutes = remainingKm <= 0.05
            ? 0
            : (int)Math.Ceiling((remainingKm / effectiveSpeed) * 60.0);

        var estimatedArrivalUtc = DateTime.UtcNow.AddMinutes(estimatedRemainingMinutes);

        var summary = new TripTrackingSummaryResponseDto
        {
            TripId = trip.Id,
            TripCode = trip.TripCode,
            OriginName = trip.OriginAddress,
            DestName = trip.DestinationAddress,
            DriverName = driverName,
            VehiclePlate = vehiclePlate,
            TripStatus = trip.Status.ToString(),
            TrackingStatus = trackingStatus,
            TotalGpsPoints = totalPoints,
            OfflineGpsPoints = offlinePoints,
            TunnelWarningCount = tunnelCount,
            LatestLatitude = latest?.Latitude,
            LatestLongitude = latest?.Longitude,
            LatestRecordedAtUtc = latest?.RecordedAtUtc,
            LatestSignalState = latest?.SignalState,
            CurrentSpeedKmh = currentSpeed,
            AverageSpeedKmh = avgSpeed,
            EffectiveSpeedForEtaKmh = Math.Round(effectiveSpeed, 1, MidpointRounding.AwayFromZero),
            TraveledDistanceKm = traveledKm,
            PlannedDistanceKm = Math.Round(plannedKm, 2, MidpointRounding.AwayFromZero),
            RemainingDistanceKm = remainingKm,
            CompletionPercent = completionPercent,
            EstimatedRemainingMinutes = estimatedRemainingMinutes,
            EstimatedArrivalUtc = estimatedArrivalUtc
        };

        return ServiceResult<TripTrackingSummaryResponseDto>.Ok(summary);
    }

    public async Task<IReadOnlyList<TrackingTripListItemDto>> GetTrackingTripsAsync(
        CancellationToken cancellationToken = default)
    {
        var trips = await db.Trips
            .AsNoTracking()
            .OrderBy(t => t.Id)
            .ToListAsync(cancellationToken);

        if (trips.Count == 0)
        {
            return [];
        }

        var tripIds = trips.Select(t => t.Id).ToList();

        var assignments = await db.TripAssignments
            .AsNoTracking()
            .Where(a => tripIds.Contains(a.TripId) && a.IsActive)
            .ToListAsync(cancellationToken);

        var driverIds = assignments.Select(a => a.DriverId).Distinct().ToList();
        var vehicleIds = assignments.Select(a => a.VehicleId).Distinct().ToList();

        var drivers = await db.Drivers
            .AsNoTracking()
            .Where(d => driverIds.Contains(d.Id))
            .ToDictionaryAsync(d => d.Id, d => d.FullName, cancellationToken);

        var vehicles = await db.Vehicles
            .AsNoTracking()
            .Where(v => vehicleIds.Contains(v.Id))
            .ToDictionaryAsync(v => v.Id, v => v.LicensePlate, cancellationToken);

        var gpsCounts = await db.TripGpsLogs
            .AsNoTracking()
            .Where(g => tripIds.Contains(g.TripId))
            .GroupBy(g => g.TripId)
            .Select(g => new { TripId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TripId, x => x.Count, cancellationToken);

        return trips.Select(t =>
        {
            var assign = assignments.FirstOrDefault(a => a.TripId == t.Id);
            return new TrackingTripListItemDto
            {
                TripId = t.Id,
                TripCode = t.TripCode,
                OriginName = t.OriginAddress,
                DestName = t.DestinationAddress,
                DriverName = assign is not null && drivers.TryGetValue(assign.DriverId, out var dName) ? dName : "Chưa phân công",
                VehiclePlate = assign is not null && vehicles.TryGetValue(assign.VehicleId, out var vPlate) ? vPlate : "Chưa gán xe",
                Status = t.Status.ToString(),
                PlannedDistanceKm = t.PlannedDistanceKm,
                GpsLogCount = gpsCounts.TryGetValue(t.Id, out var cnt) ? cnt : 0,
                PlannedDepartureTime = t.PlannedDepartureTime
            };
        }).ToList();
    }

    private async Task<(string DriverName, string VehiclePlate)> GetAssignedDriverAndVehicleAsync(
        int tripId,
        CancellationToken cancellationToken)
    {
        var assignment = await db.TripAssignments
            .AsNoTracking()
            .Where(a => a.TripId == tripId && a.IsActive)
            .OrderByDescending(a => a.AssignedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (assignment is null)
        {
            return ("Chưa phân công", "Chưa gán xe");
        }

        var driverName = await db.Drivers
            .AsNoTracking()
            .Where(d => d.Id == assignment.DriverId)
            .Select(d => d.FullName)
            .FirstOrDefaultAsync(cancellationToken) ?? "Chưa phân công";

        var vehiclePlate = await db.Vehicles
            .AsNoTracking()
            .Where(v => v.Id == assignment.VehicleId)
            .Select(v => v.LicensePlate)
            .FirstOrDefaultAsync(cancellationToken) ?? "Chưa gán xe";

        return (driverName, vehiclePlate);
    }

    private static double EstimateRemainingAlongRouteKm(
        double currentLat,
        double currentLng,
        List<RoutePointDto> polyline)
    {
        if (polyline.Count == 0)
        {
            return 0.0;
        }

        if (polyline.Count == 1)
        {
            return HaversineKm(currentLat, currentLng, polyline[0].Lat, polyline[0].Lng);
        }

        // Tìm điểm trên polyline gần vị trí hiện tại của xe nhất
        int nearestIdx = 0;
        double minDist = double.MaxValue;
        for (int i = 0; i < polyline.Count; i++)
        {
            var d = HaversineKm(currentLat, currentLng, polyline[i].Lat, polyline[i].Lng);
            if (d < minDist)
            {
                minDist = d;
                nearestIdx = i;
            }
        }

        // Nếu đã ở nút cuối cùng -> trả khoảng cách trực tiếp tới đích
        if (nearestIdx >= polyline.Count - 1)
        {
            var last = polyline[^1];
            return HaversineKm(currentLat, currentLng, last.Lat, last.Lng);
        }

        // Cộng khoảng cách từ vị trí hiện tại tới điểm kế tiếp + phần polyline còn lại tới đích
        double remaining = HaversineKm(currentLat, currentLng, polyline[nearestIdx + 1].Lat, polyline[nearestIdx + 1].Lng);
        for (int i = nearestIdx + 1; i < polyline.Count - 1; i++)
        {
            remaining += HaversineKm(
                polyline[i].Lat, polyline[i].Lng,
                polyline[i + 1].Lat, polyline[i + 1].Lng);
        }

        return remaining;
    }

    private static double HaversineKm(double lat1, double lon1, double lat2, double lon2)
    {
        static double ToRad(double deg) => deg * Math.PI / 180.0;

        var dLat = ToRad(lat2 - lat1);
        var dLon = ToRad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(ToRad(lat1)) * Math.Cos(ToRad(lat2)) *
                Math.Sin(dLon / 2) * Math.Sin(dLon / 2);

        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return EarthRadiusKm * c;
    }

    private static DateTime NormalizeToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}
