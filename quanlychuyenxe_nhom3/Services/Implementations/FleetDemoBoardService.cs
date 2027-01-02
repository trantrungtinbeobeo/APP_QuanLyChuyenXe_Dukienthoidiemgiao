using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using quanlychuyenxe_nhom3.Data;
using quanlychuyenxe_nhom3.DTOs.Common;
using quanlychuyenxe_nhom3.DTOs.Routes;
using quanlychuyenxe_nhom3.DTOs.Simulation;
using quanlychuyenxe_nhom3.DTOs.Tracking;
using quanlychuyenxe_nhom3.DTOs.Trips;
using quanlychuyenxe_nhom3.Hubs;
using quanlychuyenxe_nhom3.Models.Entities;
using quanlychuyenxe_nhom3.Models.Enums;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Services.Implementations;

public class FleetDemoBoardService(
    AppDbContext db,
    IRoutingService routingService,
    ITripService tripService,
    ISimulationService simulationService,
    IHubContext<TrackingHub> hubContext) : IFleetDemoBoardService
{
    public const string DynamicJamZoneCode = "DEMO_AHEAD";
    public const string ReceiveDriverOrdersUpdatedEvent = "ReceiveDriverOrdersUpdated";

    private static readonly IReadOnlyList<BranchOptionDto> FixedBranches =
    [
        new()
        {
            Code = "Q9",
            Name = "Quận 9",
            BranchTitle = "Quán Cà Phê Phin Việt - Chi nhánh Quận 9",
            Address = "188 Lê Văn Việt, P. Hiệp Phú, Quận 9, TP.HCM",
            Lat = 10.8456,
            Lng = 106.7944
        },
        new()
        {
            Code = "Q1",
            Name = "Quận 1",
            BranchTitle = "Quán Cà Phê Phin Việt - Chi nhánh Quận 1",
            Address = "88 Lê Lợi, P. Bến Nghé, Quận 1, TP.HCM",
            Lat = 10.7736,
            Lng = 106.7007
        },
        new()
        {
            Code = "Q12",
            Name = "Quận 12",
            BranchTitle = "Quán Cà Phê Phin Việt - Chi nhánh Quận 12",
            Address = "245 Nguyễn Ảnh Thủ, P. Hiệp Thành, Quận 12, TP.HCM",
            Lat = 10.8671,
            Lng = 106.6413
        }
    ];

    public async Task<FleetBoardSnapshotDto> GetFleetSnapshotAsync(
        double? depotLat,
        double? depotLng,
        CancellationToken cancellationToken = default)
    {
        var baseLat = depotLat ?? DbSeeder.DefaultDepotLat;
        var baseLng = depotLng ?? DbSeeder.DefaultDepotLng;

        var drivers = await db.Drivers
            .AsNoTracking()
            .OrderBy(d => d.Id)
            .Take(4)
            .ToListAsync(cancellationToken);

        var vehicles = await db.Vehicles
            .AsNoTracking()
            .OrderBy(v => v.Id)
            .Take(4)
            .ToListAsync(cancellationToken);

        var driverIds = drivers.Select(d => d.Id).ToList();

        // Lấy các chuyến chưa kết thúc (Scheduled / CheckedIn / InProgress) gắn với 4 tài xế
        var activeAssignments = await db.TripAssignments
            .AsNoTracking()
            .Where(a => a.IsActive && driverIds.Contains(a.DriverId))
            .OrderByDescending(a => a.AssignedAt)
            .ToListAsync(cancellationToken);

        var tripIds = activeAssignments.Select(a => a.TripId).Distinct().ToList();
        var trips = await db.Trips
            .AsNoTracking()
            .Include(t => t.PrimaryDistrict)
            .Include(t => t.Orders)
                .ThenInclude(o => o.District)
            .Where(t => tripIds.Contains(t.Id) && t.Status != TripStatus.Completed && t.Status != TripStatus.Cancelled)
            .ToDictionaryAsync(t => t.Id, cancellationToken);

        var latestLogsByTrip = await db.TripGpsLogs
            .AsNoTracking()
            .Where(g => tripIds.Contains(g.TripId))
            .GroupBy(g => g.TripId)
            .Select(g => g.OrderByDescending(x => x.RecordedAtUtc).ThenByDescending(x => x.Id).First())
            .ToDictionaryAsync(x => x.TripId, cancellationToken);

        var simConfig = await db.SimulationConfigs.AsNoTracking().OrderBy(c => c.Id).FirstOrDefaultAsync(cancellationToken);
        var jamAheadActive = await db.CongestionZones
            .AsNoTracking()
            .AnyAsync(z => z.Code == DynamicJamZoneCode && z.IsActive, cancellationToken);

        var fleet = new List<FleetVehicleSnapshotDto>();

        for (int i = 0; i < drivers.Count; i++)
        {
            var driver = drivers[i];
            var defaultVehicle = i < vehicles.Count ? vehicles[i] : vehicles.FirstOrDefault();

            // Ưu tiên chuyến đang InProgress, sau đó tới Scheduled
            var driverAssigns = activeAssignments.Where(a => a.DriverId == driver.Id).ToList();
            Trip? currentTrip = null;
            TripAssignment? currentAssign = null;

            foreach (var a in driverAssigns)
            {
                if (!trips.TryGetValue(a.TripId, out var t)) continue;
                if (t.Status == TripStatus.InProgress)
                {
                    currentTrip = t;
                    currentAssign = a;
                    break;
                }
                if (currentTrip is null)
                {
                    currentTrip = t;
                    currentAssign = a;
                }
            }

            var assignedVehicle = currentAssign is not null
                ? vehicles.FirstOrDefault(v => v.Id == currentAssign.VehicleId) ?? defaultVehicle
                : defaultVehicle;

            var orders = currentTrip?.Orders
                .Where(o => o.Status != OrderStatus.Failed)
                .OrderBy(o => o.StopSequence ?? int.MaxValue)
                .ThenBy(o => o.Id)
                .ToList() ?? [];

            var pendingCount = orders.Count(o => o.Status != OrderStatus.Delivered);

            // Tạo offset cực nhỏ ~18m quanh Kho cho 4 xe đứng yên để nhìn rõ cả 4 icon xe tại Kho
            var offsetAngle = (i * Math.PI) / 2.0;
            var idleLat = baseLat + Math.Cos(offsetAngle) * 0.00018;
            var idleLng = baseLng + Math.Sin(offsetAngle) * 0.00018;

            string state;
            double curLat = idleLat;
            double curLng = idleLng;
            double curSpeed = 0.0;
            int remainMins = 0;
            DateTimeOffset? etaUtc = null;

            if (currentTrip is not null && currentTrip.Status == TripStatus.InProgress)
            {
                state = "IN_TRANSIT";
                if (latestLogsByTrip.TryGetValue(currentTrip.Id, out var log))
                {
                    curLat = log.Latitude;
                    curLng = log.Longitude;
                    curSpeed = Math.Round(currentTrip.SmoothedSpeedKmh ?? log.SpeedKmh, 1);
                }
                else
                {
                    curLat = currentTrip.OriginLat;
                    curLng = currentTrip.OriginLng;
                    curSpeed = Math.Round(currentTrip.SmoothedSpeedKmh ?? 26.0, 1);
                }

                etaUtc = currentTrip.LastBroadcastEtaUtc ?? currentTrip.EstimatedArrivalTime;
                remainMins = Math.Max(0, (int)Math.Ceiling((etaUtc.Value - DateTimeOffset.UtcNow).TotalMinutes));
            }
            else if (currentTrip is not null && pendingCount > 0)
            {
                state = "READY_AT_DEPOT";
                remainMins = Math.Max(1, currentTrip.EstimatedDurationMinutes);
                etaUtc = DateTimeOffset.UtcNow.AddMinutes(remainMins);
            }
            else
            {
                state = "IDLE_AT_DEPOT";
            }

            fleet.Add(new FleetVehicleSnapshotDto
            {
                DriverId = driver.Id,
                DriverName = driver.FullName,
                DriverPhone = driver.Phone,
                VehicleId = assignedVehicle?.Id,
                VehiclePlate = assignedVehicle?.LicensePlate ?? "Chưa gán xe",
                VehicleType = assignedVehicle?.VehicleType ?? "Xe tải giao hàng",
                ActiveTripId = currentTrip?.Id,
                ActiveTripCode = currentTrip?.TripCode,
                State = state,
                CurrentLat = Math.Round(curLat, 6),
                CurrentLng = Math.Round(curLng, 6),
                CurrentSpeedKmh = curSpeed,
                DestinationBranchName = currentTrip?.PrimaryDistrict?.Name ?? orders.FirstOrDefault()?.District?.Name,
                PendingOrderCount = pendingCount,
                EstimatedArrivalUtc = etaUtc,
                EstimatedRemainingMinutes = remainMins,
                TrafficAdvisoryMessage = currentTrip?.TrafficAdvisoryMessage,
                Orders = orders.Select(MapOrder).ToList()
            });
        }

        return new FleetBoardSnapshotDto
        {
            DepotLat = Math.Round(baseLat, 6),
            DepotLng = Math.Round(baseLng, 6),
            DepotAddress = DbSeeder.DefaultDepotAddress,
            IsPeakHour = simConfig?.IsPeakHour ?? false,
            IsJamAheadActive = jamAheadActive,
            Fleet = fleet,
            Branches = FixedBranches.ToList()
        };
    }

    public async Task<ServiceResult<PreviewDriverRouteResponse>> PreviewDriverRouteAsync(
        int driverId,
        PreviewDriverRouteRequest request,
        CancellationToken cancellationToken = default)
    {
        var driver = await db.Drivers.AsNoTracking().FirstOrDefaultAsync(d => d.Id == driverId, cancellationToken);
        if (driver is null)
        {
            return ServiceResult<PreviewDriverRouteResponse>.NotFound($"Không tìm thấy tài xế mã {driverId}.");
        }

        var activeAssigns = await db.TripAssignments
            .Where(a => a.DriverId == driverId && a.IsActive)
            .OrderByDescending(a => a.AssignedAt)
            .ToListAsync(cancellationToken);

        Trip? trip = null;
        TripAssignment? assign = null;
        foreach (var a in activeAssigns)
        {
            var t = await db.Trips
                .Include(x => x.Orders)
                    .ThenInclude(o => o.District)
                .FirstOrDefaultAsync(x => x.Id == a.TripId && x.Status != TripStatus.Completed && x.Status != TripStatus.Cancelled, cancellationToken);
            if (t is not null)
            {
                trip = t;
                assign = a;
                break;
            }
        }

        var vehiclePlate = "Chưa gán xe";
        if (assign is not null)
        {
            vehiclePlate = await db.Vehicles.AsNoTracking()
                .Where(v => v.Id == assign.VehicleId)
                .Select(v => v.LicensePlate)
                .FirstOrDefaultAsync(cancellationToken) ?? vehiclePlate;
        }

        var waypoints = new List<GeoCoordinate>
        {
            new()
            {
                Lat = request.DepotLat,
                Lng = request.DepotLng,
                Label = string.IsNullOrWhiteSpace(request.DepotAddress) ? DbSeeder.DefaultDepotAddress : request.DepotAddress.Trim()
            }
        };

        string destLabel;
        double destLat;
        double destLng;

        // Nếu người dùng vừa ghim điểm đích mới trên bản đồ -> lưu điểm đích chờ xuất phát (GIỮ trạng thái Scheduled, CHƯA bật InProgress / EMA!)
        if (request.DestLat.HasValue && request.DestLng.HasValue)
        {
            var districts = await db.Districts.ToListAsync(cancellationToken);
            var nearestDistrict = districts
                .OrderBy(d => Math.Pow(d.CenterLat - request.DestLat.Value, 2) + Math.Pow(d.CenterLng - request.DestLng.Value, 2))
                .FirstOrDefault();

            if (nearestDistrict is null)
            {
                nearestDistrict = new District
                {
                    Code = "Q1",
                    Name = "Quận 1",
                    City = "TP. Hồ Chí Minh",
                    DirectionZone = "Center",
                    CenterLat = request.DestLat.Value,
                    CenterLng = request.DestLng.Value
                };
                db.Districts.Add(nearestDistrict);
                await db.SaveChangesAsync(cancellationToken);
            }

            // Không gọi thêm OSRM Nearest (gây chậm 4-6s) vì TomTom/OSRM Routing tự hút điểm lên mặt đường gần nhất ngay trong 1 lượt gọi!
            destLat = Math.Round(request.DestLat.Value, 6);
            destLng = Math.Round(request.DestLng.Value, 6);

            destLabel = string.IsNullOrWhiteSpace(request.DestLabel)
                ? $"Điểm giao tại {nearestDistrict.Name} ({destLat:F4}, {destLng:F4})"
                : request.DestLabel.Trim();

            var nowUtc = DateTimeOffset.UtcNow;

            if (trip is null)
            {
                var allDrivers = await db.Drivers.AsNoTracking().OrderBy(d => d.Id).ToListAsync(cancellationToken);
                var allVehicles = await db.Vehicles.AsNoTracking().OrderBy(v => v.Id).ToListAsync(cancellationToken);
                var idx = Math.Max(0, allDrivers.FindIndex(d => d.Id == driverId));
                var vehicle = idx < allVehicles.Count ? allVehicles[idx] : allVehicles.First();
                vehiclePlate = vehicle.LicensePlate;

                var count = await db.Trips.CountAsync(cancellationToken);
                var tripCode = $"TR-PIN-{count + 1:000}";
                while (await db.Trips.AsNoTracking().AnyAsync(t => t.TripCode == tripCode, cancellationToken))
                {
                    count++;
                    tripCode = $"TR-PIN-{count + 1:000}";
                }

                trip = new Trip
                {
                    TripCode = tripCode,
                    PrimaryDistrictId = nearestDistrict.Id,
                    OriginAddress = request.DepotAddress ?? DbSeeder.DefaultDepotAddress,
                    OriginLat = request.DepotLat,
                    OriginLng = request.DepotLng,
                    DestinationAddress = destLabel,
                    DestinationLat = destLat,
                    DestinationLng = destLng,
                    PlannedDepartureTime = nowUtc,
                    EstimatedArrivalTime = nowUtc.AddMinutes(20),
                    PlannedDistanceKm = 5.0m,
                    EstimatedDurationMinutes = 20,
                    Status = TripStatus.Scheduled,
                    CreatedAt = nowUtc
                };
                db.Trips.Add(trip);
                await db.SaveChangesAsync(cancellationToken);

                db.TripAssignments.Add(new TripAssignment
                {
                    TripId = trip.Id,
                    VehicleId = vehicle.Id,
                    DriverId = driver.Id,
                    ShiftStart = nowUtc,
                    ShiftEnd = nowUtc.AddHours(2),
                    AssignedAt = nowUtc,
                    IsActive = true
                });
                await db.SaveChangesAsync(cancellationToken);
            }

            // Cập nhật đơn chờ giao thành điểm ghim mới (trạng thái vẫn là Assigned - chờ tài xế bấm Xuất phát!)
            var pendingOrders = trip.Orders
                .Where(o => o.Status is not (OrderStatus.Delivered or OrderStatus.Failed))
                .ToList();

            if (pendingOrders.Count > 0)
            {
                var primary = pendingOrders[0];
                primary.CustomerName = $"Chi nhánh Cà phê • {nearestDistrict.Name} (Điểm ghim)";
                primary.DeliveryAddress = destLabel;
                primary.DeliveryLat = destLat;
                primary.DeliveryLng = destLng;
                primary.DistrictId = nearestDistrict.Id;
                primary.StopSequence = 1;
                if (trip.Status != TripStatus.InProgress) primary.Status = OrderStatus.Assigned;
            }
            else
            {
                var ordCount = await db.ShipmentOrders.CountAsync(cancellationToken);
                var orderCode = $"ORD-PIN-{ordCount + 1:000}";
                while (await db.ShipmentOrders.AsNoTracking().AnyAsync(o => o.OrderCode == orderCode, cancellationToken))
                {
                    ordCount++;
                    orderCode = $"ORD-PIN-{ordCount + 1:000}";
                }

                db.ShipmentOrders.Add(new ShipmentOrder
                {
                    OrderCode = orderCode,
                    TripId = trip.Id,
                    StopSequence = 1,
                    DistrictId = nearestDistrict.Id,
                    CustomerName = $"Chi nhánh Cà phê • {nearestDistrict.Name} (Điểm ghim)",
                    CustomerPhone = "0903999888",
                    DeliveryAddress = destLabel,
                    DeliveryLat = destLat,
                    DeliveryLng = destLng,
                    CargoDescription = "25kg hạt cà phê rang xay, 10 thùng sữa tươi, 5 thùng ly giấy",
                    CargoWeightKg = 190m,
                    Status = OrderStatus.Assigned,
                    CreatedAt = nowUtc
                });
            }

            trip.OriginLat = request.DepotLat;
            trip.OriginLng = request.DepotLng;
            trip.OriginAddress = request.DepotAddress ?? DbSeeder.DefaultDepotAddress;
            trip.DestinationAddress = destLabel;
            trip.DestinationLat = destLat;
            trip.DestinationLng = destLng;
            trip.PrimaryDistrictId = nearestDistrict.Id;
            // Xóa cache cũ để tuyến mới tính đúng từ Kho mới -> điểm ghim mới
            trip.CachedPolylineJson = null;
            trip.BaseDistanceMeters = null;
            trip.BaseDurationSeconds = null;
            trip.RouteCachedAtUtc = null;
            routingService.InvalidateTripMemoryCache(trip.Id);
            await db.SaveChangesAsync(cancellationToken);

            waypoints.Add(new GeoCoordinate { Lat = destLat, Lng = destLng, Label = destLabel });
        }
        else
        {
            var pendingOrders = trip?.Orders
                .Where(o => o.Status is not (OrderStatus.Delivered or OrderStatus.Failed))
                .ToList() ?? [];

            if (pendingOrders.Count == 0)
            {
                return ServiceResult<PreviewDriverRouteResponse>.ValidationError(
                    $"Tài xế '{driver.FullName}' hiện chưa có đơn hàng để ước tính lộ trình.");
            }

            var ordered = OrderByNearestFromDepot(request.DepotLat, request.DepotLng, pendingOrders);
            foreach (var stop in ordered)
            {
                waypoints.Add(new GeoCoordinate
                {
                    Lat = stop.DeliveryLat,
                    Lng = stop.DeliveryLng,
                    Label = stop.DeliveryAddress,
                    OrderId = stop.Id,
                    StopSequence = stop.StopSequence
                });
            }

            var last = ordered[^1];
            destLabel = last.CustomerName;
            destLat = last.DeliveryLat;
            destLng = last.DeliveryLng;
        }

        // Gọi Routing API (TomTom Traffic nếu có key, dự phòng OSRM hiệu chỉnh VN) để lấy ước tính & tình trạng đông đúc thực tế
        var route = await routingService.GetRouteAsync(waypoints, forceRefresh: request.ForceRefresh, cancellationToken);
        var effSecs = Math.Max(60, route.EffectiveDurationSeconds);
        var estMins = (int)Math.Ceiling(effSecs / 60.0);
        var delayMins = Math.Max(0, (int)Math.Round(route.DelaySeconds / 60.0));

        if (trip is not null && trip.Status != TripStatus.InProgress)
        {
            trip.PlannedDistanceKm = Math.Round((decimal)(route.TotalDistanceMeters / 1000.0), 2, MidpointRounding.AwayFromZero);
            trip.EstimatedDurationMinutes = estMins;
            await db.SaveChangesAsync(cancellationToken);
        }

        return ServiceResult<PreviewDriverRouteResponse>.Ok(new PreviewDriverRouteResponse
        {
            DriverId = driver.Id,
            DriverName = driver.FullName,
            VehiclePlate = vehiclePlate,
            DestinationLabel = destLabel,
            DestinationLat = Math.Round(destLat, 6),
            DestinationLng = Math.Round(destLng, 6),
            DistanceKm = Math.Round(route.TotalDistanceMeters / 1000.0, 2),
            EstimatedDurationMinutes = estMins,
            TrafficDelayMinutes = delayMins,
            EstimatedArrivalUtc = DateTimeOffset.UtcNow.AddSeconds(effSecs),
            Provider = route.Provider,
            Route = route
        });
    }

    public async Task<ServiceResult<StartDriverTripResponse>> StartDriverTripFromDepotAsync(
        int driverId,
        StartDriverTripRequest request,
        CancellationToken cancellationToken = default)
    {
        var driver = await db.Drivers.FirstOrDefaultAsync(d => d.Id == driverId, cancellationToken);
        if (driver is null)
        {
            return ServiceResult<StartDriverTripResponse>.NotFound($"Không tìm thấy tài xế mã {driverId}.");
        }

        var activeAssigns = await db.TripAssignments
            .Where(a => a.DriverId == driverId && a.IsActive)
            .OrderByDescending(a => a.AssignedAt)
            .ToListAsync(cancellationToken);

        Trip? trip = null;
        TripAssignment? assign = null;
        foreach (var a in activeAssigns)
        {
            var t = await db.Trips
                .Include(x => x.Orders)
                .FirstOrDefaultAsync(x => x.Id == a.TripId && x.Status != TripStatus.Completed && x.Status != TripStatus.Cancelled, cancellationToken);
            if (t is not null)
            {
                trip = t;
                assign = a;
                break;
            }
        }

        if (trip is null || assign is null)
        {
            return ServiceResult<StartDriverTripResponse>.ValidationError(
                $"Tài xế '{driver.FullName}' hiện chưa có đơn nào. Hãy quét ML Kit (hoặc bấm + Thêm đơn) trước khi bắt đầu giao!");
        }

        var nowUtc = DateTimeOffset.UtcNow;

        // 1. Lấy toàn bộ đơn hàng chưa giao của tài xế (do Quản lý kho đẩy vào DB)
        var pendingOrders = trip.Orders
            .Where(o => o.Status is not (OrderStatus.Delivered or OrderStatus.Failed))
            .ToList();

        if (pendingOrders.Count == 0)
        {
            return ServiceResult<StartDriverTripResponse>.ValidationError(
                $"Tài xế '{driver.FullName}' không còn đơn hàng nào chờ giao.");
        }

        // 2. Sắp xếp thứ tự dừng StopSequence theo đường đi ngắn nhất từ vị trí Kho hiện tại (Nearest-Neighbor)
        var orderedStops = OrderByNearestFromDepot(request.DepotLat, request.DepotLng, pendingOrders);
        for (int i = 0; i < orderedStops.Count; i++)
        {
            orderedStops[i].StopSequence = i + 1;
            orderedStops[i].Status = OrderStatus.InTransit;
        }

        var finalStop = orderedStops[^1];

        // 3. Gán điểm xuất phát = Kho hiện tại, điểm đích = đúng địa chỉ giao trên đơn hàng của tài xế
        trip.OriginLat = request.DepotLat;
        trip.OriginLng = request.DepotLng;
        trip.OriginAddress = string.IsNullOrWhiteSpace(request.DepotAddress)
            ? DbSeeder.DefaultDepotAddress
            : request.DepotAddress.Trim();

        trip.DestinationAddress = finalStop.DeliveryAddress;
        trip.DestinationLat = finalStop.DeliveryLat;
        trip.DestinationLng = finalStop.DeliveryLng;
        trip.PrimaryDistrictId = finalStop.DistrictId;
        trip.SelectedRouteName = $"Kho hiện tại → {finalStop.CustomerName}";

        trip.PlannedDepartureTime = nowUtc;
        trip.ActualDepartureTime = nowUtc;
        trip.Status = TripStatus.InProgress;
        trip.SmoothedSpeedKmh = null;
        trip.LastBroadcastEtaUtc = null;
        trip.TrafficAdvisoryMessage = null;
        trip.LastDelayMinutes = 0;
        // Xóa sạch cache tuyến cũ trước khi vẽ tuyến mới từ Kho hiện tại -> điểm giao thực tế
        trip.CachedPolylineJson = null;
        trip.BaseDistanceMeters = null;
        trip.BaseDurationSeconds = null;
        trip.RouteCachedAtUtc = null;
        trip.RouteRerouteCount = 0;
        routingService.InvalidateTripMemoryCache(trip.Id);

        // Xóa log GPS cũ của chuyến này để xe bắt đầu chạy lại đúng từ vị trí Kho
        var oldLogs = await db.TripGpsLogs.Where(g => g.TripId == trip.Id).ToListAsync(cancellationToken);
        if (oldLogs.Count > 0)
        {
            db.TripGpsLogs.RemoveRange(oldLogs);
        }

        driver.Status = DriverStatus.OnTrip;
        var vehicle = await db.Vehicles.FirstOrDefaultAsync(v => v.Id == assign.VehicleId, cancellationToken);
        if (vehicle is not null) vehicle.Status = VehicleStatus.InTransit;

        await db.SaveChangesAsync(cancellationToken);

        // Lấy tuyến từ vị trí Kho hiện tại tới các điểm giao (tái sử dụng ngay cache RAM từ bước Ước tính tuyến nếu vừa xem trước -> 0ms!)
        var routeRes = await routingService.GetOrCacheTripRouteAsync(trip.Id, forceReroute: false, cancellationToken);
        if (!routeRes.IsSuccess || routeRes.Data is null)
        {
            return ServiceResult<StartDriverTripResponse>.ValidationError("Không thể tính tuyến đường OSRM cho chuyến xe.");
        }

        var route = routeRes.Data;
        var effSecs = Math.Max(60, route.EffectiveDurationSeconds);
        trip.EstimatedDurationMinutes = (int)Math.Ceiling(effSecs / 60.0);
        trip.EstimatedArrivalTime = nowUtc.AddSeconds(effSecs);
        trip.LastBroadcastEtaUtc = trip.EstimatedArrivalTime;
        trip.LastDelayMinutes = Math.Max(0, (int)Math.Round(route.DelaySeconds / 60.0));
        trip.TrafficAdvisoryMessage = trip.LastDelayMinutes >= 2
            ? $"Đường phía trước hơi đông, +{trip.LastDelayMinutes} phút"
            : null;

        var activeStops = trip.Orders
            .Where(o => o.Status != OrderStatus.Failed)
            .OrderBy(o => o.StopSequence ?? int.MaxValue)
            .ThenBy(o => o.Id)
            .ToList();

        for (int i = 0; i < activeStops.Count; i++)
        {
            var ratio = (i + 1.0) / activeStops.Count;
            activeStops[i].EstimatedArrivalAtStopUtc = nowUtc.AddSeconds(effSecs * ratio);
        }

        await db.SaveChangesAsync(cancellationToken);

        var detailRes = await tripService.GetTripByIdAsync(trip.Id, includeRoute: false, cancellationToken);
        if (!detailRes.IsSuccess || detailRes.Data is null)
        {
            return ServiceResult<StartDriverTripResponse>.ValidationError("Không đọc lại được chi tiết chuyến vừa khởi hành.");
        }

        // Báo cho tất cả tài khoản tài xế khác biết xe này vừa bắt đầu chạy
        await hubContext.Clients.All.SendAsync(
            ReceiveDriverOrdersUpdatedEvent,
            new { driverId, tripId = trip.Id, action = "STARTED" },
            cancellationToken);

        return ServiceResult<StartDriverTripResponse>.Ok(
            new StartDriverTripResponse { Trip = detailRes.Data, Route = route },
            $"Tài xế '{driver.FullName}' đã xuất phát chuyến {trip.TripCode} từ Kho.");
    }

    public async Task<ServiceResult<StartDriverTripResponse>> StartDriverToPinnedLocationAsync(
        int driverId,
        StartDriverToPinRequest request,
        CancellationToken cancellationToken = default)
    {
        var driver = await db.Drivers.FirstOrDefaultAsync(d => d.Id == driverId, cancellationToken);
        if (driver is null)
        {
            return ServiceResult<StartDriverTripResponse>.NotFound($"Không tìm thấy tài xế mã {driverId}.");
        }

        // Chọn quận gần điểm ghim nhất trong DB (Q9/Q1/Q12)
        var districts = await db.Districts.ToListAsync(cancellationToken);
        var nearestDistrict = districts
            .OrderBy(d => Math.Pow(d.CenterLat - request.DestLat, 2) + Math.Pow(d.CenterLng - request.DestLng, 2))
            .FirstOrDefault();

        if (nearestDistrict is null)
        {
            nearestDistrict = new District
            {
                Code = "Q1",
                Name = "Quận 1",
                City = "TP. Hồ Chí Minh",
                DirectionZone = "Center",
                CenterLat = request.DestLat,
                CenterLng = request.DestLng
            };
            db.Districts.Add(nearestDistrict);
            await db.SaveChangesAsync(cancellationToken);
        }

        // Không chặn thêm 1 lượt gọi OSRM Nearest để phản hồi nhanh < 1 giây (Routing API tự hút điểm lên mặt đường)
        var destLat = Math.Round(request.DestLat, 6);
        var destLng = Math.Round(request.DestLng, 6);

        var destLabel = string.IsNullOrWhiteSpace(request.DestLabel)
            ? $"Điểm giao tại {nearestDistrict.Name} ({destLat:F4}, {destLng:F4})"
            : request.DestLabel.Trim();

        request.DestLat = destLat;
        request.DestLng = destLng;

        // Tìm chuyến chưa hoàn thành của tài xế hoặc tạo mới
        var activeAssigns = await db.TripAssignments
            .Where(a => a.DriverId == driverId && a.IsActive)
            .OrderByDescending(a => a.AssignedAt)
            .ToListAsync(cancellationToken);

        Trip? trip = null;
        TripAssignment? assign = null;
        foreach (var a in activeAssigns)
        {
            var t = await db.Trips
                .Include(x => x.Orders)
                .FirstOrDefaultAsync(x => x.Id == a.TripId && x.Status != TripStatus.Completed && x.Status != TripStatus.Cancelled, cancellationToken);
            if (t is not null)
            {
                trip = t;
                assign = a;
                break;
            }
        }

        var nowUtc = DateTimeOffset.UtcNow;

        if (trip is null)
        {
            var allDrivers = await db.Drivers.AsNoTracking().OrderBy(d => d.Id).ToListAsync(cancellationToken);
            var allVehicles = await db.Vehicles.AsNoTracking().OrderBy(v => v.Id).ToListAsync(cancellationToken);
            var idx = Math.Max(0, allDrivers.FindIndex(d => d.Id == driverId));
            var vehicle = idx < allVehicles.Count ? allVehicles[idx] : allVehicles.First();

            var count = await db.Trips.CountAsync(cancellationToken);
            var tripCode = $"TR-PIN-{count + 1:000}";
            while (await db.Trips.AsNoTracking().AnyAsync(t => t.TripCode == tripCode, cancellationToken))
            {
                count++;
                tripCode = $"TR-PIN-{count + 1:000}";
            }

            trip = new Trip
            {
                TripCode = tripCode,
                PrimaryDistrictId = nearestDistrict.Id,
                OriginAddress = request.DepotAddress ?? DbSeeder.DefaultDepotAddress,
                OriginLat = request.DepotLat,
                OriginLng = request.DepotLng,
                DestinationAddress = destLabel,
                DestinationLat = request.DestLat,
                DestinationLng = request.DestLng,
                PlannedDepartureTime = nowUtc,
                EstimatedArrivalTime = nowUtc.AddMinutes(20),
                PlannedDistanceKm = 5.0m,
                EstimatedDurationMinutes = 20,
                Status = TripStatus.Scheduled,
                CreatedAt = nowUtc
            };
            db.Trips.Add(trip);
            await db.SaveChangesAsync(cancellationToken);

            assign = new TripAssignment
            {
                TripId = trip.Id,
                VehicleId = vehicle.Id,
                DriverId = driver.Id,
                ShiftStart = nowUtc,
                ShiftEnd = nowUtc.AddHours(2),
                AssignedAt = nowUtc,
                IsActive = true
            };
            db.TripAssignments.Add(assign);
            await db.SaveChangesAsync(cancellationToken);
        }

        // Tạo hoặc cập nhật đơn ghim trực tiếp tại điểm vừa click trên bản đồ để OSRM vẽ đúng tuyến ngắn nhất tới điểm này
        var existingPendingOrders = trip.Orders
            .Where(o => o.Status is not (OrderStatus.Delivered or OrderStatus.Failed))
            .ToList();

        if (existingPendingOrders.Count > 0)
        {
            // Cập nhật điểm dừng đầu tiên thành điểm ghim mới (và gỡ các điểm cũ để tuyến ngắn nhất đi thẳng tới đúng điểm bạn ghim!)
            var primaryOrder = existingPendingOrders[0];
            primaryOrder.CustomerName = $"Chi nhánh Cà phê • {nearestDistrict.Name} (Điểm ghim)";
            primaryOrder.DeliveryAddress = destLabel;
            primaryOrder.DeliveryLat = request.DestLat;
            primaryOrder.DeliveryLng = request.DestLng;
            primaryOrder.DistrictId = nearestDistrict.Id;
            primaryOrder.StopSequence = 1;
            primaryOrder.Status = OrderStatus.InTransit;

            for (int i = 1; i < existingPendingOrders.Count; i++)
            {
                existingPendingOrders[i].TripId = null;
                existingPendingOrders[i].StopSequence = null;
                existingPendingOrders[i].Status = OrderStatus.Pending;
            }
        }
        else
        {
            var ordCount = await db.ShipmentOrders.CountAsync(cancellationToken);
            var orderCode = $"ORD-PIN-{ordCount + 1:000}";
            while (await db.ShipmentOrders.AsNoTracking().AnyAsync(o => o.OrderCode == orderCode, cancellationToken))
            {
                ordCount++;
                orderCode = $"ORD-PIN-{ordCount + 1:000}";
            }

            db.ShipmentOrders.Add(new ShipmentOrder
            {
                OrderCode = orderCode,
                TripId = trip.Id,
                StopSequence = 1,
                DistrictId = nearestDistrict.Id,
                CustomerName = $"Chi nhánh Cà phê • {nearestDistrict.Name} (Điểm ghim)",
                CustomerPhone = "0903999888",
                DeliveryAddress = destLabel,
                DeliveryLat = request.DestLat,
                DeliveryLng = request.DestLng,
                CargoDescription = "25kg hạt cà phê rang xay, 10 thùng sữa tươi, 5 thùng ly giấy",
                CargoWeightKg = 190m,
                Status = OrderStatus.InTransit,
                CreatedAt = nowUtc
            });
        }

        await db.SaveChangesAsync(cancellationToken);

        // Dùng luôn luồng chuẩn StartDriverTripFromDepotAsync để gọi OSRM tìm tuyến ngắn nhất từ Kho hiện tại -> điểm ghim!
        return await StartDriverTripFromDepotAsync(
            driverId,
            new StartDriverTripRequest
            {
                DepotLat = request.DepotLat,
                DepotLng = request.DepotLng,
                DepotAddress = request.DepotAddress
            },
            cancellationToken);
    }

    public async Task<ServiceResult<OrderResponse>> PushOrderToDriverAsync(
        QuickPushBranchOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        var branch = FixedBranches.FirstOrDefault(b =>
            b.Code.Equals(request.BranchCode.Trim(), StringComparison.OrdinalIgnoreCase));

        if (branch is null)
        {
            return ServiceResult<OrderResponse>.ValidationError("Chi nhánh chỉ hỗ trợ: Q9 (Quận 9), Q1 (Quận 1), hoặc Q12 (Quận 12).");
        }

        var driver = await db.Drivers.AsNoTracking().FirstOrDefaultAsync(d => d.Id == request.DriverId, cancellationToken);
        if (driver is null)
        {
            return ServiceResult<OrderResponse>.NotFound($"Không tìm thấy tài xế mã {request.DriverId}.");
        }

        var district = await db.Districts.FirstOrDefaultAsync(d => d.Code == branch.Code, cancellationToken);
        if (district is null)
        {
            district = new District
            {
                Code = branch.Code,
                Name = branch.Name,
                City = "TP. Hồ Chí Minh",
                DirectionZone = branch.Code == "Q9" ? "East" : branch.Code == "Q1" ? "Center" : "North",
                CenterLat = branch.Lat,
                CenterLng = branch.Lng
            };
            db.Districts.Add(district);
            await db.SaveChangesAsync(cancellationToken);
        }

        // Tìm chuyến chưa hoàn thành của tài xế, nếu chưa có thì tự tạo chuyến Scheduled mới tại Kho
        var activeAssigns = await db.TripAssignments
            .Where(a => a.DriverId == driver.Id && a.IsActive)
            .OrderByDescending(a => a.AssignedAt)
            .ToListAsync(cancellationToken);

        Trip? trip = null;
        foreach (var a in activeAssigns)
        {
            var t = await db.Trips
                .Include(x => x.Orders)
                .FirstOrDefaultAsync(x => x.Id == a.TripId && x.Status != TripStatus.Completed && x.Status != TripStatus.Cancelled, cancellationToken);
            if (t is not null)
            {
                trip = t;
                break;
            }
        }

        var nowUtc = DateTimeOffset.UtcNow;
        var depotLat = request.DepotLat ?? DbSeeder.DefaultDepotLat;
        var depotLng = request.DepotLng ?? DbSeeder.DefaultDepotLng;

        if (trip is null)
        {
            var allDrivers = await db.Drivers.AsNoTracking().OrderBy(d => d.Id).ToListAsync(cancellationToken);
            var allVehicles = await db.Vehicles.AsNoTracking().OrderBy(v => v.Id).ToListAsync(cancellationToken);
            var idx = Math.Max(0, allDrivers.FindIndex(d => d.Id == driver.Id));
            var vehicle = idx < allVehicles.Count ? allVehicles[idx] : allVehicles.First();

            var count = await db.Trips.CountAsync(cancellationToken);
            var tripCode = $"TR-CF-{branch.Code}-{count + 1:00}";
            while (await db.Trips.AsNoTracking().AnyAsync(t => t.TripCode == tripCode, cancellationToken))
            {
                count++;
                tripCode = $"TR-CF-{branch.Code}-{count + 1:00}";
            }

            trip = new Trip
            {
                TripCode = tripCode,
                PrimaryDistrictId = district.Id,
                OriginAddress = DbSeeder.DefaultDepotAddress,
                OriginLat = depotLat,
                OriginLng = depotLng,
                DestinationAddress = branch.Address,
                DestinationLat = branch.Lat,
                DestinationLng = branch.Lng,
                PlannedDepartureTime = nowUtc,
                EstimatedArrivalTime = nowUtc.AddMinutes(25),
                PlannedDistanceKm = 10.0m,
                EstimatedDurationMinutes = 25,
                CongestionFactor = 1.00m,
                EtaSource = EtaCalculationSource.OsrmLive,
                SelectedRouteName = $"Kho Tổng → Chi nhánh {branch.Name}",
                Status = TripStatus.Scheduled,
                Notes = $"Đơn xác nhận từ kho (ML Kit) cho tài xế {driver.FullName}",
                CreatedAt = nowUtc
            };
            db.Trips.Add(trip);
            await db.SaveChangesAsync(cancellationToken);

            db.TripAssignments.Add(new TripAssignment
            {
                TripId = trip.Id,
                VehicleId = vehicle.Id,
                DriverId = driver.Id,
                ShiftStart = nowUtc,
                ShiftEnd = nowUtc.AddHours(2),
                AssignedAt = nowUtc,
                IsActive = true
            });
        }

        var nextSeq = (trip.Orders.Max(o => o.StopSequence) ?? 0) + 1;
        var ordCount = await db.ShipmentOrders.CountAsync(cancellationToken);
        var orderCode = $"ORD-{branch.Code}-{ordCount + 1:000}";
        while (await db.ShipmentOrders.AsNoTracking().AnyAsync(o => o.OrderCode == orderCode, cancellationToken))
        {
            ordCount++;
            orderCode = $"ORD-{branch.Code}-{ordCount + 1:000}";
        }

        var order = new ShipmentOrder
        {
            OrderCode = orderCode,
            TripId = trip.Id,
            StopSequence = nextSeq,
            DistrictId = district.Id,
            CustomerName = string.IsNullOrWhiteSpace(request.CustomerName)
                ? branch.BranchTitle
                : request.CustomerName.Trim(),
            CustomerPhone = string.IsNullOrWhiteSpace(request.CustomerPhone)
                ? (branch.Code == "Q9" ? "0903100009" : branch.Code == "Q1" ? "0903100001" : "0903100012")
                : request.CustomerPhone.Trim(),
            DeliveryAddress = string.IsNullOrWhiteSpace(request.DeliveryAddress)
                ? branch.Address
                : request.DeliveryAddress.Trim(),
            DeliveryLat = branch.Lat,
            DeliveryLng = branch.Lng,
            CargoDescription = string.IsNullOrWhiteSpace(request.CargoDescription)
                ? "25kg hạt cà phê rang xay, 10 thùng sữa tươi thanh trùng, 4 thùng ly giấy"
                : request.CargoDescription.Trim(),
            CargoWeightKg = request.CargoWeightKg,
            Status = trip.Status == TripStatus.InProgress ? OrderStatus.InTransit : OrderStatus.Assigned,
            CreatedAt = nowUtc
        };

        trip.DestinationAddress = branch.Address;
        trip.DestinationLat = branch.Lat;
        trip.DestinationLng = branch.Lng;

        db.ShipmentOrders.Add(order);
        await db.SaveChangesAsync(cancellationToken);

        // Nếu chuyến đã đang chạy -> xóa cache tuyến cũ để lần tới vẽ qua cả điểm dừng mới
        routingService.InvalidateTripMemoryCache(trip.Id);

        order.District = district;

        await hubContext.Clients.All.SendAsync(
            ReceiveDriverOrdersUpdatedEvent,
            new { driverId = driver.Id, tripId = trip.Id, orderId = order.Id, action = "ORDER_ADDED" },
            cancellationToken);

        return ServiceResult<OrderResponse>.Ok(
            MapOrder(order),
            $"Đã xác nhận đơn {order.OrderCode} ({branch.Name}) vào danh sách tài xế {driver.FullName}!");
    }

    public async Task<ServiceResult<SimulationStateResponse>> ToggleJamAheadOnTripAsync(
        ToggleJamAheadRequest request,
        CancellationToken cancellationToken = default)
    {
        var zone = await db.CongestionZones.FirstOrDefaultAsync(z => z.Code == DynamicJamZoneCode, cancellationToken);

        if (!request.Enable)
        {
            if (zone is not null)
            {
                zone.IsActive = false;
                zone.UpdatedAtUtc = DateTimeOffset.UtcNow;
                await db.SaveChangesAsync(cancellationToken);
            }

            var offState = await simulationService.GetStateAsync(cancellationToken);
            await hubContext.Clients.All.SendAsync(TrackingHub.ReceiveSimulationChangedEvent, offState, cancellationToken);
            return ServiceResult<SimulationStateResponse>.Ok(offState, "Đã tắt kẹt xe phía trước tuyến đang chạy.");
        }

        // Lấy polyline của chuyến hiện tại để đặt điểm nghẽn NGAY GIỮA ĐOẠN PHÍA TRƯỚC của chính chuyến đó!
        var routeRes = await routingService.GetOrCacheTripRouteAsync(request.TripId, forceReroute: false, cancellationToken);
        if (!routeRes.IsSuccess || routeRes.Data is null || routeRes.Data.Polyline.Count < 2)
        {
            return ServiceResult<SimulationStateResponse>.ValidationError("Chuyến xe chưa có tuyến đường để đặt điểm nghẽn.");
        }

        var pts = routeRes.Data.Polyline;
        var midIdx = Math.Clamp((int)(pts.Count * 0.55), 1, pts.Count - 1);
        var targetPoint = pts[midIdx];

        if (zone is null)
        {
            zone = new CongestionZone
            {
                Code = DynamicJamZoneCode,
                Name = "Khu vực ùn tắc giao thông",
                Latitude = targetPoint.Lat,
                Longitude = targetPoint.Lng,
                RadiusMeters = 650,
                Severity = CongestionSeverity.Heavy,
                CongestionSpeedKmh = 7.5,
                IsActive = true,
                Description = "Khu vực mật độ giao thông cao trên tuyến vận chuyển.",
                UpdatedAtUtc = DateTimeOffset.UtcNow
            };
            db.CongestionZones.Add(zone);
        }
        else
        {
            zone.Name = "Khu vực ùn tắc giao thông";
            zone.Latitude = targetPoint.Lat;
            zone.Longitude = targetPoint.Lng;
            zone.RadiusMeters = 650;
            zone.Severity = CongestionSeverity.Heavy;
            zone.CongestionSpeedKmh = 7.5;
            zone.IsActive = true;
            zone.UpdatedAtUtc = DateTimeOffset.UtcNow;
        }

        await db.SaveChangesAsync(cancellationToken);

        var onState = await simulationService.GetStateAsync(cancellationToken);
        await hubContext.Clients.All.SendAsync(TrackingHub.ReceiveSimulationChangedEvent, onState, cancellationToken);
        return ServiceResult<SimulationStateResponse>.Ok(onState, "Đã cập nhật cảnh báo ùn tắc giao thông phía trước tuyến!");
    }

    public async Task<ServiceResult<string>> ResetDriverTripToDepotAsync(
        int driverId,
        CancellationToken cancellationToken = default)
    {
        var activeAssigns = await db.TripAssignments
            .Where(a => a.DriverId == driverId && a.IsActive)
            .ToListAsync(cancellationToken);

        var tripIds = activeAssigns.Select(a => a.TripId).Distinct().ToList();
        var driverTrips = await db.Trips
            .Include(t => t.PrimaryDistrict)
            .Include(t => t.Orders)
                .ThenInclude(o => o.District)
            .Where(t => tripIds.Contains(t.Id) && t.Status != TripStatus.Cancelled)
            .ToListAsync(cancellationToken);

        var districtsByCode = await db.Districts.ToDictionaryAsync(
            d => d.Code,
            StringComparer.OrdinalIgnoreCase,
            cancellationToken);

        foreach (var trip in driverTrips)
        {
            await ResetSingleTripAndClearAllCachesAsync(trip, districtsByCode, cancellationToken);
        }

        // Xóa sạch RAM cache tuyến đường & tắt vùng kẹt động nếu đang bật
        routingService.ClearAllMemoryCache();

        var simChanged = false;
        var dynamicJam = await db.CongestionZones
            .FirstOrDefaultAsync(z => z.Code == DynamicJamZoneCode && z.IsActive, cancellationToken);
        if (dynamicJam is not null)
        {
            dynamicJam.IsActive = false;
            dynamicJam.UpdatedAtUtc = DateTimeOffset.UtcNow;
            simChanged = true;
        }

        var driver = await db.Drivers.FirstOrDefaultAsync(d => d.Id == driverId, cancellationToken);
        if (driver is not null) driver.Status = DriverStatus.Available;

        var vehicleIds = activeAssigns.Select(a => a.VehicleId).Distinct().ToList();
        var driverVehicles = await db.Vehicles.Where(v => vehicleIds.Contains(v.Id)).ToListAsync(cancellationToken);
        foreach (var v in driverVehicles) v.Status = VehicleStatus.Available;

        await db.SaveChangesAsync(cancellationToken);

        // Phát sự kiện cập nhật trạng thái xe về Kho TRƯỚC khi phát simulation state để không bao giờ kích hoạt vẽ lại tuyến cũ!
        await hubContext.Clients.All.SendAsync(
            ReceiveDriverOrdersUpdatedEvent,
            new { driverId, action = "RESET_TO_DEPOT" },
            cancellationToken);
        await hubContext.Clients.All.SendAsync(
            "ReceiveScheduleUpdated",
            new { driverId, action = "RESET_TO_DEPOT" },
            cancellationToken);

        if (simChanged)
        {
            var simState = await simulationService.GetStateAsync(cancellationToken);
            await hubContext.Clients.All.SendAsync(TrackingHub.ReceiveSimulationChangedEvent, simState, cancellationToken);
        }

        return ServiceResult<string>.Ok("OK", "Đã đưa xe về Kho, xóa sạch cache tuyến cũ & điểm ghim trước đó.");
    }

    public async Task<ServiceResult<string>> ResetAllFleetToDepotAsync(
        CancellationToken cancellationToken = default)
    {
        var trips = await db.Trips
            .Include(t => t.PrimaryDistrict)
            .Include(t => t.Orders)
                .ThenInclude(o => o.District)
            .Where(t => t.Status != TripStatus.Cancelled)
            .ToListAsync(cancellationToken);

        var districtsByCode = await db.Districts.ToDictionaryAsync(
            d => d.Code,
            StringComparer.OrdinalIgnoreCase,
            cancellationToken);

        foreach (var trip in trips)
        {
            await ResetSingleTripAndClearAllCachesAsync(trip, districtsByCode, cancellationToken);
        }

        // Xóa sạch toàn bộ RAM cache tuyến đường (Lớp 1)
        routingService.ClearAllMemoryCache();

        var allLogs = await db.TripGpsLogs.ToListAsync(cancellationToken);
        if (allLogs.Count > 0) db.TripGpsLogs.RemoveRange(allLogs);

        var allDrivers = await db.Drivers.ToListAsync(cancellationToken);
        foreach (var d in allDrivers) d.Status = DriverStatus.Available;

        var allVehicles = await db.Vehicles.ToListAsync(cancellationToken);
        foreach (var v in allVehicles) v.Status = VehicleStatus.Available;

        var activeZones = await db.CongestionZones.Where(z => z.IsActive).ToListAsync(cancellationToken);
        foreach (var z in activeZones)
        {
            z.IsActive = false;
            z.UpdatedAtUtc = DateTimeOffset.UtcNow;
        }

        var simConfig = await db.SimulationConfigs.OrderBy(c => c.Id).FirstOrDefaultAsync(cancellationToken);
        if (simConfig is not null) simConfig.IsPeakHour = false;

        await db.SaveChangesAsync(cancellationToken);

        // Phát sự kiện đưa 4 xe về Kho TRƯỚC khi cập nhật simulation state để tránh race-condition tự vẽ lại tuyến
        await hubContext.Clients.All.SendAsync(
            ReceiveDriverOrdersUpdatedEvent,
            new { action = "RESET_ALL_TO_DEPOT" },
            cancellationToken);
        await hubContext.Clients.All.SendAsync(
            "ReceiveScheduleUpdated",
            new { action = "RESET_ALL_TO_DEPOT" },
            cancellationToken);

        var simState = await simulationService.GetStateAsync(cancellationToken);
        await hubContext.Clients.All.SendAsync(TrackingHub.ReceiveSimulationChangedEvent, simState, cancellationToken);

        return ServiceResult<string>.Ok("OK", "Đã đưa toàn bộ 4 xe về Kho, xóa sạch cache tuyến cũ & điểm ghim trước đó.");
    }

    private async Task ResetSingleTripAndClearAllCachesAsync(
        Trip trip,
        Dictionary<string, District> districtsByCode,
        CancellationToken cancellationToken)
    {
        // 1. Xóa sạch GPS log cũ của chuyến
        var logs = await db.TripGpsLogs.Where(g => g.TripId == trip.Id).ToListAsync(cancellationToken);
        if (logs.Count > 0) db.TripGpsLogs.RemoveRange(logs);

        // 2. Xóa sạch Cache tuyến đường cả Lớp 1 (RAM) và Lớp 2 (PostgreSQL)
        routingService.InvalidateTripMemoryCache(trip.Id);
        trip.CachedPolylineJson = null;
        trip.BaseDistanceMeters = null;
        trip.BaseDurationSeconds = null;
        trip.RouteProvider = null;
        trip.RouteCachedAtUtc = null;
        trip.RouteRerouteCount = 0;

        // 3. Đặt lại trạng thái chuyến & xóa thông số Live ETA cũ
        trip.Status = TripStatus.Scheduled;
        trip.ActualDepartureTime = null;
        trip.ActualArrivalTime = null;
        trip.SmoothedSpeedKmh = null;
        trip.LastBroadcastEtaUtc = null;
        trip.TrafficAdvisoryMessage = null;
        trip.LastDelayMinutes = 0;

        // 4. Dọn sạch điểm ghim tạm (ORD-PIN-*) hoặc khôi phục đơn thật từng bị ghi đè "(Điểm ghim)" về đúng chi nhánh gốc
        var ordersToRemove = new List<ShipmentOrder>();
        foreach (var o in trip.Orders.Where(o => o.Status != OrderStatus.Failed).ToList())
        {
            if (o.OrderCode.StartsWith("ORD-PIN-", StringComparison.OrdinalIgnoreCase))
            {
                ordersToRemove.Add(o);
                continue;
            }

            var wasPinnedOverride =
                (o.CustomerName?.Contains("(Điểm ghim)", StringComparison.OrdinalIgnoreCase) ?? false) ||
                (o.DeliveryAddress?.Contains("Điểm giao ghim", StringComparison.OrdinalIgnoreCase) ?? false);

            if (wasPinnedOverride)
            {
                var branch = ResolveOriginalBranchForOrder(o, trip);
                if (branch is not null)
                {
                    o.CustomerName = branch.BranchTitle;
                    o.DeliveryAddress = branch.Address;
                    o.DeliveryLat = branch.Lat;
                    o.DeliveryLng = branch.Lng;
                    if (districtsByCode.TryGetValue(branch.Code, out var origDistrict))
                    {
                        o.DistrictId = origDistrict.Id;
                        o.District = origDistrict;
                    }
                }
            }

            o.Status = OrderStatus.Assigned;
            o.DeliveredAt = null;
            o.EstimatedArrivalAtStopUtc = null;
        }

        if (ordersToRemove.Count > 0)
        {
            db.ShipmentOrders.RemoveRange(ordersToRemove);
            foreach (var rem in ordersToRemove)
            {
                trip.Orders.Remove(rem);
            }
        }

        // Nếu chuyến này là chuyến tạm tạo riêng cho điểm ghim (TR-PIN-*) và không còn đơn thật nào -> xóa luôn chuyến tạm
        if (trip.TripCode.StartsWith("TR-PIN-", StringComparison.OrdinalIgnoreCase) &&
            !trip.Orders.Any(o => o.Status != OrderStatus.Failed))
        {
            var assigns = await db.TripAssignments.Where(a => a.TripId == trip.Id).ToListAsync(cancellationToken);
            if (assigns.Count > 0) db.TripAssignments.RemoveRange(assigns);
            db.Trips.Remove(trip);
            return;
        }

        // 5. Cập nhật lại điểm đích trên Trip khớp với đơn thật (không còn dính tọa độ điểm ghim cũ!)
        var firstRealOrder = trip.Orders
            .Where(o => o.Status != OrderStatus.Failed)
            .OrderBy(o => o.StopSequence ?? int.MaxValue)
            .ThenBy(o => o.Id)
            .FirstOrDefault();

        if (firstRealOrder is not null)
        {
            trip.DestinationAddress = firstRealOrder.DeliveryAddress;
            trip.DestinationLat = firstRealOrder.DeliveryLat;
            trip.DestinationLng = firstRealOrder.DeliveryLng;
            trip.PrimaryDistrictId = firstRealOrder.DistrictId;
            trip.SelectedRouteName = $"Kho Tổng → {firstRealOrder.CustomerName}";
        }
    }

    private static BranchOptionDto? ResolveOriginalBranchForOrder(ShipmentOrder order, Trip trip)
    {
        var code = order.OrderCode ?? string.Empty;
        if (code.Contains("-Q12-", StringComparison.OrdinalIgnoreCase))
            return FixedBranches.FirstOrDefault(b => b.Code == "Q12");
        if (code.Contains("-Q9-", StringComparison.OrdinalIgnoreCase))
            return FixedBranches.FirstOrDefault(b => b.Code == "Q9");
        if (code.Contains("-Q1-", StringComparison.OrdinalIgnoreCase))
            return FixedBranches.FirstOrDefault(b => b.Code == "Q1");

        var districtCode = order.District?.Code ?? trip.PrimaryDistrict?.Code;
        if (!string.IsNullOrWhiteSpace(districtCode))
        {
            var matched = FixedBranches.FirstOrDefault(b => b.Code.Equals(districtCode, StringComparison.OrdinalIgnoreCase));
            if (matched is not null) return matched;
        }

        return FixedBranches[0];
    }

    private static List<ShipmentOrder> OrderByNearestFromDepot(
        double startLat,
        double startLng,
        List<ShipmentOrder> orders)
    {
        var remaining = new List<ShipmentOrder>(orders);
        var ordered = new List<ShipmentOrder>(orders.Count);
        double curLat = startLat;
        double curLng = startLng;

        while (remaining.Count > 0)
        {
            int bestIdx = 0;
            double bestDist = double.MaxValue;
            for (int i = 0; i < remaining.Count; i++)
            {
                var dLat = remaining[i].DeliveryLat - curLat;
                var dLng = remaining[i].DeliveryLng - curLng;
                var distSq = (dLat * dLat) + (dLng * dLng);
                if (distSq < bestDist)
                {
                    bestDist = distSq;
                    bestIdx = i;
                }
            }

            var picked = remaining[bestIdx];
            ordered.Add(picked);
            remaining.RemoveAt(bestIdx);
            curLat = picked.DeliveryLat;
            curLng = picked.DeliveryLng;
        }

        return ordered;
    }

    private static OrderResponse MapOrder(ShipmentOrder o) => new()
    {
        Id = o.Id,
        OrderCode = o.OrderCode,
        TripId = o.TripId,
        StopSequence = o.StopSequence,
        DistrictId = o.DistrictId,
        DistrictCode = o.District?.Code,
        DistrictName = o.District?.Name,
        DirectionZone = o.District?.DirectionZone,
        WardCode = o.WardCode,
        CustomerName = o.CustomerName,
        CustomerPhone = o.CustomerPhone,
        DeliveryAddress = o.DeliveryAddress,
        DeliveryLat = o.DeliveryLat,
        DeliveryLng = o.DeliveryLng,
        CargoDescription = o.CargoDescription,
        CargoWeightKg = o.CargoWeightKg,
        Status = o.Status,
        EstimatedArrivalAtStopUtc = o.EstimatedArrivalAtStopUtc,
        DeliveredAt = o.DeliveredAt,
        CreatedAt = o.CreatedAt
    };
}
