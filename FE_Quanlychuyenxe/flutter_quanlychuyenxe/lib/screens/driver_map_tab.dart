import 'dart:async';
import 'dart:math' as math;
import 'package:material_ui/material_ui.dart';
import 'package:flutter_map/flutter_map.dart';
import 'package:geolocator/geolocator.dart';
import 'package:latlong2/latlong.dart';
import '../config/api_config.dart';
import '../models/auth_session.dart';
import '../models/fleet_models.dart';
import '../services/delivery_notification_service.dart';
import '../services/fleet_api_service.dart';
import '../services/signalr_service.dart';

class _AmbientCar {
  _AmbientCar({
    required this.distM,
    required this.dir,
    required this.baseSpeedKmh,
    required this.emoji,
    this.isJamCar = false,
  }) : currentSpeedKmh = baseSpeedKmh;

  double distM;
  final int dir; // +1 cùng chiều, -1 ngược chiều
  final double baseSpeedKmh;
  double currentSpeedKmh;
  final String emoji;
  final bool isJamCar;
}

class DriverMapTab extends StatefulWidget {
  const DriverMapTab({
    super.key,
    required this.session,
    required this.member,
    required this.externalLiveUpdate,
    required this.depotLat,
    required this.depotLng,
    required this.signalR,
    required this.onDepotChanged,
    required this.onLiveUpdateReceived,
    required this.onBoardNeedRefresh,
  });

  final AuthSession session;
  final FleetMemberSnapshot? member;
  final LiveTrackingUpdate? externalLiveUpdate;
  final double depotLat;
  final double depotLng;
  final TrackingSignalRService signalR;
  final void Function(double lat, double lng, String label) onDepotChanged;
  final void Function(LiveTrackingUpdate update) onLiveUpdateReceived;
  final Future<void> Function() onBoardNeedRefresh;

  @override
  State<DriverMapTab> createState() => _DriverMapTabState();
}

class _DriverMapTabState extends State<DriverMapTab>
    with AutomaticKeepAliveClientMixin {
  final MapController _mapController = MapController();

  bool _tomtomTrafficAvailable = false;
  bool _showTomTomTraffic = true;
  int _trafficTileVersion = 1;
  bool _showAmbientCars = true;
  bool _pinDestinationMode = false;
  bool _isBusy = false;
  String? _busyMessage;

  // Chế độ chạy: false = Chạy tuyến 1x/10x/20x | true = GPS Thật 3G ngoài đường (đo km/h từ vệ tinh!)
  bool _useRealGpsMode = false;
  int _speedMultiplier = 1; // Mặc định 1x sát thời gian thực
  bool _isPaused = false;
  bool _isJamAhead = false;

  ComputedRoute? _activeRoute;
  PreviewRouteResult? _previewRoute;
  LiveTrackingUpdate? _liveUpdate;

  LatLng? _currentTruckPos;
  double _lastRealGpsSpeedKmh = 0.0;

  // Bộ chạy tuyến theo đồng hồ thực (wall-clock elapsedSec)
  Timer? _simTimer;
  List<double> _cumLen = [];
  int _simIdx = 0;
  double _simSubProgress = 0.0;
  double _simLastSpeedKmh = 21.0;
  DateTime _lastSimWallTime = DateTime.now();
  bool _simInFlight = false;
  int _pauseHeartbeatTick = 0;

  // Xe con lưu thông trên tuyến
  Timer? _carTimer;
  final List<_AmbientCar> _ambientCars = [];
  DateTime _lastCarTick = DateTime.now();

  // Stream GPS thật (3G ngoài đường)
  StreamSubscription<Position>? _realGpsSub;
  DateTime _lastRealGpsSentAt = DateTime.fromMillisecondsSinceEpoch(0);

  @override
  bool get wantKeepAlive => true;

  int get _driverId => widget.session.driverId ?? 1;

  @override
  void initState() {
    super.initState();
    _currentTruckPos = LatLng(widget.depotLat, widget.depotLng);
    DeliveryNotificationService.instance.initialize();
    _initMapConfigAndSync();
  }

  @override
  void didUpdateWidget(covariant DriverMapTab oldWidget) {
    super.didUpdateWidget(oldWidget);
    final ext = widget.externalLiveUpdate;
    if (ext != null && ext != oldWidget.externalLiveUpdate) {
      _applyLiveUpdate(ext, notifyParent: false);
    }

    final me = widget.member;
    if (me != null &&
        me.isInTransit &&
        me.activeTripId != null &&
        _activeRoute == null &&
        !_isBusy) {
      _loadRunningTripRouteAndState(me.activeTripId!);
    }
    if (me != null && !me.isInTransit && _liveUpdate != null) {
      _stopAllTrackers();
      setState(() {
        _liveUpdate = null;
        _currentTruckPos = LatLng(widget.depotLat, widget.depotLng);
      });
    }
  }

  @override
  void dispose() {
    _stopAllTrackers();
    super.dispose();
  }

  Future<void> _initMapConfigAndSync() async {
    final enabled = await FleetApiService.isTomTomTrafficEnabled();
    if (!mounted) return;
    setState(() {
      _tomtomTrafficAvailable = enabled;
      _showTomTomTraffic = enabled;
    });

    final me = widget.member;
    if (me != null && me.isInTransit && me.activeTripId != null) {
      await _loadRunningTripRouteAndState(me.activeTripId!);
    }
  }

  Future<void> _loadRunningTripRouteAndState(int tripId) async {
    try {
      final results = await Future.wait([
        FleetApiService.getCachedTripRoute(tripId),
        FleetApiService.getLatestLiveState(tripId),
      ]);
      if (!mounted) return;

      final route = results[0] as ComputedRoute;
      final live = results[1] as LiveTrackingUpdate;

      setState(() {
        _previewRoute = null;
        _activeRoute = route;
        _liveUpdate = live;
        _currentTruckPos = LatLng(live.lat, live.lng);
        _cumLen = _buildCumulativeLengths(route.polyline);
      });

      widget.onLiveUpdateReceived(live);
      await widget.signalR.joinTripGroup(tripId);
      _rebuildAmbientCars();
      _fitRouteBounds(route.polyline);
    } catch (_) {
      // ignore transient error
    }
  }

  // ================= ĐỊNH VỊ GPS THẬT LÀM KHO / CHẠY NGOÀI ĐƯỜNG 3G =================
  Future<bool> _ensureLocationPermission() async {
    final serviceEnabled = await Geolocator.isLocationServiceEnabled();
    if (!serviceEnabled) {
      _showSnack('Vui lòng bật Định vị (GPS) trên điện thoại trước nhé!', isWarn: true);
      return false;
    }

    var permission = await Geolocator.checkPermission();
    if (permission == LocationPermission.denied) {
      permission = await Geolocator.requestPermission();
    }
    if (permission == LocationPermission.denied ||
        permission == LocationPermission.deniedForever) {
      _showSnack('Ứng dụng cần quyền Vị trí (GPS) để đo tọa độ & vận tốc thực tế!', isWarn: true);
      return false;
    }
    return true;
  }

  Future<void> _useMyCurrentGpsAsDepot() async {
    if (!await _ensureLocationPermission()) return;
    setState(() {
      _isBusy = true;
      _busyMessage = 'Đang lấy tọa độ GPS hiện tại...';
    });

    try {
      final pos = await Geolocator.getCurrentPosition(
        locationSettings: const LocationSettings(
          accuracy: LocationAccuracy.bestForNavigation,
          timeLimit: Duration(seconds: 10),
        ),
      );
      widget.onDepotChanged(
        pos.latitude,
        pos.longitude,
        'Vị trí GPS hiện tại (±${pos.accuracy.round()}m)',
      );
      if (mounted) {
        setState(() {
          if (widget.member?.isInTransit != true) {
            _currentTruckPos = LatLng(pos.latitude, pos.longitude);
          }
        });
        _mapController.move(LatLng(pos.latitude, pos.longitude), 15.5);
        _showSnack('📍 Đã đặt vị trí hiện tại làm Kho (±${pos.accuracy.round()}m)!');
      }
    } catch (e) {
      _showSnack('Không lấy được GPS hiện tại: $e', isError: true);
    } finally {
      if (mounted) {
        setState(() {
          _isBusy = false;
          _busyMessage = null;
        });
      }
    }
  }

  // ================= GIAI ĐOẠN 1: ƯỚC TÍNH LỘ TRÌNH TRƯỚC KHI XUẤT PHÁT =================
  Future<void> _loadPreviewRoute({
    double? destLat,
    double? destLng,
    bool forceRefresh = false,
  }) async {
    setState(() {
      _isBusy = true;
      _busyMessage = forceRefresh
          ? 'Đang cập nhật lưu lượng giao thông mới nhất...'
          : 'Đang tải tuyến đường & ước tính thời gian...';
    });

    try {
      final preview = await FleetApiService.previewDriverRoute(
        driverId: _driverId,
        depotLat: widget.depotLat,
        depotLng: widget.depotLng,
        destLat: destLat,
        destLng: destLng,
        forceRefresh: forceRefresh,
      );
      if (!mounted) return;

      setState(() {
        _previewRoute = preview;
        _activeRoute = preview.route;
        _cumLen = _buildCumulativeLengths(preview.route.polyline);
      });
      _fitRouteBounds(preview.route.polyline);
      _showSnack(
        '🗺️ Ước tính: ~${preview.estimatedDurationMinutes} phút • ${preview.distanceKm.toStringAsFixed(2)} km — bấm Bắt đầu để xuất phát!',
      );
      unawaited(widget.onBoardNeedRefresh());
    } catch (e) {
      _showSnack('Không ước tính được lộ trình: $e', isError: true);
    } finally {
      if (mounted) {
        setState(() {
          _isBusy = false;
          _busyMessage = null;
        });
      }
    }
  }

  // ================= GIAI ĐOẠN 2: BẮT ĐẦU GIAO HÀNG & KÍCH HOẠT LIVE ETA (EMA) =================
  Future<void> _startDeliveryFromDepot() async {
    setState(() {
      _isBusy = true;
      _busyMessage = 'Đang khởi tạo chuyến giao & tính Live ETA...';
    });

    try {
      final route = await FleetApiService.startDriverTrip(
        driverId: _driverId,
        depotLat: widget.depotLat,
        depotLng: widget.depotLng,
      );
      await widget.onBoardNeedRefresh();
      if (!mounted) return;

      final tripId = widget.member?.activeTripId;
      setState(() {
        _previewRoute = null;
        if (route != null) {
          _activeRoute = route;
          _cumLen = _buildCumulativeLengths(route.polyline);
        }
        _speedMultiplier = 1;
        _isPaused = false;
      });

      if (tripId != null) {
        await widget.signalR.joinTripGroup(tripId);
        if (_activeRoute == null) {
          await _loadRunningTripRouteAndState(tripId);
        } else {
          final live = await FleetApiService.getLatestLiveState(tripId);
          if (mounted) _applyLiveUpdate(live);
        }

        if (_useRealGpsMode) {
          await _startRealGpsTracking(tripId);
        } else {
          _startRouteSimulation(tripId);
        }
      }
    } catch (e) {
      _showSnack('Không thể bắt đầu chuyến: $e', isError: true);
    } finally {
      if (mounted) {
        setState(() {
          _isBusy = false;
          _busyMessage = null;
        });
      }
    }
  }

  // ================= CHẾ ĐỘ 1: GPS THẬT NGOÀI ĐƯỜNG (3G/4G - ĐO VẬN TỐC THỰC TẾ XE MÁY!) =================
  Future<void> _startRealGpsTracking(int tripId) async {
    _stopRouteSimulation();
    if (!await _ensureLocationPermission()) {
      setState(() => _useRealGpsMode = false);
      return;
    }

    await _realGpsSub?.cancel();
    _showSnack('📡 Đang theo dõi GPS thật (3G/4G) — vận tốc xe bạn chạy sẽ cập nhật Live ETA ngay!');

    const settings = LocationSettings(
      accuracy: LocationAccuracy.bestForNavigation,
      distanceFilter: 2,
    );

    _realGpsSub = Geolocator.getPositionStream(locationSettings: settings).listen(
      (Position pos) async {
        // Quy đổi m/s -> km/h thật từ vệ tinh GPS (lọc nhiễu nhỏ < 1.2 km/h về 0 km/h khi đứng đèn đỏ)
        final rawKmh = pos.speed > 0.35 ? (pos.speed * 3.6) : 0.0;
        final clampedKmh = rawKmh.clamp(0.0, 110.0);

        if (mounted) {
          setState(() {
            _currentTruckPos = LatLng(pos.latitude, pos.longitude);
            _lastRealGpsSpeedKmh = clampedKmh;
          });
        }

        final now = DateTime.now();
        if (now.difference(_lastRealGpsSentAt).inMilliseconds < 2800) {
          return;
        }
        _lastRealGpsSentAt = now;

        await _pushGpsPingToBackend(
          tripId: tripId,
          lat: pos.latitude,
          lng: pos.longitude,
          speedKmh: double.parse(clampedKmh.toStringAsFixed(1)),
          accuracyM: pos.accuracy,
        );
      },
      onError: (Object err) {
        _showSnack('Lỗi tín hiệu GPS thật: $err', isWarn: true);
      },
    );
  }

  // ================= CHẾ ĐỘ 2: CHẠY TUYẾN THEO ĐỒNG HỒ THỰC (1x / 10x / 20x + XE CON LƯU THÔNG) =================
  void _startRouteSimulation(int tripId) {
    _realGpsSub?.cancel();
    _realGpsSub = null;
    _simTimer?.cancel();

    final pts = _activeRoute?.polyline ?? const <RoutePoint>[];
    if (pts.length < 2) return;

    _cumLen = _buildCumulativeLengths(pts);
    _simIdx = 0;
    _simSubProgress = 0.0;
    _simLastSpeedKmh = 21.0;
    _isPaused = false;
    _pauseHeartbeatTick = 0;
    _lastSimWallTime = DateTime.now();

    _rebuildAmbientCars();
    _simTimer = Timer.periodic(
      const Duration(seconds: 1),
      (_) => _stepSimulation(tripId),
    );
    _stepSimulation(tripId);
  }

  void _stopRouteSimulation() {
    _simTimer?.cancel();
    _simTimer = null;
    _carTimer?.cancel();
    _carTimer = null;
    _ambientCars.clear();
  }

  void _stopAllTrackers() {
    _stopRouteSimulation();
    _realGpsSub?.cancel();
    _realGpsSub = null;
  }

  Future<void> _stepSimulation(int tripId) async {
    if (_simInFlight) return;
    _simInFlight = true;
    try {
      final pts = _activeRoute?.polyline ?? const <RoutePoint>[];
      if (pts.length < 2 || _simIdx >= pts.length - 1) {
        _stopRouteSimulation();
        final dest = _liveUpdate?.nextStopName ??
            widget.member?.destinationBranchName ??
            'Chi nhánh cà phê';
        await DeliveryNotificationService.instance.showArrivedNotification(dest);
        _showSnack('🎉 Đã đến điểm giao hàng!');
        if (mounted) setState(() {});
        return;
      }

      final now = DateTime.now();
      final elapsedSec = (now.difference(_lastSimWallTime).inMilliseconds / 1000.0)
          .clamp(0.25, 3600.0);
      _lastSimWallTime = now;

      final a = pts[_simIdx];
      final b = pts[_simIdx + 1];
      final curLat = a.lat + (b.lat - a.lat) * _simSubProgress;
      final curLng = a.lng + (b.lng - a.lng) * _simSubProgress;

      if (_isPaused) {
        _pauseHeartbeatTick++;
        if (_pauseHeartbeatTick == 1 || _pauseHeartbeatTick % 3 == 0) {
          await _pushGpsPingToBackend(
            tripId: tripId,
            lat: curLat,
            lng: curLng,
            speedKmh: 0.0,
          );
        }
        return;
      }

      // Tính tốc độ xe tải đô thị VN + tương tác với dòng xe con chậm phía trước
      final segLenCur = math.max(0.5, _haversineMeters(a.lat, a.lng, b.lat, b.lng));
      final truckDistM = (_simIdx < _cumLen.length ? _cumLen[_simIdx] : 0.0) +
          segLenCur * _simSubProgress;
      final slowCarKmh = _findSlowestCarAhead(truckDistM);

      final rand = math.Random();
      double targetKmh;
      if (_isJamAhead) {
        targetKmh = 6.5 + rand.nextDouble() * 3.0;
      } else if (slowCarKmh != null) {
        targetKmh = math.max(6.5, slowCarKmh + 0.5);
      } else if (a.liveTrafficLevel == 'RED' || b.liveTrafficLevel == 'RED') {
        targetKmh = 7.5 + rand.nextDouble() * 3.0;
      } else if (a.liveTrafficLevel == 'ORANGE' || b.liveTrafficLevel == 'ORANGE') {
        targetKmh = 13.0 + rand.nextDouble() * 4.0;
      } else if (a.isMajorRoad || b.isMajorRoad) {
        targetKmh = 21.5 + rand.nextDouble() * 5.5;
      } else {
        targetKmh = 15.5 + rand.nextDouble() * 4.5;
      }

      _simLastSpeedKmh = (_simLastSpeedKmh * 0.5 + targetKmh * 0.5).clamp(5.5, 29.0);
      final speedKmh = double.parse(_simLastSpeedKmh.toStringAsFixed(1));

      var stepDistM = ((speedKmh * 1000.0) / 3600.0) * elapsedSec * _speedMultiplier;
      while (stepDistM > 0 && _simIdx < pts.length - 1) {
        final p1 = pts[_simIdx];
        final p2 = pts[_simIdx + 1];
        final segLen = math.max(1.0, _haversineMeters(p1.lat, p1.lng, p2.lat, p2.lng));
        final remain = (1.0 - _simSubProgress) * segLen;
        if (stepDistM < remain) {
          _simSubProgress += stepDistM / segLen;
          stepDistM = 0;
        } else {
          stepDistM -= remain;
          _simIdx++;
          _simSubProgress = 0.0;
        }
      }

      final i = math.min(_simIdx, pts.length - 1);
      final j = math.min(i + 1, pts.length - 1);
      final lat = i == j
          ? pts[i].lat
          : pts[i].lat + (pts[j].lat - pts[i].lat) * _simSubProgress;
      final lng = i == j
          ? pts[i].lng
          : pts[i].lng + (pts[j].lng - pts[i].lng) * _simSubProgress;

      await _pushGpsPingToBackend(
        tripId: tripId,
        lat: lat,
        lng: lng,
        speedKmh: speedKmh,
      );
    } finally {
      _simInFlight = false;
    }
  }

  Future<void> _pushGpsPingToBackend({
    required int tripId,
    required double lat,
    required double lng,
    required double speedKmh,
    double accuracyM = 8.0,
  }) async {
    // Ưu tiên đẩy trực tiếp qua SignalR; nếu SignalR tạm mất sóng 3G thì tự gọi HTTP và cập nhật UI ngay!
    final sentViaHub = await widget.signalR.sendGpsUpdate(
      tripId: tripId,
      lat: double.parse(lat.toStringAsFixed(6)),
      lng: double.parse(lng.toStringAsFixed(6)),
      currentSpeedKmh: speedKmh,
      accuracyM: accuracyM,
    );

    if (!sentViaHub) {
      try {
        final update = await FleetApiService.sendLiveGpsPing(
          tripId: tripId,
          lat: double.parse(lat.toStringAsFixed(6)),
          lng: double.parse(lng.toStringAsFixed(6)),
          currentSpeedKmh: speedKmh,
          accuracyM: accuracyM,
        );
        if (mounted) _applyLiveUpdate(update);
      } catch (_) {
        // ignore transient 3G hiccup
      }
    }
  }

  void _applyLiveUpdate(LiveTrackingUpdate u, {bool notifyParent = true}) {
    if (!mounted) return;
    if (widget.member?.activeTripId != null && u.tripId != widget.member!.activeTripId) {
      return;
    }

    setState(() {
      _liveUpdate = u;
      _currentTruckPos = LatLng(u.lat, u.lng);
      if (u.wasRerouted && u.updatedRoute != null) {
        _activeRoute = u.updatedRoute;
        _cumLen = _buildCumulativeLengths(u.updatedRoute!.polyline);
        _simIdx = 0;
        _simSubProgress = 0.0;
        _rebuildAmbientCars();
      }
    });

    if (notifyParent) {
      widget.onLiveUpdateReceived(u);
    }

    // Cập nhật thanh tiến trình ngay trên Thông báo Android!
    final dest = u.nextStopName ??
        widget.member?.destinationBranchName ??
        'Chi nhánh cà phê';
    DeliveryNotificationService.instance.showOrUpdateLiveProgress(
      update: u,
      destinationLabel: dest,
      isRealGpsMode: _useRealGpsMode,
    );
  }

  // ================= XE CON LƯU THÔNG & ÙN TẮC TRÊN TUYẾN =================
  void _rebuildAmbientCars() {
    _carTimer?.cancel();
    _carTimer = null;
    _ambientCars.clear();

    final pts = _activeRoute?.polyline ?? const <RoutePoint>[];
    if (!_showAmbientCars || pts.length < 2 || _cumLen.isEmpty) return;

    final totalM = _cumLen.last;
    if (totalM < 150) return;

    const icons = ['🚗', '🚕', '🚙'];
    final count = (totalM / 550).round().clamp(4, 10);
    for (var i = 0; i < count; i++) {
      final ratio = (i + 0.6) / (count + 0.5);
      final dir = i % 3 == 0 ? -1 : 1;
      final slowCar = dir == 1 && i == count ~/ 2;
      _ambientCars.add(
        _AmbientCar(
          distM: totalM * ratio,
          dir: dir,
          baseSpeedKmh: slowCar ? 13.5 : (22.0 + (i * 4) % 12),
          emoji: icons[i % icons.length],
        ),
      );
    }

    if (_isJamAhead) {
      final anchor = totalM * 0.52;
      for (var k = 0; k < 4; k++) {
        _ambientCars.add(
          _AmbientCar(
            distM: math.min(totalM - 30, anchor + k * 40),
            dir: 1,
            baseSpeedKmh: 7.0,
            emoji: icons[(k + 1) % icons.length],
            isJamCar: true,
          ),
        );
      }
    }

    _lastCarTick = DateTime.now();
    _carTimer = Timer.periodic(const Duration(milliseconds: 280), (_) {
      if (!mounted || !_showAmbientCars || _cumLen.isEmpty) return;
      final now = DateTime.now();
      final realDt =
          (now.difference(_lastCarTick).inMilliseconds / 1000.0).clamp(0.05, 10.0);
      _lastCarTick = now;
      final dt = realDt * math.min(_speedMultiplier, 10);
      final total = _cumLen.last;

      for (final car in _ambientCars) {
        final spd = car.isJamCar ? 7.0 : car.baseSpeedKmh;
        car.currentSpeedKmh = car.currentSpeedKmh * 0.7 + spd * 0.3;
        car.distM += car.dir * ((car.currentSpeedKmh * 1000.0) / 3600.0) * dt;
        if (car.distM >= total - 15) car.distM = 20;
        if (car.distM <= 15) car.distM = total - 20;
      }
      setState(() {});
    });
  }

  double? _findSlowestCarAhead(double truckDistM) {
    if (!_showAmbientCars) return null;
    double? slowest;
    for (final car in _ambientCars) {
      if (car.dir != 1) continue;
      final gap = car.distM - truckDistM;
      if (gap >= 8 && gap <= 140 && car.currentSpeedKmh <= 17.5) {
        if (slowest == null || car.currentSpeedKmh < slowest) {
          slowest = car.currentSpeedKmh;
        }
      }
    }
    return slowest;
  }

  // ================= ACTIONS PHỤ TRỢ =================
  Future<void> _refreshTrafficAndRoute() async {
    final ver = await FleetApiService.refreshTrafficOverlayVersion();
    if (mounted) {
      setState(() => _trafficTileVersion = ver);
    }

    final me = widget.member;
    if (me != null && me.isInTransit && me.activeTripId != null) {
      try {
        final fresh = await FleetApiService.getCachedTripRoute(
          me.activeTripId!,
          forceReroute: true,
        );
        if (mounted) {
          setState(() {
            _activeRoute = fresh;
            _cumLen = _buildCumulativeLengths(fresh.polyline);
            _simIdx = math.min(_simIdx, math.max(0, fresh.polyline.length - 2));
          });
        }
      } catch (_) {}
    } else if (_previewRoute != null) {
      await _loadPreviewRoute(forceRefresh: true);
    }

    _showSnack('↻ Đã cập nhật lưu lượng giao thông thời gian thực mới nhất!');
  }

  Future<void> _toggleJamAhead() async {
    final tripId = widget.member?.activeTripId;
    if (tripId == null) return;
    final next = !_isJamAhead;
    try {
      await FleetApiService.toggleJamAhead(tripId: tripId, enable: next);
      if (mounted) {
        setState(() => _isJamAhead = next);
        _rebuildAmbientCars();
        final fresh = await FleetApiService.getCachedTripRoute(tripId);
        if (mounted) setState(() => _activeRoute = fresh);
      }
    } catch (e) {
      _showSnack('Không đổi được trạng thái ùn tắc: $e', isWarn: true);
    }
  }

  Future<void> _resetToDepot() async {
    _stopAllTrackers();
    await DeliveryNotificationService.instance.cancelProgressNotification();
    setState(() {
      _activeRoute = null;
      _previewRoute = null;
      _liveUpdate = null;
      _isJamAhead = false;
      _isPaused = false;
      _pinDestinationMode = false;
      _currentTruckPos = LatLng(widget.depotLat, widget.depotLng);
    });

    try {
      await FleetApiService.resetDriverTripToDepot(_driverId);
      await widget.onBoardNeedRefresh();
      _mapController.move(LatLng(widget.depotLat, widget.depotLng), 15);
      _showSnack('↺ Đã đưa xe về Kho & xóa sạch lộ trình cũ!');
    } catch (e) {
      _showSnack('Lỗi đưa xe về Kho: $e', isError: true);
    }
  }

  // ================= HÌNH HỌC & RENDER =================
  List<double> _buildCumulativeLengths(List<RoutePoint> pts) {
    final cum = <double>[0.0];
    for (var i = 0; i < pts.length - 1; i++) {
      final d = _haversineMeters(pts[i].lat, pts[i].lng, pts[i + 1].lat, pts[i + 1].lng);
      cum.add(cum.last + math.max(0.5, d));
    }
    return cum;
  }

  LatLng _samplePoint(List<RoutePoint> pts, double targetDistM, {double laneOffsetM = 0}) {
    final total = _cumLen.last;
    final clamped = targetDistM.clamp(0.0, total);
    var lo = 0;
    var hi = _cumLen.length - 2;
    while (lo < hi) {
      final mid = (lo + hi) >> 1;
      if (_cumLen[mid + 1] < clamped) {
        lo = mid + 1;
      } else {
        hi = mid;
      }
    }
    final segLen = math.max(0.5, _cumLen[lo + 1] - _cumLen[lo]);
    final t = ((clamped - _cumLen[lo]) / segLen).clamp(0.0, 1.0);
    final a = pts[lo];
    final b = pts[lo + 1];
    var lat = a.lat + (b.lat - a.lat) * t;
    var lng = a.lng + (b.lng - a.lng) * t;

    if (laneOffsetM != 0) {
      final dLat = b.lat - a.lat;
      final dLng = b.lng - a.lng;
      final norm = math.sqrt(dLat * dLat + dLng * dLng);
      if (norm > 1e-9) {
        lat += (-dLng / norm) * (laneOffsetM / 111132.0);
        lng += (dLat / norm) *
            (laneOffsetM / (111320.0 * math.cos(lat * math.pi / 180.0)));
      }
    }
    return LatLng(lat, lng);
  }

  double _haversineMeters(double lat1, double lng1, double lat2, double lng2) {
    const r = 6371000.0;
    double toRad(double d) => d * math.pi / 180.0;
    final dLat = toRad(lat2 - lat1);
    final dLng = toRad(lng2 - lng1);
    final a = math.sin(dLat / 2) * math.sin(dLat / 2) +
        math.cos(toRad(lat1)) *
            math.cos(toRad(lat2)) *
            math.sin(dLng / 2) *
            math.sin(dLng / 2);
    return r * 2 * math.atan2(math.sqrt(a), math.sqrt(1 - a));
  }

  void _fitRouteBounds(List<RoutePoint> pts) {
    if (pts.length < 2) return;
    final bounds = LatLngBounds.fromPoints(
      pts.map((p) => LatLng(p.lat, p.lng)).toList(),
    );
    _mapController.fitCamera(
      CameraFit.bounds(bounds: bounds, padding: const EdgeInsets.all(48)),
    );
  }

  void _showSnack(String msg, {bool isWarn = false, bool isError = false}) {
    if (!mounted) return;
    ScaffoldMessenger.of(context)
      ..hideCurrentSnackBar()
      ..showSnackBar(
        SnackBar(
          content: Text(msg, style: const TextStyle(fontWeight: FontWeight.w600)),
          backgroundColor: isError
              ? const Color(0xFFB91C1C)
              : isWarn
                  ? const Color(0xFFB45309)
                  : const Color(0xFF0F172A),
          duration: const Duration(seconds: 3),
        ),
      );
  }

  List<Polyline> _buildOwnRoutePolylines() {
    final route = _activeRoute;
    if (route == null || route.polyline.length < 2) return const [];

    final pts = route.polyline;
    final polylines = <Polyline>[
      // Lớp viền trắng nổi khối giống Google Maps / Xanh SM
      Polyline(
        points: pts.map((p) => LatLng(p.lat, p.lng)).toList(),
        strokeWidth: 9.5,
        color: Colors.white.withValues(alpha: 0.92),
      ),
    ];

    final segs = route.trafficSegments.isNotEmpty
        ? route.trafficSegments
        : [
            RouteTrafficSegment(
              fromIndex: 0,
              toIndex: pts.length - 1,
              trafficLevel: 'GREEN',
            ),
          ];

    for (final seg in segs) {
      final start = seg.fromIndex.clamp(0, pts.length - 1);
      final end = seg.toIndex.clamp(start, pts.length - 1);
      if (end <= start) continue;

      final color = seg.trafficLevel == 'RED'
          ? const Color(0xFFEF4444)
          : seg.trafficLevel == 'ORANGE'
              ? const Color(0xFFF59E0B)
              : const Color(0xFF00B894);

      polylines.add(
        Polyline(
          points: pts
              .sublist(start, end + 1)
              .map((p) => LatLng(p.lat, p.lng))
              .toList(),
          strokeWidth: seg.trafficLevel == 'RED' ? 6.5 : 5.8,
          color: color,
        ),
      );
    }

    return polylines;
  }

  List<Marker> _buildMarkers() {
    final markers = <Marker>[];
    final me = widget.member;
    final isRunning = me?.isInTransit == true;

    // 1. Marker Kho
    markers.add(
      Marker(
        point: LatLng(widget.depotLat, widget.depotLng),
        width: 92,
        height: 44,
        alignment: Alignment.topCenter,
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Container(
              padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 4),
              decoration: BoxDecoration(
                color: const Color(0xFF0F172A),
                borderRadius: BorderRadius.circular(999),
                border: Border.all(color: Colors.white, width: 2),
                boxShadow: const [
                  BoxShadow(color: Color(0x44000000), blurRadius: 8),
                ],
              ),
              child: const Text(
                '🏭 Kho',
                style: TextStyle(
                  color: Colors.white,
                  fontSize: 11,
                  fontWeight: FontWeight.w800,
                ),
              ),
            ),
            const Icon(Icons.arrow_drop_down, size: 16, color: Color(0xFF0F172A)),
          ],
        ),
      ),
    );

    // 2. Chấm đích của chính tài xế này (Preview hoặc Đơn hàng thật)
    if (_previewRoute != null && !isRunning) {
      markers.add(
        Marker(
          point: LatLng(
            _previewRoute!.destinationLat,
            _previewRoute!.destinationLng,
          ),
          width: 32,
          height: 32,
          child: _stopPin('1', false),
        ),
      );
    } else if (me != null && isRunning) {
      for (var i = 0; i < me.orders.length; i++) {
        final o = me.orders[i];
        markers.add(
          Marker(
            point: LatLng(o.deliveryLat, o.deliveryLng),
            width: 32,
            height: 32,
            child: _stopPin(
              o.isDelivered ? '✓' : '${o.stopSequence ?? (i + 1)}',
              o.isDelivered,
            ),
          ),
        );
      }
    }

    // 3. Xe con lưu thông / ùn tắc trên tuyến (chỉ khi ở chế độ mô phỏng hoặc có tuyến)
    final pts = _activeRoute?.polyline ?? const <RoutePoint>[];
    if (_showAmbientCars && pts.length >= 2 && _cumLen.isNotEmpty) {
      for (final car in _ambientCars) {
        final pos = _samplePoint(
          pts,
          car.distM,
          laneOffsetM: car.dir < 0 ? 5.5 : 0,
        );
        markers.add(
          Marker(
            point: pos,
            width: 24,
            height: 24,
            child: Container(
              decoration: BoxDecoration(
                color: car.isJamCar ? const Color(0xFFFEF2F2) : Colors.white,
                shape: BoxShape.circle,
                border: Border.all(
                  color: car.isJamCar
                      ? const Color(0xFFEF4444)
                      : car.currentSpeedKmh <= 16
                          ? const Color(0xFFF59E0B)
                          : const Color(0xFF64748B),
                  width: 2,
                ),
              ),
              alignment: Alignment.center,
              child: Text(car.emoji, style: const TextStyle(fontSize: 12)),
            ),
          ),
        );
      }
    }

    // 4. Vị trí xe tải của chính tài xế này khi đang chạy
    if (isRunning && _currentTruckPos != null) {
      markers.add(
        Marker(
          point: _currentTruckPos!,
          width: 44,
          height: 44,
          child: Container(
            decoration: BoxDecoration(
              gradient: const LinearGradient(
                colors: [Color(0xFF00C4A7), Color(0xFF00796B)],
              ),
              shape: BoxShape.circle,
              border: Border.all(color: Colors.white, width: 3),
              boxShadow: const [
                BoxShadow(
                  color: Color(0x5500A88F),
                  blurRadius: 12,
                  spreadRadius: 3,
                ),
              ],
            ),
            alignment: Alignment.center,
            child: const Text('🚚', style: TextStyle(fontSize: 19)),
          ),
        ),
      );
    }

    return markers;
  }

  Widget _stopPin(String label, bool done) {
    return Container(
      decoration: BoxDecoration(
        color: done ? const Color(0xFF10B981) : const Color(0xFFB45309),
        shape: BoxShape.circle,
        border: Border.all(color: Colors.white, width: 2.5),
        boxShadow: const [BoxShadow(color: Color(0x44000000), blurRadius: 6)],
      ),
      alignment: Alignment.center,
      child: Text(
        label,
        style: const TextStyle(
          color: Colors.white,
          fontSize: 12,
          fontWeight: FontWeight.w800,
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    super.build(context);
    final me = widget.member;
    final isRunning = me?.isInTransit == true;
    final live = _liveUpdate;

    return Column(
      children: [
        // 1. BANNER LIVE ETA GỌN KIỂU XANH SM (KHÔNG có thanh tiến trình trong app — thanh tiến trình nằm ở thông báo Android!)
        _buildTopEtaBanner(me, isRunning, live),

        // 2. KHUNG BẢN ĐỒ OSM + LỚP LƯU LƯỢNG THẬT TOMTOM + ĐIỀU KHIỂN NỔI
        Expanded(
          child: Stack(
            children: [
              FlutterMap(
                mapController: _mapController,
                options: MapOptions(
                  initialCenter: LatLng(widget.depotLat, widget.depotLng),
                  initialZoom: 15,
                  minZoom: 5,
                  maxZoom: 19,
                  onTap: (_, latLng) {
                    if (_pinDestinationMode) {
                      setState(() => _pinDestinationMode = false);
                      _loadPreviewRoute(
                        destLat: double.parse(latLng.latitude.toStringAsFixed(6)),
                        destLng: double.parse(latLng.longitude.toStringAsFixed(6)),
                      );
                    }
                  },
                ),
                children: [
                  TileLayer(
                    urlTemplate: 'https://tile.openstreetmap.org/{z}/{x}/{y}.png',
                    userAgentPackageName: 'com.example.flutter_quanlychuyenxe',
                  ),
                  if (_tomtomTrafficAvailable && _showTomTomTraffic)
                    Opacity(
                      opacity: 0.82,
                      child: TileLayer(
                        urlTemplate:
                            '${ApiConfig.baseUrl}/api/map-proxy/tomtom/traffic/{z}/{x}/{y}.png?v=$_trafficTileVersion',
                        tileSize: 512,
                        zoomOffset: -1.0,
                        maxZoom: 20.0,
                      ),
                    ),
                  PolylineLayer(polylines: _buildOwnRoutePolylines()),
                  MarkerLayer(markers: _buildMarkers()),
                ],
              ),

              // Chỉ báo đang tải lộ trình
              if (_isBusy && _busyMessage != null)
                Positioned(
                  top: 12,
                  left: 16,
                  right: 16,
                  child: Center(
                    child: Container(
                      padding: const EdgeInsets.symmetric(
                        horizontal: 14,
                        vertical: 8,
                      ),
                      decoration: BoxDecoration(
                        color: const Color(0xE60F172A),
                        borderRadius: BorderRadius.circular(999),
                      ),
                      child: Row(
                        mainAxisSize: MainAxisSize.min,
                        children: [
                          const SizedBox(
                            width: 14,
                            height: 14,
                            child: CircularProgressIndicator(
                              strokeWidth: 2,
                              color: Color(0xFF2DD4BF),
                            ),
                          ),
                          const SizedBox(width: 8),
                          Flexible(
                            child: Text(
                              _busyMessage!,
                              style: const TextStyle(
                                color: Colors.white,
                                fontSize: 12,
                                fontWeight: FontWeight.w600,
                              ),
                            ),
                          ),
                        ],
                      ),
                    ),
                  ),
                ),

              // Hàng nút nhanh nổi góc trên bên phải bản đồ
              Positioned(
                top: 10,
                right: 10,
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.end,
                  children: [
                    _mapActionChip(
                      icon: Icons.my_location,
                      label: 'Vị trí tôi',
                      onTap: _useMyCurrentGpsAsDepot,
                    ),
                    const SizedBox(height: 6),
                    _mapActionChip(
                      icon: Icons.push_pin_outlined,
                      label: _pinDestinationMode ? 'Chạm điểm đến...' : 'Ghim điểm',
                      active: _pinDestinationMode,
                      onTap: () {
                        setState(() => _pinDestinationMode = !_pinDestinationMode);
                        if (_pinDestinationMode) {
                          _showSnack('Chạm 1 điểm trên bản đồ để ước tính tuyến đường!');
                        }
                      },
                    ),
                    const SizedBox(height: 6),
                    _mapActionChip(
                      icon: Icons.refresh,
                      label: 'Làm mới',
                      onTap: _refreshTrafficAndRoute,
                    ),
                    if (_tomtomTrafficAvailable) ...[
                      const SizedBox(height: 6),
                      _mapActionChip(
                        icon: Icons.traffic,
                        label: _showTomTomTraffic ? 'Kẹt xe: BẬT' : 'Kẹt xe: Tắt',
                        active: _showTomTomTraffic,
                        onTap: () =>
                            setState(() => _showTomTomTraffic = !_showTomTomTraffic),
                      ),
                    ],
                  ],
                ),
              ),

              // Thanh chọn chế độ chạy (GPS Thật 3G <-> Chạy tuyến 1x/10x/20x) nổi dưới đáy bản đồ
              Positioned(
                left: 10,
                right: 10,
                bottom: 10,
                child: _buildBottomControlsCard(isRunning),
              ),
            ],
          ),
        ),
      ],
    );
  }

  Widget _buildTopEtaBanner(
    FleetMemberSnapshot? me,
    bool isRunning,
    LiveTrackingUpdate? live,
  ) {
    String headline;
    String subLine;
    String? badgeText;
    Color badgeColor = const Color(0xFF10B981);

    if (isRunning && live != null) {
      final eta = formatVnHourMinute(live.broadcastEtaUtc);
      final dist = formatRemainingMeters(live.remainingDistanceMeters);
      headline = 'Đến lúc $eta • Còn ${live.estimatedRemainingMinutes}p • $dist';
      final speedNow = _useRealGpsMode ? _lastRealGpsSpeedKmh : live.rawSpeedKmh;
      subLine =
          'EMA: ${live.smoothedSpeedKmh.toStringAsFixed(1)} km/h (Thực: ${speedNow.toStringAsFixed(0)} km/h) • ${_useRealGpsMode ? "📡 GPS Thật 3G" : "⏱️ ${_speedMultiplier}x"}';
      if (live.trafficLevel == 'RED') {
        badgeText = 'Kẹt nặng';
        badgeColor = const Color(0xFFEF4444);
      } else if (live.trafficLevel == 'ORANGE') {
        badgeText = 'Hơi đông';
        badgeColor = const Color(0xFFF59E0B);
      } else {
        badgeText = 'Thông thoáng';
        badgeColor = const Color(0xFF10B981);
      }
    } else if (_previewRoute != null) {
      final pv = _previewRoute!;
      headline =
          'Ước tính: ~${pv.estimatedDurationMinutes}p • ${pv.distanceKm.toStringAsFixed(2)} km (Đến ${formatVnHourMinute(pv.estimatedArrivalUtc)})';
      subLine = 'Đích: ${pv.destinationLabel} • Chờ bấm Bắt đầu giao hàng';
    } else {
      final pending = me?.pendingOrderCount ?? 0;
      headline = pending > 0
          ? 'Có $pending đơn chờ giao (${me?.destinationBranchName ?? "Chi nhánh"})'
          : 'Đang chờ đơn hàng tại Kho';
      subLine = 'Bấm Ước tính tuyến hoặc Bắt đầu giao hàng để kích hoạt Live ETA';
    }

    return Container(
      width: double.infinity,
      padding: const EdgeInsets.fromLTRB(14, 10, 14, 10),
      decoration: const BoxDecoration(
        gradient: LinearGradient(
          colors: [Color(0xFF0B2434), Color(0xFF00695C)],
        ),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Expanded(
                child: Text(
                  headline,
                  style: const TextStyle(
                    color: Colors.white,
                    fontSize: 15,
                    fontWeight: FontWeight.w800,
                  ),
                ),
              ),
              if (badgeText != null)
                Container(
                  padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 3),
                  decoration: BoxDecoration(
                    color: badgeColor.withValues(alpha: 0.25),
                    borderRadius: BorderRadius.circular(999),
                    border: Border.all(color: badgeColor),
                  ),
                  child: Text(
                    badgeText,
                    style: const TextStyle(
                      color: Colors.white,
                      fontSize: 11,
                      fontWeight: FontWeight.w700,
                    ),
                  ),
                ),
            ],
          ),
          const SizedBox(height: 3),
          Text(
            subLine,
            style: const TextStyle(color: Colors.white70, fontSize: 12),
          ),
          if (isRunning &&
              live?.trafficAdvisoryMessage != null &&
              live!.trafficAdvisoryMessage!.isNotEmpty) ...[
            const SizedBox(height: 6),
            Container(
              padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 5),
              decoration: BoxDecoration(
                color: const Color(0x38F59E0B),
                borderRadius: BorderRadius.circular(8),
              ),
              child: Text(
                '⚠️ ${live.trafficAdvisoryMessage!}',
                style: const TextStyle(
                  color: Color(0xFFFEF3C7),
                  fontSize: 12,
                  fontWeight: FontWeight.w600,
                ),
              ),
            ),
          ],
          if (!isRunning && (me?.pendingOrderCount ?? 0) > 0) ...[
            const SizedBox(height: 8),
            Row(
              children: [
                OutlinedButton.icon(
                  onPressed: _isBusy ? null : () => _loadPreviewRoute(),
                  style: OutlinedButton.styleFrom(
                    foregroundColor: Colors.white,
                    side: const BorderSide(color: Colors.white54),
                    padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
                    minimumSize: Size.zero,
                  ),
                  icon: const Icon(Icons.route, size: 16),
                  label: const Text('Ước tính', style: TextStyle(fontSize: 12.5)),
                ),
                const SizedBox(width: 8),
                Expanded(
                  child: FilledButton.icon(
                    onPressed: _isBusy ? null : _startDeliveryFromDepot,
                    style: FilledButton.styleFrom(
                      backgroundColor: const Color(0xFF10B981),
                      foregroundColor: Colors.white,
                      padding: const EdgeInsets.symmetric(vertical: 8),
                      minimumSize: Size.zero,
                    ),
                    icon: const Icon(Icons.play_arrow_rounded, size: 18),
                    label: const Text(
                      'Bắt đầu giao hàng',
                      style: TextStyle(fontWeight: FontWeight.w800),
                    ),
                  ),
                ),
              ],
            ),
          ],
        ],
      ),
    );
  }

  Widget _buildBottomControlsCard(bool isRunning) {
    final tripId = widget.member?.activeTripId;

    return Container(
      padding: const EdgeInsets.all(10),
      decoration: BoxDecoration(
        color: Colors.white.withValues(alpha: 0.96),
        borderRadius: BorderRadius.circular(14),
        boxShadow: const [
          BoxShadow(color: Color(0x280F172A), blurRadius: 14, offset: Offset(0, 4)),
        ],
      ),
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          // Dòng 1: Công tắc chọn GPS Thật 3G (chạy xe máy ngoài đường) <-> Chạy tuyến 1x/10x/20x
          Row(
            children: [
              Expanded(
                child: SegmentedButton<bool>(
                  segments: const [
                    ButtonSegment<bool>(
                      value: true,
                      icon: Icon(Icons.gps_fixed, size: 16),
                      label: Text('GPS Thật 3G', style: TextStyle(fontSize: 12)),
                    ),
                    ButtonSegment<bool>(
                      value: false,
                      icon: Icon(Icons.speed, size: 16),
                      label: Text('Chạy tuyến', style: TextStyle(fontSize: 12)),
                    ),
                  ],
                  selected: {_useRealGpsMode},
                  onSelectionChanged: (sel) async {
                    final realGps = sel.first;
                    setState(() => _useRealGpsMode = realGps);
                    if (isRunning && tripId != null) {
                      if (realGps) {
                        await _startRealGpsTracking(tripId);
                      } else {
                        _startRouteSimulation(tripId);
                      }
                    }
                  },
                  style: const ButtonStyle(
                    visualDensity: VisualDensity.compact,
                    tapTargetSize: MaterialTapTargetSize.shrinkWrap,
                  ),
                ),
              ),
              if (isRunning) ...[
                const SizedBox(width: 6),
                IconButton.filledTonal(
                  onPressed: _resetToDepot,
                  tooltip: 'Đưa xe về Kho',
                  icon: const Icon(Icons.restart_alt, size: 20),
                ),
              ],
            ],
          ),

          // Dòng 2: Điều khiển tốc độ & tình huống khi đang chạy tuyến (1x mặc định / 10x / 20x)
          if (isRunning && !_useRealGpsMode) ...[
            const SizedBox(height: 8),
            Wrap(
              spacing: 6,
              runSpacing: 6,
              alignment: WrapAlignment.spaceBetween,
              crossAxisAlignment: WrapCrossAlignment.center,
              children: [
                for (final m in [1, 10, 20])
                  ChoiceChip(
                    label: Text('${m}x', style: const TextStyle(fontSize: 12, fontWeight: FontWeight.w700)),
                    selected: _speedMultiplier == m,
                    onSelected: (_) => setState(() => _speedMultiplier = m),
                    visualDensity: VisualDensity.compact,
                  ),
                FilledButton.tonalIcon(
                  onPressed: () {
                    setState(() => _isPaused = !_isPaused);
                    _lastSimWallTime = DateTime.now();
                    if (_simTimer == null && tripId != null) {
                      _startRouteSimulation(tripId);
                    }
                  },
                  style: FilledButton.styleFrom(
                    padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
                    minimumSize: Size.zero,
                    visualDensity: VisualDensity.compact,
                  ),
                  icon: Icon(_isPaused ? Icons.play_arrow : Icons.pause, size: 16),
                  label: Text(_isPaused ? 'Tiếp tục' : 'Tạm dừng', style: const TextStyle(fontSize: 12)),
                ),
                ActionChip(
                  avatar: Icon(
                    Icons.directions_car,
                    size: 15,
                    color: _showAmbientCars ? const Color(0xFF00796B) : Colors.grey,
                  ),
                  label: const Text('Xe lưu thông', style: TextStyle(fontSize: 11.5)),
                  onPressed: () {
                    setState(() => _showAmbientCars = !_showAmbientCars);
                    _rebuildAmbientCars();
                  },
                  visualDensity: VisualDensity.compact,
                ),
                ActionChip(
                  avatar: Icon(
                    Icons.warning_amber_rounded,
                    size: 15,
                    color: _isJamAhead ? const Color(0xFFDC2626) : const Color(0xFFB45309),
                  ),
                  label: Text(
                    _isJamAhead ? 'Đang ùn tắc' : 'Ùn tắc',
                    style: const TextStyle(fontSize: 11.5),
                  ),
                  onPressed: _toggleJamAhead,
                  visualDensity: VisualDensity.compact,
                ),
              ],
            ),
          ],
        ],
      ),
    );
  }

  Widget _mapActionChip({
    required IconData icon,
    required String label,
    required VoidCallback onTap,
    bool active = false,
  }) {
    return Material(
      color: active ? const Color(0xFF00A88F) : Colors.white.withValues(alpha: 0.95),
      elevation: 3,
      borderRadius: BorderRadius.circular(10),
      child: InkWell(
        onTap: onTap,
        borderRadius: BorderRadius.circular(10),
        child: Padding(
          padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 7),
          child: Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              Icon(
                icon,
                size: 15,
                color: active ? Colors.white : const Color(0xFF0F172A),
              ),
              const SizedBox(width: 5),
              Text(
                label,
                style: TextStyle(
                  fontSize: 12,
                  fontWeight: FontWeight.w700,
                  color: active ? Colors.white : const Color(0xFF0F172A),
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}
