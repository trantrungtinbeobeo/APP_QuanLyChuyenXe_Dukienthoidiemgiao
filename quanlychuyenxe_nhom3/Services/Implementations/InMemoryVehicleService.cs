using quanlychuyenxe_nhom3.Data;
using quanlychuyenxe_nhom3.DTOs.Common;
using quanlychuyenxe_nhom3.DTOs.Vehicles;
using quanlychuyenxe_nhom3.Models.Entities;
using quanlychuyenxe_nhom3.Models.Enums;
using quanlychuyenxe_nhom3.Services.Interfaces;

namespace quanlychuyenxe_nhom3.Services.Implementations;

public class InMemoryVehicleService(InMemoryFleetStore store) : IVehicleService
{
    public IReadOnlyList<VehicleResponse> GetAll(VehicleStatus? status = null)
    {
        lock (store.SyncRoot)
        {
            var query = store.Vehicles.AsEnumerable();
            if (status.HasValue)
            {
                query = query.Where(v => v.Status == status.Value);
            }

            return query.OrderBy(v => v.Id).Select(MapToResponse).ToList();
        }
    }

    public ServiceResult<VehicleResponse> GetById(int id)
    {
        lock (store.SyncRoot)
        {
            var vehicle = store.Vehicles.FirstOrDefault(v => v.Id == id);
            return vehicle is null
                ? ServiceResult<VehicleResponse>.NotFound($"Không tìm thấy xe tải có mã {id}.")
                : ServiceResult<VehicleResponse>.Ok(MapToResponse(vehicle));
        }
    }

    public ServiceResult<VehicleResponse> Create(CreateVehicleRequest request)
    {
        var normalizedPlate = request.LicensePlate.Trim().ToUpperInvariant();

        lock (store.SyncRoot)
        {
            if (store.Vehicles.Any(v => v.LicensePlate.Equals(normalizedPlate, StringComparison.OrdinalIgnoreCase)))
            {
                return ServiceResult<VehicleResponse>.Conflict($"Biển số xe '{normalizedPlate}' đã tồn tại trong hệ thống.");
            }

            var vehicle = new Vehicle
            {
                Id = store.NextVehicleId(),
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

            store.Vehicles.Add(vehicle);
            return ServiceResult<VehicleResponse>.Ok(MapToResponse(vehicle), "Thêm xe tải thành công.");
        }
    }

    public ServiceResult<VehicleResponse> UpdateStatus(int id, VehicleStatus status)
    {
        lock (store.SyncRoot)
        {
            var vehicle = store.Vehicles.FirstOrDefault(v => v.Id == id);
            if (vehicle is null)
            {
                return ServiceResult<VehicleResponse>.NotFound($"Không tìm thấy xe tải có mã {id}.");
            }

            if (status == VehicleStatus.Maintenance)
            {
                var hasRunningTrip = store.TripAssignments.Any(a =>
                    a.IsActive &&
                    a.VehicleId == id &&
                    store.Trips.Any(t => t.Id == a.TripId && t.Status == TripStatus.InProgress));

                if (hasRunningTrip)
                {
                    return ServiceResult<VehicleResponse>.Conflict(
                        $"Xe '{vehicle.LicensePlate}' đang trong chuyến chạy thực tế, không thể chuyển sang trạng thái bảo trì.");
                }
            }

            vehicle.Status = status;
            return ServiceResult<VehicleResponse>.Ok(MapToResponse(vehicle), "Cập nhật trạng thái xe thành công.");
        }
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
