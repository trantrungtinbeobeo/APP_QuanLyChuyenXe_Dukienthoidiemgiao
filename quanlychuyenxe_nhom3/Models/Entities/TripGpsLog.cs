using System.ComponentModel.DataAnnotations;

namespace quanlychuyenxe_nhom3.Models.Entities;

public class TripGpsLog
{
    public long Id { get; set; }

    [Required]
    [MaxLength(64)]
    public string ClientLogId { get; set; } = string.Empty;

    public int TripId { get; set; }

    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public double SpeedKmh { get; set; }
    public double AccuracyM { get; set; }
    public bool IsOfflineLog { get; set; }

    [Required]
    [MaxLength(32)]
    public string SignalState { get; set; } = "OK";

    public DateTime RecordedAtUtc { get; set; }
    public DateTime SyncedAtUtc { get; set; }

    public Trip? Trip { get; set; }
}
