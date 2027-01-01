namespace quanlychuyenxe_nhom3.Models.Enums;

public enum VehicleStatus
{
    Available = 0,
    InTransit = 1,
    Maintenance = 2
}

/// <summary>
/// Phân nhóm tải trọng tính phí trạm BOT tại Việt Nam (Thông tư Bộ GTVT).
/// </summary>
public enum BotVehicleGroup
{
    Group1_Under2Tons = 1,
    Group2_From2To4Tons = 2,
    Group3_From4To10Tons = 3,
    Group4_From10To18Tons = 4,
    Group5_Over18TonsOrContainer = 5
}

/// <summary>
/// Hạng GPLX theo thứ bậc tăng dần để kiểm tra điều kiện lái xe tải.
/// </summary>
public enum LicenseClass
{
    B2 = 1, // Xe tải dưới 3.5 tấn
    C = 2,  // Xe tải từ 3.5 tấn trở lên
    FC = 3  // Xe đầu kéo, container kéo rơ-moóc
}

public enum FuelType
{
    Diesel = 0,
    Gasoline = 1
}

public enum DriverStatus
{
    Available = 0,
    OnTrip = 1,
    OffDuty = 2
}

public enum TripStatus
{
    Scheduled = 0,
    CheckedIn = 1,
    InProgress = 2,
    Completed = 3,
    Cancelled = 4
}

public enum OrderStatus
{
    Pending = 0,
    InTransit = 1,
    Delivered = 2,
    Failed = 3,
    Assigned = 4
}

public enum CongestionSeverity
{
    Moderate = 1, // Hơi đông (màu cam)
    Heavy = 2     // Kẹt nặng (màu đỏ)
}

public enum TollDetectionMethod
{
    GeofenceAuto = 0,
    DriverManual = 1
}

public enum EtaCalculationSource
{
    OfflinePeakHourFallback = 0,
    RouteTemplateFallback = 1,
    OsrmLive = 2,
    LiveGpsEma = 3
}
