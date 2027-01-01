namespace quanlychuyenxe_nhom3.Models.Entities;

public class TrafficPeakRule
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public decimal CongestionMultiplier { get; set; }
    public string Description { get; set; } = string.Empty;
}

public class RouteTemplate
{
    public int Id { get; set; }
    public string RouteName { get; set; } = string.Empty;
    public string OriginArea { get; set; } = string.Empty;
    public string DestinationArea { get; set; } = string.Empty;
    public decimal DistanceKm { get; set; }
    public int BaseDurationMinutes { get; set; }
    public List<int> TollStationIds { get; set; } = [];
    public bool IsHighway { get; set; }
}
