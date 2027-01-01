using quanlychuyenxe_nhom3.Models.Entities;
using quanlychuyenxe_nhom3.Models.Enums;

namespace quanlychuyenxe_nhom3.Data;

/// <summary>
/// Kho dữ liệu In-Memory dùng tạm cho Tuần 1 (thread-safe).
/// Cấu trúc bảng phản ánh trực tiếp sơ đồ PostgreSQL để thay thế bằng AppDbContext ở Tuần 2.
/// </summary>
public class InMemoryFleetStore
{
    public object SyncRoot { get; } = new();

    public List<Vehicle> Vehicles { get; } = [];
    public List<Driver> Drivers { get; } = [];
    public List<Trip> Trips { get; } = [];
    public List<TripAssignment> TripAssignments { get; } = [];
    public List<ShipmentOrder> Orders { get; } = [];
    public List<TollStation> TollStations { get; } = [];
    public List<TollFeeRate> TollFeeRates { get; } = [];
    public List<TollRecord> TollRecords { get; } = [];
    public List<FuelPriceConfig> FuelPriceConfigs { get; } = [];
    public List<FuelExpense> FuelExpenses { get; } = [];
    public List<TrafficPeakRule> TrafficPeakRules { get; } = [];
    public List<RouteTemplate> RouteTemplates { get; } = [];

    private int _vehicleSeq;
    private int _driverSeq;
    private int _tripSeq;
    private int _assignmentSeq;
    private int _orderSeq;
    private int _tollStationSeq;
    private int _tollFeeRateSeq;
    private int _tollRecordSeq;
    private int _fuelPriceSeq;
    private int _fuelExpenseSeq;
    private int _peakRuleSeq;
    private int _routeTemplateSeq;

    public InMemoryFleetStore()
    {
        SeedData();
    }

    public int NextVehicleId() => ++_vehicleSeq;
    public int NextDriverId() => ++_driverSeq;
    public int NextTripId() => ++_tripSeq;
    public int NextAssignmentId() => ++_assignmentSeq;
    public int NextOrderId() => ++_orderSeq;
    public int NextTollStationId() => ++_tollStationSeq;
    public int NextTollFeeRateId() => ++_tollFeeRateSeq;
    public int NextTollRecordId() => ++_tollRecordSeq;
    public int NextFuelPriceId() => ++_fuelPriceSeq;
    public int NextFuelExpenseId() => ++_fuelExpenseSeq;

    private void SeedData()
    {
        var vnOffset = TimeSpan.FromHours(7);
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        var nowVn = DateTimeOffset.UtcNow.ToOffset(vnOffset);

        // 1. Đội xe tải mẫu
        Vehicles.AddRange([
            new Vehicle
            {
                Id = NextVehicleId(),
                LicensePlate = "51C-456.78",
                VehicleType = "Xe tải thùng kín Hyundai Mighty 1.9T",
                PayloadCapacityTons = 1.9m,
                BotVehicleGroup = BotVehicleGroup.Group1_Under2Tons,
                RequiredLicenseClass = LicenseClass.B2,
                FuelNormPer100Km = 10.5m,
                FuelType = FuelType.Diesel,
                Status = VehicleStatus.InTransit,
                CreatedAt = nowVn.AddDays(-30)
            },
            new Vehicle
            {
                Id = NextVehicleId(),
                LicensePlate = "51D-889.12",
                VehicleType = "Xe tải Isuzu NQR 5 tấn",
                PayloadCapacityTons = 5.0m,
                BotVehicleGroup = BotVehicleGroup.Group3_From4To10Tons,
                RequiredLicenseClass = LicenseClass.C,
                FuelNormPer100Km = 16.0m,
                FuelType = FuelType.Diesel,
                Status = VehicleStatus.Available,
                CreatedAt = nowVn.AddDays(-25)
            },
            new Vehicle
            {
                Id = NextVehicleId(),
                LicensePlate = "61C-321.45",
                VehicleType = "Xe tải Hino FG 8.5 tấn",
                PayloadCapacityTons = 8.5m,
                BotVehicleGroup = BotVehicleGroup.Group3_From4To10Tons,
                RequiredLicenseClass = LicenseClass.C,
                FuelNormPer100Km = 21.5m,
                FuelType = FuelType.Diesel,
                Status = VehicleStatus.Available,
                CreatedAt = nowVn.AddDays(-20)
            },
            new Vehicle
            {
                Id = NextVehicleId(),
                LicensePlate = "50H-777.99",
                VehicleType = "Xe đầu kéo Chenglong 24 tấn (Container)",
                PayloadCapacityTons = 24.0m,
                BotVehicleGroup = BotVehicleGroup.Group5_Over18TonsOrContainer,
                RequiredLicenseClass = LicenseClass.FC,
                FuelNormPer100Km = 34.0m,
                FuelType = FuelType.Diesel,
                Status = VehicleStatus.Available,
                CreatedAt = nowVn.AddDays(-15)
            }
        ]);

        // 2. Danh sách tài xế mẫu
        Drivers.AddRange([
            new Driver
            {
                Id = NextDriverId(),
                FullName = "Nguyễn Văn Hùng",
                Phone = "0903111222",
                LicenseNumber = "790123456001",
                LicenseClass = LicenseClass.B2,
                LicenseExpiryDate = today.AddYears(2),
                Status = DriverStatus.OnTrip,
                CreatedAt = nowVn.AddDays(-30)
            },
            new Driver
            {
                Id = NextDriverId(),
                FullName = "Trần Minh Tuấn",
                Phone = "0908222333",
                LicenseNumber = "790123456002",
                LicenseClass = LicenseClass.C,
                LicenseExpiryDate = today.AddYears(3),
                Status = DriverStatus.Available,
                CreatedAt = nowVn.AddDays(-25)
            },
            new Driver
            {
                Id = NextDriverId(),
                FullName = "Lê Hoàng Nam",
                Phone = "0912333444",
                LicenseNumber = "790123456003",
                LicenseClass = LicenseClass.FC,
                LicenseExpiryDate = today.AddYears(4),
                Status = DriverStatus.Available,
                CreatedAt = nowVn.AddDays(-20)
            },
            new Driver
            {
                Id = NextDriverId(),
                FullName = "Phạm Quốc Bảo",
                Phone = "0934555666",
                LicenseNumber = "790123456004",
                LicenseClass = LicenseClass.C,
                LicenseExpiryDate = today.AddYears(1),
                Status = DriverStatus.Available,
                CreatedAt = nowVn.AddDays(-12)
            }
        ]);

        // 3. Khung giờ cao điểm (dùng cho ETA Offline Fallback)
        TrafficPeakRules.AddRange([
            new TrafficPeakRule
            {
                Id = ++_peakRuleSeq,
                Name = "Cao điểm sáng",
                StartTime = new TimeOnly(6, 30),
                EndTime = new TimeOnly(9, 0),
                CongestionMultiplier = 1.45m,
                Description = "Mật độ phương tiện cao tại các cửa ngõ TP.HCM buổi sáng."
            },
            new TrafficPeakRule
            {
                Id = ++_peakRuleSeq,
                Name = "Đông xe buổi trưa",
                StartTime = new TimeOnly(11, 30),
                EndTime = new TimeOnly(13, 0),
                CongestionMultiplier = 1.15m,
                Description = "Lưu lượng xe tải trung chuyển tăng nhẹ giữa trưa."
            },
            new TrafficPeakRule
            {
                Id = ++_peakRuleSeq,
                Name = "Cao điểm chiều",
                StartTime = new TimeOnly(16, 30),
                EndTime = new TimeOnly(19, 30),
                CongestionMultiplier = 1.55m,
                Description = "Ùn tắc nặng tại Xa lộ Hà Nội, QL1A và các nút giao cửa ngõ chiều tối."
            }
        ]);

        // 4. Trạm thu phí BOT quanh TP.HCM và liên tỉnh
        var botXlhn = AddTollStation("Trạm BOT Xa Lộ Hà Nội", "Xa Lộ Hà Nội - QL1A", 10.8235, 106.7628, 180,
            today.AddMonths(-6), 28_000, 40_000, 55_000, 95_000, 140_000);
        var botLongPhuoc = AddTollStation("Trạm BOT Long Phước", "Cao tốc TP.HCM - Long Thành - Dầu Giây", 10.8091, 106.8427, 200,
            today.AddMonths(-6), 40_000, 60_000, 80_000, 120_000, 180_000);
        var botAnSuong = AddTollStation("Trạm BOT An Sương - An Lạc", "Quốc Lộ 1A - Bình Tân", 10.7796, 106.5978, 180,
            today.AddMonths(-6), 15_000, 25_000, 35_000, 60_000, 90_000);
        var botPhuMy = AddTollStation("Trạm BOT Cầu Phú Mỹ", "Vành Đai 2 - Cát Lái", 10.7445, 106.7438, 180,
            today.AddMonths(-6), 25_000, 35_000, 50_000, 85_000, 130_000);
        var botBenLuc = AddTollStation("Trạm BOT Bến Lức", "Cao tốc TP.HCM - Trung Lương", 10.6420, 106.4892, 200,
            today.AddMonths(-6), 35_000, 50_000, 70_000, 110_000, 160_000);

        // 5. Tuyến mẫu nội bộ (dùng để gợi ý tuyến & Fallback offline khi không nối OSRM)
        RouteTemplates.AddRange([
            new RouteTemplate
            {
                Id = ++_routeTemplateSeq,
                RouteName = "Cao tốc TP.HCM - Long Thành - Dầu Giây",
                OriginArea = "TP.HCM",
                DestinationArea = "Đồng Nai",
                DistanceKm = 42m,
                BaseDurationMinutes = 52,
                TollStationIds = [botLongPhuoc.Id],
                IsHighway = true
            },
            new RouteTemplate
            {
                Id = ++_routeTemplateSeq,
                RouteName = "Xa Lộ Hà Nội - Quốc Lộ 1A",
                OriginArea = "TP.HCM",
                DestinationArea = "Đồng Nai",
                DistanceKm = 36m,
                BaseDurationMinutes = 65,
                TollStationIds = [botXlhn.Id],
                IsHighway = false
            },
            new RouteTemplate
            {
                Id = ++_routeTemplateSeq,
                RouteName = "Cao tốc TP.HCM - Trung Lương",
                OriginArea = "TP.HCM",
                DestinationArea = "Long An",
                DistanceKm = 48m,
                BaseDurationMinutes = 55,
                TollStationIds = [botBenLuc.Id],
                IsHighway = true
            },
            new RouteTemplate
            {
                Id = ++_routeTemplateSeq,
                RouteName = "Quốc Lộ 1A - Bình Chánh - Bến Lức",
                OriginArea = "TP.HCM",
                DestinationArea = "Long An",
                DistanceKm = 44m,
                BaseDurationMinutes = 74,
                TollStationIds = [botAnSuong.Id],
                IsHighway = false
            },
            new RouteTemplate
            {
                Id = ++_routeTemplateSeq,
                RouteName = "Vành Đai 2 - Cao tốc Long Thành - QL51",
                OriginArea = "TP.HCM",
                DestinationArea = "Bà Rịa - Vũng Tàu",
                DistanceKm = 98m,
                BaseDurationMinutes = 125,
                TollStationIds = [botPhuMy.Id, botLongPhuoc.Id],
                IsHighway = true
            }
        ]);

        // 6. Đơn giá nhiên liệu hiện hành
        FuelPriceConfigs.AddRange([
            new FuelPriceConfig
            {
                Id = NextFuelPriceId(),
                FuelType = FuelType.Diesel,
                PricePerLiterVnd = 20_850m,
                EffectiveFrom = today.AddDays(-7)
            },
            new FuelPriceConfig
            {
                Id = NextFuelPriceId(),
                FuelType = FuelType.Gasoline,
                PricePerLiterVnd = 22_400m,
                EffectiveFrom = today.AddDays(-7)
            }
        ]);

        // 7. Chuyến đi, phân công, đơn hàng & lộ phí mẫu
        var trip1Depart = new DateTimeOffset(today.Year, today.Month, today.Day, 7, 30, 0, vnOffset);
        var trip1 = new Trip
        {
            Id = NextTripId(),
            TripCode = "TR-2026-001",
            OriginAddress = "Kho Logistics Cát Lái, TP. Thủ Đức, TP.HCM",
            OriginLat = 10.7662,
            OriginLng = 106.7876,
            DestinationAddress = "KCN Amata, TP. Biên Hòa, Đồng Nai",
            DestinationLat = 10.9429,
            DestinationLng = 106.8856,
            PlannedDepartureTime = trip1Depart,
            ActualDepartureTime = trip1Depart.AddMinutes(5),
            EstimatedArrivalTime = trip1Depart.AddMinutes(94),
            PlannedDistanceKm = 36m,
            CongestionFactor = 1.45m,
            EstimatedDurationMinutes = 94,
            EtaSource = EtaCalculationSource.OfflinePeakHourFallback,
            SelectedRouteName = "Xa Lộ Hà Nội - Quốc Lộ 1A",
            Status = TripStatus.InProgress,
            Notes = "Giao lô linh kiện điện tử trước 10h00",
            CreatedAt = trip1Depart.AddHours(-12)
        };
        Trips.Add(trip1);

        TripAssignments.Add(new TripAssignment
        {
            Id = NextAssignmentId(),
            TripId = trip1.Id,
            VehicleId = Vehicles[0].Id,
            DriverId = Drivers[0].Id,
            ShiftStart = trip1.PlannedDepartureTime,
            ShiftEnd = trip1.EstimatedArrivalTime.AddMinutes(30),
            AssignedAt = trip1.CreatedAt,
            IsActive = true
        });

        Orders.AddRange([
            new ShipmentOrder
            {
                Id = NextOrderId(),
                OrderCode = "ORD-2026-001",
                TripId = trip1.Id,
                StopSequence = 1,
                DistrictId = 1,
                CustomerName = "Công ty TNHH Linh Kiện Đồng Nai",
                CustomerPhone = "02513888999",
                DeliveryAddress = "Lô A4, KCN Amata, TP. Biên Hòa, Đồng Nai",
                DeliveryLat = 10.9429,
                DeliveryLng = 106.8856,
                CargoDescription = "Thùng linh kiện điện tử đóng pallet",
                CargoWeightKg = 850m,
                Status = OrderStatus.InTransit,
                CreatedAt = trip1.CreatedAt
            },
            new ShipmentOrder
            {
                Id = NextOrderId(),
                OrderCode = "ORD-2026-002",
                TripId = trip1.Id,
                StopSequence = 2,
                DistrictId = 1,
                CustomerName = "Kho Phân Phối Hố Nai",
                CustomerPhone = "02513777888",
                DeliveryAddress = "QL1A, Hố Nai, TP. Biên Hòa, Đồng Nai",
                DeliveryLat = 10.9581,
                DeliveryLng = 106.9044,
                CargoDescription = "Vật tư đóng gói công nghiệp",
                CargoWeightKg = 620m,
                Status = OrderStatus.InTransit,
                CreatedAt = trip1.CreatedAt
            }
        ]);

        // Xe 51C-456.78 (Nhóm 1) đã đi qua trạm BOT Xa Lộ Hà Nội
        TollRecords.Add(new TollRecord
        {
            Id = NextTollRecordId(),
            TripId = trip1.Id,
            VehicleId = Vehicles[0].Id,
            TollStationId = botXlhn.Id,
            PassedAt = trip1Depart.AddMinutes(28),
            FeeAmountVnd = 28_000m,
            DetectionMethod = TollDetectionMethod.GeofenceAuto,
            ClientEventId = Guid.Parse("11111111-1111-1111-1111-111111111101")
        });

        var trip2Depart = new DateTimeOffset(today.Year, today.Month, today.Day, 17, 0, 0, vnOffset).AddDays(1);
        var trip2 = new Trip
        {
            Id = NextTripId(),
            TripCode = "TR-2026-002",
            OriginAddress = "Kho Trung Chuyển Bình Tân, TP.HCM",
            OriginLat = 10.7652,
            OriginLng = 106.6038,
            DestinationAddress = "KCN Bến Lức, Long An",
            DestinationLat = 10.6378,
            DestinationLng = 106.4852,
            PlannedDepartureTime = trip2Depart,
            EstimatedArrivalTime = trip2Depart.AddMinutes(85),
            PlannedDistanceKm = 48m,
            CongestionFactor = 1.55m,
            EstimatedDurationMinutes = 85,
            EtaSource = EtaCalculationSource.OfflinePeakHourFallback,
            SelectedRouteName = "Cao tốc TP.HCM - Trung Lương",
            Status = TripStatus.Scheduled,
            Notes = "Chuyến chiều cao điểm, ưu tiên đi cao tốc Trung Lương",
            CreatedAt = nowVn.AddHours(-2)
        };
        Trips.Add(trip2);

        TripAssignments.Add(new TripAssignment
        {
            Id = NextAssignmentId(),
            TripId = trip2.Id,
            VehicleId = Vehicles[1].Id,
            DriverId = Drivers[1].Id,
            ShiftStart = trip2.PlannedDepartureTime,
            ShiftEnd = trip2.EstimatedArrivalTime.AddMinutes(30),
            AssignedAt = nowVn.AddHours(-1),
            IsActive = true
        });

        Orders.Add(new ShipmentOrder
        {
            Id = NextOrderId(),
            OrderCode = "ORD-2026-003",
            TripId = trip2.Id,
            StopSequence = 1,
            DistrictId = 6,
            CustomerName = "Nhà máy Bao Bì Long An",
            CustomerPhone = "02723666777",
            DeliveryAddress = "Đường số 3, KCN Bến Lức, Long An",
            DeliveryLat = 10.6378,
            DeliveryLng = 106.4852,
            CargoDescription = "Cuộn giấy kraft nguyên liệu",
            CargoWeightKg = 3200m,
            Status = OrderStatus.Pending,
            CreatedAt = nowVn.AddHours(-2)
        });
    }

    private TollStation AddTollStation(
        string name,
        string routeName,
        double lat,
        double lng,
        double radiusMeters,
        DateOnly effectiveFrom,
        decimal feeGroup1,
        decimal feeGroup2,
        decimal feeGroup3,
        decimal feeGroup4,
        decimal feeGroup5)
    {
        var station = new TollStation
        {
            Id = NextTollStationId(),
            Name = name,
            RouteName = routeName,
            Latitude = lat,
            Longitude = lng,
            GeofenceRadiusMeters = radiusMeters,
            IsActive = true
        };
        TollStations.Add(station);

        decimal[] fees = [feeGroup1, feeGroup2, feeGroup3, feeGroup4, feeGroup5];
        for (int i = 0; i < fees.Length; i++)
        {
            TollFeeRates.Add(new TollFeeRate
            {
                Id = NextTollFeeRateId(),
                TollStationId = station.Id,
                BotVehicleGroup = (BotVehicleGroup)(i + 1),
                FeeAmountVnd = fees[i],
                EffectiveFrom = effectiveFrom
            });
        }

        return station;
    }
}
