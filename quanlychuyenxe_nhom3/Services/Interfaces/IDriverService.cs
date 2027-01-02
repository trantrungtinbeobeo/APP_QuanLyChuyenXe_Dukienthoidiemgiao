using quanlychuyenxe_nhom3.DTOs.Common;
using quanlychuyenxe_nhom3.DTOs.Drivers;
using quanlychuyenxe_nhom3.DTOs.Warehouse;
using quanlychuyenxe_nhom3.Models.Enums;

namespace quanlychuyenxe_nhom3.Services.Interfaces;

public interface IDriverService
{
    IReadOnlyList<DriverResponse> GetAll(DriverStatus? status = null, LicenseClass? minLicenseClass = null);
    ServiceResult<DriverResponse> GetById(int id);
    ServiceResult<DriverResponse> Create(CreateDriverRequest request);
    ServiceResult<DriverResponse> Update(int id, UpdateDriverRequest request);
    ServiceResult<DriverResponse> UpdateStatus(int id, DriverStatus status);
    ServiceResult<string> Delete(int id);
}
