using quanlychuyenxe_nhom3.DTOs.Common;
using quanlychuyenxe_nhom3.DTOs.Trips;
using quanlychuyenxe_nhom3.DTOs.Warehouse;
using quanlychuyenxe_nhom3.Models.Enums;

namespace quanlychuyenxe_nhom3.Services.Interfaces;

public interface ITripService
{
    Task<IReadOnlyList<DistrictResponse>> GetAllDistrictsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TripDetailResponse>> GetAllTripsAsync(
        TripStatus? status = null,
        int? districtId = null,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<TripDetailResponse>> GetTripByIdAsync(
        int id,
        bool includeRoute = true,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<TripDetailResponse>> CreateTripAsync(
        CreateTripRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gom 2-4 đơn nguyên liệu quán cà phê cùng khu vực/hướng thành 1 Trip theo thứ tự StopSequence.
    /// </summary>
    Task<ServiceResult<TripDetailResponse>> GroupOrdersIntoTripAsync(
        GroupOrdersIntoTripRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Bắt đầu chuyến xe (TripStarted): chuyển trạng thái sang InProgress và gọi OSRM 1 lần duy nhất để lưu cache tuyến.
    /// </summary>
    Task<ServiceResult<TripDetailResponse>> StartTripAsync(
        int tripId,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<TripDetailResponse>> AssignVehicleAndDriverAsync(
        int tripId,
        AssignTripRequest request,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<TripDetailResponse>> UpdateTripStatusAsync(
        int tripId,
        UpdateTripStatusRequest request,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<OrderResponse>> GetAllOrdersAsync(
        int? tripId = null,
        OrderStatus? status = null,
        int? districtId = null,
        string? directionZone = null,
        bool? unassignedOnly = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<OrderResponse>> GetOrdersByDriverAsync(
        int driverId,
        OrderStatus? status = null,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<OrderResponse>> CreateOrderAsync(
        CreateOrderRequest request,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<OrderResponse>> UpdateOrderStatusAsync(
        int orderId,
        OrderStatus status,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<OrderResponse>> UpdateOrderAsync(
        int orderId,
        UpdateOrderRequest request,
        CancellationToken cancellationToken = default);

    Task<ServiceResult<string>> DeleteOrderAsync(
        int orderId,
        CancellationToken cancellationToken = default);
}
