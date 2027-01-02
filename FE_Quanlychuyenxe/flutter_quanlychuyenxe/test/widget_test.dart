import 'package:flutter_test/flutter_test.dart';
import 'package:flutter_quanlychuyenxe/main.dart';
import 'package:flutter_quanlychuyenxe/services/delivery_notification_service.dart';
import 'package:flutter_quanlychuyenxe/widgets/osm_live_map_view.dart';

void main() {
  testWidgets('LoginScreen renders CafeFleet Mobile title', (WidgetTester tester) async {
    await tester.pumpWidget(const CafeFleetApp());
    expect(find.text('CaféFleet Mobile'), findsOneWidget);
    expect(find.text('Đăng nhập'), findsOneWidget);
  });

  test('Mobile map styles expose native OpenFreeMap Vector liberty as default', () {
    expect(kMobileMapStyles.first.id, 'osm_liberty');
    expect(kMobileMapStyles.first.isVector, isTrue);
    expect(
      kMobileMapStyles.first.vectorStyleUrl,
      'https://tiles.openfreemap.org/styles/liberty',
    );
  });

  test('Xanh SM notification compact track moves truck from 0% to 100%', () {
    final start = DeliveryNotificationService.buildCompactTrackText(0);
    final mid = DeliveryNotificationService.buildCompactTrackText(50);
    final end = DeliveryNotificationService.buildCompactTrackText(100);
    expect(start, startsWith('Kho 🚚'));
    expect(mid, contains('━━━'));
    expect(end, endsWith('🚚📍'));
  });

  testWidgets('Xanh SM live notification route banner renders PNG bytes', (WidgetTester tester) async {
    final png = await tester.runAsync(() async {
      return DeliveryNotificationService.renderXanhSmRouteBannerPng(
        etaText: '20:15',
        remainingMinutes: 14,
        remainingDistanceText: '4.20 km',
        speedText: '22.5 km/h',
        destinationLabel: 'Quán Cà Phê Phin Việt - Quận 9',
        progressPercent: 45,
        trafficLevel: 'ORANGE',
        advisoryMessage: 'Đường phía trước hơi đông, +4 phút',
      );
    });
    expect(png, isNotNull);
    expect(png!.length, greaterThan(1000));
  });
}
