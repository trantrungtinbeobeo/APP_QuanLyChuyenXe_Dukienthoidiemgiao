import 'package:flutter/foundation.dart';

/// Quản lý địa chỉ Backend ASP.NET Core (hỗ trợ Emulator, Web/Desktop, LAN, Conveyor và Cloud HTTPS trên điện thoại thật).
class ApiConfig {
  ApiConfig._();

  static String _baseUrl = _defaultBaseUrl();

  static String get baseUrl => _baseUrl;

  static void setBaseUrl(String rawUrl) {
    var cleaned = rawUrl.trim();
    if (cleaned.isEmpty) return;

    if (!cleaned.startsWith('http://') && !cleaned.startsWith('https://')) {
      cleaned = 'http://$cleaned';
    }
    while (cleaned.endsWith('/')) {
      cleaned = cleaned.substring(0, cleaned.length - 1);
    }
    if (cleaned.isNotEmpty) {
      _baseUrl = cleaned;
    }
  }

  static String _defaultBaseUrl() {
    if (kIsWeb) {
      return 'http://localhost:5296';
    }
    if (defaultTargetPlatform == TargetPlatform.android) {
      // Android Emulator ánh xạ localhost của máy Windows qua 10.0.2.2
      return 'http://10.0.2.2:5296';
    }
    return 'http://localhost:5296';
  }
}
