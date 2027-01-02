import 'dart:math' as math;
import 'dart:ui' as ui;
import 'package:flutter/foundation.dart';
import 'package:flutter_local_notifications/flutter_local_notifications.dart';
import 'package:material_ui/material_ui.dart';
import '../models/fleet_models.dart';

/// Thông báo hành trình trực tiếp kiểu Xanh SM / Grab trên thanh trạng thái Android:
/// - Tự động hiện ngay khi vừa mở app (nếu có chuyến đang chạy) hoặc ngay khi bấm Bắt đầu giao hàng.
/// - Tiếp tục cập nhật Live ETA, quãng đường còn lại và hình chiếc xe tải chạy dọc tuyến đường
///   ngay cả khi tài xế thoát ra màn hình chính hoặc kéo thanh thông báo xuống!
class DeliveryNotificationService {
  DeliveryNotificationService._();

  static final DeliveryNotificationService instance =
      DeliveryNotificationService._();

  static const int _liveProgressNotificationId = 3001;
  static const String _channelId = 'cafefleet_live_delivery_v3';
  static const String _channelName = 'Hành trình giao hàng trực tiếp (Live ETA)';
  static const String _channelDesc =
      'Hiển thị tuyến đường, icon xe chạy dọc thanh tiến trình và thời gian dự kiến đến nơi kiểu Xanh SM.';

  final FlutterLocalNotificationsPlugin _plugin =
      FlutterLocalNotificationsPlugin();
  bool _initialized = false;
  DateTime _lastRenderedAt = DateTime.fromMillisecondsSinceEpoch(0);
  int _lastProgressBucket = -1;
  String _lastEtaKey = '';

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

  /// Hiện thông báo tức thì ngay khoảnh khắc vừa mở app hoặc vừa bấm "Bắt đầu giao hàng"
  /// trước cả khi có gói GPS tiếp theo!
  Future<void> showFromMemberSnapshot({
    required FleetMemberSnapshot member,
    required bool isRealGpsMode,
  }) async {
    if (!_isAndroid || !member.isInTransit) return;
    final dest = member.destinationBranchName ??
        (member.orders.isNotEmpty ? member.orders.first.customerName : 'Chi nhánh cà phê');
    final etaUtc = member.estimatedArrivalUtc ??
        DateTime.now()
            .toUtc()
            .add(Duration(minutes: math.max(1, member.estimatedRemainingMinutes)));

    final synthetic = LiveTrackingUpdate(
      tripId: member.activeTripId ?? 0,
      tripCode: member.activeTripCode ?? 'CHUYẾN GIAO',
      tripStatus: 'InProgress',
      driverName: member.driverName,
      vehiclePlate: member.vehiclePlate,
      lat: member.currentLat,
      lng: member.currentLng,
      rawSpeedKmh: member.currentSpeedKmh,
      smoothedSpeedKmh: member.currentSpeedKmh,
      timestampUtc: DateTime.now().toUtc(),
      totalDistanceMeters: 0,
      remainingDistanceMeters: 0,
      remainingDistanceKm: 0,
      completionPercent: 2,
      broadcastEtaUtc: etaUtc,
      estimatedRemainingMinutes: math.max(1, member.estimatedRemainingMinutes),
      delayMinutes: 0,
      trafficAdvisoryMessage: member.trafficAdvisoryMessage,
      trafficLevel: member.trafficAdvisoryMessage != null ? 'ORANGE' : 'GREEN',
      isPeakHour: false,
      wasRerouted: false,
      nextStopName: dest,
    );

    await showOrUpdateLiveProgress(
      update: synthetic,
      destinationLabel: dest,
      isRealGpsMode: isRealGpsMode,
      force: true,
    );
  }

  /// Cập nhật thanh tiến trình (0–100%) + hình ảnh tuyến đường có icon xe tải chạy kiểu Xanh SM
  /// ngay trên thanh thông báo Android (hỗ trợ cả khi thu gọn lẫn khi lướt mở rộng).
  Future<void> showOrUpdateLiveProgress({
    required LiveTrackingUpdate update,
    required String destinationLabel,
    required bool isRealGpsMode,
    bool force = false,
  }) async {
    if (!_isAndroid) return;
    if (!_initialized) await initialize();

    final progress = update.completionPercent.round().clamp(0, 100);
    final etaText = formatVnHourMinute(update.broadcastEtaUtc);
    final etaKey = '$etaText|${update.estimatedRemainingMinutes}|${update.trafficLevel}|$destinationLabel';
    final now = DateTime.now();

    // Giảm tải CPU khi tua 20x: chỉ vẽ lại bitmap nếu tiến độ đổi >= 1%, đổi ETA/kẹt xe, hoặc quá 1.2 giây
    if (!force &&
        progress == _lastProgressBucket &&
        etaKey == _lastEtaKey &&
        now.difference(_lastRenderedAt).inMilliseconds < 1200) {
      return;
    }
    _lastRenderedAt = now;
    _lastProgressBucket = progress;
    _lastEtaKey = etaKey;

    final distText = update.remainingDistanceMeters > 0
        ? formatRemainingMeters(update.remainingDistanceMeters)
        : 'Đang đo...';
    final speedText = '${update.smoothedSpeedKmh.toStringAsFixed(1)} km/h';
    final statusVi = _trafficStatusVietnamese(update.trafficLevel);
    final compactTrack = buildCompactTrackText(progress);

    final title = '🚚 Đến lúc $etaText • Còn ${update.estimatedRemainingMinutes}p ($progress%)';
    final advisory = update.trafficAdvisoryMessage;
    final body = advisory != null && advisory.isNotEmpty
        ? '$compactTrack • $distText • $advisory'
        : '$compactTrack • $distText • $speedText • $statusVi';

    // Vẽ thẻ hành trình Live Route kiểu Xanh SM (icon xe tải chạy dọc đường từ Kho -> Đích)
    final bannerBytes = await renderXanhSmRouteBannerPng(
      etaText: etaText,
      remainingMinutes: update.estimatedRemainingMinutes,
      remainingDistanceText: distText,
      speedText: speedText,
      destinationLabel: destinationLabel,
      progressPercent: progress,
      trafficLevel: update.trafficLevel,
      advisoryMessage: advisory,
      modeBadge: isRealGpsMode ? 'GPS Thật 3G' : 'Đang giao hàng',
    );

    final StyleInformation styleInfo = bannerBytes != null
        ? BigPictureStyleInformation(
            ByteArrayAndroidBitmap(bannerBytes),
            contentTitle: title,
            summaryText: 'Đích: $destinationLabel • $distText • $speedText ($statusVi)',
            hideExpandedLargeIcon: true,
          )
        : BigTextStyleInformation(
            body,
            contentTitle: title,
            summaryText: '${update.tripCode} • $destinationLabel',
          );

    final androidDetails = AndroidNotificationDetails(
      _channelId,
      _channelName,
      channelDescription: _channelDesc,
      // Importance.defaultImportance + không chuông/rung để Samsung/Android luôn ghim
      // lên ĐẦU thanh thông báo & hiện icon trên thanh trạng thái (không bị ẩn vào mục Im lặng)
      importance: Importance.defaultImportance,
      priority: Priority.high,
      playSound: false,
      enableVibration: false,
      category: AndroidNotificationCategory.navigation,
      color: const Color(0xFF00A88F),
      colorized: false,
      visibility: NotificationVisibility.public,
      ongoing: true,
      autoCancel: false,
      onlyAlertOnce: true,
      showWhen: true,
      showProgress: true,
      maxProgress: 100,
      progress: progress,
      subText: '${update.tripCode} • $progress%',
      styleInformation: styleInfo,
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

    final bannerBytes = await renderXanhSmRouteBannerPng(
      etaText: formatVnHourMinute(DateTime.now().toUtc()),
      remainingMinutes: 0,
      remainingDistanceText: '0 m',
      speedText: '0.0 km/h',
      destinationLabel: destinationLabel,
      progressPercent: 100,
      trafficLevel: 'GREEN',
      advisoryMessage: 'Đã đến điểm giao hàng — vui lòng xác nhận giao xong!',
      modeBadge: 'Hoàn thành tuyến',
    );

    final androidDetails = AndroidNotificationDetails(
      _channelId,
      _channelName,
      channelDescription: _channelDesc,
      importance: Importance.high,
      priority: Priority.high,
      color: const Color(0xFF10B981),
      visibility: NotificationVisibility.public,
      ongoing: false,
      autoCancel: true,
      showProgress: true,
      maxProgress: 100,
      progress: 100,
      styleInformation: bannerBytes != null
          ? BigPictureStyleInformation(
              ByteArrayAndroidBitmap(bannerBytes),
              contentTitle: '✅ Đã đến $destinationLabel (100%)',
              summaryText: 'Nhấn vào để xác nhận giao xong đơn hàng!',
              hideExpandedLargeIcon: true,
            )
          : null,
    );

    await _plugin.show(
      _liveProgressNotificationId,
      '✅ Đã đến $destinationLabel (100%)',
      'Tài xế đã hoàn thành quãng đường giao nguyên liệu. Vui lòng xác nhận giao xong đơn hàng!',
      NotificationDetails(android: androidDetails),
    );
  }

  Future<void> cancelProgressNotification() async {
    _lastProgressBucket = -1;
    _lastEtaKey = '';
    if (!_isAndroid || !_initialized) return;
    await _plugin.cancel(_liveProgressNotificationId);
  }

  /// Thanh tuyến thu gọn có icon xe chạy ngang cho chế độ thông báo chưa mở rộng:
  /// VD: `Kho ━━━🚚━━━━ 📍`
  static String buildCompactTrackText(int progressPercent) {
    const slots = 8;
    final p = progressPercent.clamp(0, 100);
    final idx = ((p / 100.0) * slots).round().clamp(0, slots);
    final done = '━' * idx;
    final left = '─' * (slots - idx);
    return 'Kho $done🚚$left📍';
  }

  static String _trafficStatusVietnamese(String level) {
    switch (level.toUpperCase()) {
      case 'RED':
        return 'Kẹt nặng';
      case 'ORANGE':
        return 'Hơi đông';
      default:
        return 'Thông thoáng';
    }
  }

  /// Vẽ thẻ đồ họa Live Tracking kiểu Xanh SM (880x280px PNG) bằng dart:ui Canvas:
  /// - Mốc Dự kiến đến + số phút còn lại + quãng đường + trạng thái kẹt xe.
  /// - Đường tuyến từ [Kho] ═══[Xe tải]───[Đích] với icon xe tải di chuyển chính xác theo % hành trình!
  static Future<Uint8List?> renderXanhSmRouteBannerPng({
    required String etaText,
    required int remainingMinutes,
    required String remainingDistanceText,
    required String speedText,
    required String destinationLabel,
    required int progressPercent,
    required String trafficLevel,
    String? advisoryMessage,
    String modeBadge = 'Đang giao hàng',
  }) async {
    try {
      const width = 880.0;
      const height = 280.0;

      final recorder = ui.PictureRecorder();
      final canvas = Canvas(recorder, const Rect.fromLTWH(0, 0, width, height));

      // 1. Nền gradient xanh ngọc đậm kiểu Xanh SM
      final bgPaint = Paint()
        ..shader = ui.Gradient.linear(
          const Offset(0, 0),
          const Offset(width, height),
          const [Color(0xFF091E2C), Color(0xFF0D4A4E), Color(0xFF006D5B)],
          const [0.0, 0.58, 1.0],
        );
      canvas.drawRRect(
        RRect.fromRectAndRadius(
          const Rect.fromLTWH(0, 0, width, height),
          const Radius.circular(24),
        ),
        bgPaint,
      );

      // Ánh sáng trang trí dịu góc phải
      canvas.drawCircle(
        const Offset(width - 70, 28),
        120,
        Paint()..color = const Color(0x182DD4BF),
      );

      final lvl = trafficLevel.toUpperCase();
      final statusColor = lvl == 'RED'
          ? const Color(0xFFEF4444)
          : lvl == 'ORANGE'
              ? const Color(0xFFF59E0B)
              : const Color(0xFF10B981);
      final statusLabel = _trafficStatusVietnamese(lvl);

      // 2. Dòng tiêu đề trên: Giờ dự kiến đến + Còn X phút • X.XX km
      _drawText(
        canvas,
        text: 'Dự kiến đến $etaText',
        offset: const Offset(30, 22),
        maxWidth: 480,
        fontSize: 32,
        fontWeight: FontWeight.w800,
        color: Colors.white,
      );

      _drawText(
        canvas,
        text: 'Còn $remainingMinutes phút • $remainingDistanceText • $speedText',
        offset: const Offset(30, 64),
        maxWidth: 600,
        fontSize: 20,
        fontWeight: FontWeight.w600,
        color: const Color(0xFF99F6E4),
      );

      // Huy hiệu trạng thái giao thông góc phải trên
      final badgeRect = RRect.fromRectAndRadius(
        const Rect.fromLTWH(width - 220, 24, 190, 40),
        const Radius.circular(20),
      );
      canvas.drawRRect(
        badgeRect,
        Paint()..color = statusColor.withValues(alpha: 0.24),
      );
      canvas.drawRRect(
        badgeRect,
        Paint()
          ..color = statusColor
          ..style = PaintingStyle.stroke
          ..strokeWidth = 2,
      );
      canvas.drawCircle(
        const Offset(width - 196, 44),
        6,
        Paint()..color = statusColor,
      );
      _drawText(
        canvas,
        text: statusLabel,
        offset: const Offset(width - 182, 31),
        maxWidth: 145,
        fontSize: 19,
        fontWeight: FontWeight.w700,
        color: Colors.white,
      );

      // 3. THANH TUYẾN ĐƯỜNG CÓ ICON XE TẢI CHẠY DỌC ĐẾN ĐÍCH
      const trackStartX = 76.0;
      const trackEndX = width - 76.0;
      const trackY = 158.0;
      final t = (progressPercent.clamp(0, 100)) / 100.0;
      final truckX = trackStartX + (trackEndX - trackStartX) * t;

      // Đoạn đường còn lại phía trước xe (tô màu nhẹ theo tình trạng giao thông)
      final remainLineColor = lvl == 'RED'
          ? const Color(0xC2EF4444)
          : lvl == 'ORANGE'
              ? const Color(0xC2F59E0B)
              : const Color(0x55FFFFFF);
      canvas.drawLine(
        const Offset(trackStartX, trackY),
        const Offset(trackEndX, trackY),
        Paint()
          ..color = remainLineColor
          ..strokeWidth = 11
          ..strokeCap = StrokeCap.round,
      );

      // Các vạch mốc nhỏ dọc tuyến giống đường đi trên Xanh SM
      for (final frac in const [0.25, 0.5, 0.75]) {
        final mx = trackStartX + (trackEndX - trackStartX) * frac;
        canvas.drawCircle(
          Offset(mx, trackY),
          3.2,
          Paint()..color = Colors.white54,
        );
      }

      // Đoạn đường đã đi (xanh ngọc Xanh SM sáng rực)
      if (truckX > trackStartX + 2) {
        canvas.drawLine(
          const Offset(trackStartX, trackY),
          Offset(truckX, trackY),
          Paint()
            ..color = const Color(0xFF2DD4BF)
            ..strokeWidth = 11
            ..strokeCap = StrokeCap.round,
        );
      }

      // Chấm Kho xuất phát (bên trái)
      canvas.drawCircle(
        const Offset(trackStartX, trackY),
        15,
        Paint()..color = const Color(0xFF0F172A),
      );
      canvas.drawCircle(
        const Offset(trackStartX, trackY),
        15,
        Paint()
          ..color = Colors.white
          ..style = PaintingStyle.stroke
          ..strokeWidth = 3,
      );
      _drawText(
        canvas,
        text: 'Kho',
        offset: const Offset(trackStartX - 18, trackY + 20),
        maxWidth: 64,
        fontSize: 16,
        fontWeight: FontWeight.w700,
        color: Colors.white70,
      );

      // Chấm Đích giao hàng (bên phải)
      final destDone = progressPercent >= 100;
      canvas.drawCircle(
        const Offset(trackEndX, trackY),
        16,
        Paint()
          ..color =
              destDone ? const Color(0xFF10B981) : const Color(0xFFF59E0B),
      );
      canvas.drawCircle(
        const Offset(trackEndX, trackY),
        16,
        Paint()
          ..color = Colors.white
          ..style = PaintingStyle.stroke
          ..strokeWidth = 3,
      );
      _drawText(
        canvas,
        text: 'Đích',
        offset: const Offset(trackEndX - 19, trackY + 20),
        maxWidth: 64,
        fontSize: 16,
        fontWeight: FontWeight.w700,
        color: Colors.white70,
      );

      // Vẽ huy hiệu Xe tải phát sáng chạy dọc đúng vị trí truckX
      canvas.drawCircle(
        Offset(truckX, trackY),
        33,
        Paint()..color = const Color(0x452DD4BF),
      );
      canvas.drawCircle(
        Offset(truckX, trackY),
        24,
        Paint()..color = const Color(0xFF00B89C),
      );
      canvas.drawCircle(
        Offset(truckX, trackY),
        24,
        Paint()
          ..color = Colors.white
          ..style = PaintingStyle.stroke
          ..strokeWidth = 3,
      );
      _drawTruckSilhouette(canvas, Offset(truckX, trackY));

      // Nhãn % nhỏ ngay phía trên xe tải
      final pctLabel = '$progressPercent%';
      _drawText(
        canvas,
        text: pctLabel,
        offset: Offset((truckX - 22).clamp(58.0, width - 110.0), trackY - 50),
        maxWidth: 68,
        fontSize: 17,
        fontWeight: FontWeight.w800,
        color: const Color(0xFFCCFBF1),
      );

      // 4. Dòng đáy: Điểm giao hàng / Cảnh báo kẹt xe + Chế độ chạy
      final footerText = (advisoryMessage != null && advisoryMessage.isNotEmpty)
          ? '⚠ $advisoryMessage • Đích: $destinationLabel'
          : 'Đích giao: $destinationLabel';
      _drawText(
        canvas,
        text: footerText,
        offset: const Offset(30, 226),
        maxWidth: 630,
        fontSize: 18,
        fontWeight: FontWeight.w600,
        color: (advisoryMessage != null && advisoryMessage.isNotEmpty)
            ? const Color(0xFFFDE68A)
            : Colors.white,
        maxLines: 1,
      );

      _drawText(
        canvas,
        text: modeBadge,
        offset: const Offset(width - 200, 228),
        maxWidth: 170,
        fontSize: 16,
        fontWeight: FontWeight.w700,
        color: Colors.white70,
        textAlign: TextAlign.right,
      );

      final picture = recorder.endRecording();
      final img = await picture.toImage(width.toInt(), height.toInt());
      final byteData = await img.toByteData(format: ui.ImageByteFormat.png);
      img.dispose();
      return byteData?.buffer.asUint8List();
    } catch (_) {
      return null;
    }
  }

  /// Vẽ hình chiếc xe tải giao hàng sắc nét bằng vector (không phụ thuộc font emoji của từng máy Android).
  static void _drawTruckSilhouette(Canvas canvas, Offset center) {
    final whiteFill = Paint()..color = Colors.white;
    final darkDetail = Paint()..color = const Color(0xFF0B2434);

    // Thùng xe phía sau
    canvas.drawRRect(
      RRect.fromRectAndRadius(
        Rect.fromLTWH(center.dx - 13, center.dy - 9, 16, 12),
        const Radius.circular(2.5),
      ),
      whiteFill,
    );

    // Đầu cabin phía trước (hướng sang phải -> Đích)
    final cabPath = Path()
      ..moveTo(center.dx + 4, center.dy - 6)
      ..lineTo(center.dx + 10, center.dy - 6)
      ..lineTo(center.dx + 13, center.dy - 1)
      ..lineTo(center.dx + 13, center.dy + 3)
      ..lineTo(center.dx + 4, center.dy + 3)
      ..close();
    canvas.drawPath(cabPath, whiteFill);

    // Kính chắn gió nhỏ trên cabin
    canvas.drawRect(
      Rect.fromLTWH(center.dx + 6, center.dy - 4.5, 4.5, 3.5),
      darkDetail,
    );

    // Hai bánh xe
    canvas.drawCircle(Offset(center.dx - 7, center.dy + 6), 3.4, darkDetail);
    canvas.drawCircle(Offset(center.dx - 7, center.dy + 6), 1.4, whiteFill);
    canvas.drawCircle(Offset(center.dx + 8, center.dy + 6), 3.4, darkDetail);
    canvas.drawCircle(Offset(center.dx + 8, center.dy + 6), 1.4, whiteFill);
  }

  static void _drawText(
    Canvas canvas, {
    required String text,
    required Offset offset,
    required double maxWidth,
    required double fontSize,
    required FontWeight fontWeight,
    required Color color,
    int maxLines = 1,
    TextAlign textAlign = TextAlign.left,
  }) {
    final tp = TextPainter(
      text: TextSpan(
        text: text,
        style: TextStyle(
          color: color,
          fontSize: fontSize,
          fontWeight: fontWeight,
        ),
      ),
      maxLines: maxLines,
      ellipsis: '...',
      textDirection: TextDirection.ltr,
      textAlign: textAlign,
    )..layout(maxWidth: maxWidth);
    tp.paint(canvas, offset);
  }
}
