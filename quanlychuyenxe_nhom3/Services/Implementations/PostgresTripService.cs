using Microsoft.EntityFrameworkCore;
using quanlychuyenxe_nhom3.Data;
using quanlychuyenxe_nhom3.DTOs.Common;
using quanlychuyenxe_nhom3.DTOs.Routes;
using quanlychuyenxe_nhom3.DTOs.Trips;
using quanlychuyenxe_nhom3.DTOs.Warehouse;
using quanlychuyenxe_nhom3.Models.Entities;
using quanlychuyenxe_nhom3.Models.Enums;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Services.Implementations;

/// <summary>
/// Dịch vụ quản lý Chuyến xe (Trip) và Đơn hàng nguyên liệu cà phê (ShipmentOrder) chạy 100% trên PostgreSQL.
/// Tích hợp gom 2-4 đơn cùng hướng theo StopSequence và tự động gọi OSRM Routing + Cache 2 lớp khi bắt đầu chuyến.
/// </summary>
public class PostgresTripService(
    AppDbContext db,
    IRoutingService routingService,
    IEtaCalculationService etaService) : ITripService
{
    private const int TurnaroundBufferMinutes = 30;
    private const string DefaultDepotAddress = "Kho Tổng Nguyên Liệu Cà Phê Thủ Đức, Xa lộ Hà Nội, TP. Thủ Đức, TP.HCM";
    private const double DefaultDepotLat = 10.8491;
    private const double DefaultDepotLng = 106.7717;
    private const double EarthRadiusKm = 6371.0;

    public async Task<IReadOnlyList<DistrictResponse>> GetAllDistrictsAsync(CancellationToken cancellationToken = default)
    {
        var districts = await db.Districts
            .AsNoTracking()
            .OrderBy(d => d.Id)
            .ToListAsync(cancellationToken);

        var pendingCounts = await db.ShipmentOrders
            .AsNoTracking()
            .Where(o => o.Status == OrderStatus.Pending && o.TripId == null)
            .GroupBy(o => o.DistrictId)
            .Select(g => new { DistrictId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.DistrictId, x => x.Count, cancellationToken);

        return districts.Select(d => new DistrictResponse
        {
            Id = d.Id,
            Code = d.Code,
            Name = d.Name,
            City = d.City,
            DirectionZone = d.DirectionZone,
            CenterLat = d.CenterLat,
            CenterLng = d.CenterLng,
            PendingOrderCount = pendingCounts.TryGetValue(d.Id, out var c) ? c : 0
        }).ToList();
    }

    public async Task<IReadOnlyList<TripDetailResponse>> GetAllTripsAsync(
        TripStatus? status = null,
        int? districtId = null,
        CancellationToken cancellationToken = default)
    {
        var query = db.Trips
            .AsNoTracking()
            .Include(t => t.PrimaryDistrict)
            .Include(t => t.Orders)
                .ThenInclude(o => o.District)
            .AsQueryable();

        if (status.HasValue)
        {
            query = query.Where(t => t.Status == status.Value);
        }

        if (districtId.HasValue)
        {
            query = query.Where(t => t.PrimaryDistrictId == districtId.Value);
        }

        var trips = await query
            .OrderByDescending(t => t.PlannedDepartureTime)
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

        var vehicleIds = assignments.Select(a => a.VehicleId).Distinct().ToList();
        var driverIds = assignments.Select(a => a.DriverId).Distinct().ToList();

        var vehicles = await db.Vehicles
            .AsNoTracking()
            .Where(v => vehicleIds.Contains(v.Id))
            .ToDictionaryAsync(v => v.Id, cancellationToken);

        var drivers = await db.Drivers
            .AsNoTracking()
            .Where(d => driverIds.Contains(d.Id))
            .ToDictionaryAsync(d => d.Id, cancellationToken);

        return trips.Select(t =>
        {
            var assign = assignments.FirstOrDefault(a => a.TripId == t.Id);
            Vehicle? vehicle = assign is not null && vehicles.TryGetValue(assign.VehicleId, out var v) ? v : null;
            Driver? driver = assign is not null && drivers.TryGetValue(assign.DriverId, out var d) ? d : null;
            return MapTripDetail(t, assign, vehicle, driver, cachedRoute: null);
        }).ToList();
    }

    public async Task<ServiceResult<TripDetailResponse>> GetTripByIdAsync(
        int id,
        bool includeRoute = true,
        CancellationToken cancellationToken = default)
    {
        var trip = await db.Trips
            .AsNoTracking()
            .Include(t => t.PrimaryDistrict)
            .Include(t => t.Orders)
                .ThenInclude(o => o.District)
            .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

        if (trip is null)
        {
            return ServiceResult<TripDetailResponse>.NotFound($"Không tìm thấy chuyến đi có mã {id} trong PostgreSQL.");
        }

        ComputedRouteResult? route = null;
        if (includeRoute && (!string.IsNullOrWhiteSpace(trip.CachedPolylineJson) || trip.Status == TripStatus.InProgress))
        {
            var routeResult = await routingService.GetOrCacheTripRouteAsync(trip.Id, forceReroute: false, cancellationToken);
            if (routeResult.IsSuccess)
            {
                route = routeResult.Data;
            }
        }

        var detail = await BuildTripDetailAsync(trip, route, cancellationToken);
        return ServiceResult<TripDetailResponse>.Ok(detail);
    }

    public async Task<ServiceResult<TripDetailResponse>> CreateTripAsync(
        CreateTripRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.VehicleId.HasValue != request.DriverId.HasValue)
        {
            return ServiceResult<TripDetailResponse>.ValidationError(
                "Nếu phân công ngay khi tạo chuyến, vui lòng cung cấp đủ cả VehicleId và DriverId.");
        }

        if (request.PrimaryDistrictId.HasValue)
        {
            var districtExists = await db.Districts.AsNoTracking().AnyAsync(d => d.Id == request.PrimaryDistrictId.Value, cancellationToken);
            if (!districtExists)
            {
                return ServiceResult<TripDetailResponse>.NotFound($"Không tìm thấy Quận/Huyện có mã {request.PrimaryDistrictId.Value}.");
            }
        }

        var eta = etaService.EstimateOffline(new EtaEstimateRequest
        {
            DistanceKm = request.PlannedDistanceKm,
            DepartureTime = request.PlannedDepartureTime,
            IsHighway = request.IsHighway
        });

        var tripCode = await GenerateTripCodeAsync(cancellationToken);
        var trip = new Trip
        {
            TripCode = tripCode,
            PrimaryDistrictId = request.PrimaryDistrictId,
            OriginAddress = request.OriginAddress.Trim(),
            OriginLat = request.OriginLat,
            OriginLng = request.OriginLng,
            DestinationAddress = request.DestinationAddress.Trim(),
            DestinationLat = request.DestinationLat,
            DestinationLng = request.DestinationLng,
            PlannedDepartureTime = request.PlannedDepartureTime,
            EstimatedArrivalTime = eta.EstimatedArrivalTime,
            PlannedDistanceKm = request.PlannedDistanceKm,
            CongestionFactor = eta.CongestionFactor,
            EstimatedDurationMinutes = eta.EstimatedDurationMinutes,
            EtaSource = eta.Source,
            SelectedRouteName = request.SelectedRouteName?.Trim(),
            Status = TripStatus.Scheduled,
            Notes = request.Notes?.Trim(),
            CreatedAt = DateTimeOffset.UtcNow
        };

        if (request.VehicleId.HasValue && request.DriverId.HasValue)
        {
            var (error, vehicle, driver) = await ValidateAssignmentRulesAsync(
                trip,
                request.VehicleId.Value,
                request.DriverId.Value,
                extraCargoWeightKg: 0m,
                cancellationToken);

            if (error is not null)
            {
                return error;
            }

            db.Trips.Add(trip);
            await db.SaveChangesAsync(cancellationToken);

            db.TripAssignments.Add(new TripAssignment
            {
                TripId = trip.Id,
                VehicleId = vehicle!.Id,
                DriverId = driver!.Id,
                ShiftStart = trip.PlannedDepartureTime,
                ShiftEnd = trip.EstimatedArrivalTime.AddMinutes(TurnaroundBufferMinutes),
                AssignedAt = DateTimeOffset.UtcNow,
                IsActive = true
            });
            await db.SaveChangesAsync(cancellationToken);

            var detail = await BuildTripDetailByIdAsync(trip.Id, null, cancellationToken);
            return ServiceResult<TripDetailResponse>.Ok(detail!, "Tạo chuyến đi và phân công xe/tài xế thành công.");
        }

        db.Trips.Add(trip);
        await db.SaveChangesAsync(cancellationToken);

        var createdDetail = await BuildTripDetailByIdAsync(trip.Id, null, cancellationToken);
        return ServiceResult<TripDetailResponse>.Ok(createdDetail!, "Tạo chuyến đi thành công.");
    }

    public async Task<ServiceResult<TripDetailResponse>> GroupOrdersIntoTripAsync(
        GroupOrdersIntoTripRequest request,
        CancellationToken cancellationToken = default)
    {
        var distinctOrderIds = request.OrderIds.Distinct().ToList();
        if (distinctOrderIds.Count == 0)
        {
            return ServiceResult<TripDetailResponse>.ValidationError("Vui lòng chọn ít nhất 1 đơn hàng để gom chuyến.");
        }

        if (request.VehicleId.HasValue != request.DriverId.HasValue)
        {
            return ServiceResult<TripDetailResponse>.ValidationError(
                "Nếu phân công ngay khi gom chuyến, vui lòng cung cấp đủ cả VehicleId và DriverId.");
        }

        if (request.StartImmediately && (!request.VehicleId.HasValue || !request.DriverId.HasValue))
        {
            return ServiceResult<TripDetailResponse>.ValidationError(
                "Để bắt đầu chuyến ngay (StartImmediately = true), vui lòng gán cả VehicleId và DriverId.");
        }

        var orders = await db.ShipmentOrders
            .Include(o => o.District)
            .Where(o => distinctOrderIds.Contains(o.Id))
            .ToListAsync(cancellationToken);

        if (orders.Count != distinctOrderIds.Count)
        {
            var foundIds = orders.Select(o => o.Id).ToHashSet();
            var missing = distinctOrderIds.Where(id => !foundIds.Contains(id));
            return ServiceResult<TripDetailResponse>.NotFound(
                $"Không tìm thấy các đơn hàng có mã: {string.Join(", ", missing)}.");
        }

        var unavailableOrder = orders.FirstOrDefault(o => o.TripId.HasValue || o.Status != OrderStatus.Pending);
        if (unavailableOrder is not null)
        {
            return ServiceResult<TripDetailResponse>.Conflict(
                $"Đơn '{unavailableOrder.OrderCode}' đã được gán chuyến hoặc không ở trạng thái Pending (hiện là {unavailableOrder.Status}).");
        }

        var originAddress = string.IsNullOrWhiteSpace(request.OriginAddress) ? DefaultDepotAddress : request.OriginAddress.Trim();
        var originLat = request.OriginLat ?? DefaultDepotLat;
        var originLng = request.OriginLng ?? DefaultDepotLng;
        var departureTime = request.PlannedDepartureTime ?? DateTimeOffset.UtcNow;

        // Sắp xếp thứ tự dừng StopSequence (Nearest-Neighbor từ kho nếu bật tối ưu, ngược lại giữ thứ tự Admin chọn)
        List<ShipmentOrder> orderedStops;
        if (request.AutoOptimizeStopSequence)
        {
            orderedStops = OrderByNearestNeighbor(originLat, originLng, orders);
        }
        else
        {
            var orderMap = orders.ToDictionary(o => o.Id);
            orderedStops = distinctOrderIds.Select(id => orderMap[id]).ToList();
        }

        var lastStop = orderedStops[^1];
        var primaryDistrictId = orderedStops
            .GroupBy(o => o.DistrictId)
            .OrderByDescending(g => g.Count())
            .First().Key;

        var districtNames = orderedStops
            .Select(o => o.District?.Name)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct()
            .ToList();

        var directionZones = orderedStops
            .Select(o => o.District?.DirectionZone)
            .Where(z => !string.IsNullOrWhiteSpace(z))
            .Distinct()
            .ToList();

        // Ước tính sơ bộ khoảng cách & ETA để kiểm tra trùng lịch phân công trước khi lưu
        var roughDistanceKm = EstimateMultiStopDistanceKm(originLat, originLng, orderedStops);
        var roughMinutes = Math.Max(15, (int)Math.Ceiling((roughDistanceKm / 26.0) * 60.0));
        var totalWeightKg = orderedStops.Sum(o => o.CargoWeightKg);

        var tripCode = await GenerateTripCodeAsync(cancellationToken);
        var trip = new Trip
        {
            TripCode = tripCode,
            PrimaryDistrictId = primaryDistrictId,
            OriginAddress = originAddress,
            OriginLat = originLat,
            OriginLng = originLng,
            DestinationAddress = lastStop.DeliveryAddress,
            DestinationLat = lastStop.DeliveryLat,
            DestinationLng = lastStop.DeliveryLng,
            PlannedDepartureTime = departureTime,
            EstimatedArrivalTime = departureTime.AddMinutes(roughMinutes),
            PlannedDistanceKm = Math.Round((decimal)roughDistanceKm, 2, MidpointRounding.AwayFromZero),
            EstimatedDurationMinutes = roughMinutes,
            CongestionFactor = 1.00m,
            EtaSource = EtaCalculationSource.OsrmLive,
            SelectedRouteName = $"Tuyến gom {orderedStops.Count} điểm ({string.Join(" → ", districtNames)})",
            Status = TripStatus.Scheduled,
            Notes = string.IsNullOrWhiteSpace(request.Notes)
                ? $"Gom {orderedStops.Count} đơn nguyên liệu cà phê" +
                  (directionZones.Count > 1 ? $" (lưu ý: liên hướng {string.Join("/", directionZones)})" : $" (cùng hướng {directionZones.FirstOrDefault()})")
                : request.Notes.Trim(),
            CreatedAt = DateTimeOffset.UtcNow
        };

        Vehicle? assignedVehicle = null;
        Driver? assignedDriver = null;

        if (request.VehicleId.HasValue && request.DriverId.HasValue)
        {
            var (error, vehicle, driver) = await ValidateAssignmentRulesAsync(
                trip,
                request.VehicleId.Value,
                request.DriverId.Value,
                extraCargoWeightKg: totalWeightKg,
                cancellationToken);

            if (error is not null)
            {
                return error;
            }

            assignedVehicle = vehicle;
            assignedDriver = driver;
        }

        db.Trips.Add(trip);
        await db.SaveChangesAsync(cancellationToken);

        // Gắn từng đơn vào Trip với StopSequence rõ ràng (1, 2, 3, 4...)
        for (int i = 0; i < orderedStops.Count; i++)
        {
            orderedStops[i].TripId = trip.Id;
            orderedStops[i].StopSequence = i + 1;
            orderedStops[i].Status = request.StartImmediately ? OrderStatus.InTransit : OrderStatus.Assigned;
        }

        if (assignedVehicle is not null && assignedDriver is not null)
        {
            db.TripAssignments.Add(new TripAssignment
            {
                TripId = trip.Id,
                VehicleId = assignedVehicle.Id,
                DriverId = assignedDriver.Id,
                ShiftStart = trip.PlannedDepartureTime,
                ShiftEnd = trip.EstimatedArrivalTime.AddMinutes(TurnaroundBufferMinutes),
                AssignedAt = DateTimeOffset.UtcNow,
                IsActive = true
            });
        }

        if (request.StartImmediately)
        {
            trip.Status = TripStatus.InProgress;
            trip.ActualDepartureTime = DateTimeOffset.UtcNow;
            if (assignedVehicle is not null) assignedVehicle.Status = VehicleStatus.InTransit;
            if (assignedDriver is not null) assignedDriver.Status = DriverStatus.OnTrip;
        }

        await db.SaveChangesAsync(cancellationToken);

        // Gọi OSRM 1 lần để tính tuyến đường thật qua đúng StopSequence và lưu cache vào PostgreSQL + RAM
        ComputedRouteResult? cachedRoute = null;
        var routeRes = await routingService.GetOrCacheTripRouteAsync(trip.Id, forceReroute: true, cancellationToken);
        if (routeRes.IsSuccess && routeRes.Data is not null)
        {
            cachedRoute = routeRes.Data;
            await ApplyRouteEstimateToTripAndStopsAsync(trip.Id, cachedRoute, cancellationToken);
        }

        var detail = await BuildTripDetailByIdAsync(trip.Id, cachedRoute, cancellationToken);
        var message = request.StartImmediately
            ? $"Đã gom {orderedStops.Count} đơn vào chuyến '{trip.TripCode}', bắt đầu chạy và cache tuyến ({cachedRoute?.Provider ?? "OSRM"})."
            : $"Đã gom {orderedStops.Count} đơn vào chuyến '{trip.TripCode}' theo thứ tự StopSequence (1..{orderedStops.Count}).";

        return ServiceResult<TripDetailResponse>.Ok(detail!, message);
    }

    public async Task<ServiceResult<TripDetailResponse>> StartTripAsync(
        int tripId,
        CancellationToken cancellationToken = default)
    {
        var trip = await db.Trips
            .Include(t => t.Orders)
            .FirstOrDefaultAsync(t => t.Id == tripId, cancellationToken);

        if (trip is null)
        {
            return ServiceResult<TripDetailResponse>.NotFound($"Không tìm thấy chuyến đi có mã {tripId}.");
        }

        if (trip.Status is not (TripStatus.Scheduled or TripStatus.CheckedIn))
        {
            return ServiceResult<TripDetailResponse>.ValidationError(
                $"Chuyến '{trip.TripCode}' đang ở trạng thái '{trip.Status}', chỉ có thể bắt đầu từ Scheduled hoặc CheckedIn.");
        }

        var activeAssignment = await db.TripAssignments
            .FirstOrDefaultAsync(a => a.TripId == trip.Id && a.IsActive, cancellationToken);

        if (activeAssignment is null)
        {
            return ServiceResult<TripDetailResponse>.ValidationError(
                $"Chuyến '{trip.TripCode}' chưa được phân công xe và tài xế.");
        }

        var nowUtc = DateTimeOffset.UtcNow;
        trip.Status = TripStatus.InProgress;
        trip.ActualDepartureTime ??= nowUtc;

        var vehicle = await db.Vehicles.FirstOrDefaultAsync(v => v.Id == activeAssignment.VehicleId, cancellationToken);
        var driver = await db.Drivers.FirstOrDefaultAsync(d => d.Id == activeAssignment.DriverId, cancellationToken);
        if (vehicle is not null) vehicle.Status = VehicleStatus.InTransit;
        if (driver is not null) driver.Status = DriverStatus.OnTrip;

        foreach (var order in trip.Orders.Where(o => o.Status is OrderStatus.Pending or OrderStatus.Assigned))
        {
            order.Status = OrderStatus.InTransit;
        }

        await db.SaveChangesAsync(cancellationToken);

        // TripStarted: Gọi Routing API đúng 1 lần (nếu chưa có cache) để lấy Polyline + BaseDurationSeconds rồi cache lại
        ComputedRouteResult? cachedRoute = null;
        var routeResult = await routingService.GetOrCacheTripRouteAsync(trip.Id, forceReroute: false, cancellationToken);
        if (routeResult.IsSuccess && routeResult.Data is not null)
        {
            cachedRoute = routeResult.Data;
            await ApplyRouteEstimateToTripAndStopsAsync(trip.Id, cachedRoute, cancellationToken);
        }

        var detail = await BuildTripDetailByIdAsync(trip.Id, cachedRoute, cancellationToken);
        return ServiceResult<TripDetailResponse>.Ok(
            detail!,
            $"Chuyến '{trip.TripCode}' đã bắt đầu (TripStarted) và lưu cache tuyến đường ({cachedRoute?.Provider ?? "OSRM"}).");
    }

    public async Task<ServiceResult<TripDetailResponse>> AssignVehicleAndDriverAsync(
        int tripId,
        AssignTripRequest request,
        CancellationToken cancellationToken = default)
    {
        var trip = await db.Trips
            .Include(t => t.Orders)
            .FirstOrDefaultAsync(t => t.Id == tripId, cancellationToken);

        if (trip is null)
        {
            return ServiceResult<TripDetailResponse>.NotFound($"Không tìm thấy chuyến đi có mã {tripId}.");
        }

        if (trip.Status is TripStatus.Completed or TripStatus.Cancelled)
        {
            return ServiceResult<TripDetailResponse>.ValidationError(
                $"Chuyến '{trip.TripCode}' đã ở trạng thái {trip.Status}, không thể phân công lại.");
        }

        var (error, vehicle, driver) = await ValidateAssignmentRulesAsync(
            trip,
            request.VehicleId,
            request.DriverId,
            extraCargoWeightKg: 0m,
            cancellationToken);

        if (error is not null)
        {
            return error;
        }

        var oldAssignments = await db.TripAssignments
            .Where(a => a.TripId == trip.Id && a.IsActive)
            .ToListAsync(cancellationToken);

        foreach (var old in oldAssignments)
        {
            old.IsActive = false;
        }

        db.TripAssignments.Add(new TripAssignment
        {
            TripId = trip.Id,
            VehicleId = vehicle!.Id,
            DriverId = driver!.Id,
            ShiftStart = trip.PlannedDepartureTime,
            ShiftEnd = trip.EstimatedArrivalTime.AddMinutes(TurnaroundBufferMinutes),
            AssignedAt = DateTimeOffset.UtcNow,
            IsActive = true
        });

        await db.SaveChangesAsync(cancellationToken);

        var detail = await BuildTripDetailByIdAsync(trip.Id, null, cancellationToken);
        return ServiceResult<TripDetailResponse>.Ok(
            detail!,
            $"Phân công xe '{vehicle.LicensePlate}' và tài xế '{driver.FullName}' cho chuyến '{trip.TripCode}' thành công.");
    }

    public async Task<ServiceResult<TripDetailResponse>> UpdateTripStatusAsync(
        int tripId,
        UpdateTripStatusRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.Status == TripStatus.InProgress)
        {
            return await StartTripAsync(tripId, cancellationToken);
        }

        var trip = await db.Trips
            .Include(t => t.Orders)
            .FirstOrDefaultAsync(t => t.Id == tripId, cancellationToken);

        if (trip is null)
        {
            return ServiceResult<TripDetailResponse>.NotFound($"Không tìm thấy chuyến đi có mã {tripId}.");
        }

        if (!IsValidStatusTransition(trip.Status, request.Status))
        {
            return ServiceResult<TripDetailResponse>.ValidationError(
                $"Không thể chuyển trạng thái chuyến '{trip.TripCode}' từ '{trip.Status}' sang '{request.Status}'.");
        }

        var activeAssignment = await db.TripAssignments
            .FirstOrDefaultAsync(a => a.TripId == trip.Id && a.IsActive, cancellationToken);

        if (request.Status == TripStatus.CheckedIn && activeAssignment is null)
        {
            return ServiceResult<TripDetailResponse>.ValidationError(
                $"Chuyến '{trip.TripCode}' chưa được phân công xe và tài xế.");
        }

        var now = DateTimeOffset.UtcNow;
        trip.Status = request.Status;

        if (request.Status == TripStatus.Completed)
        {
            trip.ActualArrivalTime = now;
            trip.ActualDistanceKm = request.ActualDistanceKm ?? trip.PlannedDistanceKm;
            await ReleaseResourcesIfIdleAsync(activeAssignment, trip.Id, cancellationToken);
            routingService.InvalidateTripMemoryCache(trip.Id);
        }
        else if (request.Status == TripStatus.Cancelled)
        {
            if (activeAssignment is not null)
            {
                activeAssignment.IsActive = false;
                await ReleaseResourcesIfIdleAsync(activeAssignment, trip.Id, cancellationToken);
            }

            // Trả các đơn chưa giao về hàng đợi Pending để điều phối gom lại
            foreach (var order in trip.Orders.Where(o => o.Status is OrderStatus.Assigned or OrderStatus.InTransit))
            {
                order.TripId = null;
                order.StopSequence = null;
                order.Status = OrderStatus.Pending;
            }

            routingService.InvalidateTripMemoryCache(trip.Id);
        }

        await db.SaveChangesAsync(cancellationToken);

        var detail = await BuildTripDetailByIdAsync(trip.Id, null, cancellationToken);
        return ServiceResult<TripDetailResponse>.Ok(
            detail!,
            $"Cập nhật trạng thái chuyến '{trip.TripCode}' sang '{trip.Status}' thành công.");
    }

    public async Task<IReadOnlyList<OrderResponse>> GetAllOrdersAsync(
        int? tripId = null,
        OrderStatus? status = null,
        int? districtId = null,
        string? directionZone = null,
        bool? unassignedOnly = null,
        CancellationToken cancellationToken = default)
    {
        var query = db.ShipmentOrders
            .AsNoTracking()
            .Include(o => o.District)
            .AsQueryable();

        if (tripId.HasValue)
        {
            query = query.Where(o => o.TripId == tripId.Value);
        }

        if (status.HasValue)
        {
            query = query.Where(o => o.Status == status.Value);
        }

        if (districtId.HasValue)
        {
            query = query.Where(o => o.DistrictId == districtId.Value);
        }

        if (!string.IsNullOrWhiteSpace(directionZone))
        {
            var zone = directionZone.Trim().ToLowerInvariant();
            query = query.Where(o => o.District != null && o.District.DirectionZone.ToLower() == zone);
        }

        if (unassignedOnly == true)
        {
            query = query.Where(o => o.TripId == null);
        }

        var orders = await query
            .OrderBy(o => o.StopSequence ?? int.MaxValue)
            .ThenByDescending(o => o.Id)
            .ToListAsync(cancellationToken);

        return orders.Select(MapOrder).ToList();
    }

    public async Task<IReadOnlyList<OrderResponse>> GetOrdersByDriverAsync(
        int driverId,
        OrderStatus? status = null,
        CancellationToken cancellationToken = default)
    {
        var tripIds = await db.TripAssignments
            .AsNoTracking()
            .Where(a => a.DriverId == driverId && a.IsActive)
            .Select(a => a.TripId)
            .Distinct()
            .ToListAsync(cancellationToken);

        if (tripIds.Count == 0)
        {
            return [];
        }

        var query = db.ShipmentOrders
            .AsNoTracking()
            .Include(o => o.District)
            .Where(o => o.TripId.HasValue && tripIds.Contains(o.TripId.Value));

        if (status.HasValue)
        {
            query = query.Where(o => o.Status == status.Value);
        }

        var orders = await query
            .OrderBy(o => o.TripId)
            .ThenBy(o => o.StopSequence ?? int.MaxValue)
            .ThenByDescending(o => o.CreatedAt)
            .ToListAsync(cancellationToken);

        return orders.Select(MapOrder).ToList();
    }

    public async Task<ServiceResult<OrderResponse>> CreateOrderAsync(
        CreateOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        var district = await db.Districts
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == request.DistrictId, cancellationToken);

        if (district is null)
        {
            return ServiceResult<OrderResponse>.NotFound($"Không tìm thấy Quận/Huyện có mã {request.DistrictId}.");
        }

        int? stopSequence = request.StopSequence;

        if (request.TripId.HasValue)
        {
            var trip = await db.Trips
                .Include(t => t.Orders)
                .FirstOrDefaultAsync(t => t.Id == request.TripId.Value, cancellationToken);

            if (trip is null)
            {
                return ServiceResult<OrderResponse>.NotFound($"Không tìm thấy chuyến đi có mã {request.TripId.Value}.");
            }

            if (trip.Status is TripStatus.Completed or TripStatus.Cancelled)
            {
                return ServiceResult<OrderResponse>.ValidationError(
                    $"Không thể thêm đơn hàng vào chuyến '{trip.TripCode}' đã kết thúc/hủy.");
            }

            var assignment = await db.TripAssignments
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.TripId == trip.Id && a.IsActive, cancellationToken);

            if (assignment is not null)
            {
                var vehicle = await db.Vehicles
                    .AsNoTracking()
                    .FirstOrDefaultAsync(v => v.Id == assignment.VehicleId, cancellationToken);

                if (vehicle is not null)
                {
                    var currentWeightKg = trip.Orders
                        .Where(o => o.Status != OrderStatus.Failed)
                        .Sum(o => o.CargoWeightKg);

                    var maxPayloadKg = vehicle.PayloadCapacityTons * 1000m;
                    if (currentWeightKg + request.CargoWeightKg > maxPayloadKg)
                    {
                        return ServiceResult<OrderResponse>.ValidationError(
                            $"Vượt tải trọng xe '{vehicle.LicensePlate}' (tối đa {maxPayloadKg:N0} kg; hiện có {currentWeightKg:N0} kg, thêm {request.CargoWeightKg:N0} kg).");
                    }
                }
            }

            stopSequence ??= (trip.Orders.Max(o => o.StopSequence) ?? 0) + 1;
        }

        var orderCode = await GenerateOrderCodeAsync(cancellationToken);
        var order = new ShipmentOrder
        {
            OrderCode = orderCode,
            TripId = request.TripId,
            StopSequence = stopSequence,
            DistrictId = request.DistrictId,
            WardCode = request.WardCode?.Trim(),
            CustomerName = request.CustomerName.Trim(),
            CustomerPhone = request.CustomerPhone.Trim(),
            DeliveryAddress = request.DeliveryAddress.Trim(),
            DeliveryLat = request.DeliveryLat,
            DeliveryLng = request.DeliveryLng,
            CargoDescription = request.CargoDescription.Trim(),
            CargoWeightKg = request.CargoWeightKg,
            Status = request.TripId.HasValue ? OrderStatus.Assigned : OrderStatus.Pending,
            CreatedAt = DateTimeOffset.UtcNow
        };

        db.ShipmentOrders.Add(order);
        await db.SaveChangesAsync(cancellationToken);

        order.District = district;
        return ServiceResult<OrderResponse>.Ok(MapOrder(order), "Tạo đơn hàng nguyên liệu cà phê thành công.");
    }

    public async Task<ServiceResult<OrderResponse>> UpdateOrderStatusAsync(
        int orderId,
        OrderStatus status,
        CancellationToken cancellationToken = default)
    {
        var order = await db.ShipmentOrders
            .Include(o => o.District)
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);

        if (order is null)
        {
            return ServiceResult<OrderResponse>.NotFound($"Không tìm thấy đơn hàng có mã {orderId}.");
        }

        order.Status = status;
        if (status == OrderStatus.Delivered)
        {
            order.DeliveredAt = DateTimeOffset.UtcNow;
        }

        await db.SaveChangesAsync(cancellationToken);
        return ServiceResult<OrderResponse>.Ok(MapOrder(order), "Cập nhật trạng thái đơn hàng thành công.");
    }

    public async Task<ServiceResult<OrderResponse>> UpdateOrderAsync(
        int orderId,
        UpdateOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        var order = await db.ShipmentOrders
            .Include(o => o.District)
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);

        if (order is null)
        {
            return ServiceResult<OrderResponse>.NotFound($"Không tìm thấy đơn hàng có mã {orderId}.");
        }

        if (request.DistrictId.HasValue && request.DistrictId.Value != order.DistrictId)
        {
            var dist = await db.Districts.FirstOrDefaultAsync(d => d.Id == request.DistrictId.Value, cancellationToken);
            if (dist is null)
            {
                return ServiceResult<OrderResponse>.NotFound($"Không tìm thấy Quận/Huyện mã {request.DistrictId.Value}.");
            }
            order.DistrictId = dist.Id;
            order.District = dist;
        }

        order.CustomerName = request.CustomerName.Trim();
        order.CustomerPhone = request.CustomerPhone.Trim();
        order.DeliveryAddress = request.DeliveryAddress.Trim();
        if (request.DeliveryLat.HasValue) order.DeliveryLat = request.DeliveryLat.Value;
        if (request.DeliveryLng.HasValue) order.DeliveryLng = request.DeliveryLng.Value;
        order.CargoDescription = request.CargoDescription.Trim();
        order.CargoWeightKg = request.CargoWeightKg;
        order.Status = request.Status;

        if (request.Status == OrderStatus.Delivered && !order.DeliveredAt.HasValue)
        {
            order.DeliveredAt = DateTimeOffset.UtcNow;
        }

        await db.SaveChangesAsync(cancellationToken);
        return ServiceResult<OrderResponse>.Ok(MapOrder(order), $"Đã cập nhật đơn {order.OrderCode}.");
    }

    public async Task<ServiceResult<string>> DeleteOrderAsync(
        int orderId,
        CancellationToken cancellationToken = default)
    {
        var order = await db.ShipmentOrders.FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);
        if (order is null)
        {
            return ServiceResult<string>.NotFound($"Không tìm thấy đơn hàng có mã {orderId}.");
        }

        var code = order.OrderCode;
        var tripId = order.TripId;
        db.ShipmentOrders.Remove(order);
        await db.SaveChangesAsync(cancellationToken);

        if (tripId.HasValue)
        {
            routingService.InvalidateTripMemoryCache(tripId.Value);
        }

        return ServiceResult<string>.Ok("OK", $"Đã xóa đơn hàng {code}.");
    }

    private async Task ApplyRouteEstimateToTripAndStopsAsync(
        int tripId,
        ComputedRouteResult route,
        CancellationToken cancellationToken)
    {
        var trip = await db.Trips
            .Include(t => t.Orders)
            .FirstOrDefaultAsync(t => t.Id == tripId, cancellationToken);

        if (trip is null) return;

        var startReference = trip.ActualDepartureTime ?? trip.PlannedDepartureTime;
        var effectiveMinutes = Math.Max(1, (int)Math.Ceiling(route.EffectiveDurationSeconds / 60.0));
        var delayMinutes = (int)Math.Round(route.DelaySeconds / 60.0, MidpointRounding.AwayFromZero);

        trip.EstimatedDurationMinutes = effectiveMinutes;
        trip.EstimatedArrivalTime = startReference.AddSeconds(route.EffectiveDurationSeconds);
        trip.LastBroadcastEtaUtc = trip.EstimatedArrivalTime;
        trip.LastDelayMinutes = delayMinutes;
        trip.CongestionFactor = route.BaseDurationSeconds > 0
            ? Math.Round((decimal)route.EffectiveDurationSeconds / route.BaseDurationSeconds, 2, MidpointRounding.AwayFromZero)
            : 1.00m;

        trip.TrafficAdvisoryMessage = delayMinutes >= 2
            ? route.ActiveCongestionZonesHit.Count > 0
                ? $"Đường qua {route.ActiveCongestionZonesHit[0]} đang đông, +{delayMinutes} phút"
                : $"Đường phía trước hơi đông (giờ cao điểm), +{delayMinutes} phút"
            : null;

        // Ước tính mốc ETA tới từng điểm dừng theo tỷ lệ quãng đường tích lũy
        var stops = trip.Orders
            .Where(o => o.Status != OrderStatus.Failed)
            .OrderBy(o => o.StopSequence ?? int.MaxValue)
            .ThenBy(o => o.Id)
            .ToList();

        if (stops.Count > 0)
        {
            var legDistances = new List<double>(stops.Count);
            double prevLat = trip.OriginLat;
            double prevLng = trip.OriginLng;
            double sumKm = 0.0;

            foreach (var stop in stops)
            {
                var d = HaversineKm(prevLat, prevLng, stop.DeliveryLat, stop.DeliveryLng);
                sumKm += Math.Max(0.2, d);
                legDistances.Add(sumKm);
                prevLat = stop.DeliveryLat;
                prevLng = stop.DeliveryLng;
            }

            for (int i = 0; i < stops.Count; i++)
            {
                var ratio = sumKm > 0.001 ? legDistances[i] / sumKm : 1.0;
                stops[i].EstimatedArrivalAtStopUtc = startReference.AddSeconds(route.EffectiveDurationSeconds * ratio);
            }
        }

        // Cập nhật khung giờ ShiftEnd nếu chuyến đã gán xe/tài xế
        var activeAssign = await db.TripAssignments.FirstOrDefaultAsync(a => a.TripId == trip.Id && a.IsActive, cancellationToken);
        if (activeAssign is not null)
        {
            activeAssign.ShiftEnd = trip.EstimatedArrivalTime.AddMinutes(TurnaroundBufferMinutes);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<(ServiceResult<TripDetailResponse>? Error, Vehicle? Vehicle, Driver? Driver)> ValidateAssignmentRulesAsync(
        Trip targetTrip,
        int vehicleId,
        int driverId,
        decimal extraCargoWeightKg,
        CancellationToken cancellationToken)
    {
        var vehicle = await db.Vehicles.FirstOrDefaultAsync(v => v.Id == vehicleId, cancellationToken);
        if (vehicle is null)
        {
            return (ServiceResult<TripDetailResponse>.NotFound($"Không tìm thấy xe tải có mã {vehicleId}."), null, null);
        }

        var driver = await db.Drivers.FirstOrDefaultAsync(d => d.Id == driverId, cancellationToken);
        if (driver is null)
        {
            return (ServiceResult<TripDetailResponse>.NotFound($"Không tìm thấy tài xế có mã {driverId}."), null, null);
        }

        if (vehicle.Status == VehicleStatus.Maintenance)
        {
            return (ServiceResult<TripDetailResponse>.Conflict($"Xe '{vehicle.LicensePlate}' đang bảo trì, không thể phân công."), null, null);
        }

        if (driver.Status == DriverStatus.OffDuty)
        {
            return (ServiceResult<TripDetailResponse>.Conflict($"Tài xế '{driver.FullName}' đang nghỉ ca (OffDuty)."), null, null);
        }

        var todayVn = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        if (driver.LicenseExpiryDate < todayVn)
        {
            return (ServiceResult<TripDetailResponse>.ValidationError(
                $"GPLX của tài xế '{driver.FullName}' đã hết hạn ngày {driver.LicenseExpiryDate:yyyy-MM-dd}."), null, null);
        }

        if (driver.LicenseClass < vehicle.RequiredLicenseClass)
        {
            return (ServiceResult<TripDetailResponse>.ValidationError(
                $"Tài xế '{driver.FullName}' có bằng hạng {driver.LicenseClass}, không đủ điều kiện lái xe '{vehicle.LicensePlate}' (yêu cầu từ hạng {vehicle.RequiredLicenseClass})."), null, null);
        }

        decimal existingCargoKg = 0m;
        if (targetTrip.Id > 0)
        {
            existingCargoKg = await db.ShipmentOrders
                .AsNoTracking()
                .Where(o => o.TripId == targetTrip.Id && o.Status != OrderStatus.Failed)
                .SumAsync(o => (decimal?)o.CargoWeightKg, cancellationToken) ?? 0m;
        }

        var totalCargoKg = existingCargoKg + extraCargoWeightKg;
        var maxPayloadKg = vehicle.PayloadCapacityTons * 1000m;
        if (totalCargoKg > maxPayloadKg)
        {
            return (ServiceResult<TripDetailResponse>.ValidationError(
                $"Tổng khối lượng hàng của chuyến ({totalCargoKg:N0} kg) vượt tải trọng tối đa của xe '{vehicle.LicensePlate}' ({maxPayloadKg:N0} kg)."), null, null);
        }

        var newStart = targetTrip.PlannedDepartureTime;
        var newEnd = targetTrip.EstimatedArrivalTime.AddMinutes(TurnaroundBufferMinutes);

        var candidateAssignments = await db.TripAssignments
            .AsNoTracking()
            .Where(a => a.IsActive && a.TripId != targetTrip.Id && (a.VehicleId == vehicle.Id || a.DriverId == driver.Id))
            .Join(
                db.Trips.AsNoTracking().Where(t => t.Status != TripStatus.Completed && t.Status != TripStatus.Cancelled),
                a => a.TripId,
                t => t.Id,
                (a, t) => new { Assignment = a, TripCode = t.TripCode })
            .ToListAsync(cancellationToken);

        foreach (var item in candidateAssignments)
        {
            var overlaps = newStart < item.Assignment.ShiftEnd && item.Assignment.ShiftStart < newEnd;
            if (!overlaps) continue;

            if (item.Assignment.VehicleId == vehicle.Id)
            {
                return (ServiceResult<TripDetailResponse>.Conflict(
                    $"Trùng lịch xe: xe '{vehicle.LicensePlate}' đã được phân công cho chuyến '{item.TripCode}'."), null, null);
            }

            if (item.Assignment.DriverId == driver.Id)
            {
                return (ServiceResult<TripDetailResponse>.Conflict(
                    $"Trùng lịch tài xế: tài xế '{driver.FullName}' đã được phân công cho chuyến '{item.TripCode}'."), null, null);
            }
        }

        return (null, vehicle, driver);
    }

    private async Task ReleaseResourcesIfIdleAsync(
        TripAssignment? assignment,
        int excludedTripId,
        CancellationToken cancellationToken)
    {
        if (assignment is null) return;

        var vehicleStillRunning = await db.TripAssignments
            .AsNoTracking()
            .Where(a => a.IsActive && a.VehicleId == assignment.VehicleId && a.TripId != excludedTripId)
            .Join(db.Trips.AsNoTracking(), a => a.TripId, t => t.Id, (a, t) => t.Status)
            .AnyAsync(s => s == TripStatus.InProgress, cancellationToken);

        if (!vehicleStillRunning)
        {
            var vehicle = await db.Vehicles.FirstOrDefaultAsync(v => v.Id == assignment.VehicleId, cancellationToken);
            if (vehicle is not null && vehicle.Status == VehicleStatus.InTransit)
            {
                vehicle.Status = VehicleStatus.Available;
            }
        }

        var driverStillRunning = await db.TripAssignments
            .AsNoTracking()
            .Where(a => a.IsActive && a.DriverId == assignment.DriverId && a.TripId != excludedTripId)
            .Join(db.Trips.AsNoTracking(), a => a.TripId, t => t.Id, (a, t) => t.Status)
            .AnyAsync(s => s == TripStatus.InProgress, cancellationToken);

        if (!driverStillRunning)
        {
            var driver = await db.Drivers.FirstOrDefaultAsync(d => d.Id == assignment.DriverId, cancellationToken);
            if (driver is not null && driver.Status == DriverStatus.OnTrip)
            {
                driver.Status = DriverStatus.Available;
            }
        }
    }

    private async Task<TripDetailResponse?> BuildTripDetailByIdAsync(
        int tripId,
        ComputedRouteResult? cachedRoute,
        CancellationToken cancellationToken)
    {
        var trip = await db.Trips
            .AsNoTracking()
            .Include(t => t.PrimaryDistrict)
            .Include(t => t.Orders)
                .ThenInclude(o => o.District)
            .FirstOrDefaultAsync(t => t.Id == tripId, cancellationToken);

        if (trip is null) return null;
        return await BuildTripDetailAsync(trip, cachedRoute, cancellationToken);
    }

    private async Task<TripDetailResponse> BuildTripDetailAsync(
        Trip trip,
        ComputedRouteResult? cachedRoute,
        CancellationToken cancellationToken)
    {
        var assignment = await db.TripAssignments
            .AsNoTracking()
            .Where(a => a.TripId == trip.Id && a.IsActive)
            .OrderByDescending(a => a.AssignedAt)
            .FirstOrDefaultAsync(cancellationToken);

        Vehicle? vehicle = null;
        Driver? driver = null;

        if (assignment is not null)
        {
            vehicle = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(v => v.Id == assignment.VehicleId, cancellationToken);
            driver = await db.Drivers.AsNoTracking().FirstOrDefaultAsync(d => d.Id == assignment.DriverId, cancellationToken);
        }

        return MapTripDetail(trip, assignment, vehicle, driver, cachedRoute);
    }

    private async Task<string> GenerateTripCodeAsync(CancellationToken cancellationToken)
    {
        var count = await db.Trips.CountAsync(cancellationToken);
        var vnNow = DateTime.UtcNow.AddHours(7);
        var candidate = $"TR-CF-{vnNow:yyMMdd}-{count + 1:000}";

        while (await db.Trips.AsNoTracking().AnyAsync(t => t.TripCode == candidate, cancellationToken))
        {
            count++;
            candidate = $"TR-CF-{vnNow:yyMMdd}-{count + 1:000}";
        }

        return candidate;
    }

    private async Task<string> GenerateOrderCodeAsync(CancellationToken cancellationToken)
    {
        var count = await db.ShipmentOrders.CountAsync(cancellationToken);
        var candidate = $"ORD-CF-{count + 1:000}";

        while (await db.ShipmentOrders.AsNoTracking().AnyAsync(o => o.OrderCode == candidate, cancellationToken))
        {
            count++;
            candidate = $"ORD-CF-{count + 1:000}";
        }

        return candidate;
    }

    private static List<ShipmentOrder> OrderByNearestNeighbor(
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
                var d = HaversineKm(curLat, curLng, remaining[i].DeliveryLat, remaining[i].DeliveryLng);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestIdx = i;
                }
            }

            var chosen = remaining[bestIdx];
            ordered.Add(chosen);
            remaining.RemoveAt(bestIdx);
            curLat = chosen.DeliveryLat;
            curLng = chosen.DeliveryLng;
        }

        return ordered;
    }

    private static double EstimateMultiStopDistanceKm(
        double startLat,
        double startLng,
        List<ShipmentOrder> stops)
    {
        double total = 0.0;
        double curLat = startLat;
        double curLng = startLng;

        foreach (var s in stops)
        {
            total += HaversineKm(curLat, curLng, s.DeliveryLat, s.DeliveryLng) * 1.25;
            curLat = s.DeliveryLat;
            curLng = s.DeliveryLng;
        }

        return Math.Max(0.5, total);
    }

    private static double HaversineKm(double lat1, double lon1, double lat2, double lon2)
    {
        static double ToRad(double deg) => deg * Math.PI / 180.0;
        var dLat = ToRad(lat2 - lat1);
        var dLon = ToRad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(ToRad(lat1)) * Math.Cos(ToRad(lat2)) *
                Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return EarthRadiusKm * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    private static bool IsValidStatusTransition(TripStatus current, TripStatus next) => (current, next) switch
    {
        (TripStatus.Scheduled, TripStatus.CheckedIn) => true,
        (TripStatus.Scheduled, TripStatus.InProgress) => true,
        (TripStatus.Scheduled, TripStatus.Cancelled) => true,
        (TripStatus.CheckedIn, TripStatus.InProgress) => true,
        (TripStatus.CheckedIn, TripStatus.Cancelled) => true,
        (TripStatus.InProgress, TripStatus.Completed) => true,
        (TripStatus.InProgress, TripStatus.Cancelled) => true,
        _ => false
    };

    private static TripDetailResponse MapTripDetail(
        Trip trip,
        TripAssignment? assignment,
        Vehicle? vehicle,
        Driver? driver,
        ComputedRouteResult? cachedRoute)
    {
        TripAssignmentResponse? assignmentDto = null;
        if (assignment is not null)
        {
            assignmentDto = new TripAssignmentResponse
            {
                Id = assignment.Id,
                TripId = assignment.TripId,
                VehicleId = assignment.VehicleId,
                VehicleLicensePlate = vehicle?.LicensePlate ?? "N/A",
                VehiclePayloadTons = vehicle?.PayloadCapacityTons ?? 0m,
                DriverId = assignment.DriverId,
                DriverFullName = driver?.FullName ?? "N/A",
                DriverLicenseClass = driver?.LicenseClass ?? LicenseClass.B2,
                ShiftStart = assignment.ShiftStart,
                ShiftEnd = assignment.ShiftEnd,
                IsActive = assignment.IsActive
            };
        }

        var orders = trip.Orders
            .OrderBy(o => o.StopSequence ?? int.MaxValue)
            .ThenBy(o => o.Id)
            .Select(MapOrder)
            .ToList();

        return new TripDetailResponse
        {
            Id = trip.Id,
            TripCode = trip.TripCode,
            PrimaryDistrictId = trip.PrimaryDistrictId,
            PrimaryDistrictName = trip.PrimaryDistrict?.Name,
            OriginAddress = trip.OriginAddress,
            OriginLat = trip.OriginLat,
            OriginLng = trip.OriginLng,
            DestinationAddress = trip.DestinationAddress,
            DestinationLat = trip.DestinationLat,
            DestinationLng = trip.DestinationLng,
            PlannedDepartureTime = trip.PlannedDepartureTime,
            ActualDepartureTime = trip.ActualDepartureTime,
            EstimatedArrivalTime = trip.EstimatedArrivalTime,
            ActualArrivalTime = trip.ActualArrivalTime,
            PlannedDistanceKm = trip.PlannedDistanceKm,
            ActualDistanceKm = trip.ActualDistanceKm,
            CongestionFactor = trip.CongestionFactor,
            EstimatedDurationMinutes = trip.EstimatedDurationMinutes,
            EtaSource = trip.EtaSource,
            SelectedRouteName = trip.SelectedRouteName,
            BaseDistanceMeters = trip.BaseDistanceMeters,
            BaseDurationSeconds = trip.BaseDurationSeconds,
            RouteProvider = trip.RouteProvider,
            RouteCachedAtUtc = trip.RouteCachedAtUtc,
            RouteRerouteCount = trip.RouteRerouteCount,
            SmoothedSpeedKmh = trip.SmoothedSpeedKmh,
            LastBroadcastEtaUtc = trip.LastBroadcastEtaUtc,
            LastDelayMinutes = trip.LastDelayMinutes,
            TrafficAdvisoryMessage = trip.TrafficAdvisoryMessage,
            Status = trip.Status,
            Notes = trip.Notes,
            ActiveAssignment = assignmentDto,
            Orders = orders,
            TotalCargoWeightKg = orders.Where(o => o.Status != OrderStatus.Failed).Sum(o => o.CargoWeightKg),
            CachedRoute = cachedRoute
        };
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
