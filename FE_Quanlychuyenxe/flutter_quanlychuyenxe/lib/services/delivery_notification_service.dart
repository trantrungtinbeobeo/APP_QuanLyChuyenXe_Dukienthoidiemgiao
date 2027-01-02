import 'package:flutter/foundation.dart';
import 'package:flutter_local_notifications/flutter_local_notifications.dart';
import '../models/fleet_models.dart';

/// Quản lý Thanh tiến trình giao hàng hiển thị trực tiếp trên Thông báo (Notification) của Android.
/// (Theo yêu cầu: thanh tiến trình hành trình chỉ đặt ở phần thông báo trong App Android của tài xế!)
class DeliveryNotificationService {
  DeliveryNotificationService._();

  static final DeliveryNotificationService instance =
      DeliveryNotificationService._();

  static const int _liveProgressNotificationId = 3001;
  static const String _channelId = 'cafefleet_live_delivery';
  static const String _channelName = 'Hành trình giao hàng trực tiếp';
  static const String _channelDesc =
      'Hiển thị thanh tiến trình, khoảng cách còn lại và thời gian dự kiến đến nơi (Live ETA).';

  final FlutterLocalNotificationsPlugin _plugin =
      FlutterLocalNotificationsPlugin();
  bool _initialized = false;

  bool get _isAndroid =>
      !kIsWeb && defaultTargetPlatform == TargetPlatform.android;

  Future<void> initialize() async {
    if (!_isAndroid || _initialized) return;

    const androidInit = AndroidInitializationSettings('@mipmap/ic_launcher');
    const initSettings = InitializationSettings(android: androidInit);
    await _plugin.initialize(initSettings);

    // Xin quyền thông báo trên Android 13+
    final androidImpl = _plugin.resolvePlatformSpecificImplementation<
        AndroidFlutterLocalNotificationsPlugin>();
    await androidImpl?.requestNotificationsPermission();

    _initialized = true;
  }

  /// Cập nhật thanh tiến trình (0–100%) + Live ETA ngay trên thanh thông báo Android.
  Future<void> showOrUpdateLiveProgress({
    required LiveTrackingUpdate update,
    required String destinationLabel,
    required bool isRealGpsMode,
  }) async {
    if (!_isAndroid) return;
    if (!_initialized) await initialize();

    final progress = update.completionPercent.round().clamp(0, 100);
    final etaText = formatVnHourMinute(update.broadcastEtaUtc);
    final distText = formatRemainingMeters(update.remainingDistanceMeters);
    final modeTag = isRealGpsMode ? 'GPS Thật' : 'Mô phỏng';
    final speedText = '${update.smoothedSpeedKmh.toStringAsFixed(1)} km/h';

    final title =
        '🚚 Đến $destinationLabel lúc $etaText ($progress%)';
    final advisory = update.trafficAdvisoryMessage;
    final body = advisory != null && advisory.isNotEmpty
        ? 'Còn $distText (${update.estimatedRemainingMinutes}p) • $speedText • $advisory'
        : 'Còn $distText (${update.estimatedRemainingMinutes}p) • $speedText • $modeTag';

    final androidDetails = AndroidNotificationDetails(
      _channelId,
      _channelName,
      channelDescription: _channelDesc,
      importance: Importance.low,
      priority: Priority.low,
      ongoing: true,
      autoCancel: false,
      onlyAlertOnce: true,
      showProgress: true,
      maxProgress: 100,
      progress: progress,
      subText: '${update.tripCode} • $progress%',
    );

    await _plugin.show(
      _liveProgressNotificationId,
      title,
      body,
      NotificationDetails(android: androidDetails),
    );
  }

  Future<void> showArrivedNotification(String destinationLabel) async {
    if (!_isAndroid) return;
    if (!_initialized) await initialize();

    const androidDetails = AndroidNotificationDetails(
      _channelId,
      _channelName,
      channelDescription: _channelDesc,
      importance: Importance.high,
      priority: Priority.high,
      ongoing: false,
      autoCancel: true,
      showProgress: true,
      maxProgress: 100,
      progress: 100,
    );

    await _plugin.show(
      _liveProgressNotificationId,
      '✅ Đã đến $destinationLabel (100%)',
      'Tài xế đã hoàn thành quãng đường giao nguyên liệu. Vui lòng xác nhận giao xong đơn hàng!',
      const NotificationDetails(android: androidDetails),
    );
  }

  Future<void> cancelProgressNotification() async {
    if (!_isAndroid || !_initialized) return;
    await _plugin.cancel(_liveProgressNotificationId);
  }
}
