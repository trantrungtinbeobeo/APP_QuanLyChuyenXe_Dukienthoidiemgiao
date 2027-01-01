using quanlychuyenxe_nhom3.DTOs.Common;
using quanlychuyenxe_nhom3.DTOs.Vehicles;
using quanlychuyenxe_nhom3.DTOs.Warehouse;
using quanlychuyenxe_nhom3.Models.Enums;

namespace quanlychuyenxe_nhom3.Services.Interfaces;

public interface IVehicleService
{
    IReadOnlyList<VehicleResponse> GetAll(VehicleStatus? status = null);
    ServiceResult<VehicleResponse> GetById(int id);
    ServiceResult<VehicleResponse> Create(CreateVehicleRequest request);
    ServiceResult<VehicleResponse> Update(int id, UpdateVehicleRequest request);
    ServiceResult<VehicleResponse> UpdateStatus(int id, VehicleStatus status);
    ServiceResult<string> Delete(int id);
}
