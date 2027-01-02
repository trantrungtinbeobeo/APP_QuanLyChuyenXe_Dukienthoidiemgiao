import 'package:flutter/services.dart' show rootBundle;
import 'package:flutter_test/flutter_test.dart';
import 'package:flutter_quanlychuyenxe/main.dart';

void main() {
  testWidgets('LoginScreen renders CafeFleet Mobile title', (WidgetTester tester) async {
    await tester.pumpWidget(const CafeFleetApp());
    expect(find.text('CaféFleet Mobile'), findsOneWidget);
    expect(find.text('Đăng nhập'), findsOneWidget);
  });

  testWidgets('Bundled Flutter map asset loads independently from FE', (WidgetTester tester) async {
    final html = await rootBundle.loadString('assets/mobile_map.html');
    expect(html.contains('window.CafeFleetMobileMap'), isTrue);
    expect(html.contains('/*__CAFEFLEET_INIT_SCRIPT__*/'), isTrue);
  });
}
