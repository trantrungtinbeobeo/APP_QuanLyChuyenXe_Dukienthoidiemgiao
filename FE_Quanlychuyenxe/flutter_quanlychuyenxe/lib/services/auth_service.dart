import 'dart:async';
import 'dart:convert';
import 'package:flutter/foundation.dart';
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
    final candidates = <String>[ApiConfig.baseUrl];

    // Trên Flutter Web (Laptop), nếu Backend chạy profile https (7231) hoặc http (5296), tự động dò cổng còn lại để đăng nhập mượt ngay lần đầu!
    if (kIsWeb) {
      if (ApiConfig.baseUrl == 'http://localhost:5296') {
        candidates.add('https://localhost:7231');
      } else if (ApiConfig.baseUrl == 'https://localhost:7231') {
        candidates.add('http://localhost:5296');
      }
    }

    Object? lastError;
    for (final base in candidates) {
      try {
        final session = await _loginAt(
          baseUrl: base,
          username: username,
          password: password,
        );
        if (base != ApiConfig.baseUrl) {
          ApiConfig.setBaseUrl(base);
        }
        return session;
      } on AuthException {
        rethrow;
      } catch (e) {
        lastError = e;
      }
    }

    if (lastError is TimeoutException) {
      throw AuthException(
        'Hết thời gian kết nối tới ${ApiConfig.baseUrl}. Hãy kiểm tra Visual Studio (Backend) đã bấm F5 chạy chưa.',
      );
    }

    throw AuthException(
      'Không kết nối được Backend (${ApiConfig.baseUrl}).\n'
      '• Hãy chắc chắn Visual Studio (BE) đang chạy.\n'
      '• Nếu chạy trên điện thoại thật, bấm biểu tượng ⚙️ để nhập IP LAN / Conveyor.\n'
      'Chi tiết: $lastError',
    );
  }

  static Future<AuthSession> _loginAt({
    required String baseUrl,
    required String username,
    required String password,
  }) async {
    final uri = Uri.parse('$baseUrl/api/auth/login');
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
        .timeout(const Duration(seconds: 7));

    Map<String, dynamic> body = <String, dynamic>{};
    if (response.body.isNotEmpty) {
      try {
        final parsed = jsonDecode(response.body);
        if (parsed is Map<String, dynamic>) body = parsed;
      } catch (_) {}
    }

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
  }
}
