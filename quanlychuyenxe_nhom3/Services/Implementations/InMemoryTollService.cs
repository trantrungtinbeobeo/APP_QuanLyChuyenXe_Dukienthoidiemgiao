using quanlychuyenxe_nhom3.Data;
using quanlychuyenxe_nhom3.DTOs.Common;
using quanlychuyenxe_nhom3.DTOs.Tolls;
using quanlychuyenxe_nhom3.Models.Entities;
using quanlychuyenxe_nhom3.Models.Enums;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Services.Implementations;

public class InMemoryTollService(InMemoryFleetStore store) : ITollService
{
    private const double EarthRadiusMeters = 6_371_000.0;
    private static readonly TimeSpan DuplicatePassCooldown = TimeSpan.FromMinutes(15);

    public IReadOnlyList<TollStationResponse> GetAllStations()
    {
        lock (store.SyncRoot)
        {
            return store.TollStations
                .OrderBy(s => s.Id)
                .Select(s => new TollStationResponse
                {
                    Id = s.Id,
                    Name = s.Name,
                    RouteName = s.RouteName,
                    Latitude = s.Latitude,
                    Longitude = s.Longitude,
                    GeofenceRadiusMeters = s.GeofenceRadiusMeters,
                    IsActive = s.IsActive,
                    FeeRates = store.TollFeeRates
                        .Where(r => r.TollStationId == s.Id)
                        .OrderBy(r => r.BotVehicleGroup)
                        .Select(r => new TollFeeRateResponse
                        {
                            BotVehicleGroup = r.BotVehicleGroup,
                            FeeAmountVnd = r.FeeAmountVnd
                        })
                        .ToList()
                })
                .ToList();
        }
    }

    public IReadOnlyList<TollRecordResponse> GetRecords(int? tripId = null, int? vehicleId = null)
    {
        lock (store.SyncRoot)
        {
            var query = store.TollRecords.AsEnumerable();
            if (tripId.HasValue)
            {
                query = query.Where(r => r.TripId == tripId.Value);
            }

            if (vehicleId.HasValue)
            {
                query = query.Where(r => r.VehicleId == vehicleId.Value);
            }

            return query
                .OrderByDescending(r => r.PassedAt)
                .Select(MapRecord)
                .ToList();
        }
    }

    public ServiceResult<TollRecordResponse> RecordTollPass(RecordTollPassRequest request)
    {
        lock (store.SyncRoot)
        {
            var eventId = request.ClientEventId ?? Guid.NewGuid();
            var existingByEvent = store.TollRecords.FirstOrDefault(r => r.ClientEventId == eventId);
            if (existingByEvent is not null)
            {
                return ServiceResult<TollRecordResponse>.Ok(
                    MapRecord(existingByEvent),
                    "Sự kiện qua trạm đã được ghi nhận trước đó (idempotent).");
            }

            var trip = store.Trips.FirstOrDefault(t => t.Id == request.TripId);
            if (trip is null)
            {
                return ServiceResult<TollRecordResponse>.NotFound($"Không tìm thấy chuyến đi có mã {request.TripId}.");
            }

            var assignment = store.TripAssignments.FirstOrDefault(a => a.TripId == trip.Id && a.IsActive);
            if (assignment is null)
            {
                return ServiceResult<TollRecordResponse>.ValidationError(
                    $"Chuyến '{trip.TripCode}' chưa có xe được phân công nên không xác định được nhóm tải trọng BOT.");
            }

            var vehicle = store.Vehicles.FirstOrDefault(v => v.Id == assignment.VehicleId);
            if (vehicle is null)
            {
                return ServiceResult<TollRecordResponse>.NotFound($"Không tìm thấy xe có mã {assignment.VehicleId}.");
            }

            var station = store.TollStations.FirstOrDefault(s => s.Id == request.TollStationId && s.IsActive);
            if (station is null)
            {
                return ServiceResult<TollRecordResponse>.NotFound($"Không tìm thấy trạm thu phí BOT có mã {request.TollStationId}.");
            }

            var passedAt = request.PassedAt ?? DateTimeOffset.UtcNow;

            var recentDuplicate = store.TollRecords.FirstOrDefault(r =>
                r.TripId == trip.Id &&
                r.TollStationId == station.Id &&
                Math.Abs((r.PassedAt - passedAt).TotalMinutes) <= DuplicatePassCooldown.TotalMinutes);

            if (recentDuplicate is not null)
            {
                return ServiceResult<TollRecordResponse>.Ok(
                    MapRecord(recentDuplicate),
                    $"Chuyến '{trip.TripCode}' vừa ghi nhận qua '{station.Name}' trong vòng 15 phút (tránh tính phí trùng).");
            }

            var feeAmount = store.TollFeeRates
                .Where(f => f.TollStationId == station.Id && f.BotVehicleGroup == vehicle.BotVehicleGroup)
                .OrderByDescending(f => f.EffectiveFrom)
                .FirstOrDefault()?.FeeAmountVnd ?? 0m;

            var record = new TollRecord
            {
                Id = store.NextTollRecordId(),
                TripId = trip.Id,
                VehicleId = vehicle.Id,
                TollStationId = station.Id,
                PassedAt = passedAt,
                FeeAmountVnd = feeAmount,
                DetectionMethod = request.DetectionMethod,
                ClientEventId = eventId
            };

            store.TollRecords.Add(record);
            return ServiceResult<TollRecordResponse>.Ok(
                MapRecord(record),
                $"Đã ghi nhận xe '{vehicle.LicensePlate}' ({vehicle.BotVehicleGroup}) qua '{station.Name}', mức phí {feeAmount:N0} VND.");
        }
    }

    public ServiceResult<TollRecordResponse?> CheckGeofenceAndRecord(CheckGeofenceTollRequest request)
    {
        lock (store.SyncRoot)
        {
            var matchedStation = store.TollStations
                .Where(s => s.IsActive)
                .Select(s => new
                {
                    Station = s,
                    DistanceMeters = CalculateHaversineMeters(request.Latitude, request.Longitude, s.Latitude, s.Longitude)
                })
                .Where(x => x.DistanceMeters <= x.Station.GeofenceRadiusMeters)
                .OrderBy(x => x.DistanceMeters)
                .FirstOrDefault();

            if (matchedStation is null)
            {
                return ServiceResult<TollRecordResponse?>.Ok(
                    null,
                    "Tọa độ hiện tại chưa nằm trong vùng bán kính geofence của trạm BOT nào.");
            }

            var recorded = RecordTollPass(new RecordTollPassRequest
            {
                TripId = request.TripId,
                TollStationId = matchedStation.Station.Id,
                PassedAt = request.RecordedAt ?? DateTimeOffset.UtcNow,
                DetectionMethod = TollDetectionMethod.GeofenceAuto,
                ClientEventId = request.ClientEventId
            });

            if (!recorded.IsSuccess)
            {
                return recorded.ErrorType switch
                {
                    ServiceErrorType.NotFound => ServiceResult<TollRecordResponse?>.NotFound(recorded.Message),
                    ServiceErrorType.Conflict => ServiceResult<TollRecordResponse?>.Conflict(recorded.Message),
                    _ => ServiceResult<TollRecordResponse?>.ValidationError(recorded.Message)
                };
            }

            return ServiceResult<TollRecordResponse?>.Ok(
                recorded.Data,
                $"Phát hiện tự động qua geofence '{matchedStation.Station.Name}' (cách tâm trạm {matchedStation.DistanceMeters:0.0}m). {recorded.Message}");
        }
    }

    public TollSummaryReportResponse GetSummaryReport(int? year = null, int? month = null)
    {
        lock (store.SyncRoot)
        {
            var vnOffset = TimeSpan.FromHours(7);
            var query = store.TollRecords.AsEnumerable();

            if (year.HasValue)
            {
                query = query.Where(r => r.PassedAt.ToOffset(vnOffset).Year == year.Value);
            }

            if (month.HasValue)
            {
                query = query.Where(r => r.PassedAt.ToOffset(vnOffset).Month == month.Value);
            }

            var filtered = query.ToList();

            var byVehicle = filtered
                .GroupBy(r => r.VehicleId)
                .Select(g =>
                {
                    var vehicle = store.Vehicles.FirstOrDefault(v => v.Id == g.Key);
                    return new TollSummaryItem
                    {
                        ReferenceId = g.Key,
                        Label = vehicle?.LicensePlate ?? $"Vehicle #{g.Key}",
                        PassCount = g.Count(),
                        TotalFeeVnd = g.Sum(x => x.FeeAmountVnd)
                    };
                })
                .OrderByDescending(x => x.TotalFeeVnd)
                .ToList();

            var byTrip = filtered
                .GroupBy(r => r.TripId)
                .Select(g =>
                {
                    var trip = store.Trips.FirstOrDefault(t => t.Id == g.Key);
                    return new TollSummaryItem
                    {
                        ReferenceId = g.Key,
                        Label = trip?.TripCode ?? $"Trip #{g.Key}",
                        PassCount = g.Count(),
                        TotalFeeVnd = g.Sum(x => x.FeeAmountVnd)
                    };
                })
                .OrderByDescending(x => x.TotalFeeVnd)
                .ToList();

            return new TollSummaryReportResponse
            {
                Year = year,
                Month = month,
                TotalPassCount = filtered.Count,
                GrandTotalFeeVnd = filtered.Sum(x => x.FeeAmountVnd),
                ByVehicle = byVehicle,
                ByTrip = byTrip
            };
        }
    }

    private TollRecordResponse MapRecord(TollRecord r)
    {
        var trip = store.Trips.FirstOrDefault(t => t.Id == r.TripId);
        var vehicle = store.Vehicles.FirstOrDefault(v => v.Id == r.VehicleId);
        var station = store.TollStations.FirstOrDefault(s => s.Id == r.TollStationId);

        return new TollRecordResponse
        {
            Id = r.Id,
            TripId = r.TripId,
            TripCode = trip?.TripCode ?? $"Trip #{r.TripId}",
            VehicleId = r.VehicleId,
            LicensePlate = vehicle?.LicensePlate ?? $"Vehicle #{r.VehicleId}",
            TollStationId = r.TollStationId,
            TollStationName = station?.Name ?? $"Station #{r.TollStationId}",
            PassedAt = r.PassedAt,
            FeeAmountVnd = r.FeeAmountVnd,
            DetectionMethod = r.DetectionMethod,
            ClientEventId = r.ClientEventId
        };
    }

    private static double CalculateHaversineMeters(double lat1, double lon1, double lat2, double lon2)
    {
        static double ToRad(double deg) => deg * Math.PI / 180.0;

        var dLat = ToRad(lat2 - lat1);
        var dLon = ToRad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(ToRad(lat1)) * Math.Cos(ToRad(lat2)) *
                Math.Sin(dLon / 2) * Math.Sin(dLon / 2);

        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return EarthRadiusMeters * c;
    }
}
