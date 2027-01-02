import 'dart:async';
import 'dart:convert';
import 'package:flutter/foundation.dart';
import 'package:flutter/gestures.dart';
import 'package:flutter/services.dart' show rootBundle;
import 'package:flutter_map/flutter_map.dart';
import 'package:latlong2/latlong.dart';
import 'package:material_ui/material_ui.dart';
import 'package:webview_flutter/webview_flutter.dart';
import '../config/api_config.dart';
import '../models/fleet_models.dart';

/// Danh sách 6 kiểu bản đồ đồng bộ 100% với trang Web Quản lý kho.
class MobileMapStyleItem {
  const MobileMapStyleItem({
    required this.id,
    required this.label,
    required this.subtitle,
  });

  final String id;
  final String label;
  final String subtitle;
}

const List<MobileMapStyleItem> kMobileMapStyles = [
  MobileMapStyleItem(
    id: 'osm_liberty',
    label: '🎨 OSM Hiện đại',
    subtitle: 'Giống hệt Web (Vector sắc nét + tên đường VN)',
  ),
  MobileMapStyleItem(
    id: 'osm_full_poi',
    label: '🇻🇳 OSM Chi tiết VN',
    subtitle: 'Đầy đủ siêu thị, bệnh viện, trường học, hẻm nhỏ',
  ),
  MobileMapStyleItem(
    id: 'osm_positron',
    label: '✨ OSM Tối giản',
    subtitle: 'Nền sáng gọn nhẹ, làm nổi bật vệt kẹt xe',
  ),
  MobileMapStyleItem(
    id: 'osm_bright',
    label: '☀️ OSM Sắc nét',
    subtitle: 'Tương phản cao, dễ nhìn ngoài trời nắng',
  ),
  MobileMapStyleItem(
    id: 'osm_dark',
    label: '🌙 OSM Ban đêm',
    subtitle: 'Nền tối dịu mắt khi giao hàng buổi tối',
  ),
  MobileMapStyleItem(
    id: 'esri',
    label: '🗺️ Esri Đường phố',
    subtitle: 'Bản đồ đường phố quốc tế tải siêu nhanh',
  ),
];

class MapStopPinData {
  const MapStopPinData({
    required this.lat,
    required this.lng,
    required this.label,
    required this.done,
    this.title,
    this.address,
  });

  final double lat;
  final double lng;
  final String label;
  final bool done;
  final String? title;
  final String? address;

  Map<String, dynamic> toJson() => {
        'lat': lat,
        'lng': lng,
        'label': label,
        'done': done,
        'title': ?title,
        'address': ?address,
      };
}

class MapAmbientCarData {
  const MapAmbientCarData({
    required this.lat,
    required this.lng,
    required this.emoji,
    required this.isJam,
    required this.isSlow,
  });

  final double lat;
  final double lng;
  final String emoji;
  final bool isJam;
  final bool isSlow;

  Map<String, dynamic> toJson() => {
        'lat': lat,
        'lng': lng,
        'emoji': emoji,
        'jam': isJam,
        'slow': isSlow,
      };
}

class OsmLiveMapController {
  _OsmLiveMapViewState? _state;

  void _attach(_OsmLiveMapViewState state) => _state = state;

  void _detach(_OsmLiveMapViewState state) {
    if (_state == state) _state = null;
  }

  void moveTo(double lat, double lng, {double zoom = 15.5}) {
    _state?._moveTo(lat, lng, zoom);
  }

  void fitRoute() {
    _state?._fitRoute();
  }

  void reload() {
    _state?._reloadWebMap();
  }
}

/// Bản đồ Live ETA độc lập nằm hoàn toàn trong Flutter FE (tài nguyên assets/mobile_map.html).
/// Chỉ gọi đúng REST API /api/map-proxy/* từ Backend MVC để lấy dữ liệu lưu lượng TomTom & OSM.
class OsmLiveMapView extends StatefulWidget {
  const OsmLiveMapView({
    super.key,
    required this.controller,
    required this.isVisible,
    required this.depotLat,
    required this.depotLng,
    required this.depotLabel,
    required this.mapStyleId,
    required this.showTomTomTraffic,
    required this.trafficTileVersion,
    required this.pinDestinationMode,
    required this.followTruck,
    required this.activeRoute,
    required this.routeKey,
    required this.stops,
    required this.truckPos,
    required this.ambientCars,
    required this.onMapTap,
    this.onFollowTruckChanged,
  });

  final OsmLiveMapController controller;
  final bool isVisible;
  final double depotLat;
  final double depotLng;
  final String depotLabel;
  final String mapStyleId;
  final bool showTomTomTraffic;
  final int trafficTileVersion;
  final bool pinDestinationMode;
  final bool followTruck;
  final ComputedRoute? activeRoute;
  final String routeKey;
  final List<MapStopPinData> stops;
  final LatLng? truckPos;
  final List<MapAmbientCarData> ambientCars;
  final void Function(LatLng pos) onMapTap;
  final void Function(bool follow)? onFollowTruckChanged;

  @override
  State<OsmLiveMapView> createState() => _OsmLiveMapViewState();
}

class _OsmLiveMapViewState extends State<OsmLiveMapView> {
  final MapController _fallbackMapController = MapController();
  WebViewController? _webController;

  bool _webReady = false;
  bool _webViewFailed = false;
  Timer? _webReadyWatchdog;
  String _lastSyncedRouteKey = '';
  bool _pendingFitRoute = false;
  ({double lat, double lng, double zoom})? _pendingMoveTo;

  bool get _supportsMobileWebView =>
      !kIsWeb &&
      (defaultTargetPlatform == TargetPlatform.android ||
          defaultTargetPlatform == TargetPlatform.iOS);

  bool get _useWebView => _supportsMobileWebView && !_webViewFailed;

  @override
  void initState() {
    super.initState();
    widget.controller._attach(this);
    // Chỉ khởi tạo WebView khi Tab Bản đồ thực sự hiển thị để tránh lỗi canvas WebGL 0x0 trong IndexedStack!
    if (_useWebView && widget.isVisible) {
      _initWebView();
    }
  }

  @override
  void dispose() {
    _webReadyWatchdog?.cancel();
    widget.controller._detach(this);
    super.dispose();
  }

  void _initWebView() {
    if (_webController != null) return;
    final controller = WebViewController()
      ..setJavaScriptMode(JavaScriptMode.unrestricted)
      ..setBackgroundColor(const Color(0xFFE5ECEA))
      ..addJavaScriptChannel(
        'CafeFleetBridge',
        onMessageReceived: _handleJsBridgeMessage,
      )
      ..setNavigationDelegate(
        NavigationDelegate(
          onWebResourceError: (WebResourceError err) {
            if (err.isForMainFrame == true && mounted) {
              _webReadyWatchdog?.cancel();
              setState(() => _webViewFailed = true);
            }
          },
          onHttpError: (HttpResponseError err) {
            final status = err.response?.statusCode ?? 0;
            final reqUrl = err.request?.uri.toString() ?? '';
            if (status >= 400 && reqUrl.contains('mobile-map.html') && mounted) {
              _webReadyWatchdog?.cancel();
              setState(() => _webViewFailed = true);
            }
          },
        ),
      );

    _webController = controller;
    _loadLocalMapAsset();
  }

  Future<void> _loadLocalMapAsset() async {
    final ctrl = _webController;
    if (ctrl == null) return;
    _webReadyWatchdog?.cancel();
    if (mounted) {
      setState(() => _webReady = false);
    }
    _lastSyncedRouteKey = '';

    try {
      final template = await rootBundle.loadString('assets/mobile_map.html');
      if (!mounted || _webController != ctrl) return;

      final initPayload = jsonEncode({
        'apiBaseUrl': ApiConfig.baseUrl,
        'lat': widget.depotLat,
        'lng': widget.depotLng,
        'zoom': 15,
        'style': widget.mapStyleId,
      });

      final html = template.replaceFirst(
        '/*__CAFEFLEET_INIT_SCRIPT__*/',
        'window.__CAFEFLEET_INIT__ = $initPayload;',
      );

      // Dùng baseUrl là origin của Backend API để WebGL/Worker hoạt động chuẩn và gọi /api/map-proxy/* không bị lỗi CORS
      await ctrl.loadHtmlString(html, baseUrl: '${ApiConfig.baseUrl}/');

      // Nếu sau 10 giây WebView vẫn chưa phản hồi ready, tự chuyển dự phòng bản đồ native ngay
      _webReadyWatchdog = Timer(const Duration(seconds: 10), () {
        if (mounted && !_webReady && !_webViewFailed) {
          setState(() => _webViewFailed = true);
        }
      });
    } catch (_) {
      if (mounted) setState(() => _webViewFailed = true);
    }
  }

  void _triggerWebResize() {
    final ctrl = _webController;
    if (ctrl == null || !_webReady) return;
    for (final delayMs in const [60, 280]) {
      Future<void>.delayed(Duration(milliseconds: delayMs), () {
        if (!mounted || !_webReady) return;
        ctrl.runJavaScript(
          'window.CafeFleetMobileMap && window.CafeFleetMobileMap.resize();',
        );
      });
    }
  }

  void _reloadWebMap() {
    if (_supportsMobileWebView) {
      if (_webViewFailed) {
        setState(() => _webViewFailed = false);
        _initWebView();
      } else {
        _loadLocalMapAsset();
      }
    }
  }

  void _handleJsBridgeMessage(JavaScriptMessage msg) {
    try {
      final decoded = jsonDecode(msg.message);
      if (decoded is! Map<String, dynamic>) return;
      final type = decoded['type']?.toString();
      if (type == 'ready') {
        _webReadyWatchdog?.cancel();
        if (mounted) setState(() => _webReady = true);
        _pushFullStateToWeb();
        _triggerWebResize();
        if (_pendingMoveTo != null) {
          final m = _pendingMoveTo!;
          _pendingMoveTo = null;
          _moveTo(m.lat, m.lng, m.zoom);
        }
        if (_pendingFitRoute) {
          _pendingFitRoute = false;
          _fitRoute();
        }
      } else if (type == 'tap') {
        final lat = (decoded['lat'] as num?)?.toDouble();
        final lng = (decoded['lng'] as num?)?.toDouble();
        if (lat != null && lng != null) {
          widget.onMapTap(LatLng(lat, lng));
        }
      } else if (type == 'follow_changed') {
        widget.onFollowTruckChanged?.call(decoded['value'] == true);
      } else if (type == 'fatal_error') {
        if (mounted) setState(() => _webViewFailed = true);
      }
    } catch (_) {
      // ignore malformed bridge message
    }
  }

  bool _stopsChanged(List<MapStopPinData> a, List<MapStopPinData> b) {
    if (a.length != b.length) return true;
    for (var i = 0; i < a.length; i++) {
      if (a[i].lat != b[i].lat ||
          a[i].lng != b[i].lng ||
          a[i].done != b[i].done ||
          a[i].label != b[i].label ||
          a[i].title != b[i].title) {
        return true;
      }
    }
    return false;
  }

  @override
  void didUpdateWidget(covariant OsmLiveMapView oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (!_useWebView) return;

    // Lần đầu tiên người dùng mở Tab Bản đồ -> khởi tạo WebView lúc khung đã có kích thước thật 100%
    if (widget.isVisible && _webController == null) {
      _initWebView();
      return;
    }

    if (!_webReady) return;

    if (widget.isVisible && !oldWidget.isVisible) {
      _triggerWebResize();
    }

    final needsFullSync = oldWidget.mapStyleId != widget.mapStyleId ||
        oldWidget.showTomTomTraffic != widget.showTomTomTraffic ||
        oldWidget.trafficTileVersion != widget.trafficTileVersion ||
        oldWidget.pinDestinationMode != widget.pinDestinationMode ||
        oldWidget.followTruck != widget.followTruck ||
        oldWidget.depotLat != widget.depotLat ||
        oldWidget.depotLng != widget.depotLng ||
        oldWidget.depotLabel != widget.depotLabel ||
        oldWidget.routeKey != widget.routeKey ||
        _stopsChanged(oldWidget.stops, widget.stops);

    if (needsFullSync) {
      _pushFullStateToWeb();
    } else {
      _pushDynamicToWeb();
    }
  }

  void _pushFullStateToWeb() {
    final ctrl = _webController;
    if (ctrl == null || !_webReady) return;

    final routeChanged = widget.routeKey != _lastSyncedRouteKey;
    _lastSyncedRouteKey = widget.routeKey;

    Map<String, dynamic>? routePayload;
    if (routeChanged &&
        widget.activeRoute != null &&
        widget.activeRoute!.polyline.length >= 2) {
      final r = widget.activeRoute!;
      routePayload = {
        'points': r.polyline.map((p) => [p.lat, p.lng]).toList(),
        'segments': r.trafficSegments
            .map(
              (s) => {
                'from': s.fromIndex,
                'to': s.toIndex,
                'level': s.trafficLevel,
              },
            )
            .toList(),
      };
    }

    final payload = <String, dynamic>{
      'mapStyle': widget.mapStyleId,
      'showTraffic': widget.showTomTomTraffic,
      'trafficVersion': widget.trafficTileVersion,
      'pinMode': widget.pinDestinationMode,
      'followTruck': widget.followTruck,
      'depotLat': widget.depotLat,
      'depotLng': widget.depotLng,
      'depotLabel': widget.depotLabel,
      'routeKey': widget.routeKey,
      'route': ?routePayload,
      'stops': widget.stops.map((s) => s.toJson()).toList(),
      'truck': widget.truckPos != null
          ? {'lat': widget.truckPos!.latitude, 'lng': widget.truckPos!.longitude}
          : null,
      'cars': widget.ambientCars.map((c) => c.toJson()).toList(),
    };

    ctrl.runJavaScript(
      'window.CafeFleetMobileMap && window.CafeFleetMobileMap.syncState(${jsonEncode(payload)});',
    );
  }

  void _pushDynamicToWeb() {
    final ctrl = _webController;
    if (ctrl == null || !_webReady) return;

    final payload = <String, dynamic>{
      'followTruck': widget.followTruck,
      'truck': widget.truckPos != null
          ? {'lat': widget.truckPos!.latitude, 'lng': widget.truckPos!.longitude}
          : null,
      'cars': widget.ambientCars.map((c) => c.toJson()).toList(),
    };

    ctrl.runJavaScript(
      'window.CafeFleetMobileMap && window.CafeFleetMobileMap.updateDynamic(${jsonEncode(payload)});',
    );
  }

  void _moveTo(double lat, double lng, double zoom) {
    if (_useWebView) {
      if (!_webReady || _webController == null) {
        _pendingMoveTo = (lat: lat, lng: lng, zoom: zoom);
        return;
      }
      _webController!.runJavaScript(
        'window.CafeFleetMobileMap && window.CafeFleetMobileMap.moveTo($lat, $lng, $zoom);',
      );
    } else {
      _fallbackMapController.move(LatLng(lat, lng), zoom);
    }
  }

  void _fitRoute() {
    if (_useWebView) {
      if (!_webReady || _webController == null) {
        _pendingFitRoute = true;
        return;
      }
      _webController!.runJavaScript(
        'window.CafeFleetMobileMap && window.CafeFleetMobileMap.fitRoute();',
      );
    } else {
      final pts = widget.activeRoute?.polyline ?? const <RoutePoint>[];
      if (pts.length < 2) return;
      final bounds = LatLngBounds.fromPoints(
        pts.map((p) => LatLng(p.lat, p.lng)).toList(),
      );
      _fallbackMapController.fitCamera(
        CameraFit.bounds(bounds: bounds, padding: const EdgeInsets.all(48)),
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    if (_useWebView) {
      if (_webController == null) {
        return const ColoredBox(color: Color(0xFFE5ECEA));
      }
      return Stack(
        fit: StackFit.expand,
        children: [
          WebViewWidget(
            controller: _webController!,
            gestureRecognizers: const <Factory<OneSequenceGestureRecognizer>>{
              Factory<OneSequenceGestureRecognizer>(EagerGestureRecognizer.new),
            },
          ),
          if (!_webReady)
            Center(
              child: Container(
                padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 10),
                decoration: BoxDecoration(
                  color: const Color(0xE60F172A),
                  borderRadius: BorderRadius.circular(999),
                ),
                child: const Row(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    SizedBox(
                      width: 15,
                      height: 15,
                      child: CircularProgressIndicator(
                        strokeWidth: 2,
                        color: Color(0xFF2DD4BF),
                      ),
                    ),
                    SizedBox(width: 8),
                    Text(
                      'Đang tải bản đồ OSM Hiện đại...',
                      style: TextStyle(
                        color: Colors.white,
                        fontSize: 12.5,
                        fontWeight: FontWeight.w600,
                      ),
                    ),
                  ],
                ),
              ),
            ),
        ],
      );
    }

    return _buildFallbackFlutterMap();
  }

  /// Bản đồ dự phòng dùng trực tiếp Proxy OSM / Esri của Backend MVC (không bao giờ bị OSM chặn 403).
  Widget _buildFallbackFlutterMap() {
    final baseTileUrl = widget.mapStyleId == 'esri'
        ? 'https://server.arcgisonline.com/ArcGIS/rest/services/World_Street_Map/MapServer/tile/{z}/{y}/{x}'
        : '${ApiConfig.baseUrl}/api/map-proxy/osm/standard/{z}/{x}/{y}.png';

    return FlutterMap(
      mapController: _fallbackMapController,
      options: MapOptions(
        initialCenter: LatLng(widget.depotLat, widget.depotLng),
        initialZoom: 15,
        minZoom: 5,
        maxZoom: 19,
        onTap: (_, latLng) {
          if (widget.pinDestinationMode) {
            widget.onMapTap(latLng);
          }
        },
      ),
      children: [
        TileLayer(
          urlTemplate: baseTileUrl,
          fallbackUrl:
              'https://server.arcgisonline.com/ArcGIS/rest/services/World_Street_Map/MapServer/tile/{z}/{y}/{x}',
          userAgentPackageName: 'vn.cafefleet.mobile',
        ),
        if (widget.showTomTomTraffic)
          Opacity(
            opacity: 0.85,
            child: TileLayer(
              urlTemplate:
                  '${ApiConfig.baseUrl}/api/map-proxy/tomtom/traffic/{z}/{x}/{y}.png?v=${widget.trafficTileVersion}',
              tileSize: 512,
              zoomOffset: -1.0,
              maxZoom: 20.0,
              userAgentPackageName: 'vn.cafefleet.mobile',
            ),
          ),
        PolylineLayer(polylines: _buildFallbackPolylines()),
        MarkerLayer(markers: _buildFallbackMarkers()),
      ],
    );
  }

  List<Polyline> _buildFallbackPolylines() {
    final route = widget.activeRoute;
    if (route == null || route.polyline.length < 2) return const [];

    final pts = route.polyline;
    final polylines = <Polyline>[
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

  List<Marker> _buildFallbackMarkers() {
    final markers = <Marker>[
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
    ];

    for (final st in widget.stops) {
      markers.add(
        Marker(
          point: LatLng(st.lat, st.lng),
          width: 32,
          height: 32,
          child: Container(
            decoration: BoxDecoration(
              color: st.done ? const Color(0xFF10B981) : const Color(0xFFB45309),
              shape: BoxShape.circle,
              border: Border.all(color: Colors.white, width: 2.5),
              boxShadow: const [BoxShadow(color: Color(0x44000000), blurRadius: 6)],
            ),
            alignment: Alignment.center,
            child: Text(
              st.label,
              style: const TextStyle(
                color: Colors.white,
                fontSize: 12,
                fontWeight: FontWeight.w800,
              ),
            ),
          ),
        ),
      );
    }

    for (final car in widget.ambientCars) {
      markers.add(
        Marker(
          point: LatLng(car.lat, car.lng),
          width: 24,
          height: 24,
          child: Container(
            decoration: BoxDecoration(
              color: car.isJam ? const Color(0xFFFEF2F2) : Colors.white,
              shape: BoxShape.circle,
              border: Border.all(
                color: car.isJam
                    ? const Color(0xFFEF4444)
                    : car.isSlow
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

    if (widget.truckPos != null) {
      markers.add(
        Marker(
          point: widget.truckPos!,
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
}
