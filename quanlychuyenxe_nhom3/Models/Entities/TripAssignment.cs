namespace quanlychuyenxe_nhom3.Models.Entities;

public class TripAssignment
{
    public int Id { get; set; }
    public int TripId { get; set; }
    public int VehicleId { get; set; }
    public int DriverId { get; set; }
    public DateTimeOffset ShiftStart { get; set; }
    public DateTimeOffset ShiftEnd { get; set; }
    public DateTimeOffset AssignedAt { get; set; } = DateTimeOffset.UtcNow;
    public bool IsActive { get; set; } = true;
}
