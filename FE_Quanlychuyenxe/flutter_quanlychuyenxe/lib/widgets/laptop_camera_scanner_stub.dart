import 'dart:typed_data';
import 'package:material_ui/material_ui.dart';

/// Stub cho nền tảng Android/iOS/Desktop (trên điện thoại dùng trực tiếp Google ML Kit Camera).
bool get supportsLaptopWebCamera => false;

Future<({String sourceType, String text})?> scanLaptopImageBytes(
  Uint8List bytes, {
  String mimeType = 'image/jpeg',
}) async =>
    null;

class LaptopCameraScannerView extends StatelessWidget {
  const LaptopCameraScannerView({
    super.key,
    required this.autoScan,
    required this.cameraMode,
    required this.onScanResult,
    required this.onError,
    required this.onClose,
  });

  final bool autoScan;
  final String cameraMode; // 'laptop' | 'phone'
  final void Function(String text, String sourceType, {required bool isAuto})
      onScanResult;
  final void Function(String message) onError;
  final VoidCallback onClose;

  @override
  Widget build(BuildContext context) => const SizedBox.shrink();
}
