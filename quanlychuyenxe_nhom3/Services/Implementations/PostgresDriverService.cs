using Microsoft.EntityFrameworkCore;
using quanlychuyenxe_nhom3.Data;
using quanlychuyenxe_nhom3.DTOs.Common;
using quanlychuyenxe_nhom3.DTOs.Drivers;
using quanlychuyenxe_nhom3.Models.Entities;
using quanlychuyenxe_nhom3.Models.Enums;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Services.Implementations;

public class PostgresDriverService(AppDbContext db) : IDriverService
{
    public IReadOnlyList<DriverResponse> GetAll(DriverStatus? status = null, LicenseClass? minLicenseClass = null)
    {
        var query = db.Drivers.AsNoTracking().AsQueryable();

        if (status.HasValue)
        {
            query = query.Where(d => d.Status == status.Value);
        }

        if (minLicenseClass.HasValue)
        {
            query = query.Where(d => d.LicenseClass >= minLicenseClass.Value);
        }

        return query.OrderBy(d => d.Id).ToList().Select(MapToResponse).ToList();
    }

    public ServiceResult<DriverResponse> GetById(int id)
    {
        var driver = db.Drivers.AsNoTracking().FirstOrDefault(d => d.Id == id);
        return driver is null
            ? ServiceResult<DriverResponse>.NotFound($"Không tìm thấy tài xế có mã {id} trong PostgreSQL.")
            : ServiceResult<DriverResponse>.Ok(MapToResponse(driver));
    }

    public ServiceResult<DriverResponse> Create(CreateDriverRequest request)
    {
        var normalizedLicense = request.LicenseNumber.Trim().ToUpperInvariant();
        if (db.Drivers.Any(d => d.LicenseNumber.ToUpper() == normalizedLicense))
        {
            return ServiceResult<DriverResponse>.Conflict($"Số GPLX '{normalizedLicense}' đã tồn tại trong hệ thống.");
        }

        var driver = new Driver
        {
            FullName = request.FullName.Trim(),
            Phone = request.Phone.Trim(),
            LicenseNumber = normalizedLicense,
            LicenseClass = request.LicenseClass,
            LicenseExpiryDate = request.LicenseExpiryDate,
            Status = DriverStatus.Available,
            CreatedAt = DateTimeOffset.UtcNow
        };

        db.Drivers.Add(driver);
        db.SaveChanges();

        return ServiceResult<DriverResponse>.Ok(MapToResponse(driver), "Thêm tài xế thành công.");
    }

    public ServiceResult<DriverResponse> UpdateStatus(int id, DriverStatus status)
    {
        var driver = db.Drivers.FirstOrDefault(d => d.Id == id);
        if (driver is null)
        {
            return ServiceResult<DriverResponse>.NotFound($"Không tìm thấy tài xế có mã {id}.");
        }

        if (status == DriverStatus.OffDuty)
        {
            var hasRunningTrip = db.TripAssignments
                .AsNoTracking()
                .Where(a => a.IsActive && a.DriverId == id)
                .Join(db.Trips.AsNoTracking(), a => a.TripId, t => t.Id, (a, t) => t.Status)
                .Any(s => s == TripStatus.InProgress);

            if (hasRunningTrip)
            {
                return ServiceResult<DriverResponse>.Conflict(
                    $"Tài xế '{driver.FullName}' đang thực hiện chuyến đi, không thể chuyển sang nghỉ ca.");
            }
        }

        driver.Status = status;
        db.SaveChanges();

        return ServiceResult<DriverResponse>.Ok(MapToResponse(driver), "Cập nhật trạng thái tài xế thành công.");
    }

    private static DriverResponse MapToResponse(Driver d)
    {
        var todayVn = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        return new DriverResponse
        {
            Id = d.Id,
            FullName = d.FullName,
            Phone = d.Phone,
            LicenseNumber = d.LicenseNumber,
            LicenseClass = d.LicenseClass,
            LicenseExpiryDate = d.LicenseExpiryDate,
            IsLicenseExpired = d.LicenseExpiryDate < todayVn,
            Status = d.Status,
            CreatedAt = d.CreatedAt
        };
    }
}
