using quanlychuyenxe_nhom3.Data;
using quanlychuyenxe_nhom3.DTOs.Common;
using quanlychuyenxe_nhom3.DTOs.Fuel;
using quanlychuyenxe_nhom3.DTOs.Routes;
using quanlychuyenxe_nhom3.DTOs.Trips;
using quanlychuyenxe_nhom3.Models.Entities;
using quanlychuyenxe_nhom3.Models.Enums;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Services.Implementations;

public class InMemoryTripService(
    InMemoryFleetStore store,
    IEtaCalculationService etaService,
    IFuelExpenseService fuelExpenseService) : ITripService
{
    private const int TurnaroundBufferMinutes = 30;

    public IReadOnlyList<TripDetailResponse> GetAllTrips(TripStatus? status = null)
    {
        lock (store.SyncRoot)
        {
            var query = store.Trips.AsEnumerable();
            if (status.HasValue)
            {
                query = query.Where(t => t.Status == status.Value);
            }

            return query
                .OrderByDescending(t => t.PlannedDepartureTime)
                .Select(MapTripDetail)
                .ToList();
        }
    }

    public ServiceResult<TripDetailResponse> GetTripById(int id)
    {
        lock (store.SyncRoot)
        {
            var trip = store.Trips.FirstOrDefault(t => t.Id == id);
            return trip is null
                ? ServiceResult<TripDetailResponse>.NotFound($"Không tìm thấy chuyến đi có mã {id}.")
                : ServiceResult<TripDetailResponse>.Ok(MapTripDetail(trip));
        }
    }

    public ServiceResult<TripDetailResponse> CreateTrip(CreateTripRequest request)
    {
        if (request.VehicleId.HasValue != request.DriverId.HasValue)
        {
            return ServiceResult<TripDetailResponse>.ValidationError(
                "Nếu phân công ngay khi tạo chuyến, vui lòng cung cấp đủ cả VehicleId và DriverId.");
        }

        var eta = etaService.EstimateOffline(new EtaEstimateRequest
        {
            DistanceKm = request.PlannedDistanceKm,
            DepartureTime = request.PlannedDepartureTime,
            IsHighway = request.IsHighway
        });

        lock (store.SyncRoot)
        {
            var nextId = store.NextTripId();
            var trip = new Trip
            {
                Id = nextId,
                TripCode = $"TR-{DateTime.UtcNow.AddHours(7):yyyy}-{nextId:000}",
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
                var validationError = ValidateAssignmentRules(
                    trip,
                    request.VehicleId.Value,
                    request.DriverId.Value,
                    out var vehicle,
                    out var driver);

                if (validationError is not null)
                {
                    return validationError;
                }

                store.Trips.Add(trip);
                store.TripAssignments.Add(new TripAssignment
                {
                    Id = store.NextAssignmentId(),
                    TripId = trip.Id,
                    VehicleId = vehicle!.Id,
                    DriverId = driver!.Id,
                    ShiftStart = trip.PlannedDepartureTime,
                    ShiftEnd = trip.EstimatedArrivalTime.AddMinutes(TurnaroundBufferMinutes),
                    AssignedAt = DateTimeOffset.UtcNow,
                    IsActive = true
                });

                return ServiceResult<TripDetailResponse>.Ok(
                    MapTripDetail(trip),
                    "Tạo chuyến đi, dự kiến ETA và phân công xe/tài xế thành công.");
            }

            store.Trips.Add(trip);
            return ServiceResult<TripDetailResponse>.Ok(
                MapTripDetail(trip),
                "Tạo chuyến đi và tính dự kiến ETA thành công.");
        }
    }

    public ServiceResult<TripDetailResponse> AssignVehicleAndDriver(int tripId, AssignTripRequest request)
    {
        lock (store.SyncRoot)
        {
            var trip = store.Trips.FirstOrDefault(t => t.Id == tripId);
            if (trip is null)
            {
                return ServiceResult<TripDetailResponse>.NotFound($"Không tìm thấy chuyến đi có mã {tripId}.");
            }

            if (trip.Status is TripStatus.Completed or TripStatus.Cancelled)
            {
                return ServiceResult<TripDetailResponse>.ValidationError(
                    $"Chuyến '{trip.TripCode}' đã ở trạng thái {trip.Status}, không thể phân công lại.");
            }

            var validationError = ValidateAssignmentRules(
                trip,
                request.VehicleId,
                request.DriverId,
                out var vehicle,
                out var driver);

            if (validationError is not null)
            {
                return validationError;
            }

            // Vô hiệu hóa phân công cũ của chuyến này (nếu đổi xe/đổi tài xế trước khi chạy)
            foreach (var oldAssignment in store.TripAssignments.Where(a => a.TripId == trip.Id && a.IsActive))
            {
                oldAssignment.IsActive = false;
            }

            store.TripAssignments.Add(new TripAssignment
            {
                Id = store.NextAssignmentId(),
                TripId = trip.Id,
                VehicleId = vehicle!.Id,
                DriverId = driver!.Id,
                ShiftStart = trip.PlannedDepartureTime,
                ShiftEnd = trip.EstimatedArrivalTime.AddMinutes(TurnaroundBufferMinutes),
                AssignedAt = DateTimeOffset.UtcNow,
                IsActive = true
            });

            return ServiceResult<TripDetailResponse>.Ok(
                MapTripDetail(trip),
                $"Phân công xe '{vehicle.LicensePlate}' và tài xế '{driver.FullName}' cho chuyến '{trip.TripCode}' thành công.");
        }
    }

    public ServiceResult<TripDetailResponse> UpdateTripStatus(int tripId, UpdateTripStatusRequest request)
    {
        lock (store.SyncRoot)
        {
            var trip = store.Trips.FirstOrDefault(t => t.Id == tripId);
            if (trip is null)
            {
                return ServiceResult<TripDetailResponse>.NotFound($"Không tìm thấy chuyến đi có mã {tripId}.");
            }

            if (!IsValidStatusTransition(trip.Status, request.Status))
            {
                return ServiceResult<TripDetailResponse>.ValidationError(
                    $"Không thể chuyển trạng thái chuyến '{trip.TripCode}' từ '{trip.Status}' sang '{request.Status}'.");
            }

            var activeAssignment = store.TripAssignments.FirstOrDefault(a => a.TripId == trip.Id && a.IsActive);
            if (request.Status is TripStatus.CheckedIn or TripStatus.InProgress && activeAssignment is null)
            {
                return ServiceResult<TripDetailResponse>.ValidationError(
                    $"Chuyến '{trip.TripCode}' chưa được phân công xe và tài xế.");
            }

            var now = DateTimeOffset.UtcNow;
            trip.Status = request.Status;

            if (request.Status == TripStatus.InProgress)
            {
                trip.ActualDepartureTime ??= now;
                if (activeAssignment is not null)
                {
                    var vehicle = store.Vehicles.FirstOrDefault(v => v.Id == activeAssignment.VehicleId);
                    var driver = store.Drivers.FirstOrDefault(d => d.Id == activeAssignment.DriverId);
                    if (vehicle is not null) vehicle.Status = VehicleStatus.InTransit;
                    if (driver is not null) driver.Status = DriverStatus.OnTrip;
                }

                foreach (var order in store.Orders.Where(o => o.TripId == trip.Id && o.Status == OrderStatus.Pending))
                {
                    order.Status = OrderStatus.InTransit;
                }
            }
            else if (request.Status == TripStatus.Completed)
            {
                trip.ActualArrivalTime = now;
                trip.ActualDistanceKm = request.ActualDistanceKm ?? trip.PlannedDistanceKm;

                ReleaseResourcesIfIdle(activeAssignment, trip.Id);

                // Tự động chốt chi phí xăng/dầu khi chuyến hoàn thành
                if (activeAssignment is not null)
                {
                    fuelExpenseService.CalculateOrUpdateTripExpense(new CalculateFuelExpenseRequest
                    {
                        TripId = trip.Id,
                        ActualDistanceKm = trip.ActualDistanceKm
                    });
                }
            }
            else if (request.Status == TripStatus.Cancelled)
            {
                if (activeAssignment is not null)
                {
                    activeAssignment.IsActive = false;
                    ReleaseResourcesIfIdle(activeAssignment, trip.Id);
                }
            }

            return ServiceResult<TripDetailResponse>.Ok(
                MapTripDetail(trip),
                $"Cập nhật trạng thái chuyến '{trip.TripCode}' sang '{trip.Status}' thành công.");
        }
    }

    public IReadOnlyList<OrderResponse> GetAllOrders(int? tripId = null, OrderStatus? status = null)
    {
        lock (store.SyncRoot)
        {
            var query = store.Orders.AsEnumerable();
            if (tripId.HasValue)
            {
                query = query.Where(o => o.TripId == tripId.Value);
            }

            if (status.HasValue)
            {
                query = query.Where(o => o.Status == status.Value);
            }

            return query.OrderByDescending(o => o.Id).Select(MapOrder).ToList();
        }
    }

    public ServiceResult<OrderResponse> CreateOrder(CreateOrderRequest request)
    {
        lock (store.SyncRoot)
        {
            if (request.TripId.HasValue)
            {
                var trip = store.Trips.FirstOrDefault(t => t.Id == request.TripId.Value);
                if (trip is null)
                {
                    return ServiceResult<OrderResponse>.NotFound($"Không tìm thấy chuyến đi có mã {request.TripId.Value}.");
                }

                if (trip.Status is TripStatus.Completed or TripStatus.Cancelled)
                {
                    return ServiceResult<OrderResponse>.ValidationError(
                        $"Không thể thêm đơn hàng vào chuyến '{trip.TripCode}' đã kết thúc/hủy.");
                }

                // Kiểm tra quá tải nếu chuyến đã phân công xe
                var assignment = store.TripAssignments.FirstOrDefault(a => a.TripId == trip.Id && a.IsActive);
                if (assignment is not null)
                {
                    var vehicle = store.Vehicles.FirstOrDefault(v => v.Id == assignment.VehicleId);
                    if (vehicle is not null)
                    {
                        var currentWeightKg = store.Orders
                            .Where(o => o.TripId == trip.Id && o.Status != OrderStatus.Failed)
                            .Sum(o => o.CargoWeightKg);

                        var maxPayloadKg = vehicle.PayloadCapacityTons * 1000m;
                        if (currentWeightKg + request.CargoWeightKg > maxPayloadKg)
                        {
                            return ServiceResult<OrderResponse>.ValidationError(
                                $"Vượt tải trọng xe '{vehicle.LicensePlate}' (tối đa {maxPayloadKg:N0} kg; hiện có {currentWeightKg:N0} kg, thêm {request.CargoWeightKg:N0} kg).");
                        }
                    }
                }
            }

            var nextId = store.NextOrderId();
            var order = new ShipmentOrder
            {
                Id = nextId,
                OrderCode = $"ORD-{DateTime.UtcNow.AddHours(7):yyyy}-{nextId:000}",
                TripId = request.TripId,
                StopSequence = request.StopSequence,
                DistrictId = request.DistrictId,
                WardCode = request.WardCode?.Trim(),
                CustomerName = request.CustomerName.Trim(),
                CustomerPhone = request.CustomerPhone.Trim(),
                DeliveryAddress = request.DeliveryAddress.Trim(),
                DeliveryLat = request.DeliveryLat,
                DeliveryLng = request.DeliveryLng,
                CargoDescription = request.CargoDescription.Trim(),
                CargoWeightKg = request.CargoWeightKg,
                Status = OrderStatus.Pending,
                CreatedAt = DateTimeOffset.UtcNow
            };

            store.Orders.Add(order);
            return ServiceResult<OrderResponse>.Ok(MapOrder(order), "Tạo đơn hàng thành công.");
        }
    }

    public ServiceResult<OrderResponse> UpdateOrderStatus(int orderId, OrderStatus status)
    {
        lock (store.SyncRoot)
        {
            var order = store.Orders.FirstOrDefault(o => o.Id == orderId);
            if (order is null)
            {
                return ServiceResult<OrderResponse>.NotFound($"Không tìm thấy đơn hàng có mã {orderId}.");
            }

            order.Status = status;
            if (status == OrderStatus.Delivered)
            {
                order.DeliveredAt = DateTimeOffset.UtcNow;
            }

            return ServiceResult<OrderResponse>.Ok(MapOrder(order), "Cập nhật trạng thái đơn hàng thành công.");
        }
    }

    private ServiceResult<TripDetailResponse>? ValidateAssignmentRules(
        Trip targetTrip,
        int vehicleId,
        int driverId,
        out Vehicle? vehicle,
        out Driver? driver)
    {
        vehicle = store.Vehicles.FirstOrDefault(v => v.Id == vehicleId);
        if (vehicle is null)
        {
            driver = null;
            return ServiceResult<TripDetailResponse>.NotFound($"Không tìm thấy xe tải có mã {vehicleId}.");
        }

        driver = store.Drivers.FirstOrDefault(d => d.Id == driverId);
        if (driver is null)
        {
            return ServiceResult<TripDetailResponse>.NotFound($"Không tìm thấy tài xế có mã {driverId}.");
        }

        if (vehicle.Status == VehicleStatus.Maintenance)
        {
            return ServiceResult<TripDetailResponse>.Conflict(
                $"Xe '{vehicle.LicensePlate}' đang bảo trì, không thể phân công.");
        }

        if (driver.Status == DriverStatus.OffDuty)
        {
            return ServiceResult<TripDetailResponse>.Conflict(
                $"Tài xế '{driver.FullName}' đang ở trạng thái nghỉ ca (OffDuty).");
        }

        // 1. Kiểm tra hạn GPLX
        var todayVn = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        if (driver.LicenseExpiryDate < todayVn)
        {
            return ServiceResult<TripDetailResponse>.ValidationError(
                $"GPLX của tài xế '{driver.FullName}' đã hết hạn ngày {driver.LicenseExpiryDate:yyyy-MM-dd}.");
        }

        // 2. Kiểm tra hạng GPLX phù hợp tải trọng xe
        if (driver.LicenseClass < vehicle.RequiredLicenseClass)
        {
            return ServiceResult<TripDetailResponse>.ValidationError(
                $"Tài xế '{driver.FullName}' có bằng hạng {driver.LicenseClass}, không đủ điều kiện lái xe '{vehicle.LicensePlate}' ({vehicle.PayloadCapacityTons} tấn, yêu cầu bằng từ hạng {vehicle.RequiredLicenseClass}).");
        }

        // 3. Kiểm tra tải trọng đơn hàng đã gán cho chuyến
        var totalCargoKg = store.Orders
            .Where(o => o.TripId == targetTrip.Id && o.Status != OrderStatus.Failed)
            .Sum(o => o.CargoWeightKg);

        var maxPayloadKg = vehicle.PayloadCapacityTons * 1000m;
        if (totalCargoKg > maxPayloadKg)
        {
            return ServiceResult<TripDetailResponse>.ValidationError(
                $"Tổng khối lượng hàng của chuyến ({totalCargoKg:N0} kg) vượt tải trọng tối đa của xe '{vehicle.LicensePlate}' ({maxPayloadKg:N0} kg).");
        }

        // 4. Chống trùng lịch xe và chống trùng lịch tài xế
        var newStart = targetTrip.PlannedDepartureTime;
        var newEnd = targetTrip.EstimatedArrivalTime.AddMinutes(TurnaroundBufferMinutes);

        foreach (var existing in store.TripAssignments.Where(a => a.IsActive && a.TripId != targetTrip.Id))
        {
            var otherTrip = store.Trips.FirstOrDefault(t => t.Id == existing.TripId);
            if (otherTrip is null || otherTrip.Status is TripStatus.Completed or TripStatus.Cancelled)
            {
                continue;
            }

            var overlaps = newStart < existing.ShiftEnd && existing.ShiftStart < newEnd;
            if (!overlaps)
            {
                continue;
            }

            if (existing.VehicleId == vehicle.Id)
            {
                return ServiceResult<TripDetailResponse>.Conflict(
                    $"Trùng lịch xe: xe '{vehicle.LicensePlate}' đã được phân công cho chuyến '{otherTrip.TripCode}' ({existing.ShiftStart:HH:mm dd/MM} - {existing.ShiftEnd:HH:mm dd/MM}).");
            }

            if (existing.DriverId == driver.Id)
            {
                return ServiceResult<TripDetailResponse>.Conflict(
                    $"Trùng lịch tài xế: tài xế '{driver.FullName}' đã được phân công cho chuyến '{otherTrip.TripCode}' ({existing.ShiftStart:HH:mm dd/MM} - {existing.ShiftEnd:HH:mm dd/MM}).");
            }
        }

        return null;
    }

    private void ReleaseResourcesIfIdle(TripAssignment? assignment, int completedTripId)
    {
        if (assignment is null) return;

        var vehicleStillRunning = store.TripAssignments.Any(a =>
            a.IsActive &&
            a.VehicleId == assignment.VehicleId &&
            a.TripId != completedTripId &&
            store.Trips.Any(t => t.Id == a.TripId && t.Status == TripStatus.InProgress));

        if (!vehicleStillRunning)
        {
            var vehicle = store.Vehicles.FirstOrDefault(v => v.Id == assignment.VehicleId);
            if (vehicle is not null && vehicle.Status == VehicleStatus.InTransit)
            {
                vehicle.Status = VehicleStatus.Available;
            }
        }

        var driverStillRunning = store.TripAssignments.Any(a =>
            a.IsActive &&
            a.DriverId == assignment.DriverId &&
            a.TripId != completedTripId &&
            store.Trips.Any(t => t.Id == a.TripId && t.Status == TripStatus.InProgress));

        if (!driverStillRunning)
        {
            var driver = store.Drivers.FirstOrDefault(d => d.Id == assignment.DriverId);
            if (driver is not null && driver.Status == DriverStatus.OnTrip)
            {
                driver.Status = DriverStatus.Available;
            }
        }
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

    private TripDetailResponse MapTripDetail(Trip trip)
    {
        var assignment = store.TripAssignments.FirstOrDefault(a => a.TripId == trip.Id && a.IsActive);
        TripAssignmentResponse? assignmentDto = null;

        if (assignment is not null)
        {
            var vehicle = store.Vehicles.FirstOrDefault(v => v.Id == assignment.VehicleId);
            var driver = store.Drivers.FirstOrDefault(d => d.Id == assignment.DriverId);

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

        var orders = store.Orders
            .Where(o => o.TripId == trip.Id)
            .OrderBy(o => o.StopSequence ?? int.MaxValue)
            .ThenBy(o => o.Id)
            .Select(MapOrder)
            .ToList();

        return new TripDetailResponse
        {
            Id = trip.Id,
            TripCode = trip.TripCode,
            OriginAddress = trip.OriginAddress,
            DestinationAddress = trip.DestinationAddress,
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
            Status = trip.Status,
            Notes = trip.Notes,
            ActiveAssignment = assignmentDto,
            Orders = orders,
            TotalCargoWeightKg = orders.Where(o => o.Status != OrderStatus.Failed).Sum(o => o.CargoWeightKg)
        };
    }

    private static OrderResponse MapOrder(ShipmentOrder o) => new()
    {
        Id = o.Id,
        OrderCode = o.OrderCode,
        TripId = o.TripId,
        StopSequence = o.StopSequence,
        DistrictId = o.DistrictId,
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
        DeliveredAt = o.DeliveredAt
    };
}
