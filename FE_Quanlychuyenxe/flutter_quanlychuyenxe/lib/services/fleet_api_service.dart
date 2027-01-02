import 'dart:async';
import 'dart:convert';
import 'package:http/http.dart' as http;
import '../config/api_config.dart';
import '../models/fleet_models.dart';

class FleetApiException implements Exception {
  FleetApiException(this.message);
  final String message;

  @override
  String toString() => message;
}

class FleetApiService {
  static const _timeout = Duration(seconds: 12);

  static Future<Map<String, dynamic>> _request(
    String method,
    String path, {
    Map<String, dynamic>? body,
  }) async {
    final uri = Uri.parse('${ApiConfig.baseUrl}$path');
    final headers = const {'Content-Type': 'application/json'};

    try {
      late http.Response response;
      switch (method) {
        case 'GET':
          response = await http.get(uri).timeout(_timeout);
          break;
        case 'POST':
          response = await http
              .post(uri, headers: headers, body: body != null ? jsonEncode(body) : null)
              .timeout(_timeout);
          break;
        case 'PATCH':
          response = await http
              .patch(uri, headers: headers, body: body != null ? jsonEncode(body) : null)
              .timeout(_timeout);
          break;
        default:
          throw FleetApiException('Phương thức HTTP không hỗ trợ: $method');
      }

      Map<String, dynamic> decoded = <String, dynamic>{};
      if (response.body.isNotEmpty) {
        try {
          final parsed = jsonDecode(response.body);
          if (parsed is Map<String, dynamic>) {
            decoded = parsed;
          }
        } catch (_) {
          // Phản hồi lỗi dạng HTML/text thuần
        }
      }

      if (response.statusCode >= 200 && response.statusCode < 300) {
        return decoded;
      }

      throw FleetApiException(
        decoded['message']?.toString() ??
            decoded['title']?.toString() ??
            'Lỗi máy chủ (HTTP ${response.statusCode}).',
      );
    } on TimeoutException {
      throw FleetApiException('Hết thời gian kết nối tới máy chủ (${ApiConfig.baseUrl}).');
    } on FleetApiException {
      rethrow;
    } catch (e) {
      throw FleetApiException('Không kết nối được Backend: $e');
    }
  }

  static Future<bool> isTomTomTrafficEnabled() async {
    try {
      final res = await _request('GET', '/api/map-proxy/config');
      final data = res['data'] as Map<String, dynamic>?;
      return data?['tomtomTrafficEnabled'] == true || data?['tomtomEnabled'] == true;
    } catch (_) {
      return false;
    }
  }

  static Future<int> refreshTrafficOverlayVersion() async {
    try {
      final res = await _request('POST', '/api/map-proxy/refresh-traffic');
      final data = res['data'] as Map<String, dynamic>?;
      return (data?['version'] as int?) ?? DateTime.now().millisecondsSinceEpoch;
    } catch (_) {
      return DateTime.now().millisecondsSinceEpoch;
    }
  }

  static Future<AddressSearchResult> searchVietnamAddress(String query) async {
    final encoded = Uri.encodeQueryComponent(query.trim());
    final res = await _request('GET', '/api/map-proxy/search?q=$encoded');
    final data = (res['data'] as Map<String, dynamic>?) ?? const {};
    return AddressSearchResult.fromJson(data);
  }

  /// Dự phòng ước lượng vị trí khu vực tức thì (~300ms) qua Backend khi Laptop/Windows tắt Location Services.
  static Future<({double lat, double lng, String label, bool isFallback})?>
      getApproxLocation() async {
    try {
      final res = await _request('GET', '/api/map-proxy/approx-location');
      final data = res['data'] as Map<String, dynamic>?;
      if (data == null) return null;
      final lat = (data['lat'] as num?)?.toDouble();
      final lng = (data['lng'] as num?)?.toDouble();
      if (lat == null || lng == null) return null;
      return (
        lat: lat,
        lng: lng,
        label: data['label']?.toString() ?? 'TP. Hồ Chí Minh',
        isFallback: data['isFallback'] == true,
      );
    } catch (_) {
      return null;
    }
  }

  static Future<FleetBoardSnapshot> getFleetSnapshot({
    double? depotLat,
    double? depotLng,
  }) async {
    final query = (depotLat != null && depotLng != null)
        ? '?depotLat=${depotLat.toStringAsFixed(6)}&depotLng=${depotLng.toStringAsFixed(6)}'
        : '';
    final res = await _request('GET', '/api/fleet-board/snapshot$query');
    final data = (res['data'] as Map<String, dynamic>?) ?? const {};
    return FleetBoardSnapshot.fromJson(data);
  }

  static Future<PreviewRouteResult> previewDriverRoute({
    required int driverId,
    required double depotLat,
    required double depotLng,
    String? depotAddress,
    double? destLat,
    double? destLng,
    String? destLabel,
    bool forceRefresh = false,
  }) async {
    final res = await _request(
      'POST',
      '/api/fleet-board/drivers/$driverId/preview-route',
      body: {
        'depotLat': depotLat,
        'depotLng': depotLng,
        'depotAddress': ?depotAddress,
        'destLat': ?destLat,
        'destLng': ?destLng,
        'destLabel': ?destLabel,
        'forceRefresh': forceRefresh,
      },
    );
    final data = (res['data'] as Map<String, dynamic>?) ?? const {};
    return PreviewRouteResult.fromJson(data);
  }

  static Future<ComputedRoute?> startDriverTrip({
    required int driverId,
    required double depotLat,
    required double depotLng,
    String? depotAddress,
  }) async {
    final res = await _request(
      'POST',
      '/api/fleet-board/drivers/$driverId/start',
      body: {
        'depotLat': depotLat,
        'depotLng': depotLng,
        'depotAddress': ?depotAddress,
      },
    );
    final data = res['data'] as Map<String, dynamic>?;
    final routeJson = data?['route'] as Map<String, dynamic>?;
    return routeJson != null ? ComputedRoute.fromJson(routeJson) : null;
  }

  static Future<ComputedRoute> getCachedTripRoute(
    int tripId, {
    bool forceReroute = false,
  }) async {
    final res = await _request(
      'GET',
      '/api/routes/trips/$tripId/cached?forceReroute=$forceReroute',
    );
    final data = (res['data'] as Map<String, dynamic>?) ?? const {};
    return ComputedRoute.fromJson(data);
  }

  static Future<LiveTrackingUpdate> getLatestLiveState(int tripId) async {
    final res = await _request('GET', '/api/tracking/trips/$tripId/live-state');
    final data = (res['data'] as Map<String, dynamic>?) ?? const {};
    return LiveTrackingUpdate.fromJson(data);
  }

  static Future<LiveTrackingUpdate> sendLiveGpsPing({
    required int tripId,
    required double lat,
    required double lng,
    required double currentSpeedKmh,
    double accuracyM = 8.0,
  }) async {
    final res = await _request(
      'POST',
      '/api/tracking/live-ping',
      body: {
        'tripId': tripId,
        'lat': lat,
        'lng': lng,
        'currentSpeed': currentSpeedKmh,
        'accuracyM': accuracyM,
        'timestamp': DateTime.now().toUtc().toIso8601String(),
      },
    );
    final data = (res['data'] as Map<String, dynamic>?) ?? const {};
    return LiveTrackingUpdate.fromJson(data);
  }

  static Future<void> markOrderDelivered(int orderId) async {
    await _request(
      'PATCH',
      '/api/orders/$orderId/status',
      body: const {'status': 'Delivered'},
    );
  }

  static Future<void> resetDriverTripToDepot(int driverId) async {
    await _request('POST', '/api/fleet-board/drivers/$driverId/reset');
  }

  static Future<void> toggleJamAhead({
    required int tripId,
    required bool enable,
  }) async {
    await _request(
      'POST',
      '/api/fleet-board/simulation/jam-ahead',
      body: {'tripId': tripId, 'enable': enable},
    );
  }

  static Future<OcrPushResult> pushOcrScannedOrder({
    required String rawText,
    int? driverId,
    String? branchCode,
    String? customerName,
    String? deliveryAddress,
    String? customerPhone,
    String? cargoDescription,
    double? cargoWeightKg,
    String? scannedBy,
  }) async {
    final res = await _request(
      'POST',
      '/api/warehouse/ocr-scan-push',
      body: {
        'rawText': rawText,
        'driverId': ?driverId,
        if (branchCode != null && branchCode.isNotEmpty) 'branchCode': branchCode,
        if (customerName != null && customerName.isNotEmpty)
          'customerName': customerName,
        if (deliveryAddress != null && deliveryAddress.isNotEmpty)
          'deliveryAddress': deliveryAddress,
        if (customerPhone != null && customerPhone.isNotEmpty)
          'customerPhone': customerPhone,
        if (cargoDescription != null && cargoDescription.isNotEmpty)
          'cargoDescription': cargoDescription,
        if (cargoWeightKg != null && cargoWeightKg > 0)
          'cargoWeightKg': cargoWeightKg,
        if (scannedBy != null && scannedBy.isNotEmpty) 'scannedBy': scannedBy,
      },
    );
    final data = (res['data'] as Map<String, dynamic>?) ?? const {};
    final message = (res['message'] ?? 'Đã đẩy đơn vào hệ thống!').toString();
    return OcrPushResult.fromJson(data, message);
  }
}
