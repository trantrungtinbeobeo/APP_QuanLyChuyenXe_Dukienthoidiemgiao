import 'package:flutter_test/flutter_test.dart';
import 'package:flutter_quanlychuyenxe/main.dart';

void main() {
  testWidgets('LoginScreen renders CafeFleet Mobile title', (WidgetTester tester) async {
    await tester.pumpWidget(const CafeFleetApp());
    expect(find.text('CaféFleet Mobile'), findsOneWidget);
    expect(find.text('Đăng nhập'), findsOneWidget);
  });
}
