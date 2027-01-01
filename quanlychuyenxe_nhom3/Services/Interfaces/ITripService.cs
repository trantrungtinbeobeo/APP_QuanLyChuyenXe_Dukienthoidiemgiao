using quanlychuyenxe_nhom3.DTOs.Common;
using quanlychuyenxe_nhom3.DTOs.Trips;
using quanlychuyenxe_nhom3.Models.Enums;

namespace quanlychuyenxe_nhom3.Services.Interfaces;

public interface ITripService
{
    IReadOnlyList<TripDetailResponse> GetAllTrips(TripStatus? status = null);
    ServiceResult<TripDetailResponse> GetTripById(int id);
    ServiceResult<TripDetailResponse> CreateTrip(CreateTripRequest request);
    ServiceResult<TripDetailResponse> AssignVehicleAndDriver(int tripId, AssignTripRequest request);
    ServiceResult<TripDetailResponse> UpdateTripStatus(int tripId, UpdateTripStatusRequest request);

    IReadOnlyList<OrderResponse> GetAllOrders(int? tripId = null, OrderStatus? status = null);
    ServiceResult<OrderResponse> CreateOrder(CreateOrderRequest request);
    ServiceResult<OrderResponse> UpdateOrderStatus(int orderId, OrderStatus status);
}
