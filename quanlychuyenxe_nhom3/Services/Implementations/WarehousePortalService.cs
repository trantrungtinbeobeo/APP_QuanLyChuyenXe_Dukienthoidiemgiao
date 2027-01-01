using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using quanlychuyenxe_nhom3.Data;
using quanlychuyenxe_nhom3.DTOs.Common;
using quanlychuyenxe_nhom3.DTOs.Tracking;
using quanlychuyenxe_nhom3.DTOs.Warehouse;
using quanlychuyenxe_nhom3.Hubs;
using quanlychuyenxe_nhom3.Models.Enums;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Services.Implementations;

public class WarehousePortalService(
    AppDbContext db,
    IFleetDemoBoardService fleetBoardService,
    IRoutingService routingService,
    IHubContext<TrackingHub> hubContext) : IWarehousePortalService
{
    private static readonly TimeSpan VietnamOffset = TimeSpan.FromHours(7);
    public const string ReceiveScheduleUpdatedEvent = "ReceiveScheduleUpdated";

    public async Task<DailyScheduleResponse> GetDailyScheduleAsync(
        DateOnly? dateVn,
        CancellationToken cancellationToken = default)
    {
        var nowVn = DateTimeOffset.UtcNow.ToOffset(VietnamOffset);
        var targetDate = dateVn ?? DateOnly.FromDateTime(nowVn.DateTime);

        var startOfDayVn = new DateTimeOffset(targetDate.Year, targetDate.Month, targetDate.Day, 0, 0, 0, VietnamOffset);
        var endOfDayVn = startOfDayVn.AddDays(1);
        var startUtc = startOfDayVn.ToUniversalTime();
        var endUtc = endOfDayVn.ToUniversalTime();

        var drivers = await db.Drivers.AsNoTracking().OrderBy(d => d.Id).ToListAsync(cancellationToken);
        var vehicles = await db.Vehicles.AsNoTracking().OrderBy(v => v.Id).ToListAsync(cancellationToken);

        var ordersToday = await db.ShipmentOrders
            .AsNoTracking()
            .Include(o => o.District)
            .Include(o => o.Trip)
            .Where(o => o.CreatedAt >= startUtc && o.CreatedAt < endUtc)
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync(cancellationToken);

        var tripIds = ordersToday.Where(o => o.TripId.HasValue).Select(o => o.TripId!.Value).Distinct().ToList();

        var allActiveAssigns = await db.TripAssignments
            .AsNoTracking()
            .Where(a => a.IsActive)
            .OrderByDescending(a => a.AssignedAt)
            .ToListAsync(cancellationToken);

        var assignByTrip = allActiveAssigns
            .GroupBy(a => a.TripId)
            .ToDictionary(g => g.Key, g => g.First());

        var driverById = drivers.ToDictionary(d => d.Id);
        var vehicleById = vehicles.ToDictionary(v => v.Id);

        // Lấy các chuyến đang chạy thực tế để biết trạng thái live của từng tài xế
        var runningTripIds = await db.Trips
            .AsNoTracking()
            .Where(t => t.Status == TripStatus.InProgress)
            .Select(t => new { t.Id, t.LastBroadcastEtaUtc, t.EstimatedArrivalTime, Branch = t.PrimaryDistrict != null ? t.PrimaryDistrict.Name : null })
            .ToListAsync(cancellationToken);
        var runningMap = runningTripIds.ToDictionary(x => x.Id);

        var orderDtos = new List<DailyScheduleOrderItemDto>(ordersToday.Count);
        foreach (var o in ordersToday)
        {
            int? driverId = null;
            string driverName = "Chưa phân công";
            string vehiclePlate = "--";

            if (o.TripId.HasValue && assignByTrip.TryGetValue(o.TripId.Value, out var assign))
            {
                driverId = assign.DriverId;
                if (driverById.TryGetValue(assign.DriverId, out var d)) driverName = d.FullName;
                if (vehicleById.TryGetValue(assign.VehicleId, out var v)) vehiclePlate = v.LicensePlate;
            }

            // So chiếu chặt chẽ trạng thái & ETA của đơn theo ĐÚNG trạng thái chuyến đang chạy của tài xế!
            var isTripRunning = o.TripId.HasValue && runningMap.ContainsKey(o.TripId.Value);
            string effectiveStatus;
            DateTimeOffset? effectiveEta = null;

            if (o.Status == OrderStatus.Delivered)
            {
                effectiveStatus = nameof(OrderStatus.Delivered);
            }
            else if (isTripRunning)
            {
                effectiveStatus = nameof(OrderStatus.InTransit);
                var rt = runningMap[o.TripId!.Value];
                effectiveEta = o.EstimatedArrivalAtStopUtc ?? rt.LastBroadcastEtaUtc ?? rt.EstimatedArrivalTime;
            }
            else
            {
                // Tài xế chưa bấm Bắt đầu giao -> trạng thái là Chưa giao (Assigned/Pending) và KHÔNG hiện ETA cũ!
                effectiveStatus = nameof(OrderStatus.Pending);
                effectiveEta = null;
            }

            orderDtos.Add(new DailyScheduleOrderItemDto
            {
                OrderId = o.Id,
                OrderCode = o.OrderCode,
                TripId = o.TripId,
                TripCode = o.Trip?.TripCode,
                StopSequence = o.StopSequence,
                DriverId = driverId,
                DriverName = driverName,
                VehiclePlate = vehiclePlate,
                BranchCode = o.District?.Code ?? "",
                DistrictName = o.District?.Name ?? "",
                CustomerName = o.CustomerName,
                DeliveryAddress = o.DeliveryAddress,
                CargoDescription = o.CargoDescription,
                CargoWeightKg = o.CargoWeightKg,
                Status = effectiveStatus,
                CreatedAtUtc = o.CreatedAt,
                EstimatedArrivalAtStopUtc = effectiveEta,
                DeliveredAtUtc = o.DeliveredAt
            });
        }

        var driverRows = new List<DailyScheduleDriverRowDto>(drivers.Count);
        for (int i = 0; i < drivers.Count; i++)
        {
            var d = drivers[i];
            var myOrders = orderDtos.Where(o => o.DriverId == d.Id).ToList();

            var runningAssign = allActiveAssigns.FirstOrDefault(a => a.DriverId == d.Id && runningMap.ContainsKey(a.TripId));
            string plate = i < vehicles.Count ? vehicles[i].LicensePlate : "--";
            if (runningAssign is not null && vehicleById.TryGetValue(runningAssign.VehicleId, out var rv))
            {
                plate = rv.LicensePlate;
            }
            else if (myOrders.Count > 0 && myOrders[0].VehiclePlate != "--")
            {
                plate = myOrders[0].VehiclePlate;
            }

            string liveState;
            DateTimeOffset? latestEta = null;
            string? activeBranch = myOrders.FirstOrDefault()?.DistrictName;

            if (runningAssign is not null && runningMap.TryGetValue(runningAssign.TripId, out var rt))
            {
                liveState = "IN_TRANSIT";
                latestEta = rt.LastBroadcastEtaUtc ?? rt.EstimatedArrivalTime;
                activeBranch = rt.Branch ?? activeBranch;
            }
            else if (myOrders.Any(o => o.Status is "Pending" or "Assigned"))
            {
                liveState = "READY_AT_DEPOT";
            }
            else
            {
                liveState = "IDLE_AT_DEPOT";
            }

            driverRows.Add(new DailyScheduleDriverRowDto
            {
                DriverId = d.Id,
                DriverName = d.FullName,
                Phone = d.Phone,
                VehiclePlate = plate,
                LiveState = liveState,
                TotalOrdersToday = myOrders.Count,
                DeliveredToday = myOrders.Count(o => o.Status == nameof(OrderStatus.Delivered)),
                InTransitToday = myOrders.Count(o => o.Status == nameof(OrderStatus.InTransit)),
                WaitingToday = myOrders.Count(o => o.Status is nameof(OrderStatus.Pending) or nameof(OrderStatus.Assigned)),
                ActiveBranchName = activeBranch,
                LatestEtaUtc = latestEta
            });
        }

        return new DailyScheduleResponse
        {
            DateVn = targetDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            TotalOrders = orderDtos.Count,
            WaitingOrders = orderDtos.Count(o => o.Status is nameof(OrderStatus.Pending) or nameof(OrderStatus.Assigned)),
            InTransitOrders = orderDtos.Count(o => o.Status == nameof(OrderStatus.InTransit)),
            DeliveredOrders = orderDtos.Count(o => o.Status == nameof(OrderStatus.Delivered)),
            ActiveDriversCount = driverRows.Count(r => r.LiveState == "IN_TRANSIT"),
            Drivers = driverRows,
            Orders = orderDtos
        };
    }

    public async Task<ServiceResult<OrderPrintDetailDto>> GetOrderPrintDetailAsync(
        int orderId,
        CancellationToken cancellationToken = default)
    {
        var order = await db.ShipmentOrders
            .AsNoTracking()
            .Include(o => o.District)
            .Include(o => o.Trip)
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);

        if (order is null)
        {
            return ServiceResult<OrderPrintDetailDto>.NotFound($"Không tìm thấy đơn hàng có mã {orderId}.");
        }

        string driverName = "Chưa phân công";
        string driverPhone = "--";
        string vehiclePlate = "--";
        string vehicleType = "--";

        if (order.TripId.HasValue)
        {
            var assign = await db.TripAssignments
                .AsNoTracking()
                .Where(a => a.TripId == order.TripId.Value && a.IsActive)
                .OrderByDescending(a => a.AssignedAt)
                .FirstOrDefaultAsync(cancellationToken);

            if (assign is not null)
            {
                var driver = await db.Drivers.AsNoTracking().FirstOrDefaultAsync(d => d.Id == assign.DriverId, cancellationToken);
                var vehicle = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(v => v.Id == assign.VehicleId, cancellationToken);
                if (driver is not null)
                {
                    driverName = driver.FullName;
                    driverPhone = driver.Phone;
                }
                if (vehicle is not null)
                {
                    vehiclePlate = vehicle.LicensePlate;
                    vehicleType = vehicle.VehicleType;
                }
            }
        }

        static string FormatVn(DateTimeOffset dto) =>
            dto.ToOffset(VietnamOffset).ToString("HH:mm:ss dd/MM/yyyy", CultureInfo.InvariantCulture);

        var districtName = order.District?.Name ?? "TP.HCM";
        var dto = new OrderPrintDetailDto
        {
            OrderId = order.Id,
            OrderCode = order.OrderCode,
            TripCode = order.Trip?.TripCode ?? "--",
            Status = order.Status.ToString(),
            PrintedAtVn = FormatVn(DateTimeOffset.UtcNow),
            CreatedAtVn = FormatVn(order.CreatedAt),
            EstimatedArrivalVn = order.EstimatedArrivalAtStopUtc.HasValue ? FormatVn(order.EstimatedArrivalAtStopUtc.Value) : null,
            DeliveredAtVn = order.DeliveredAt.HasValue ? FormatVn(order.DeliveredAt.Value) : null,
            DepotAddress = order.Trip?.OriginAddress ?? DbSeeder.DefaultDepotAddress,
            CustomerName = order.CustomerName,
            CustomerPhone = order.CustomerPhone,
            DistrictName = districtName,
            DeliveryAddress = order.DeliveryAddress,
            DriverName = driverName,
            DriverPhone = driverPhone,
            VehiclePlate = vehiclePlate,
            VehicleType = vehicleType,
            CargoDescription = order.CargoDescription,
            CargoWeightKg = order.CargoWeightKg,
            StopSequence = order.StopSequence,
            LabelTextForMlKit = $"Tài xế: {driverName} | {districtName} | {order.OrderCode} | {order.CargoDescription} ({order.CargoWeightKg:0.#}kg)"
        };

        return ServiceResult<OrderPrintDetailDto>.Ok(dto);
    }

    public async Task<ServiceResult<OcrScanPushResponse>> ProcessOcrScanPushAsync(
        OcrScanPushRequest request,
        CancellationToken cancellationToken = default)
    {
        var rawText = request.RawText?.Trim() ?? string.Empty;
        var normalized = RemoveDiacritics(rawText).ToLowerInvariant();

        // Hỗ trợ cả QR JSON ({"driver":"Hung","branch":"Q9","cargo":"..."}) lẫn chữ OCR nhãn giấy viết tay/in
        string? jsonDriver = null;
        string? jsonBranch = null;
        string? jsonCargo = null;
        decimal? jsonWeight = null;

        if (rawText.StartsWith('{') && rawText.EndsWith('}'))
        {
            try
            {
                using var doc = JsonDocument.Parse(rawText);
                var root = doc.RootElement;
                if (root.TryGetProperty("driver", out var dProp)) jsonDriver = dProp.GetString();
                if (root.TryGetProperty("branch", out var bProp)) jsonBranch = bProp.GetString();
                if (root.TryGetProperty("cargo", out var cProp)) jsonCargo = cProp.GetString();
                if (root.TryGetProperty("weightKg", out var wProp) && wProp.TryGetDecimal(out var w)) jsonWeight = w;
            }
            catch
            {
                // Không phải JSON chuẩn -> tiếp tục parse như văn bản OCR bình thường
            }
        }

        // 1. Xác định Tài xế (ưu tiên driverId -> khớp tên trong OCR/QR -> mặc định tài xế 1)
        var drivers = await db.Drivers.AsNoTracking().OrderBy(d => d.Id).ToListAsync(cancellationToken);
        if (drivers.Count == 0)
        {
            return ServiceResult<OcrScanPushResponse>.ValidationError("Hệ thống chưa có tài xế nào trong PostgreSQL.");
        }

        var vehicles = await db.Vehicles.AsNoTracking().OrderBy(v => v.Id).ToListAsync(cancellationToken);

        var matchedDriver = request.DriverId.HasValue
            ? drivers.FirstOrDefault(d => d.Id == request.DriverId.Value)
            : null;

        if (matchedDriver is null)
        {
            var searchDriverText = RemoveDiacritics(jsonDriver ?? rawText).ToLowerInvariant();
            foreach (var d in drivers)
            {
                var normFull = RemoveDiacritics(d.FullName).ToLowerInvariant();
                var lastName = normFull.Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? normFull;
                if (!string.IsNullOrWhiteSpace(searchDriverText) &&
                    (searchDriverText.Contains(normFull, StringComparison.Ordinal) ||
                     Regex.IsMatch(searchDriverText, $@"\b{Regex.Escape(lastName)}\b")))
                {
                    matchedDriver = d;
                    break;
                }
            }
        }

        matchedDriver ??= drivers[0];
        var driverIdx = Math.Max(0, drivers.FindIndex(d => d.Id == matchedDriver.Id));
        var vehiclePlate = driverIdx < vehicles.Count ? vehicles[driverIdx].LicensePlate : "--";

        // 2. Xác định Chi nhánh (Q9 | Q1 | Q12)
        var branchCode = !string.IsNullOrWhiteSpace(request.BranchCode)
            ? request.BranchCode.Trim().ToUpperInvariant()
            : DetectBranchCode(jsonBranch ?? normalized);

        // 3. Trích xuất khối lượng (VD: "30kg", "25 kg") & mô tả nguyên liệu
        var weightKg = request.CargoWeightKg ?? jsonWeight ?? ExtractWeightKg(rawText) ?? 180m;
        var cargoDesc = !string.IsNullOrWhiteSpace(request.CargoDescription)
            ? request.CargoDescription.Trim()
            : !string.IsNullOrWhiteSpace(jsonCargo)
                ? jsonCargo.Trim()
                : !string.IsNullOrWhiteSpace(rawText)
                    ? $"[OCR] {rawText}"[..Math.Min(195, rawText.Length + 6)]
                    : "25kg hạt cà phê rang xay, 10 thùng sữa tươi thanh trùng";

        // 4. Đẩy đơn trực tiếp vào PostgreSQL qua dịch vụ chuẩn FleetDemoBoardService
        var pushRes = await fleetBoardService.PushOrderToDriverAsync(
            new QuickPushBranchOrderRequest
            {
                DriverId = matchedDriver.Id,
                BranchCode = branchCode,
                CargoDescription = cargoDesc,
                CargoWeightKg = Math.Clamp(weightKg, 5m, 5000m),
                DepotLat = request.DepotLat,
                DepotLng = request.DepotLng
            },
            cancellationToken);

        if (!pushRes.IsSuccess || pushRes.Data is null)
        {
            return ServiceResult<OcrScanPushResponse>.ValidationError(pushRes.Message);
        }

        var createdOrder = pushRes.Data;
        var vnNow = createdOrder.CreatedAt.ToOffset(VietnamOffset);

        var response = new OcrScanPushResponse
        {
            OrderId = createdOrder.Id,
            OrderCode = createdOrder.OrderCode,
            DriverId = matchedDriver.Id,
            DriverName = matchedDriver.FullName,
            VehiclePlate = vehiclePlate,
            BranchCode = branchCode,
            BranchName = createdOrder.DistrictName ?? branchCode,
            CargoDescription = createdOrder.CargoDescription,
            CargoWeightKg = createdOrder.CargoWeightKg,
            RecordedAtUtc = createdOrder.CreatedAt,
            RecordedDateVn = vnNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            RecordedTimeVn = vnNow.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
            ParsedSummary = $"Nhận diện: Tài xế {matchedDriver.FullName} • Chi nhánh {createdOrder.DistrictName ?? branchCode} • {createdOrder.CargoWeightKg:0.#} kg lúc {vnNow:HH:mm dd/MM}"
        };

        // 5. Bắn SignalR realtime cập nhật Lịch biểu ngày hôm đó trên Web Quản lý kho & App Tài xế
        await hubContext.Clients.All.SendAsync(
            ReceiveScheduleUpdatedEvent,
            new { action = "OCR_SCANNED", dateVn = response.RecordedDateVn, order = response },
            cancellationToken);

        return ServiceResult<OcrScanPushResponse>.Ok(response, response.ParsedSummary);
    }

    public async Task<IReadOnlyList<ActiveDriverRouteSummaryDto>> GetAllActiveDriverRoutesAsync(
        CancellationToken cancellationToken = default)
    {
        var activeTrips = await db.Trips
            .AsNoTracking()
            .Include(t => t.PrimaryDistrict)
            .Where(t => t.Status == TripStatus.InProgress)
            .ToListAsync(cancellationToken);

        if (activeTrips.Count == 0) return [];

        var tripIds = activeTrips.Select(t => t.Id).ToList();
        var assigns = await db.TripAssignments
            .AsNoTracking()
            .Where(a => a.IsActive && tripIds.Contains(a.TripId))
            .ToListAsync(cancellationToken);

        var drivers = await db.Drivers.AsNoTracking().ToDictionaryAsync(d => d.Id, cancellationToken);
        var vehicles = await db.Vehicles.AsNoTracking().ToDictionaryAsync(v => v.Id, cancellationToken);

        var result = new List<ActiveDriverRouteSummaryDto>();
        foreach (var trip in activeTrips)
        {
            var routeRes = await routingService.GetOrCacheTripRouteAsync(trip.Id, forceReroute: false, cancellationToken);
            if (!routeRes.IsSuccess || routeRes.Data is null) continue;

            var assign = assigns.FirstOrDefault(a => a.TripId == trip.Id);
            var driverName = assign is not null && drivers.TryGetValue(assign.DriverId, out var d) ? d.FullName : "Tài xế";
            var plate = assign is not null && vehicles.TryGetValue(assign.VehicleId, out var v) ? v.LicensePlate : "--";

            result.Add(new ActiveDriverRouteSummaryDto
            {
                DriverId = assign?.DriverId ?? 0,
                DriverName = driverName,
                VehiclePlate = plate,
                TripId = trip.Id,
                TripCode = trip.TripCode,
                DestinationBranchName = trip.PrimaryDistrict?.Name ?? trip.DestinationAddress,
                Route = routeRes.Data
            });
        }

        return result;
    }

    private static string DetectBranchCode(string text)
    {
        var norm = RemoveDiacritics(text).ToLowerInvariant();
        if (Regex.IsMatch(norm, @"\b(q\.?\s*12|quan\s*12|nguyen anh thu|hiep thanh)\b")) return "Q12";
        if (Regex.IsMatch(norm, @"\b(q\.?\s*9|quan\s*9|le van viet|hiep phu|thu duc)\b")) return "Q9";
        if (Regex.IsMatch(norm, @"\b(q\.?\s*1|quan\s*1|le loi|ben nghe)\b")) return "Q1";
        return "Q9";
    }

    private static decimal? ExtractWeightKg(string text)
    {
        var match = Regex.Match(text, @"(\d+(?:[.,]\d+)?)\s*kg\b", RegexOptions.IgnoreCase);
        if (match.Success &&
            decimal.TryParse(match.Groups[1].Value.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var val))
        {
            return val;
        }
        return null;
    }

    private static string RemoveDiacritics(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var formD = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(formD.Length);
        foreach (var ch in formD)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(ch == 'đ' ? 'd' : ch == 'Đ' ? 'D' : ch);
            }
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
