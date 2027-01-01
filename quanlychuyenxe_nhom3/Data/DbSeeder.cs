using Microsoft.EntityFrameworkCore;
using quanlychuyenxe_nhom3.Models.Entities;
using quanlychuyenxe_nhom3.Models.Enums;
using quanlychuyenxe_nhom3.Services;

namespace quanlychuyenxe_nhom3.Data;

/// <summary>
/// Nạp dữ liệu mẫu an toàn (idempotent) vào PostgreSQL cho bài toán
/// giao nguyên liệu & vật tư chuỗi quán cà phê theo từng chi nhánh/quận tại TP.HCM.
/// </summary>
public static class DbSeeder
{
    public static async Task SeedAsync(AppDbContext db, ILogger logger, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!await db.Database.CanConnectAsync(cancellationToken))
            {
                logger.LogWarning("Không thể kết nối PostgreSQL khi khởi động. Bỏ qua DbSeeder.");
                return;
            }

            await SeedDistrictsIfEmptyAsync(db, logger, cancellationToken);
            await SeedSimulationAndCongestionZonesIfEmptyAsync(db, logger, cancellationToken);
            await SeedTrafficPeakRulesIfEmptyAsync(db, cancellationToken);
            await SeedDriversAndVehiclesIfEmptyAsync(db, logger, cancellationToken);
            await SeedTripsAndOrdersIfEmptyAsync(db, logger, cancellationToken);
            await SeedTrip1GpsLogsIfEmptyAsync(db, logger, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Bỏ qua DbSeeder vì cơ sở dữ liệu PostgreSQL chưa sẵn sàng hoặc chưa chạy migration.");
        }
    }

    private static async Task SeedDistrictsIfEmptyAsync(
        AppDbContext db,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        if (await db.Districts.AnyAsync(cancellationToken))
        {
            return;
        }

        db.Districts.AddRange(
            new District { Code = "TD", Name = "TP. Thủ Đức", City = "TP. Hồ Chí Minh", DirectionZone = "East", CenterLat = 10.8231, CenterLng = 106.7628 },
            new District { Code = "Q1", Name = "Quận 1", City = "TP. Hồ Chí Minh", DirectionZone = "Center", CenterLat = 10.7769, CenterLng = 106.7009 },
            new District { Code = "Q3", Name = "Quận 3", City = "TP. Hồ Chí Minh", DirectionZone = "Center", CenterLat = 10.7844, CenterLng = 106.6844 },
            new District { Code = "BT", Name = "Quận Bình Thạnh", City = "TP. Hồ Chí Minh", DirectionZone = "East", CenterLat = 10.8038, CenterLng = 106.7091 },
            new District { Code = "Q7", Name = "Quận 7", City = "TP. Hồ Chí Minh", DirectionZone = "South", CenterLat = 10.7340, CenterLng = 106.7218 },
            new District { Code = "TB", Name = "Quận Tân Bình", City = "TP. Hồ Chí Minh", DirectionZone = "West", CenterLat = 10.8014, CenterLng = 106.6526 },
            new District { Code = "BTN", Name = "Quận Bình Tân", City = "TP. Hồ Chí Minh", DirectionZone = "West", CenterLat = 10.7652, CenterLng = 106.6038 }
        );

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("DbSeeder đã nạp sẵn 7 Quận/Huyện TP.HCM vào PostgreSQL.");
    }

    private static async Task SeedSimulationAndCongestionZonesIfEmptyAsync(
        AppDbContext db,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        if (!await db.SimulationConfigs.AnyAsync(cancellationToken))
        {
            db.SimulationConfigs.Add(new SimulationConfig
            {
                Id = 1,
                IsPeakHour = false,
                PeakHourSpeedMultiplier = 0.65m,
                DefaultCongestionSpeedKmh = 10.0,
                UpdatedAtUtc = DateTimeOffset.UtcNow,
                UpdatedBy = "DbSeeder"
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        if (await db.CongestionZones.AnyAsync(cancellationToken))
        {
            return;
        }

        var districts = await db.Districts.AsNoTracking().ToDictionaryAsync(d => d.Code, d => d.Id, cancellationToken);
        int? GetDistrictId(string code) => districts.TryGetValue(code, out var id) ? id : null;
        var nowUtc = DateTimeOffset.UtcNow;

        db.CongestionZones.AddRange(
            new CongestionZone
            {
                Code = "NUT_AN_PHU",
                Name = "Nút giao An Phú (Mai Chí Thọ - Xa lộ Hà Nội)",
                DistrictId = GetDistrictId("TD"),
                Latitude = 10.7990,
                Longitude = 106.7465,
                RadiusMeters = 600,
                Severity = CongestionSeverity.Heavy,
                CongestionSpeedKmh = 8.0,
                IsActive = false,
                Description = "Nút giao cửa ngõ phía Đông thường ùn tắc nặng giờ cao điểm.",
                UpdatedAtUtc = nowUtc
            },
            new CongestionZone
            {
                Code = "VX_MY_THUY",
                Name = "Vòng xoay Mỹ Thủy - Nguyễn Thị Định",
                DistrictId = GetDistrictId("TD"),
                Latitude = 10.7744,
                Longitude = 106.7738,
                RadiusMeters = 550,
                Severity = CongestionSeverity.Heavy,
                CongestionSpeedKmh = 9.0,
                IsActive = false,
                Description = "Điểm nghẽn cổ chai tuyến Đồng Văn Cống - Nguyễn Thị Định.",
                UpdatedAtUtc = nowUtc
            },
            new CongestionZone
            {
                Code = "NT_HANG_XANH",
                Name = "Ngã tư Hàng Xanh - Điện Biên Phủ",
                DistrictId = GetDistrictId("BT"),
                Latitude = 10.8013,
                Longitude = 106.7113,
                RadiusMeters = 450,
                Severity = CongestionSeverity.Moderate,
                CongestionSpeedKmh = 14.0,
                IsActive = false,
                Description = "Nút giao đông xe vào giờ cao điểm nối Bình Thạnh - Quận 1.",
                UpdatedAtUtc = nowUtc
            },
            new CongestionZone
            {
                Code = "CONG_HOA_LCC",
                Name = "Trục Cộng Hòa - Vòng xoay Lăng Cha Cả",
                DistrictId = GetDistrictId("TB"),
                Latitude = 10.8016,
                Longitude = 106.6634,
                RadiusMeters = 600,
                Severity = CongestionSeverity.Heavy,
                CongestionSpeedKmh = 10.0,
                IsActive = false,
                Description = "Tuyến cửa ngõ sân bay Tân Sơn Nhất thường kẹt kéo dài.",
                UpdatedAtUtc = nowUtc
            },
            new CongestionZone
            {
                Code = "VX_DAN_CHU",
                Name = "Vòng xoay Dân Chủ (CMT8 - 3 Tháng 2)",
                DistrictId = GetDistrictId("Q3"),
                Latitude = 10.7716,
                Longitude = 106.6762,
                RadiusMeters = 400,
                Severity = CongestionSeverity.Moderate,
                CongestionSpeedKmh = 13.0,
                IsActive = false,
                Description = "Vòng xoay trung tâm Quận 3 mật độ xe máy dày đặc.",
                UpdatedAtUtc = nowUtc
            }
        );

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("DbSeeder đã nạp sẵn cấu hình Simulation Mode và 5 điểm đen ùn tắc TP.HCM.");
    }

    private static async Task SeedTrafficPeakRulesIfEmptyAsync(
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        if (await db.TrafficPeakRules.AnyAsync(cancellationToken))
        {
            return;
        }

        db.TrafficPeakRules.AddRange(
            new TrafficPeakRule
            {
                Name = "Cao điểm sáng",
                StartTime = new TimeOnly(6, 30),
                EndTime = new TimeOnly(9, 0),
                CongestionMultiplier = 1.45m,
                Description = "Khung giờ giao nguyên liệu đầu ngày cho các quán cà phê tại cửa ngõ TP.HCM."
            },
            new TrafficPeakRule
            {
                Name = "Đông xe buổi trưa",
                StartTime = new TimeOnly(11, 30),
                EndTime = new TimeOnly(13, 0),
                CongestionMultiplier = 1.15m,
                Description = "Lưu lượng xe tăng nhẹ khu vực văn phòng Quận 1, Quận 3."
            },
            new TrafficPeakRule
            {
                Name = "Cao điểm chiều",
                StartTime = new TimeOnly(16, 30),
                EndTime = new TimeOnly(19, 30),
                CongestionMultiplier = 1.55m,
                Description = "Ùn tắc nặng tại Xa lộ Hà Nội, Hàng Xanh và các trục trung tâm."
            }
        );

        await db.SaveChangesAsync(cancellationToken);
    }

    private static async Task SeedDriversAndVehiclesIfEmptyAsync(
        AppDbContext db,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var nowUtc = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(nowUtc.AddHours(7).DateTime);

        if (!await db.Drivers.AnyAsync(cancellationToken))
        {
            db.Drivers.AddRange(
                new Driver
                {
                    FullName = "Nguyễn Văn Hùng",
                    Phone = "0903111222",
                    LicenseNumber = "790123456001",
                    LicenseClass = LicenseClass.C,
                    LicenseExpiryDate = today.AddYears(3),
                    Status = DriverStatus.OnTrip,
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
                }
            );
        }

        if (!await db.Vehicles.AnyAsync(cancellationToken))
        {
            db.Vehicles.AddRange(
                new Vehicle
                {
                    LicensePlate = "51C-456.78",
                    VehicleType = "Xe tải lạnh Hyundai Porter 1.5T (chở sữa & nguyên liệu)",
                    PayloadCapacityTons = 1.5m,
                    BotVehicleGroup = BotVehicleGroup.Group1_Under2Tons,
                    RequiredLicenseClass = LicenseClass.B2,
                    FuelNormPer100Km = 10.5m,
                    FuelType = FuelType.Diesel,
                    Status = VehicleStatus.InTransit,
                    CreatedAt = nowUtc
                },
                new Vehicle
                {
                    LicensePlate = "51D-889.12",
                    VehicleType = "Xe tải thùng kín Isuzu QKR 2.4T (giao nội thành)",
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
                    VehicleType = "Xe tải van Suzuki Blind Van 0.75T (giao hẻm/giờ cấm tải)",
                    PayloadCapacityTons = 0.75m,
                    BotVehicleGroup = BotVehicleGroup.Group1_Under2Tons,
                    RequiredLicenseClass = LicenseClass.B2,
                    FuelNormPer100Km = 7.5m,
                    FuelType = FuelType.Gasoline,
                    Status = VehicleStatus.Available,
                    CreatedAt = nowUtc
                }
            );
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static async Task SeedTripsAndOrdersIfEmptyAsync(
        AppDbContext db,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var nowUtc = DateTimeOffset.UtcNow;
        var districts = await db.Districts.AsNoTracking().ToDictionaryAsync(d => d.Code, d => d.Id, cancellationToken);
        int RequireDistrict(string code) => districts.TryGetValue(code, out var id) ? id : districts.Values.First();

        Trip? trip1 = await db.Trips.FirstOrDefaultAsync(t => t.TripCode == "TR-HCM-001", cancellationToken);
        Trip? trip2 = await db.Trips.FirstOrDefaultAsync(t => t.TripCode == "TR-HCM-002", cancellationToken);

        if (!await db.Trips.AnyAsync(cancellationToken))
        {
            var drivers = await db.Drivers.OrderBy(d => d.Id).ToListAsync(cancellationToken);
            var vehicles = await db.Vehicles.OrderBy(v => v.Id).ToListAsync(cancellationToken);

            trip1 = new Trip
            {
                TripCode = "TR-HCM-001",
                PrimaryDistrictId = RequireDistrict("TD"),
                OriginAddress = "Kho Tổng Nguyên Liệu Cà Phê Thủ Đức, Xa lộ Hà Nội, TP. Thủ Đức, TP.HCM",
                OriginLat = 10.8491,
                OriginLng = 106.7717,
                DestinationAddress = "Quán Cà Phê Highlands - Chi nhánh Cát Lái, TP. Thủ Đức, TP.HCM",
                DestinationLat = 10.7662,
                DestinationLng = 106.7876,
                PlannedDepartureTime = nowUtc.AddMinutes(-24),
                ActualDepartureTime = nowUtc.AddMinutes(-22),
                EstimatedArrivalTime = nowUtc.AddMinutes(16),
                PlannedDistanceKm = 14.50m,
                CongestionFactor = 1.25m,
                EstimatedDurationMinutes = 38,
                EtaSource = EtaCalculationSource.OfflinePeakHourFallback,
                SelectedRouteName = "Xa lộ Hà Nội - Mai Chí Thọ - Đồng Văn Cống",
                Status = TripStatus.InProgress,
                Notes = "Chuyến giao nguyên liệu pha chế sáng cho 2 chi nhánh cà phê khu vực TP. Thủ Đức",
                CreatedAt = nowUtc.AddHours(-1)
            };

            trip2 = new Trip
            {
                TripCode = "TR-HCM-002",
                PrimaryDistrictId = RequireDistrict("Q3"),
                OriginAddress = "Kho Rang Xay Trung Chuyển Bình Tân, Kinh Dương Vương, TP.HCM",
                OriginLat = 10.7652,
                OriginLng = 106.6038,
                DestinationAddress = "Quán Cà Phê Phin Việt - Chi nhánh Võ Văn Tần, Quận 3, TP.HCM",
                DestinationLat = 10.7758,
                DestinationLng = 106.6889,
                PlannedDepartureTime = nowUtc.AddHours(2),
                EstimatedArrivalTime = nowUtc.AddHours(2).AddMinutes(35),
                PlannedDistanceKm = 11.20m,
                CongestionFactor = 1.35m,
                EstimatedDurationMinutes = 35,
                EtaSource = EtaCalculationSource.OfflinePeakHourFallback,
                SelectedRouteName = "Kinh Dương Vương - Hồng Bàng - Võ Văn Tần",
                Status = TripStatus.Scheduled,
                Notes = "Giao bổ sung hạt Arabica, sữa thanh trùng & ly giấy cho chi nhánh Quận 3",
                CreatedAt = nowUtc
            };

            db.Trips.AddRange(trip1, trip2);
            await db.SaveChangesAsync(cancellationToken);

            if (drivers.Count > 0 && vehicles.Count > 0)
            {
                db.TripAssignments.AddRange(
                    new TripAssignment
                    {
                        TripId = trip1.Id,
                        VehicleId = vehicles[0].Id,
                        DriverId = drivers[0].Id,
                        ShiftStart = trip1.PlannedDepartureTime,
                        ShiftEnd = trip1.EstimatedArrivalTime.AddMinutes(30),
                        AssignedAt = nowUtc,
                        IsActive = true
                    },
                    new TripAssignment
                    {
                        TripId = trip2.Id,
                        VehicleId = vehicles.Count > 1 ? vehicles[1].Id : vehicles[0].Id,
                        DriverId = drivers.Count > 1 ? drivers[1].Id : drivers[0].Id,
                        ShiftStart = trip2.PlannedDepartureTime,
                        ShiftEnd = trip2.EstimatedArrivalTime.AddMinutes(30),
                        AssignedAt = nowUtc,
                        IsActive = true
                    });
                await db.SaveChangesAsync(cancellationToken);
            }

            logger.LogInformation("DbSeeder đã nạp sẵn 2 chuyến xe giao nguyên liệu cà phê tại TP.HCM.");
        }

        if (await db.ShipmentOrders.AnyAsync(cancellationToken))
        {
            return;
        }

        var orders = new List<ShipmentOrder>
        {
            // 2 đơn đã gom vào chuyến TR-HCM-001 theo StopSequence 1 -> 2
            new()
            {
                OrderCode = "ORD-CF-001",
                TripId = trip1?.Id,
                StopSequence = trip1 is not null ? 1 : null,
                DistrictId = RequireDistrict("TD"),
                WardCode = "AN_PHU",
                CustomerName = "Quán Cà Phê Phin Việt - Chi nhánh An Phú",
                CustomerPhone = "0903100001",
                DeliveryAddress = "18 Song Hành, P. An Phú, TP. Thủ Đức, TP.HCM",
                DeliveryLat = 10.7995,
                DeliveryLng = 106.7468,
                CargoDescription = "30kg hạt Arabica rang vừa, 12 thùng sữa tươi thanh trùng, 5 thùng ly giấy 16oz",
                CargoWeightKg = 240m,
                Status = trip1 is not null ? OrderStatus.InTransit : OrderStatus.Pending,
                CreatedAt = nowUtc.AddHours(-2)
            },
            new()
            {
                OrderCode = "ORD-CF-002",
                TripId = trip1?.Id,
                StopSequence = trip1 is not null ? 2 : null,
                DistrictId = RequireDistrict("TD"),
                WardCode = "CAT_LAI",
                CustomerName = "Quán Cà Phê Phin Việt - Chi nhánh Cát Lái",
                CustomerPhone = "0903100002",
                DeliveryAddress = "889 Nguyễn Thị Định, P. Cát Lái, TP. Thủ Đức, TP.HCM",
                DeliveryLat = 10.7662,
                DeliveryLng = 106.7876,
                CargoDescription = "25kg hạt Robusta Honey, 10 thùng sữa đặc có đường, 4 thùng syrup đào & đường đen",
                CargoWeightKg = 210m,
                Status = trip1 is not null ? OrderStatus.InTransit : OrderStatus.Pending,
                CreatedAt = nowUtc.AddHours(-2)
            },

            // 1 đơn đã gom vào chuyến TR-HCM-002 theo StopSequence 1
            new()
            {
                OrderCode = "ORD-CF-003",
                TripId = trip2?.Id,
                StopSequence = trip2 is not null ? 1 : null,
                DistrictId = RequireDistrict("Q3"),
                WardCode = "VO_THI_SAU",
                CustomerName = "Quán Cà Phê Phin Việt - Chi nhánh Võ Văn Tần",
                CustomerPhone = "0903100003",
                DeliveryAddress = "142 Võ Văn Tần, P. Võ Thị Sáu, Quận 3, TP.HCM",
                DeliveryLat = 10.7758,
                DeliveryLng = 106.6889,
                CargoDescription = "40kg hạt cà phê Espresso Blend, 15 thùng sữa hạt, 6 thùng ly nắp cầu & ống hút",
                CargoWeightKg = 310m,
                Status = trip2 is not null ? OrderStatus.Assigned : OrderStatus.Pending,
                CreatedAt = nowUtc.AddHours(-1)
            },

            // --- 3 đơn Pending cùng TP. Thủ Đức (để demo lọc Quận Thủ Đức -> gom 2-3 đơn thành 1 Trip) ---
            new()
            {
                OrderCode = "ORD-CF-004",
                DistrictId = RequireDistrict("TD"),
                WardCode = "BINH_THO",
                CustomerName = "Tiệm Cà Phê Góc Phố - Chi nhánh Võ Văn Ngân",
                CustomerPhone = "0908200004",
                DeliveryAddress = "128 Võ Văn Ngân, P. Bình Thọ, TP. Thủ Đức, TP.HCM",
                DeliveryLat = 10.8504,
                DeliveryLng = 106.7623,
                CargoDescription = "20kg hạt Robusta rang đậm, 8 thùng sữa đặc, 3 thùng trà ô long nguyên lá",
                CargoWeightKg = 165m,
                Status = OrderStatus.Pending,
                CreatedAt = nowUtc.AddMinutes(-50)
            },
            new()
            {
                OrderCode = "ORD-CF-005",
                DistrictId = RequireDistrict("TD"),
                WardCode = "PHUOC_LONG_A",
                CustomerName = "Tiệm Cà Phê Góc Phố - Chi nhánh Đỗ Xuân Hợp",
                CustomerPhone = "0908200005",
                DeliveryAddress = "260 Đỗ Xuân Hợp, P. Phước Long A, TP. Thủ Đức, TP.HCM",
                DeliveryLat = 10.8197,
                DeliveryLng = 106.7746,
                CargoDescription = "15kg hạt Arabica Cầu Đất, 10 thùng sữa tươi không đường, 4 thùng bột matcha Nhật",
                CargoWeightKg = 180m,
                Status = OrderStatus.Pending,
                CreatedAt = nowUtc.AddMinutes(-45)
            },
            new()
            {
                OrderCode = "ORD-CF-006",
                DistrictId = RequireDistrict("TD"),
                WardCode = "THAO_DIEN",
                CustomerName = "Quán Cà Phê Specialty - Chi nhánh Thảo Điền",
                CustomerPhone = "0908200006",
                DeliveryAddress = "45 Xuân Thủy, P. Thảo Điền, TP. Thủ Đức, TP.HCM",
                DeliveryLat = 10.8039,
                DeliveryLng = 106.7335,
                CargoDescription = "25kg hạt Single Origin Ethiopia, 12 thùng sữa yến mạch Oatside, 3 thùng syrup vanilla",
                CargoWeightKg = 205m,
                Status = OrderStatus.Pending,
                CreatedAt = nowUtc.AddMinutes(-40)
            },

            // --- 3 đơn Pending khu vực Trung tâm (Bình Thạnh & Quận 1) ---
            new()
            {
                OrderCode = "ORD-CF-007",
                DistrictId = RequireDistrict("BT"),
                WardCode = "PHUONG_25",
                CustomerName = "Quán Cà Phê Phin Việt - Chi nhánh Hàng Xanh",
                CustomerPhone = "0912300007",
                DeliveryAddress = "480 Điện Biên Phủ, P.25, Q. Bình Thạnh, TP.HCM",
                DeliveryLat = 10.8017,
                DeliveryLng = 106.7145,
                CargoDescription = "30kg hạt cà phê rang mộc, 10 thùng sữa đặc, 6 thùng ly nhựa PET 500ml",
                CargoWeightKg = 220m,
                Status = OrderStatus.Pending,
                CreatedAt = nowUtc.AddMinutes(-35)
            },
            new()
            {
                OrderCode = "ORD-CF-008",
                DistrictId = RequireDistrict("Q1"),
                WardCode = "DA_KAO",
                CustomerName = "Quán Cà Phê Phin Việt - Chi nhánh Đa Kao Q.1",
                CustomerPhone = "0912300008",
                DeliveryAddress = "62 Nguyễn Thị Minh Khai, P. Đa Kao, Quận 1, TP.HCM",
                DeliveryLat = 10.7867,
                DeliveryLng = 106.6994,
                CargoDescription = "20kg hạt Espresso Ý, 14 thùng sữa tươi thanh trùng, 5 thùng bột cacao nguyên chất",
                CargoWeightKg = 235m,
                Status = OrderStatus.Pending,
                CreatedAt = nowUtc.AddMinutes(-30)
            },
            new()
            {
                OrderCode = "ORD-CF-009",
                DistrictId = RequireDistrict("Q1"),
                WardCode = "BEN_NGHE",
                CustomerName = "Quán Cà Phê Phin Việt - Chi nhánh Lê Lợi Q.1",
                CustomerPhone = "0912300009",
                DeliveryAddress = "88 Lê Lợi, P. Bến Nghé, Quận 1, TP.HCM",
                DeliveryLat = 10.7736,
                DeliveryLng = 106.7007,
                CargoDescription = "35kg hạt Arabica tuyển chọn, 8 thùng trà đen đặc biệt, 8 thùng ly giấy 2 lớp",
                CargoWeightKg = 250m,
                Status = OrderStatus.Pending,
                CreatedAt = nowUtc.AddMinutes(-25)
            },

            // --- 2 đơn Pending khu vực Quận 7 (hướng Nam) ---
            new()
            {
                OrderCode = "ORD-CF-010",
                DistrictId = RequireDistrict("Q7"),
                WardCode = "TAN_HUNG",
                CustomerName = "Tiệm Cà Phê Góc Phố - Chi nhánh Nguyễn Hữu Thọ Q.7",
                CustomerPhone = "0934400010",
                DeliveryAddress = "469 Nguyễn Hữu Thọ, P. Tân Hưng, Quận 7, TP.HCM",
                DeliveryLat = 10.7411,
                DeliveryLng = 106.7021,
                CargoDescription = "25kg hạt Robusta rang bơ, 12 thùng sữa tươi, 5 thùng trân châu & thạch trà sữa",
                CargoWeightKg = 260m,
                Status = OrderStatus.Pending,
                CreatedAt = nowUtc.AddMinutes(-20)
            },
            new()
            {
                OrderCode = "ORD-CF-011",
                DistrictId = RequireDistrict("Q7"),
                WardCode = "TAN_PHU",
                CustomerName = "Quán Cà Phê Specialty - Chi nhánh Phú Mỹ Hưng Q.7",
                CustomerPhone = "0934400011",
                DeliveryAddress = "799 Nguyễn Văn Linh, P. Tân Phú, Quận 7, TP.HCM",
                DeliveryLat = 10.7294,
                DeliveryLng = 106.7219,
                CargoDescription = "20kg hạt Arabica Đà Lạt, 10 thùng sữa hạt hạnh nhân, 4 thùng syrup caramel & hazelnut",
                CargoWeightKg = 195m,
                Status = OrderStatus.Pending,
                CreatedAt = nowUtc.AddMinutes(-15)
            }
        };

        db.ShipmentOrders.AddRange(orders);
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("DbSeeder đã nạp sẵn {Count} đơn nguyên liệu quán cà phê (ShipmentOrders) tại TP.HCM.", orders.Count);
    }

    private static async Task SeedTrip1GpsLogsIfEmptyAsync(
        AppDbContext db,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var trip1 = await db.Trips
            .OrderBy(t => t.Id)
            .FirstOrDefaultAsync(t => t.TripCode == "TR-HCM-001", cancellationToken)
            ?? await db.Trips.OrderBy(t => t.Id).FirstOrDefaultAsync(cancellationToken);

        if (trip1 is null)
        {
            return;
        }

        var hasLogs = await db.TripGpsLogs
            .AsNoTracking()
            .AnyAsync(g => g.TripId == trip1.Id, cancellationToken);

        if (hasLogs)
        {
            return;
        }

        var routePoints = HcmcRoutePolylines.ThuDucToCatLai;
        var baseTimeUtc = DateTime.UtcNow.AddMinutes(-22);
        var syncedTimeUtc = DateTime.UtcNow;

        var seedSpecs = new (int PointIdx, int OffsetMin, double Speed, double Accuracy, bool IsOffline, string Signal)[]
        {
            (0,  0, 26.5,  6.5, false, "OK"),
            (1,  2, 34.2,  7.0, false, "OK"),
            (2,  4, 38.0,  6.8, false, "OK"),
            (3,  6, 35.4,  7.5, false, "OK"),
            (4,  8, 31.0,  9.2, true,  "OK"),
            (5, 10, 29.8, 10.5, true,  "OK"),
            (6, 12, 33.6,  9.8, true,  "OK"),
            (7, 14, 27.4, 11.4, true,  "OK"),
            (8, 16, 21.5, 42.0, true,  "SIGNAL_LOST_TUNNEL"),
            (9, 18, 34.8,  7.2, false, "OK"),
            (10, 20, 36.2, 6.4, false, "OK")
        };

        var logs = seedSpecs.Select((s, idx) => new TripGpsLog
        {
            ClientLogId = $"seed-tr{trip1.Id}-gps-{idx + 1:000}",
            TripId = trip1.Id,
            Latitude = routePoints[s.PointIdx].Lat,
            Longitude = routePoints[s.PointIdx].Lng,
            SpeedKmh = s.Speed,
            AccuracyM = s.Accuracy,
            IsOfflineLog = s.IsOffline,
            SignalState = s.Signal,
            RecordedAtUtc = DateTime.SpecifyKind(baseTimeUtc.AddMinutes(s.OffsetMin), DateTimeKind.Utc),
            SyncedAtUtc = s.IsOffline
                ? DateTime.SpecifyKind(baseTimeUtc.AddMinutes(18), DateTimeKind.Utc)
                : DateTime.SpecifyKind(syncedTimeUtc, DateTimeKind.Utc)
        }).ToList();

        await db.TripGpsLogs.AddRangeAsync(logs, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        logger.LogInformation("DbSeeder đã nạp sẵn {Count} điểm GPS mẫu cho chuyến {TripCode}.", logs.Count, trip1.TripCode);
    }
}
