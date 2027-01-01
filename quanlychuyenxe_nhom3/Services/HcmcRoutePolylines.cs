using quanlychuyenxe_nhom3.DTOs.Trips;
using quanlychuyenxe_nhom3.Models.Entities;

namespace quanlychuyenxe_nhom3.Services;

/// <summary>
/// Cung cấp chuỗi tọa độ bám theo trục đường bộ thực tế tại TP.HCM cho các tuyến mẫu
/// (không cần đổi schema bảng trips hiện tại).
/// </summary>
public static class HcmcRoutePolylines
{
    /// <summary>
    /// Tuyến 1 (16 điểm): Kho Tổng Thủ Đức -> Xa lộ Hà Nội -> Cầu Rạch Chiếc -> An Phú -> Mai Chí Thọ -> Đồng Văn Cống -> Mỹ Thủy -> Cảng Cát Lái.
    /// </summary>
    public static readonly IReadOnlyList<RoutePointDto> ThuDucToCatLai =
    [
        new() { Lat = 10.8491, Lng = 106.7717 }, // 0. Kho Tổng Thủ Đức (Ngã tư Thủ Đức)
        new() { Lat = 10.8415, Lng = 106.7686 }, // 1. Xa lộ Hà Nội - ĐH SPKT
        new() { Lat = 10.8342, Lng = 106.7655 }, // 2. Xa lộ Hà Nội - Ngã tư Bình Thái
        new() { Lat = 10.8268, Lng = 106.7623 }, // 3. Xa lộ Hà Nội - Ngã tư MK
        new() { Lat = 10.8224, Lng = 106.7602 }, // 4. Trạm BOT Xa Lộ Hà Nội
        new() { Lat = 10.8152, Lng = 106.7568 }, // 5. Xa lộ Hà Nội - hướng Cầu Rạch Chiếc
        new() { Lat = 10.8086, Lng = 106.7536 }, // 6. Cầu Rạch Chiếc
        new() { Lat = 10.8035, Lng = 106.7495 }, // 7. Xa lộ Hà Nội - An Phú
        new() { Lat = 10.7990, Lng = 106.7465 }, // 8. Hầm chui / Nút giao An Phú
        new() { Lat = 10.7932, Lng = 106.7498 }, // 9. Đại lộ Mai Chí Thọ
        new() { Lat = 10.7885, Lng = 106.7535 }, // 10. Giao lộ Mai Chí Thọ - Đồng Văn Cống
        new() { Lat = 10.7836, Lng = 106.7592 }, // 11. Đường Đồng Văn Cống (Thạnh Mỹ Lợi)
        new() { Lat = 10.7785, Lng = 106.7664 }, // 12. Đường Đồng Văn Cống - Cầu Giồng Ông Tố 2
        new() { Lat = 10.7744, Lng = 106.7738 }, // 13. Hầm chui / Vòng xoay Mỹ Thủy
        new() { Lat = 10.7703, Lng = 106.7812 }, // 14. Đường Nguyễn Thị Định
        new() { Lat = 10.7662, Lng = 106.7876 }  // 15. Cảng Cát Lái
    ];

    /// <summary>
    /// Tuyến 2 (14 điểm): Kho Bình Tân -> Kinh Dương Vương -> Vòng xoay Phú Lâm -> Hồng Bàng -> 3 Tháng 2 -> CMT8 -> Võ Văn Tần (Q.3).
    /// </summary>
    public static readonly IReadOnlyList<RoutePointDto> BinhTanToQuan3 =
    [
        new() { Lat = 10.7652, Lng = 106.6038 }, // 0. Kho Bình Tân (Kinh Dương Vương)
        new() { Lat = 10.7612, Lng = 106.6115 }, // 1. Kinh Dương Vương - Bến xe Miền Tây
        new() { Lat = 10.7574, Lng = 106.6198 }, // 2. Kinh Dương Vương - Công viên Phú Lâm
        new() { Lat = 10.7549, Lng = 106.6288 }, // 3. Vòng xoay Phú Lâm
        new() { Lat = 10.7547, Lng = 106.6382 }, // 4. Hồng Bàng - Vòng xoay Cây Gõ
        new() { Lat = 10.7556, Lng = 106.6476 }, // 5. Hồng Bàng - Quận 11
        new() { Lat = 10.7578, Lng = 106.6568 }, // 6. Hồng Bàng - Chợ Rẫy
        new() { Lat = 10.7610, Lng = 106.6632 }, // 7. Lý Thường Kiệt - 3 Tháng 2
        new() { Lat = 10.7642, Lng = 106.6665 }, // 8. Đường 3 Tháng 2 - Thành Thái
        new() { Lat = 10.7675, Lng = 106.6708 }, // 9. Đường 3 Tháng 2 - Cao Thắng
        new() { Lat = 10.7716, Lng = 106.6762 }, // 10. Vòng xoay Dân Chủ
        new() { Lat = 10.7740, Lng = 106.6814 }, // 11. Cách Mạng Tháng 8 - Võ Thị Sáu
        new() { Lat = 10.7752, Lng = 106.6852 }, // 12. Cách Mạng Tháng 8 - Võ Văn Tần
        new() { Lat = 10.7758, Lng = 106.6889 }  // 13. Chi nhánh Cà phê Võ Văn Tần (Q.3)
    ];

    public static List<RoutePointDto> GetPolylineForTrip(Trip trip)
    {
        if (trip.TripCode.Equals("TR-HCM-001", StringComparison.OrdinalIgnoreCase) ||
            (trip.OriginAddress.Contains("Thủ Đức", StringComparison.OrdinalIgnoreCase) &&
             trip.DestinationAddress.Contains("Cát Lái", StringComparison.OrdinalIgnoreCase)))
        {
            return ThuDucToCatLai.Select(p => new RoutePointDto { Lat = p.Lat, Lng = p.Lng }).ToList();
        }

        if (trip.TripCode.Equals("TR-HCM-002", StringComparison.OrdinalIgnoreCase) ||
            (trip.OriginAddress.Contains("Bình Tân", StringComparison.OrdinalIgnoreCase) &&
             trip.DestinationAddress.Contains("Quận 3", StringComparison.OrdinalIgnoreCase)))
        {
            return BinhTanToQuan3.Select(p => new RoutePointDto { Lat = p.Lat, Lng = p.Lng }).ToList();
        }

        return
        [
            new RoutePointDto { Lat = trip.OriginLat, Lng = trip.OriginLng },
            new RoutePointDto { Lat = trip.DestinationLat, Lng = trip.DestinationLng }
        ];
    }
}
