import 'package:flutter_map/flutter_map.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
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

  test('Disposing fallback NetworkTileProvider does NOT close external shared http.Client (keeps TomTom traffic alive)', () async {
    var closed = false;
    final sharedClient = _TrackingHttpClient(() => closed = true);
    final rasterProvider = NetworkTileProvider(
      httpClient: sharedClient,
      silenceExceptions: true,
      abortObsoleteRequests: false,
    );
    final trafficProvider = NetworkTileProvider(
      httpClient: sharedClient,
      silenceExceptions: true,
      abortObsoleteRequests: false,
    );

    // Mô phỏng Raster TileLayer unmount khi VectorTileLayer nạp xong
    await rasterProvider.dispose();
    expect(closed, isFalse);

    // Traffic TileLayer vẫn có thể gọi HTTP bình thường
    final res = await sharedClient.get(Uri.parse('https://example.test/traffic.png'));
    expect(res.statusCode, 200);

    await trafficProvider.dispose();
    expect(closed, isFalse);
    sharedClient.close();
    expect(closed, isTrue);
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

class _TrackingHttpClient extends MockClient {
  _TrackingHttpClient(this._onClose)
      : super((_) async => http.Response('ok', 200));

  final void Function() _onClose;

  @override
  void close() {
    _onClose();
    super.close();
  }
}
