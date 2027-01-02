using Microsoft.EntityFrameworkCore;
using quanlychuyenxe_nhom3.Data;
using quanlychuyenxe_nhom3.DTOs.Common;
using quanlychuyenxe_nhom3.DTOs.Vehicles;
using quanlychuyenxe_nhom3.DTOs.Warehouse;
using quanlychuyenxe_nhom3.Models.Entities;
using quanlychuyenxe_nhom3.Models.Enums;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Services.Implementations;

public class PostgresVehicleService(AppDbContext db) : IVehicleService
{
    public IReadOnlyList<VehicleResponse> GetAll(VehicleStatus? status = null)
    {
        var query = db.Vehicles.AsNoTracking().AsQueryable();
        if (status.HasValue)
        {
            query = query.Where(v => v.Status == status.Value);
        }

        return query.OrderBy(v => v.Id).ToList().Select(MapToResponse).ToList();
    }

    public ServiceResult<VehicleResponse> GetById(int id)
    {
        var vehicle = db.Vehicles.AsNoTracking().FirstOrDefault(v => v.Id == id);
        return vehicle is null
            ? ServiceResult<VehicleResponse>.NotFound($"Không tìm thấy xe tải có mã {id} trong PostgreSQL.")
            : ServiceResult<VehicleResponse>.Ok(MapToResponse(vehicle));
    }

    public ServiceResult<VehicleResponse> Create(CreateVehicleRequest request)
    {
        var normalizedPlate = request.LicensePlate.Trim().ToUpperInvariant();
        if (db.Vehicles.Any(v => v.LicensePlate.ToUpper() == normalizedPlate))
        {
            return ServiceResult<VehicleResponse>.Conflict($"Biển số xe '{normalizedPlate}' đã tồn tại trong hệ thống.");
        }

        var vehicle = new Vehicle
        {
            LicensePlate = normalizedPlate,
            VehicleType = request.VehicleType.Trim(),
            PayloadCapacityTons = request.PayloadCapacityTons,
            BotVehicleGroup = request.BotVehicleGroup ?? InferBotGroup(request.PayloadCapacityTons),
            RequiredLicenseClass = request.RequiredLicenseClass ?? InferRequiredLicense(request.PayloadCapacityTons),
            FuelNormPer100Km = request.FuelNormPer100Km,
            FuelType = request.FuelType,
            Status = VehicleStatus.Available,
            CreatedAt = DateTimeOffset.UtcNow
        };

        db.Vehicles.Add(vehicle);
        db.SaveChanges();

        return ServiceResult<VehicleResponse>.Ok(MapToResponse(vehicle), "Thêm xe tải thành công.");
    }

    public ServiceResult<VehicleResponse> Update(int id, UpdateVehicleRequest request)
    {
        var vehicle = db.Vehicles.FirstOrDefault(v => v.Id == id);
        if (vehicle is null)
        {
            return ServiceResult<VehicleResponse>.NotFound($"Không tìm thấy xe tải có mã {id}.");
        }

        var normalizedPlate = request.LicensePlate.Trim().ToUpperInvariant();
        if (db.Vehicles.Any(v => v.Id != id && v.LicensePlate.ToUpper() == normalizedPlate))
        {
            return ServiceResult<VehicleResponse>.Conflict($"Biển số '{normalizedPlate}' đã tồn tại ở xe khác.");
        }

        vehicle.LicensePlate = normalizedPlate;
        vehicle.VehicleType = request.VehicleType.Trim();
        vehicle.PayloadCapacityTons = request.PayloadCapacityTons;
        vehicle.BotVehicleGroup = InferBotGroup(request.PayloadCapacityTons);
        vehicle.RequiredLicenseClass = InferRequiredLicense(request.PayloadCapacityTons);
        vehicle.FuelNormPer100Km = request.FuelNormPer100Km;
        vehicle.FuelType = request.FuelType;
        vehicle.Status = request.Status;

        db.SaveChanges();
        return ServiceResult<VehicleResponse>.Ok(MapToResponse(vehicle), "Cập nhật thông tin xe tải thành công.");
    }

    public ServiceResult<string> Delete(int id)
    {
        var vehicle = db.Vehicles.FirstOrDefault(v => v.Id == id);
        if (vehicle is null)
        {
            return ServiceResult<string>.NotFound($"Không tìm thấy xe tải có mã {id}.");
        }

        var hasRunningTrip = db.TripAssignments
            .AsNoTracking()
            .Where(a => a.IsActive && a.VehicleId == id)
            .Join(db.Trips.AsNoTracking(), a => a.TripId, t => t.Id, (a, t) => t.Status)
            .Any(s => s == TripStatus.InProgress);

        if (hasRunningTrip)
        {
            return ServiceResult<string>.Conflict($"Xe '{vehicle.LicensePlate}' đang chạy giao hàng, không thể xóa.");
        }

        var assigns = db.TripAssignments.Where(a => a.VehicleId == id).ToList();
        if (assigns.Count > 0) db.TripAssignments.RemoveRange(assigns);

        var tolls = db.TollRecords.Where(r => r.VehicleId == id).ToList();
        if (tolls.Count > 0) db.TollRecords.RemoveRange(tolls);

        var fuels = db.FuelExpenses.Where(f => f.VehicleId == id).ToList();
        if (fuels.Count > 0) db.FuelExpenses.RemoveRange(fuels);

        db.Vehicles.Remove(vehicle);
        db.SaveChanges();
        return ServiceResult<string>.Ok("OK", $"Đã xóa xe '{vehicle.LicensePlate}'.");
    }

    public ServiceResult<VehicleResponse> UpdateStatus(int id, VehicleStatus status)
    {
        var vehicle = db.Vehicles.FirstOrDefault(v => v.Id == id);
        if (vehicle is null)
        {
            return ServiceResult<VehicleResponse>.NotFound($"Không tìm thấy xe tải có mã {id}.");
        }

        if (status == VehicleStatus.Maintenance)
        {
            var hasRunningTrip = db.TripAssignments
                .AsNoTracking()
                .Where(a => a.IsActive && a.VehicleId == id)
                .Join(db.Trips.AsNoTracking(), a => a.TripId, t => t.Id, (a, t) => t.Status)
                .Any(s => s == TripStatus.InProgress);

            if (hasRunningTrip)
            {
                return ServiceResult<VehicleResponse>.Conflict(
                    $"Xe '{vehicle.LicensePlate}' đang trong chuyến chạy thực tế, không thể chuyển sang trạng thái bảo trì.");
            }
        }

        vehicle.Status = status;
        db.SaveChanges();

        return ServiceResult<VehicleResponse>.Ok(MapToResponse(vehicle), "Cập nhật trạng thái xe thành công.");
    }

    private static BotVehicleGroup InferBotGroup(decimal payloadTons) => payloadTons switch
    {
        < 2m => BotVehicleGroup.Group1_Under2Tons,
        < 4m => BotVehicleGroup.Group2_From2To4Tons,
        < 10m => BotVehicleGroup.Group3_From4To10Tons,
        < 18m => BotVehicleGroup.Group4_From10To18Tons,
        _ => BotVehicleGroup.Group5_Over18TonsOrContainer
    };

    private static LicenseClass InferRequiredLicense(decimal payloadTons) => payloadTons switch
    {
        < 3.5m => LicenseClass.B2,
        < 18m => LicenseClass.C,
        _ => LicenseClass.FC
    };

    private static VehicleResponse MapToResponse(Vehicle v) => new()
    {
        Id = v.Id,
        LicensePlate = v.LicensePlate,
        VehicleType = v.VehicleType,
        PayloadCapacityTons = v.PayloadCapacityTons,
        BotVehicleGroup = v.BotVehicleGroup,
        RequiredLicenseClass = v.RequiredLicenseClass,
        FuelNormPer100Km = v.FuelNormPer100Km,
        FuelType = v.FuelType,
        Status = v.Status,
        CreatedAt = v.CreatedAt
    };
}
