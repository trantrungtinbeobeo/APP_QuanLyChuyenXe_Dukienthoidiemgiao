import 'package:flutter_test/flutter_test.dart';
import 'package:flutter_quanlychuyenxe/models/fleet_models.dart';
import 'package:flutter_quanlychuyenxe/utils/ocr_order_validator.dart';

void main() {
  const sampleDrivers = [
    FleetMemberSnapshot(
      driverId: 1,
      driverName: 'Nguyễn Văn Hùng',
      driverPhone: '0901000001',
      vehiclePlate: '51C-456.78',
      vehicleType: 'Xe tải 1.5T',
      state: 'READY_AT_DEPOT',
      currentLat: 10.8,
      currentLng: 106.7,
      currentSpeedKmh: 0,
      pendingOrderCount: 1,
      estimatedRemainingMinutes: 0,
      orders: [],
    ),
    FleetMemberSnapshot(
      driverId: 2,
      driverName: 'Trần Minh Tuấn',
      driverPhone: '0901000002',
      vehiclePlate: '51D-889.12',
      vehicleType: 'Xe tải 1.5T',
      state: 'READY_AT_DEPOT',
      currentLat: 10.8,
      currentLng: 106.7,
      currentSpeedKmh: 0,
      pendingOrderCount: 1,
      estimatedRemainingMinutes: 0,
      orders: [],
    ),
  ];

  group('OcrOrderValidator - Chấp nhận nhãn đơn hàng thật', () {
    test('Mảnh giấy viết ngắn: Tên tài xế + Quận', () {
      final res = OcrOrderValidator.analyze(
        rawText: 'Anh Hùng giao Q9',
        drivers: sampleDrivers,
      );
      expect(res.isValid, isTrue);
      expect(res.detectedDriverId, 1);
      expect(res.detectedBranchCode, 'Q9');
    });

    test('Nhãn in đầy đủ nguyên liệu cà phê', () {
      final res = OcrOrderValidator.analyze(
        rawText: 'Tài xế Tuấn - Quận 1 - 30kg hạt Arabica, 10 thùng sữa tươi',
        drivers: sampleDrivers,
      );
      expect(res.isValid, isTrue);
      expect(res.detectedDriverId, 2);
      expect(res.detectedBranchCode, 'Q1');
      expect(res.detectedWeightKg, 30.0);
    });

    test('Mã QR JSON đơn hàng chuẩn', () {
      final res = OcrOrderValidator.analyze(
        rawText: '{"driver":"Hung","branch":"Q12","cargo":"25kg Robusta","weightKg":25}',
        drivers: sampleDrivers,
      );
      expect(res.isValid, isTrue);
      expect(res.detectedDriverId, 1);
      expect(res.detectedBranchCode, 'Q12');
      expect(res.detectedWeightKg, 25.0);
    });

    test('Nhãn ghi biển số xe + quận', () {
      final res = OcrOrderValidator.analyze(
        rawText: '51C-456.78 - Quận 9 - 15 thùng ly giấy 16oz',
        drivers: sampleDrivers,
      );
      expect(res.isValid, isTrue);
      expect(res.detectedDriverId, 1);
      expect(res.detectedBranchCode, 'Q9');
    });
  });

  group('OcrOrderValidator - Từ chối nội dung không phải đơn hàng', () {
    test('Từ chối đường dẫn Web / Facebook / Zalo', () {
      final res = OcrOrderValidator.analyze(
        rawText: 'https://www.google.com/search?q=cafe',
        drivers: sampleDrivers,
      );
      expect(res.isValid, isFalse);
      expect(res.isBlockedNonOrder, isTrue);
    });

    test('Từ chối mã QR Wi-Fi', () {
      final res = OcrOrderValidator.analyze(
        rawText: 'WIFI:T:WPA;S:CoffeeHouse;P:12345678;;',
        drivers: sampleDrivers,
      );
      expect(res.isValid, isFalse);
      expect(res.isBlockedNonOrder, isTrue);
    });

    test('Từ chối mã VietQR chuyển khoản ngân hàng', () {
      final res = OcrOrderValidator.analyze(
        rawText: '00020101021238570010A0000007270127000697043601130011001234567',
        drivers: sampleDrivers,
      );
      expect(res.isValid, isFalse);
      expect(res.isBlockedNonOrder, isTrue);
    });

    test('Từ chối mã vạch chai nước siêu thị (EAN-13)', () {
      final res = OcrOrderValidator.analyze(
        rawText: '8934588063053',
        drivers: sampleDrivers,
      );
      expect(res.isValid, isFalse);
      expect(res.isBlockedNonOrder, isTrue);
    });

    test('Từ chối văn bản linh tinh trên bàn / chai nước', () {
      final res = OcrOrderValidator.analyze(
        rawText: 'Nước tinh khiết Aquafina 500ml - HSD 2027',
        drivers: sampleDrivers,
      );
      expect(res.isValid, isFalse);
    });

    test('Từ chối chụp trúng biển đường chỉ có chữ Quận 9', () {
      final res = OcrOrderValidator.analyze(
        rawText: 'Quận 9',
        drivers: sampleDrivers,
      );
      expect(res.isValid, isFalse);
    });

    test('Từ chối chụp trúng menu quán cà phê không phải đơn kho', () {
      final res = OcrOrderValidator.analyze(
        rawText: 'Cà phê sữa đá 25k - Trà đào cam sả 35k',
        drivers: sampleDrivers,
      );
      expect(res.isValid, isFalse);
    });

    test('Từ chối văn bản linh tinh dù người dùng có chọn sẵn dropdown', () {
      final res = OcrOrderValidator.analyze(
        rawText: 'Hello World 123',
        drivers: sampleDrivers,
        manualDriverId: 1,
        manualBranchCode: 'Q9',
      );
      expect(res.isValid, isFalse);
    });
  });
}
