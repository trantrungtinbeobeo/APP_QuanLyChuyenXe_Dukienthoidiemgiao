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
using quanlychuyenxe_nhom3.Models.Entities;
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
        if (rawText.Length < 3)
        {
            return ServiceResult<OcrScanPushResponse>.ValidationError(
                "Nội dung quét quá ngắn hoặc trống. Vui lòng chụp rõ nhãn đơn hàng (ghi tên tài xế, quận giao và/hoặc nguyên liệu cà phê).");
        }

        var normalized = RemoveDiacritics(rawText).ToLowerInvariant();

        // 0. Chặn tuyệt đối các mã QR / mã vạch / văn bản chắc chắn KHÔNG phải nhãn đơn hàng
        var blockedReason = DetectNonOrderScanReason(rawText, normalized);
        if (blockedReason is not null)
        {
            return ServiceResult<OcrScanPushResponse>.ValidationError(blockedReason);
        }

        // Hỗ trợ cả QR JSON ({"driver":"Hung","branch":"Q9","cargo":"..."}) lẫn chữ OCR nhãn giấy viết tay/in
        string? jsonDriver = null;
        string? jsonBranch = null;
        string? jsonCargo = null;
        decimal? jsonWeight = null;
        var hasValidOrderJson = false;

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
                hasValidOrderJson = !string.IsNullOrWhiteSpace(jsonBranch) ||
                                    !string.IsNullOrWhiteSpace(jsonDriver) ||
                                    !string.IsNullOrWhiteSpace(jsonCargo);
            }
            catch
            {
                // Không phải JSON chuẩn -> tiếp tục kiểm tra như văn bản OCR bình thường
            }
        }

        // 1. Lấy danh sách Tài xế & Xe trong PostgreSQL để đối chiếu thực tế
        var drivers = await db.Drivers.AsNoTracking().OrderBy(d => d.Id).ToListAsync(cancellationToken);
        if (drivers.Count == 0)
        {
            return ServiceResult<OcrScanPushResponse>.ValidationError("Hệ thống chưa có tài xế nào trong PostgreSQL.");
        }

        var vehicles = await db.Vehicles.AsNoTracking().OrderBy(v => v.Id).ToListAsync(cancellationToken);

        var driverMatchedInText = FindDriverInText(
            jsonDriver ?? rawText,
            drivers,
            vehicles);

        var branchDetectedInText = DetectBranchCodeOrNull(jsonBranch ?? normalized);
        var hasOrderCodeInText = Regex.IsMatch(rawText, @"\bORD-[A-Z0-9-]+\b", RegexOptions.IgnoreCase);
        var hasOrderKeywordInText = HasCoffeeOrDeliveryKeyword(
            RemoveDiacritics($"{rawText} {jsonCargo} {request.CargoDescription}").ToLowerInvariant());

        // Kiểm tra tính hợp lệ của nhãn đơn hàng: phải có ít nhất Chi nhánh/Mã đơn + 1 tín hiệu đơn hàng thực sự (Tài xế / Từ khóa nguyên liệu)
        var effectiveBranch = !string.IsNullOrWhiteSpace(request.BranchCode)
            ? NormalizeExplicitBranchCode(request.BranchCode)
            : branchDetectedInText;

        var signalCount =
            (branchDetectedInText is not null ? 1 : 0) +
            (driverMatchedInText is not null ? 1 : 0) +
            (hasOrderCodeInText ? 1 : 0) +
            (hasOrderKeywordInText ? 1 : 0) +
            (hasValidOrderJson ? 1 : 0);

        if (effectiveBranch is null)
        {
            return ServiceResult<OcrScanPushResponse>.ValidationError(
                "Nội dung quét KHÔNG phải nhãn đơn hàng hợp lệ: chưa nhận diện được Quận/Chi nhánh giao hàng (Quận 9, Quận 1 hoặc Quận 12). Hệ thống đã từ chối lưu!");
        }

        // BẮT BUỘC phải có TÊN TÀI XẾ khớp hệ thống trên phiếu/hóa đơn (không dựa vào mỗi Quận!)
        if (driverMatchedInText is null && !request.DriverId.HasValue)
        {
            return ServiceResult<OcrScanPushResponse>.ValidationError(
                $"Đã nhận diện khu vực {effectiveBranch}, nhưng phiếu KHÔNG có tên Tài xế phụ trách! Hệ thống yêu cầu phải có cả Quận giao và Tên tài xế hợp lệ.");
        }

        if (signalCount < 2)
        {
            return ServiceResult<OcrScanPushResponse>.ValidationError(
                "Nội dung quét không đủ thông tin của hóa đơn giao nguyên liệu cà phê (bắt buộc có Quận giao Q.9/Q.1/Q.12 kèm Tên tài xế phụ trách). Hệ thống đã từ chối lưu!");
        }

        var matchedDriver = request.DriverId.HasValue
            ? drivers.FirstOrDefault(d => d.Id == request.DriverId.Value)
            : driverMatchedInText;

        if (matchedDriver is null)
        {
            return ServiceResult<OcrScanPushResponse>.ValidationError(
                $"Không tìm thấy tài xế hợp lệ cho khu vực {effectiveBranch}. Vui lòng kiểm tra lại tên tài xế trên hóa đơn!");
        }

        var driverIdx = Math.Max(0, drivers.FindIndex(d => d.Id == matchedDriver.Id));
        var vehiclePlate = driverIdx < vehicles.Count ? vehicles[driverIdx].LicensePlate : "--";
        var branchCode = effectiveBranch;

        // 3. Trích xuất khối lượng (VD: "30kg", "25 kg") & mô tả nguyên liệu (lọc bỏ dòng rác không liên quan)
        var weightKg = request.CargoWeightKg ?? jsonWeight ?? ExtractWeightKg(rawText) ?? 180m;
        var filteredCargo = ExtractCleanCargoLines(rawText);
        var cargoDesc = !string.IsNullOrWhiteSpace(request.CargoDescription)
            ? request.CargoDescription.Trim()
            : !string.IsNullOrWhiteSpace(jsonCargo)
                ? jsonCargo.Trim()
                : !string.IsNullOrWhiteSpace(filteredCargo)
                    ? filteredCargo[..Math.Min(195, filteredCargo.Length)]
                    : $"[OCR] {rawText}"[..Math.Min(195, rawText.Length + 6)];

        // 4. Đẩy đơn trực tiếp vào PostgreSQL qua dịch vụ chuẩn FleetDemoBoardService
        var pushRes = await fleetBoardService.PushOrderToDriverAsync(
            new QuickPushBranchOrderRequest
            {
                DriverId = matchedDriver.Id,
                BranchCode = branchCode,
                CustomerName = request.CustomerName,
                DeliveryAddress = request.DeliveryAddress,
                CustomerPhone = request.CustomerPhone,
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
            CustomerName = createdOrder.CustomerName,
            DeliveryAddress = createdOrder.DeliveryAddress,
            CustomerPhone = createdOrder.CustomerPhone,
            CargoDescription = createdOrder.CargoDescription,
            CargoWeightKg = createdOrder.CargoWeightKg,
            RecordedAtUtc = createdOrder.CreatedAt,
            RecordedDateVn = vnNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            RecordedTimeVn = vnNow.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
            ParsedSummary = $"Hóa đơn {createdOrder.OrderCode}: {createdOrder.CustomerName} ({createdOrder.DistrictName ?? branchCode}) • Tài xế {matchedDriver.FullName} • {createdOrder.CargoWeightKg:0.#} kg lúc {vnNow:HH:mm dd/MM}"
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

    private static string? DetectNonOrderScanReason(string rawText, string normalizedLower)
    {
        var compact = rawText.Trim();
        if (Regex.IsMatch(compact, @"^(https?://|www\.)", RegexOptions.IgnoreCase) ||
            Regex.IsMatch(normalizedLower, @"\b(https?://|www\.|facebook\.com|fb\.com|zalo\.me|tiktok\.com|youtube\.com|youtu\.be|shopee\.vn)\b"))
        {
            return "Mã vừa quét là đường dẫn Web/mạng xã hội — KHÔNG phải nhãn đơn hàng giao nguyên liệu!";
        }

        if (Regex.IsMatch(compact, @"^(WIFI:|BEGIN:VCARD|MECARD:|MATMSG:|MAILTO:|SMSTO:|TEL:|GEO:)", RegexOptions.IgnoreCase))
        {
            return "Mã QR vừa quét là thông tin Wi-Fi / Danh bạ / Liên hệ — KHÔNG phải đơn hàng giao nguyên liệu!";
        }

        // Chuẩn VietQR / EMVCo ngân hàng luôn bắt đầu bằng 000201
        if (Regex.IsMatch(compact, @"^000201\d{10,}"))
        {
            return "Mã QR vừa quét là mã chuyển khoản ngân hàng (VietQR) — KHÔNG phải đơn hàng giao nguyên liệu!";
        }

        // Mã vạch bán lẻ siêu thị (EAN-8 / EAN-13 / UPC toàn chữ số)
        if (Regex.IsMatch(compact, @"^[\d\s\-]{6,22}$"))
        {
            return "Mã vừa quét chỉ là mã vạch sản phẩm bán lẻ / dãy số — KHÔNG phải nhãn đơn hàng giao nguyên liệu!";
        }

        return null;
    }

    private static Driver? FindDriverInText(
        string rawText,
        List<Driver> drivers,
        List<Vehicle> vehicles)
    {
        if (string.IsNullOrWhiteSpace(rawText)) return null;

        // Loại trừ các từ đồng âm tiếng Việt dễ gây nhận nhầm tên tài xế (Việt Nam/năm -> Nam, bao cà phê/bảo quản -> Bảo, tuần -> Tuấn)
        var cleanedRaw = Regex.Replace(
            rawText.ToLowerInvariant(),
            @"\b(việt\s*nam|miền\s*nam|đông\s*nam|tây\s*nam|phía\s*nam|nam\s*sài\s*gòn|năm\s*\d*|hàng\s*năm|mỗi\s*năm|nằm|thông\s*báo|đảm\s*bảo|bảo\s*quản|bảo\s*hành|báo\s*giá|tuần\s*này|hàng\s*tuần|hùng\s*vương)\b",
            " ");
        cleanedRaw = Regex.Replace(
            cleanedRaw,
            @"\b\d+\s*bao\b|\bbao\s+(?:cà\s*phê|cafe|đường|hạt|đá|bột|ly|nilon)\b",
            " ");

        var normalizedLower = RemoveDiacritics(cleanedRaw).ToLowerInvariant();
        var compactText = Regex.Replace(normalizedLower, @"[\s\-\.]", "");

        Driver? bestDriver = null;
        var bestScore = 0;

        for (int i = 0; i < drivers.Count; i++)
        {
            var d = drivers[i];
            var normFull = RemoveDiacritics(d.FullName).ToLowerInvariant();
            var accentedLast = d.FullName.ToLowerInvariant()
                .Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? normFull;
            var normLast = RemoveDiacritics(accentedLast).ToLowerInvariant();
            var plateCompact = i < vehicles.Count
                ? Regex.Replace(vehicles[i].LicensePlate.ToLowerInvariant(), @"[\s\-\.]", "")
                : string.Empty;

            var score = 0;

            if (normalizedLower.Contains(normFull, StringComparison.Ordinal) ||
                (plateCompact.Length >= 6 && compactText.Contains(plateCompact, StringComparison.Ordinal)))
            {
                score = 100;
            }

            var contextPattern = $@"(?:tai\s*xe|tx|don\s*cho|giao\s*cho|nguoi\s*giao|shipper|cho\s*anh|cho\s*chu|cho|anh|chu)\s*[:\-]?\s*{Regex.Escape(normLast)}\b";
            if (score < 85 && Regex.IsMatch(normalizedLower, contextPattern))
            {
                score = 85;
            }

            if (score < 65 && Regex.IsMatch(cleanedRaw, $@"(?<![\p{{L}}]){Regex.Escape(accentedLast)}(?![\p{{L}}])"))
            {
                score = 65;
            }

            if (score < 45 && Regex.IsMatch(normalizedLower, $@"\b{Regex.Escape(normLast)}\b"))
            {
                score = 45;
            }

            if (score < 40 && Regex.IsMatch(normalizedLower, $@"\b(?:xe|driver|tai\s*xe)\s*{i + 1}\b"))
            {
                score = 40;
            }

            if (score > bestScore)
            {
                bestScore = score;
                bestDriver = d;
            }
        }

        return bestDriver;
    }

    private static string? NormalizeExplicitBranchCode(string? branchCode)
    {
        var code = branchCode?.Trim().ToUpperInvariant();
        return code is "Q9" or "Q1" or "Q12" ? code : null;
    }

    private static string? DetectBranchCodeOrNull(string text)
    {
        var norm = RemoveDiacritics(text).ToLowerInvariant();
        if (Regex.IsMatch(norm, @"\b(q\.?\s*12|quan\s*12|nguyen anh thu|hiep thanh)\b")) return "Q12";
        if (Regex.IsMatch(norm, @"\b(q\.?\s*9|quan\s*9|le van viet|hiep phu|thu duc)\b")) return "Q9";
        if (Regex.IsMatch(norm, @"\b(q\.?\s*1|quan\s*1|le loi|ben nghe)\b")) return "Q1";
        return null;
    }

    private static bool HasCoffeeOrDeliveryKeyword(string normalizedLower)
    {
        if (string.IsNullOrWhiteSpace(normalizedLower)) return false;
        return Regex.IsMatch(
            normalizedLower,
            @"\b(ca\s*phe|cafe|coffee|arabica|robusta|espresso|phin|sua\s*tuoi|sua\s*dac|sua\s*yen\s*mach|sua|syrup|siro|tra\s*o\s*long|o\s*long|matcha|tran\s*chau|bot|ly\s*giay|ly\s*nhua|ong\s*hut|nap\s*cau|nguyen\s*lieu|thung|don\s*hang|giao\s*hang|giao|chi\s*nhanh|tai\s*xe|kho|quan\s*ca\s*phe|tiem\s*cafe|ord-[a-z0-9-]+)\b|\d+(?:[.,]\d+)?\s*kg\b");
    }

    private static string ExtractCleanCargoLines(string rawText)
    {
        var lines = rawText
            .Split(['\r', '\n', '|', ';'], StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .Where(l => l.Length >= 3);

        var kept = new List<string>();
        foreach (var line in lines)
        {
            var norm = RemoveDiacritics(line).ToLowerInvariant();
            if (Regex.IsMatch(norm, @"\b(cam on|hen gap lai|wifi|pass|mat khau|hotline|cskh|ky ten|tong tien|thanh tien|vat|hoa don ban le|phieu tinh tien)\b"))
            {
                continue;
            }
            if (Regex.IsMatch(norm, @"\b(ca\s*phe|cafe|coffee|arabica|robusta|espresso|phin|sua|syrup|siro|tra|o\s*long|matcha|tran\s*chau|bot|ly|ong\s*hut|nap|nguyen\s*lieu|thung|bich|goi|hop|bao)\b|\d+(?:[.,]\d+)?\s*kg\b"))
            {
                kept.Add(line);
            }
        }
        return string.Join(", ", kept);
    }

    private static decimal? ExtractWeightKg(string text)
    {
        var matches = Regex.Matches(text, @"(\d+(?:[.,]\d+)?)\s*kg\b", RegexOptions.IgnoreCase);
        if (matches.Count == 0) return null;
        decimal sum = 0m;
        foreach (Match match in matches)
        {
            if (decimal.TryParse(match.Groups[1].Value.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var val))
            {
                sum += val;
            }
        }
        return sum > 0 ? sum : null;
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
