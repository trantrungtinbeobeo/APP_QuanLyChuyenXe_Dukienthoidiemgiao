using quanlychuyenxe_nhom3.DTOs.Common;
using quanlychuyenxe_nhom3.DTOs.Tolls;

namespace quanlychuyenxe_nhom3.Services.Interfaces;

public interface ITollService
{
    IReadOnlyList<TollStationResponse> GetAllStations();
    IReadOnlyList<TollRecordResponse> GetRecords(int? tripId = null, int? vehicleId = null);
    ServiceResult<TollRecordResponse> RecordTollPass(RecordTollPassRequest request);
    ServiceResult<TollRecordResponse?> CheckGeofenceAndRecord(CheckGeofenceTollRequest request);
    TollSummaryReportResponse GetSummaryReport(int? year = null, int? month = null);
}
