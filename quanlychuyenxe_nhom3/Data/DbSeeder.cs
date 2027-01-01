using Microsoft.EntityFrameworkCore;
using quanlychuyenxe_nhom3.Models.Entities;
using quanlychuyenxe_nhom3.Models.Enums;

namespace quanlychuyenxe_nhom3.Data;

/// <summary>
/// Nạp dữ liệu mẫu gọn & chuẩn thực tế vào PostgreSQL:
/// - 3 Chi nhánh quán cà phê: Quận 9, Quận 1, Quận 12 (TP.HCM).
/// - 4 Tài xế & 4 Xe tải tại Kho trung tâm.
/// - Đơn hàng nguyên liệu cà phê đã được kho chuẩn bị sẵn cho các tài xế (chờ tài xế bấm Bắt đầu giao).
/// </summary>
public static class DbSeeder
{
    public const double DefaultDepotLat = 10.8018;
    public const double DefaultDepotLng = 106.7147;
    public const string DefaultDepotAddress = "Kho Nguyên Liệu Cà Phê Tổng (Vị trí hiện tại)";

    public static async Task SeedAsync(AppDbContext db, ILogger logger, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!await db.Database.CanConnectAsync(cancellationToken))
            {
                logger.LogWarning("Không thể kết nối PostgreSQL khi khởi động. Bỏ qua DbSeeder.");
                return;
            }

            await SeedThreeBranchDistrictsAsync(db, logger, cancellationToken);
            await SeedSimulationConfigAsync(db, cancellationToken);
            await SeedFourDriversAndVehiclesAsync(db, logger, cancellationToken);
            await SeedInitialDriverTripsAndOrdersAsync(db, logger, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Bỏ qua DbSeeder vì cơ sở dữ liệu PostgreSQL chưa sẵn sàng hoặc chưa chạy migration.");
        }
    }

    private static async Task SeedThreeBranchDistrictsAsync(
        AppDbContext db,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var requiredDistricts = new[]
        {
            new District
            {
                Code = "Q9",
                Name = "Quận 9",
                City = "TP. Hồ Chí Minh",
                DirectionZone = "East",
                CenterLat = 10.8428,
                CenterLng = 106.7946
            },
            new District
            {
                Code = "Q1",
                Name = "Quận 1",
                City = "TP. Hồ Chí Minh",
                DirectionZone = "Center",
                CenterLat = 10.7736,
                CenterLng = 106.7007
            },
            new District
            {
                Code = "Q12",
                Name = "Quận 12",
                City = "TP. Hồ Chí Minh",
                DirectionZone = "North",
                CenterLat = 10.8671,
                CenterLng = 106.6413
            }
        };

        var existingCodes = await db.Districts
            .AsNoTracking()
            .Select(d => d.Code)
            .ToListAsync(cancellationToken);

        var existingSet = new HashSet<string>(existingCodes, StringComparer.OrdinalIgnoreCase);
        var toAdd = requiredDistricts.Where(d => !existingSet.Contains(d.Code)).ToList();

        if (toAdd.Count > 0)
        {
            db.Districts.AddRange(toAdd);
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation("DbSeeder đã đảm bảo đủ 3 chi nhánh Quận 9, Quận 1, Quận 12 trong PostgreSQL.");
        }
    }

    private static async Task SeedSimulationConfigAsync(
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        if (!await db.SimulationConfigs.AnyAsync(cancellationToken))
        {
            db.SimulationConfigs.Add(new SimulationConfig
            {
                Id = 1,
                IsPeakHour = false,
                PeakHourSpeedMultiplier = 0.65m,
                DefaultCongestionSpeedKmh = 9.0,
                UpdatedAtUtc = DateTimeOffset.UtcNow,
                UpdatedBy = "DbSeeder"
            });
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private static async Task SeedFourDriversAndVehiclesAsync(
        AppDbContext db,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var nowUtc = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(nowUtc.AddHours(7).DateTime);

        var driverSpecs = new[]
        {
            new Driver
            {
                FullName = "Nguyễn Văn Hùng",
                Phone = "0903111222",
                LicenseNumber = "790123456001",
                LicenseClass = LicenseClass.C,
                LicenseExpiryDate = today.AddYears(3),
                Status = DriverStatus.Available,
                CreatedAt = nowUtc
            },
            new Driver
            {
                FullName = "Trần Minh Tuấn",
                Phone = "0908222333",
                LicenseNumber = "790123456002",
                LicenseClass = LicenseClass.C,
                LicenseExpiryDate = today.AddYears(3),
                Status = DriverStatus.Available,
                CreatedAt = nowUtc
            },
            new Driver
            {
                FullName = "Lê Hoàng Nam",
                Phone = "0912333444",
                LicenseNumber = "790123456003",
                LicenseClass = LicenseClass.B2,
                LicenseExpiryDate = today.AddYears(2),
                Status = DriverStatus.Available,
                CreatedAt = nowUtc
            },
            new Driver
            {
                FullName = "Phạm Quốc Bảo",
                Phone = "0934555666",
                LicenseNumber = "790123456004",
                LicenseClass = LicenseClass.B2,
                LicenseExpiryDate = today.AddYears(2),
                Status = DriverStatus.Available,
                CreatedAt = nowUtc
            }
        };

        var existingLicenses = await db.Drivers.AsNoTracking().Select(d => d.LicenseNumber).ToListAsync(cancellationToken);
        var licenseSet = new HashSet<string>(existingLicenses, StringComparer.OrdinalIgnoreCase);
        var newDrivers = driverSpecs.Where(d => !licenseSet.Contains(d.LicenseNumber)).ToList();
        if (newDrivers.Count > 0)
        {
            db.Drivers.AddRange(newDrivers);
        }

        var vehicleSpecs = new[]
        {
            new Vehicle
            {
                LicensePlate = "51C-456.78",
                VehicleType = "Xe tải lạnh Hyundai Porter 1.5T",
                PayloadCapacityTons = 1.5m,
                BotVehicleGroup = BotVehicleGroup.Group1_Under2Tons,
                RequiredLicenseClass = LicenseClass.B2,
                FuelNormPer100Km = 10.5m,
                FuelType = FuelType.Diesel,
                Status = VehicleStatus.Available,
                CreatedAt = nowUtc
            },
            new Vehicle
            {
                LicensePlate = "51D-889.12",
                VehicleType = "Xe tải thùng kín Isuzu QKR 2.4T",
                PayloadCapacityTons = 2.4m,
                BotVehicleGroup = BotVehicleGroup.Group2_From2To4Tons,
                RequiredLicenseClass = LicenseClass.B2,
                FuelNormPer100Km = 12.0m,
                FuelType = FuelType.Diesel,
                Status = VehicleStatus.Available,
                CreatedAt = nowUtc
            },
            new Vehicle
            {
                LicensePlate = "51C-702.34",
                VehicleType = "Xe tải van Suzuki 0.75T (nội thành)",
                PayloadCapacityTons = 0.75m,
                BotVehicleGroup = BotVehicleGroup.Group1_Under2Tons,
                RequiredLicenseClass = LicenseClass.B2,
                FuelNormPer100Km = 7.5m,
                FuelType = FuelType.Gasoline,
                Status = VehicleStatus.Available,
                CreatedAt = nowUtc
            },
            new Vehicle
            {
                LicensePlate = "51D-555.68",
                VehicleType = "Xe tải Kia Frontier K200 1.9T",
                PayloadCapacityTons = 1.9m,
                BotVehicleGroup = BotVehicleGroup.Group1_Under2Tons,
                RequiredLicenseClass = LicenseClass.B2,
                FuelNormPer100Km = 9.5m,
                FuelType = FuelType.Diesel,
                Status = VehicleStatus.Available,
                CreatedAt = nowUtc
            }
        };

        var existingPlates = await db.Vehicles.AsNoTracking().Select(v => v.LicensePlate).ToListAsync(cancellationToken);
        var plateSet = new HashSet<string>(existingPlates, StringComparer.OrdinalIgnoreCase);
        var newVehicles = vehicleSpecs.Where(v => !plateSet.Contains(v.LicensePlate)).ToList();
        if (newVehicles.Count > 0)
        {
            db.Vehicles.AddRange(newVehicles);
        }

        if (newDrivers.Count > 0 || newVehicles.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation("DbSeeder đã đảm bảo đủ 4 tài xế và 4 xe tải tại kho.");
        }
    }

    private static async Task SeedInitialDriverTripsAndOrdersAsync(
        AppDbContext db,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        // Nếu DB vẫn còn dữ liệu mẫu cũ (TR-HCM-001 / TR-HCM-002 bị để sẵn InProgress), tự dọn sạch để nạp chuẩn 3 chi nhánh Q9/Q1/Q12 ở trạng thái chờ tại Kho
        var hasLegacyTrips = await db.Trips
            .AsNoTracking()
            .AnyAsync(t => t.TripCode == "TR-HCM-001" || t.TripCode == "TR-HCM-002", cancellationToken);

        if (hasLegacyTrips)
        {
            var oldLogs = await db.TripGpsLogs.ToListAsync(cancellationToken);
            var oldAssigns = await db.TripAssignments.ToListAsync(cancellationToken);
            var oldOrders = await db.ShipmentOrders.ToListAsync(cancellationToken);
            var oldTrips = await db.Trips.ToListAsync(cancellationToken);
            var oldZones = await db.CongestionZones.ToListAsync(cancellationToken);

            db.TripGpsLogs.RemoveRange(oldLogs);
            db.TripAssignments.RemoveRange(oldAssigns);
            db.ShipmentOrders.RemoveRange(oldOrders);
            db.Trips.RemoveRange(oldTrips);
            db.CongestionZones.RemoveRange(oldZones);

            var allDrivers = await db.Drivers.ToListAsync(cancellationToken);
            foreach (var d in allDrivers) d.Status = DriverStatus.Available;
            var allVehicles = await db.Vehicles.ToListAsync(cancellationToken);
            foreach (var v in allVehicles) v.Status = VehicleStatus.Available;

            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation("DbSeeder đã tự dọn dữ liệu mẫu cũ TR-HCM-001/002 để nạp bộ chuẩn 3 chi nhánh (Q.9, Q.1, Q.12) chờ tại Kho.");
        }

        if (await db.Trips.AnyAsync(cancellationToken))
        {
            return;
        }

        var nowUtc = DateTimeOffset.UtcNow;
        var districts = await db.Districts.AsNoTracking().ToDictionaryAsync(d => d.Code, d => d.Id, cancellationToken);
        int GetDist(string code) => districts.TryGetValue(code, out var id) ? id : districts.Values.First();

        var drivers = await db.Drivers.OrderBy(d => d.Id).Take(4).ToListAsync(cancellationToken);
        var vehicles = await db.Vehicles.OrderBy(v => v.Id).Take(4).ToListAsync(cancellationToken);
        if (drivers.Count < 3 || vehicles.Count < 3) return;

        // 3 chuyến chuẩn bị sẵn (Scheduled - đứng yên tại Kho, chờ tài xế bấm Bắt đầu giao mới vẽ tuyến & tính ETA)
        // Xe thứ 4 ở trạng thái rảnh tại kho (chờ kho quét ML Kit đẩy đơn vào!)
        var tripQ9 = new Trip
        {
            TripCode = "TR-CF-Q9-01",
            PrimaryDistrictId = GetDist("Q9"),
            OriginAddress = DefaultDepotAddress,
            OriginLat = DefaultDepotLat,
            OriginLng = DefaultDepotLng,
            DestinationAddress = "Chi nhánh Cà phê Phin Việt - Quận 9 (188 Lê Văn Việt)",
            DestinationLat = 10.8456,
            DestinationLng = 106.7944,
            PlannedDepartureTime = nowUtc,
            EstimatedArrivalTime = nowUtc.AddMinutes(32),
            PlannedDistanceKm = 12.40m,
            EstimatedDurationMinutes = 32,
            CongestionFactor = 1.00m,
            EtaSource = EtaCalculationSource.OsrmLive,
            SelectedRouteName = "Kho Tổng → Chi nhánh Quận 9",
            Status = TripStatus.Scheduled,
            Notes = "Đơn đặt trước 1 ngày cho Chi nhánh Quận 9",
            CreatedAt = nowUtc
        };

        var tripQ1 = new Trip
        {
            TripCode = "TR-CF-Q1-02",
            PrimaryDistrictId = GetDist("Q1"),
            OriginAddress = DefaultDepotAddress,
            OriginLat = DefaultDepotLat,
            OriginLng = DefaultDepotLng,
            DestinationAddress = "Chi nhánh Cà phê Phin Việt - Quận 1 (88 Lê Lợi, Bến Nghé)",
            DestinationLat = 10.7736,
            DestinationLng = 106.7007,
            PlannedDepartureTime = nowUtc,
            EstimatedArrivalTime = nowUtc.AddMinutes(18),
            PlannedDistanceKm = 5.20m,
            EstimatedDurationMinutes = 18,
            CongestionFactor = 1.00m,
            EtaSource = EtaCalculationSource.OsrmLive,
            SelectedRouteName = "Kho Tổng → Chi nhánh Quận 1",
            Status = TripStatus.Scheduled,
            Notes = "Đơn đặt trước 1 ngày cho Chi nhánh Quận 1",
            CreatedAt = nowUtc
        };

        var tripQ12 = new Trip
        {
            TripCode = "TR-CF-Q12-03",
            PrimaryDistrictId = GetDist("Q12"),
            OriginAddress = DefaultDepotAddress,
            OriginLat = DefaultDepotLat,
            OriginLng = DefaultDepotLng,
            DestinationAddress = "Chi nhánh Cà phê Phin Việt - Quận 12 (245 Nguyễn Ảnh Thủ)",
            DestinationLat = 10.8671,
            DestinationLng = 106.6413,
            PlannedDepartureTime = nowUtc,
            EstimatedArrivalTime = nowUtc.AddMinutes(35),
            PlannedDistanceKm = 14.10m,
            EstimatedDurationMinutes = 35,
            CongestionFactor = 1.00m,
            EtaSource = EtaCalculationSource.OsrmLive,
            SelectedRouteName = "Kho Tổng → Chi nhánh Quận 12",
            Status = TripStatus.Scheduled,
            Notes = "Đơn đặt trước 1 ngày cho Chi nhánh Quận 12",
            CreatedAt = nowUtc
        };

        db.Trips.AddRange(tripQ9, tripQ1, tripQ12);
        await db.SaveChangesAsync(cancellationToken);

        db.TripAssignments.AddRange(
            new TripAssignment { TripId = tripQ9.Id, VehicleId = vehicles[0].Id, DriverId = drivers[0].Id, ShiftStart = nowUtc, ShiftEnd = nowUtc.AddHours(2), AssignedAt = nowUtc, IsActive = true },
            new TripAssignment { TripId = tripQ1.Id, VehicleId = vehicles[1].Id, DriverId = drivers[1].Id, ShiftStart = nowUtc, ShiftEnd = nowUtc.AddHours(2), AssignedAt = nowUtc, IsActive = true },
            new TripAssignment { TripId = tripQ12.Id, VehicleId = vehicles[2].Id, DriverId = drivers[2].Id, ShiftStart = nowUtc, ShiftEnd = nowUtc.AddHours(2), AssignedAt = nowUtc, IsActive = true }
        );

        db.ShipmentOrders.AddRange(
            new ShipmentOrder
            {
                OrderCode = "ORD-Q9-001",
                TripId = tripQ9.Id,
                StopSequence = 1,
                DistrictId = GetDist("Q9"),
                WardCode = "HIEP_PHU",
                CustomerName = "Quán Cà Phê Phin Việt - Chi nhánh Quận 9",
                CustomerPhone = "0903100009",
                DeliveryAddress = "188 Lê Văn Việt, P. Hiệp Phú, Quận 9, TP.HCM",
                DeliveryLat = 10.8456,
                DeliveryLng = 106.7944,
                CargoDescription = "30kg hạt Arabica rang mộc, 12 thùng sữa tươi, 5 thùng ly giấy 16oz",
                CargoWeightKg = 220m,
                Status = OrderStatus.Assigned,
                CreatedAt = nowUtc
            },
            new ShipmentOrder
            {
                OrderCode = "ORD-Q1-002",
                TripId = tripQ1.Id,
                StopSequence = 1,
                DistrictId = GetDist("Q1"),
                WardCode = "BEN_NGHE",
                CustomerName = "Quán Cà Phê Phin Việt - Chi nhánh Quận 1",
                CustomerPhone = "0903100001",
                DeliveryAddress = "88 Lê Lợi, P. Bến Nghé, Quận 1, TP.HCM",
                DeliveryLat = 10.7736,
                DeliveryLng = 106.7007,
                CargoDescription = "25kg hạt Espresso Blend, 10 thùng sữa yến mạch, 4 thùng syrup đào",
                CargoWeightKg = 195m,
                Status = OrderStatus.Assigned,
                CreatedAt = nowUtc
            },
            new ShipmentOrder
            {
                OrderCode = "ORD-Q12-003",
                TripId = tripQ12.Id,
                StopSequence = 1,
                DistrictId = GetDist("Q12"),
                WardCode = "HIEP_THANH",
                CustomerName = "Quán Cà Phê Phin Việt - Chi nhánh Quận 12",
                CustomerPhone = "0903100012",
                DeliveryAddress = "245 Nguyễn Ảnh Thủ, P. Hiệp Thành, Quận 12, TP.HCM",
                DeliveryLat = 10.8671,
                DeliveryLng = 106.6413,
                CargoDescription = "35kg hạt Robusta Honey, 14 thùng sữa đặc, 6 thùng trà ô long & ống hút",
                CargoWeightKg = 260m,
                Status = OrderStatus.Assigned,
                CreatedAt = nowUtc
            }
        );

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("DbSeeder đã nạp 3 chuyến chờ xuất phát (Quận 9, Quận 1, Quận 12) cho 4 xe tại Kho.");
    }
}
