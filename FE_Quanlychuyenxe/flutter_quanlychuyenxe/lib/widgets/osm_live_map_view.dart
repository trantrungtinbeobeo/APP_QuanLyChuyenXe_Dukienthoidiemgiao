import 'dart:async';
import 'package:flutter_map/flutter_map.dart';
import 'package:flutter_map_vector_tiles/flutter_map_vector_tiles.dart' as vt;
import 'package:http/http.dart' as http;
import 'package:latlong2/latlong.dart';
import 'package:material_ui/material_ui.dart';
import '../config/api_config.dart';
import '../models/fleet_models.dart';

/// Danh sách 6 kiểu bản đồ đồng bộ 100% với trang Web Quản lý kho.
class MobileMapStyleItem {
  const MobileMapStyleItem({
    required this.id,
    required this.label,
    required this.subtitle,
    this.vectorStyleUrl,
    this.isDark = false,
  });

  final String id;
  final String label;
  final String subtitle;
  final String? vectorStyleUrl;
  final bool isDark;

  bool get isVector => vectorStyleUrl != null;
}

const List<MobileMapStyleItem> kMobileMapStyles = [
  MobileMapStyleItem(
    id: 'osm_liberty',
    label: '🎨 OSM Hiện đại',
    subtitle: 'Vector OpenFreeMap sắc nét y chang Web + tên đường VN',
    vectorStyleUrl: 'https://tiles.openfreemap.org/styles/liberty',
  ),
  MobileMapStyleItem(
    id: 'osm_full_poi',
    label: '🇻🇳 OSM Chi tiết VN',
    subtitle: 'Đầy đủ siêu thị, bệnh viện, trường học, hẻm nhỏ',
  ),
  MobileMapStyleItem(
    id: 'osm_positron',
    label: '✨ OSM Tối giản',
    subtitle: 'Nền Vector sáng gọn nhẹ, làm nổi bật vệt kẹt xe',
    vectorStyleUrl: 'https://tiles.openfreemap.org/styles/positron',
  ),
  MobileMapStyleItem(
    id: 'osm_bright',
    label: '☀️ OSM Sắc nét',
    subtitle: 'Nền Vector tương phản cao, dễ nhìn ngoài trời nắng',
    vectorStyleUrl: 'https://tiles.openfreemap.org/styles/bright',
  ),
  MobileMapStyleItem(
    id: 'osm_dark',
    label: '🌙 OSM Ban đêm',
    subtitle: 'Nền Vector tối dịu mắt khi giao hàng buổi tối',
    vectorStyleUrl: 'https://tiles.openfreemap.org/styles/dark',
    isDark: true,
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
    _state?._reloadCurrentVectorStyle();
  }
}

/// Bản đồ Live ETA 100% Native Flutter (flutter_map 8 + flutter_map_vector_tiles):
/// - Dựng trực tiếp bản đồ Vector OpenFreeMap (Liberty / Positron / Bright / Dark) trên GPU Impeller của Flutter
///   (giống hệt giao diện trên Web, KHÔNG dùng WebView nên tuyệt đối không bị lỗi màn hình xám WebGL trên điện thoại Android!).
/// - Phủ trực tiếp lớp Lưu lượng giao thông thật TomTom API (/api/map-proxy/tomtom/traffic/...) từ Backend MVC.
/// - Có sẵn nền dự phòng tức thì qua Proxy OSM của Backend MVC & Esri nên không bao giờ trơ nền trắng/xám.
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
  final MapController _mapController = MapController();

  // Dùng 1 http.Client do chính State này quản lý vòng đời (CHỈ đóng trong dispose() của map).
  // Lý do cực quan trọng: flutter_map 8.4 tự gọi tileProvider.dispose() mỗi khi 1 TileLayer bị unmount
  // (VD khi VectorTileLayer nạp xong thay thế lớp Raster dự phòng, hoặc khi bấm Làm mới đổi version).
  // Nếu không truyền httpClient từ ngoài, TileLayer.dispose() sẽ đóng mất HTTP client khiến toàn bộ
  // lớp phủ giao thông xanh/vàng/đỏ của TomTom bị "Client is already closed" và biến mất hoàn toàn!
  late final http.Client _tileHttpClient = http.Client();
  late final TileProvider _rasterTileProvider = NetworkTileProvider(
    httpClient: _tileHttpClient,
    silenceExceptions: true,
    abortObsoleteRequests: false,
  );
  late final TileProvider _trafficTileProvider = NetworkTileProvider(
    httpClient: _tileHttpClient,
    silenceExceptions: true,
    abortObsoleteRequests: false,
  );

  // Cache các Vector Style đã tải theo styleId để đổi nền bản đồ tức thì 0ms
  final Map<String, vt.Style> _loadedVectorStyles = {};
  final Set<String> _loadingStyleIds = {};
  final Set<String> _failedStyleIds = {};

  bool _hasBeenVisible = false;
  bool _mapReady = false;
  bool _pendingFitRoute = false;
  ({double lat, double lng, double zoom})? _pendingMoveTo;

  MobileMapStyleItem get _currentStyleItem {
    for (final s in kMobileMapStyles) {
      if (s.id == widget.mapStyleId) return s;
    }
    return kMobileMapStyles.first;
  }

  @override
  void initState() {
    super.initState();
    widget.controller._attach(this);
    // Nạp sẵn Vector style trong nền ngay khi vào màn hình Tài xế để lúc bấm sang Tab Bản đồ hiện tức thì 0ms!
    _ensureVectorStyleLoaded(_currentStyleItem);
    if (widget.isVisible) {
      _hasBeenVisible = true;
    }
  }

  @override
  void didUpdateWidget(covariant OsmLiveMapView oldWidget) {
    super.didUpdateWidget(oldWidget);

    if (widget.isVisible && !_hasBeenVisible) {
      _hasBeenVisible = true;
      _ensureVectorStyleLoaded(_currentStyleItem);
    }

    if (_hasBeenVisible && oldWidget.mapStyleId != widget.mapStyleId) {
      _ensureVectorStyleLoaded(_currentStyleItem);
    }

    // Nếu đang bật chế độ "Theo xe", tự động bám mượt theo tọa độ xe tải mới
    if (widget.followTruck &&
        widget.truckPos != null &&
        widget.truckPos != oldWidget.truckPos &&
        _mapReady) {
      final z = _mapController.camera.zoom < 15.0 ? 16.0 : _mapController.camera.zoom;
      _mapController.move(widget.truckPos!, z);
    }
  }

  @override
  void dispose() {
    widget.controller._detach(this);
    _rasterTileProvider.dispose();
    _trafficTileProvider.dispose();
    _tileHttpClient.close();
    for (final style in _loadedVectorStyles.values) {
      style.dispose();
    }
    _loadedVectorStyles.clear();
    super.dispose();
  }

  Future<void> _ensureVectorStyleLoaded(
    MobileMapStyleItem item, {
    bool force = false,
  }) async {
    final uri = item.vectorStyleUrl;
    if (uri == null) return;

    if (!force &&
        (_loadedVectorStyles.containsKey(item.id) ||
            _loadingStyleIds.contains(item.id))) {
      return;
    }

    _loadingStyleIds.add(item.id);
    _failedStyleIds.remove(item.id);
    if (mounted) setState(() {});

    try {
      final style = await vt.StyleReader(
        uri: uri,
        language: 'vi',
        cache: true,
        refreshAfter: const Duration(hours: 24),
      ).read().timeout(const Duration(seconds: 12));

      if (!mounted) {
        style.dispose();
        return;
      }

      final previous = _loadedVectorStyles[item.id];
      _loadedVectorStyles[item.id] = style;
      previous?.dispose();
    } catch (_) {
      _failedStyleIds.add(item.id);
    } finally {
      _loadingStyleIds.remove(item.id);
      if (mounted) setState(() {});
    }
  }

  void _reloadCurrentVectorStyle() {
    final item = _currentStyleItem;
    if (item.isVector) {
      _ensureVectorStyleLoaded(item, force: true);
    }
  }

  void _moveTo(double lat, double lng, double zoom) {
    if (!_mapReady) {
      _pendingMoveTo = (lat: lat, lng: lng, zoom: zoom);
      return;
    }
    _mapController.move(LatLng(lat, lng), zoom);
  }

  void _fitRoute() {
    final pts = widget.activeRoute?.polyline ?? const <RoutePoint>[];
    if (pts.length < 2) return;
    if (!_mapReady) {
      _pendingFitRoute = true;
      return;
    }
    final bounds = LatLngBounds.fromPoints(
      pts.map((p) => LatLng(p.lat, p.lng)).toList(),
    );
    _mapController.fitCamera(
      CameraFit.bounds(
        bounds: bounds,
        padding: const EdgeInsets.fromLTRB(44, 72, 44, 165),
        maxZoom: 16.5,
      ),
    );
  }

  void _showPinInfo(String title, String? subtitle) {
    if (!mounted) return;
    ScaffoldMessenger.of(context)
      ..hideCurrentSnackBar()
      ..showSnackBar(
        SnackBar(
          content: Text(
            subtitle != null && subtitle.isNotEmpty ? '$title\n$subtitle' : title,
            style: const TextStyle(fontWeight: FontWeight.w600),
          ),
          backgroundColor: const Color(0xFF0F172A),
          duration: const Duration(seconds: 3),
        ),
      );
  }

  @override
  Widget build(BuildContext context) {
    final styleItem = _currentStyleItem;
    if (!_hasBeenVisible) {
      return ColoredBox(
        color: styleItem.isDark
            ? const Color(0xFF0F172A)
            : const Color(0xFFE5ECEA),
      );
    }

    final loadedVector =
        styleItem.isVector ? _loadedVectorStyles[styleItem.id] : null;
    final isLoadingVector =
        styleItem.isVector && _loadingStyleIds.contains(styleItem.id);

    // Nền dự phòng tức thì (OSM Proxy Backend MVC + fallback Esri từng tile)
    final fallbackRasterUrl = styleItem.id == 'esri'
        ? 'https://server.arcgisonline.com/ArcGIS/rest/services/World_Street_Map/MapServer/tile/{z}/{y}/{x}'
        : '${ApiConfig.baseUrl}/api/map-proxy/osm/standard/{z}/{x}/{y}.png';

    return Stack(
      fit: StackFit.expand,
      children: [
        FlutterMap(
          mapController: _mapController,
          options: MapOptions(
            initialCenter: LatLng(widget.depotLat, widget.depotLng),
            initialZoom: 15,
            minZoom: 5,
            maxZoom: 20,
            backgroundColor: styleItem.isDark
                ? const Color(0xFF0F172A)
                : const Color(0xFFE5ECEA),
            onMapReady: () {
              _mapReady = true;
              if (_pendingMoveTo != null) {
                final m = _pendingMoveTo!;
                _pendingMoveTo = null;
                _mapController.move(LatLng(m.lat, m.lng), m.zoom);
              }
              if (_pendingFitRoute) {
                _pendingFitRoute = false;
                _fitRoute();
              }
            },
            onPositionChanged: (_, hasGesture) {
              if (hasGesture && widget.followTruck) {
                widget.onFollowTruckChanged?.call(false);
              }
            },
            onTap: (_, latLng) {
              if (widget.pinDestinationMode) {
                widget.onMapTap(latLng);
              }
            },
          ),
          children: [
            // 1. LỚP NỀN BẢN ĐỒ: Ưu tiên Vector OpenFreeMap native GPU y chang Web; tự dự phòng Raster Proxy OSM/Esri
            if (loadedVector != null)
              vt.VectorTileLayer(
                key: ValueKey<String>('vt_${styleItem.id}'),
                theme: loadedVector.theme,
                tileProviders: loadedVector.providers,
                rasterSources: loadedVector.rasterSources,
                sprites: loadedVector.sprites,
                glyphs: loadedVector.glyphs,
                concurrency: 4,
                tileFadeDuration: const Duration(milliseconds: 100),
                labelFadeDuration: const Duration(milliseconds: 100),
                diskCacheMaximumSizeInBytes: 40 * 1024 * 1024,
              )
            else
              TileLayer(
                key: ValueKey<String>('raster_${styleItem.id}'),
                urlTemplate: fallbackRasterUrl,
                fallbackUrl:
                    'https://server.arcgisonline.com/ArcGIS/rest/services/World_Street_Map/MapServer/tile/{z}/{y}/{x}',
                tileProvider: _rasterTileProvider,
                evictErrorTileStrategy: EvictErrorTileStrategy.notVisible,
                keepBuffer: 2,
                panBuffer: 1,
                userAgentPackageName: 'vn.cafefleet.mobile',
              ),

            // 2. LỚP PHỦ LƯU LƯỢNG GIAO THÔNG THỰC TẾ TOMTOM API (512px HiDPI từ Backend MVC)
            // Không bọc Opacity ngoài TileLayer để tránh tạo GPU saveLayer toàn màn hình gây lag/mất vệt xanh;
            // ảnh PNG relative0 của TomTom đã trong suốt sẵn cực sắc nét!
            if (widget.showTomTomTraffic)
              TileLayer(
                key: ValueKey<String>(
                  'tomtom_traffic_${ApiConfig.baseUrl}_${widget.trafficTileVersion}',
                ),
                urlTemplate:
                    '${ApiConfig.baseUrl}/api/map-proxy/tomtom/traffic/{z}/{x}/{y}.png?v=${widget.trafficTileVersion}',
                tileDimension: 512,
                zoomOffset: -1.0,
                maxZoom: 20.0,
                tileProvider: _trafficTileProvider,
                evictErrorTileStrategy: EvictErrorTileStrategy.notVisible,
                keepBuffer: 2,
                panBuffer: 1,
                userAgentPackageName: 'vn.cafefleet.mobile',
              ),

            // 3. TUYẾN ĐƯỜNG RIÊNG CỦA TÀI XẾ (Xanh / Cam / Đỏ theo lưu lượng TomTom)
            PolylineLayer(polylines: _buildPolylines(isDark: styleItem.isDark)),

            // 4. MARKER KHO, ĐIỂM GIAO, XE CON LƯU THÔNG & XE TẢI CỦA TÀI XẾ
            MarkerLayer(markers: _buildMarkers()),
          ],
        ),

        // Gợi ý nhẹ ở góc dưới trái khi đang nạp lần đầu Vector OpenFreeMap (trong lúc vẫn thấy nền OSM/Esri rõ nét!)
        if (isLoadingVector && loadedVector == null)
          Positioned(
            top: 10,
            left: 10,
            child: IgnorePointer(
              child: Container(
                padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
                decoration: BoxDecoration(
                  color: const Color(0xCC0F172A),
                  borderRadius: BorderRadius.circular(999),
                ),
                child: const Row(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    SizedBox(
                      width: 12,
                      height: 12,
                      child: CircularProgressIndicator(
                        strokeWidth: 2,
                        color: Color(0xFF2DD4BF),
                      ),
                    ),
                    SizedBox(width: 6),
                    Text(
                      'Đang nạp Vector OSM...',
                      style: TextStyle(
                        color: Colors.white,
                        fontSize: 11,
                        fontWeight: FontWeight.w600,
                      ),
                    ),
                  ],
                ),
              ),
            ),
          ),
      ],
    );
  }

  List<Polyline> _buildPolylines({required bool isDark}) {
    final route = widget.activeRoute;
    if (route == null || route.polyline.length < 2) return const [];

    final pts = route.polyline;
    final polylines = <Polyline>[
      Polyline(
        points: pts.map((p) => LatLng(p.lat, p.lng)).toList(),
        strokeWidth: 9.5,
        color: isDark
            ? const Color(0xE60F172A)
            : Colors.white.withValues(alpha: 0.94),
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
    final markers = <Marker>[
      // 1. Marker Kho có mũi nhọn trỏ đúng vị trí giống hệt Web
      Marker(
        point: LatLng(widget.depotLat, widget.depotLng),
        width: 96,
        height: 44,
        alignment: Alignment.topCenter,
        child: GestureDetector(
          onTap: () => _showPinInfo('🏭 Kho xuất phát', widget.depotLabel),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              Container(
                padding: const EdgeInsets.symmetric(horizontal: 9, vertical: 4),
                decoration: BoxDecoration(
                  gradient: const LinearGradient(
                    colors: [Color(0xFF0B2434), Color(0xFF0F766E)],
                  ),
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
              const Icon(
                Icons.arrow_drop_down,
                size: 16,
                color: Color(0xFF0B2434),
              ),
            ],
          ),
        ),
      ),
    ];

    // 2. Các điểm giao quán cà phê
    for (final st in widget.stops) {
      markers.add(
        Marker(
          point: LatLng(st.lat, st.lng),
          width: 34,
          height: 34,
          child: GestureDetector(
            onTap: () => _showPinInfo(
              st.title ?? 'Điểm giao #${st.label}',
              st.address,
            ),
            child: Container(
              decoration: BoxDecoration(
                color: st.done ? const Color(0xFF10B981) : const Color(0xFFB45309),
                shape: BoxShape.circle,
                border: Border.all(color: Colors.white, width: 2.5),
                boxShadow: const [
                  BoxShadow(color: Color(0x44000000), blurRadius: 6),
                ],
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
        ),
      );
    }

    // 3. Xe con lưu thông / ùn tắc (chỉ hiện ở chế độ Chạy tuyến)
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

    // 4. Vị trí xe tải của chính tài xế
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
