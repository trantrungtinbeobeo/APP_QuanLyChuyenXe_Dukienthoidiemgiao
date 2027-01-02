import 'package:material_ui/material_ui.dart';
import 'screens/login_screen.dart';

void main() {
  runApp(const CafeFleetApp());
}

class CafeFleetApp extends StatelessWidget {
  const CafeFleetApp({super.key});

  @override
  Widget build(BuildContext context) {
    return MaterialApp(
      title: 'CaféFleet Mobile',
      debugShowCheckedModeBanner: false,
      theme: ThemeData(
        useMaterial3: true,
        colorScheme: ColorScheme.fromSeed(
          seedColor: const Color(0xFF00A88F),
          primary: const Color(0xFF00A88F),
        ),
      ),
      home: const LoginScreen(),
    );
  }
}
