using Microsoft.EntityFrameworkCore;
using quanlychuyenxe_nhom3.Models.Entities;
using quanlychuyenxe_nhom3.Models.Enums;
using quanlychuyenxe_nhom3.Services;

namespace quanlychuyenxe_nhom3.Data;

/// <summary>
/// Nạp dữ liệu mẫu an toàn (idempotent) vào PostgreSQL khi bảng trips hoặc trip_gps_logs của chuyến 1 còn trống.
/// Không làm sập ứng dụng nếu PostgreSQL chưa khởi chạy hoặc chưa áp dụng migration.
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

            await SeedTripsIfEmptyAsync(db, logger, cancellationToken);
            await SeedTrip1GpsLogsIfEmptyAsync(db, logger, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Bỏ qua DbSeeder vì cơ sở dữ liệu PostgreSQL chưa sẵn sàng hoặc chưa chạy migration.");
        }
    }

    private static async Task SeedTripsIfEmptyAsync(
        AppDbContext db,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        if (await db.Trips.AnyAsync(cancellationToken))
        {
            return;
        }

        var nowUtc = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(nowUtc.AddHours(7).DateTime);

        var driver = await db.Drivers.FirstOrDefaultAsync(cancellationToken);
        if (driver is null)
        {
            driver = new Driver
            {
                FullName = "Nguyễn Văn Hùng",
                Phone = "0903111222",
                LicenseNumber = "790123456001",
                LicenseClass = LicenseClass.C,
                LicenseExpiryDate = today.AddYears(3),
                Status = DriverStatus.Available,
                CreatedAt = nowUtc
            };
            db.Drivers.Add(driver);
        }

        var vehicle = await db.Vehicles.FirstOrDefaultAsync(cancellationToken);
        if (vehicle is null)
        {
            vehicle = new Vehicle
            {
                LicensePlate = "51C-456.78",
                VehicleType = "Xe tải thùng kín Hyundai Mighty 1.9T",
                PayloadCapacityTons = 1.9m,
                BotVehicleGroup = BotVehicleGroup.Group1_Under2Tons,
                RequiredLicenseClass = LicenseClass.B2,
                FuelNormPer100Km = 10.5m,
                FuelType = FuelType.Diesel,
                Status = VehicleStatus.Available,
                CreatedAt = nowUtc
            };
            db.Vehicles.Add(vehicle);
        }

        await db.SaveChangesAsync(cancellationToken);

        var trip1 = new Trip
        {
            TripCode = "TR-HCM-001",
            OriginAddress = "Kho Tổng Thủ Đức, Xa lộ Hà Nội, TP. Thủ Đức, TP.HCM",
            OriginLat = 10.8491,
            OriginLng = 106.7717,
            DestinationAddress = "Cảng Cát Lái, Đường Nguyễn Thị Định, TP. Thủ Đức, TP.HCM",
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
            Notes = "Chuyến mẫu nội thành TP.HCM dùng kiểm thử đồng bộ GPS & Route Plan",
            CreatedAt = nowUtc.AddHours(-1)
        };

        var trip2 = new Trip
        {
            TripCode = "TR-HCM-002",
            OriginAddress = "Kho Trung Chuyển Bình Tân, Đường Kinh Dương Vương, TP.HCM",
            OriginLat = 10.7652,
            OriginLng = 106.6038,
            DestinationAddress = "Chi nhánh Cà phê Võ Văn Tần, Quận 3, TP.HCM",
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
            Notes = "Giao nguyên liệu cà phê bổ sung chi nhánh Quận 3",
            CreatedAt = nowUtc
        };

        db.Trips.AddRange(trip1, trip2);
        await db.SaveChangesAsync(cancellationToken);

        db.TripAssignments.AddRange(
            new TripAssignment
            {
                TripId = trip1.Id,
                VehicleId = vehicle.Id,
                DriverId = driver.Id,
                ShiftStart = trip1.PlannedDepartureTime,
                ShiftEnd = trip1.EstimatedArrivalTime.AddMinutes(30),
                AssignedAt = nowUtc,
                IsActive = true
            },
            new TripAssignment
            {
                TripId = trip2.Id,
                VehicleId = vehicle.Id,
                DriverId = driver.Id,
                ShiftStart = trip2.PlannedDepartureTime,
                ShiftEnd = trip2.EstimatedArrivalTime.AddMinutes(30),
                AssignedAt = nowUtc,
                IsActive = true
            });

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("DbSeeder đã nạp sẵn 1 tài xế, 1 xe tải và 2 chuyến xe TP.HCM vào PostgreSQL.");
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

        // 11 điểm chạy dọc theo tuyến Kho Thủ Đức -> Xa lộ Hà Nội -> An Phú -> Mai Chí Thọ -> Đồng Văn Cống
        // (chừa lại 5 điểm cuối tới Cảng Cát Lái để nút Demo trên Web nối dài vệt xe thực tế)
        var routePoints = HcmcRoutePolylines.ThuDucToCatLai;
        var baseTimeUtc = DateTime.UtcNow.AddMinutes(-22);
        var syncedTimeUtc = DateTime.UtcNow;

        var seedSpecs = new (int PointIdx, int OffsetMin, double Speed, double Accuracy, bool IsOffline, string Signal)[]
        {
            // 4 điểm đầu: Online 4G bình thường
            (0,  0, 26.5,  6.5, false, "OK"),
            (1,  2, 34.2,  7.0, false, "OK"),
            (2,  4, 38.0,  6.8, false, "OK"),
            (3,  6, 35.4,  7.5, false, "OK"),
            // 4 điểm giữa: Rớt 4G vùng lõm sóng, ghi SQLite rồi đồng bộ lên sau
            (4,  8, 31.0,  9.2, true,  "OK"),
            (5, 10, 29.8, 10.5, true,  "OK"),
            (6, 12, 33.6,  9.8, true,  "OK"),
            (7, 14, 27.4, 11.4, true,  "OK"),
            // 1 điểm sự kiện: Qua hầm chui / gầm cầu vượt nút giao An Phú mất GPS
            (8, 16, 21.5, 42.0, true,  "SIGNAL_LOST_TUNNEL"),
            // 2 điểm cuối: Ra khỏi hầm, nối lại tín hiệu 4G trên Mai Chí Thọ -> Đồng Văn Cống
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
