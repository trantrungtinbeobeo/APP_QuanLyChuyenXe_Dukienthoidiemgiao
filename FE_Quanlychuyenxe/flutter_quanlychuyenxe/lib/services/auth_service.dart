import 'dart:async';
import 'dart:convert';
import 'package:http/http.dart' as http;
import '../config/api_config.dart';
import '../models/auth_session.dart';

class AuthException implements Exception {
  AuthException(this.message);
  final String message;

  @override
  String toString() => message;
}

class AuthService {
  static Future<AuthSession> login({
    required String username,
    required String password,
  }) async {
    final uri = Uri.parse('${ApiConfig.baseUrl}/api/auth/login');

    try {
      final response = await http
          .post(
            uri,
            headers: const {'Content-Type': 'application/json'},
            body: jsonEncode({
              'username': username.trim(),
              'password': password.trim(),
              'clientPlatform': 'Mobile',
            }),
          )
          .timeout(const Duration(seconds: 8));

      final body = response.body.isNotEmpty
          ? jsonDecode(response.body) as Map<String, dynamic>
          : <String, dynamic>{};

      if (response.statusCode >= 200 && response.statusCode < 300) {
        final data = body['data'] as Map<String, dynamic>?;
        if (data == null) {
          throw AuthException('Phản hồi đăng nhập không hợp lệ từ máy chủ.');
        }
        return AuthSession.fromJson(data);
      }

      throw AuthException(
        body['message']?.toString() ?? 'Đăng nhập thất bại (HTTP ${response.statusCode}).',
      );
    } on TimeoutException {
      throw AuthException(
        'Hết thời gian kết nối tới ${ApiConfig.baseUrl}. Hãy kiểm tra Backend đã chạy và đúng IP/Port chưa.',
      );
    } on AuthException {
      rethrow;
    } catch (e) {
      throw AuthException(
        'Không kết nối được Backend (${ApiConfig.baseUrl}). Hãy bấm biểu tượng ⚙️ để chỉnh đúng URL máy chủ.\nChi tiết: $e',
      );
    }
  }
}
