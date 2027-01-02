import 'package:material_ui/material_ui.dart';
import '../models/auth_session.dart';
import '../models/fleet_models.dart';
import '../services/delivery_notification_service.dart';
import '../services/fleet_api_service.dart';
import '../services/signalr_service.dart';
import 'driver_map_tab.dart';
import 'driver_orders_tab.dart';
import 'login_screen.dart';

/// Màn hình chính cho 4 tài khoản Tài xế:
/// - Tab 1: Danh sách đơn hôm nay (đồng bộ realtime từ PostgreSQL & Quét OCR Quản lý kho)
/// - Tab 2: Bản đồ Live ETA riêng của tài xế (OSM Hiện đại y chang Web + TomTom Traffic + GPS Thật 3G / Chạy tuyến + Thông báo tiến trình Android)
class DriverShellScreen extends StatefulWidget {
  const DriverShellScreen({super.key, required this.session});

  final AuthSession session;

  @override
  State<DriverShellScreen> createState() => _DriverShellScreenState();
}

class _DriverShellScreenState extends State<DriverShellScreen> {
  int _selectedIndex = 0;
  bool _isLoading = false;
  bool _signalRConnected = false;

  double _depotLat = 10.8018;
  double _depotLng = 106.7147;
  String _depotLabel = 'Kho Nguyên Liệu Cà Phê';
  bool _hasCustomDepot = false;
  bool _isJamAheadActive = false;
  ({double lat, double lng, int nonce})? _focusStopRequest;

  FleetMemberSnapshot? _myMember;
  LiveTrackingUpdate? _latestLiveUpdate;
  late final TrackingSignalRService _signalR;

  int get _driverId => widget.session.driverId ?? 1;

  @override
  void initState() {
    super.initState();
    _signalR = TrackingSignalRService(
      onConnectionChanged: (connected) {
        if (mounted) setState(() => _signalRConnected = connected);
      },
      onLiveTrackingUpdate: (update) {
        if (!mounted) return;
        if (_myMember?.activeTripId == update.tripId) {
          // Cập nhật ngay thanh thông báo Android dù app đang thu nhỏ ở chế độ nền (paused)
          final dest = update.nextStopName ??
              _myMember?.destinationBranchName ??
              'Chi nhánh cà phê';
          DeliveryNotificationService.instance.showOrUpdateLiveProgress(
            update: update,
            destinationLabel: dest,
            isRealGpsMode: false,
          );
          setState(() => _latestLiveUpdate = update);
        }
      },
      onOrdersOrScheduleChanged: () {
        _loadFleetForMe();
      },
      onSimulationStateChanged: () {
        _loadFleetForMe();
      },
    );

    _bootstrap();
  }

  @override
  void dispose() {
    _signalR.disconnect();
    super.dispose();
  }

  Future<void> _bootstrap() async {
    await DeliveryNotificationService.instance.initialize();
    await _loadFleetForMe();
    await _signalR.connect(tripId: _myMember?.activeTripId);
  }

  Future<void> _loadFleetForMe() async {
    if (mounted) setState(() => _isLoading = true);
    try {
      final snapshot = await FleetApiService.getFleetSnapshot(
        depotLat: _hasCustomDepot ? _depotLat : null,
        depotLng: _hasCustomDepot ? _depotLng : null,
      );
      if (!mounted) return;
      final me = snapshot.findByDriverId(_driverId);
      setState(() {
        _myMember = me;
        _isJamAheadActive = snapshot.isJamAheadActive;
        if (!_hasCustomDepot) {
          _depotLat = snapshot.depotLat;
          _depotLng = snapshot.depotLng;
          _depotLabel = snapshot.depotAddress;
        }
        if (me?.isInTransit != true) {
          _latestLiveUpdate = null;
        }
      });
      if (me?.activeTripId != null) {
        await _signalR.joinTripGroup(me!.activeTripId!);
      }
      // Ngay khi vừa mở app: nếu chuyến đang giao -> bật ngay thông báo Live ETA kiểu Xanh SM trên thanh trạng thái Android!
      if (me != null && me.isInTransit) {
        if (_latestLiveUpdate != null) {
          final dest = _latestLiveUpdate!.nextStopName ??
              me.destinationBranchName ??
              'Chi nhánh cà phê';
          await DeliveryNotificationService.instance.showOrUpdateLiveProgress(
            update: _latestLiveUpdate!,
            destinationLabel: dest,
            isRealGpsMode: false,
            force: true,
          );
        } else {
          await DeliveryNotificationService.instance.showFromMemberSnapshot(
            member: me,
            isRealGpsMode: false,
          );
        }
      } else if (me != null && !me.isInTransit) {
        await DeliveryNotificationService.instance.cancelProgressNotification();
      }
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text('Không tải được danh sách đơn: $e'),
            backgroundColor: const Color(0xFFB91C1C),
          ),
        );
      }
    } finally {
      if (mounted) setState(() => _isLoading = false);
    }
  }

  Future<void> _markOrderDelivered(int orderId) async {
    try {
      await FleetApiService.markOrderDelivered(orderId);
      await _loadFleetForMe();
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content: Text('✅ Đã xác nhận giao xong đơn hàng & đồng bộ lên Web!'),
          backgroundColor: Color(0xFF059669),
        ),
      );
    } catch (e) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text('Lỗi cập nhật đơn: $e'),
          backgroundColor: const Color(0xFFB91C1C),
        ),
      );
    }
  }

  void _openMapAtOrder(DriverOrderItem order) {
    setState(() {
      _selectedIndex = 1;
      _focusStopRequest = (
        lat: order.deliveryLat,
        lng: order.deliveryLng,
        nonce: DateTime.now().microsecondsSinceEpoch,
      );
    });
  }

  Future<void> _logout() async {
    await _signalR.disconnect();
    await DeliveryNotificationService.instance.cancelProgressNotification();
    if (!mounted) return;
    Navigator.of(context).pushReplacement(
      MaterialPageRoute<void>(builder: (_) => const LoginScreen()),
    );
  }

  @override
  Widget build(BuildContext context) {
    final s = widget.session;

    return Scaffold(
      backgroundColor: const Color(0xFFF1F5F9),
      appBar: AppBar(
        title: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              s.displayName,
              style: const TextStyle(fontSize: 16, fontWeight: FontWeight.w700),
            ),
            Text(
              'Tài xế • ${s.vehiclePlate ?? _myMember?.vehiclePlate ?? "Xe tải kho"}',
              style: const TextStyle(fontSize: 12, color: Colors.white70),
            ),
          ],
        ),
        backgroundColor: const Color(0xFF008571),
        foregroundColor: Colors.white,
        actions: [
          IconButton(
            onPressed: _loadFleetForMe,
            tooltip: 'Làm mới dữ liệu',
            icon: const Icon(Icons.refresh),
          ),
          IconButton(
            onPressed: _logout,
            tooltip: 'Đăng xuất',
            icon: const Icon(Icons.logout),
          ),
        ],
      ),
      body: IndexedStack(
        index: _selectedIndex,
        children: [
          DriverOrdersTab(
            member: _myMember,
            liveUpdate: _latestLiveUpdate,
            isLoading: _isLoading,
            signalRConnected: _signalRConnected,
            onRefresh: _loadFleetForMe,
            onOpenMap: () => setState(() => _selectedIndex = 1),
            onTapOrder: _openMapAtOrder,
            onMarkDelivered: _markOrderDelivered,
          ),
          DriverMapTab(
            isVisible: _selectedIndex == 1,
            session: widget.session,
            member: _myMember,
            externalLiveUpdate: _latestLiveUpdate,
            depotLat: _depotLat,
            depotLng: _depotLng,
            depotLabel: _depotLabel,
            hasCustomDepot: _hasCustomDepot,
            serverJamAheadActive: _isJamAheadActive,
            focusStopRequest: _focusStopRequest,
            signalR: _signalR,
            onDepotChanged: (lat, lng, label, {bool userInitiated = true}) {
              setState(() {
                _depotLat = lat;
                _depotLng = lng;
                _depotLabel = label;
                if (userInitiated) _hasCustomDepot = true;
              });
              if (userInitiated) {
                _loadFleetForMe();
              }
            },
            onLiveUpdateReceived: (u) {
              setState(() => _latestLiveUpdate = u);
            },
            onBoardNeedRefresh: _loadFleetForMe,
          ),
        ],
      ),
      bottomNavigationBar: NavigationBar(
        selectedIndex: _selectedIndex,
        onDestinationSelected: (idx) => setState(() => _selectedIndex = idx),
        indicatorColor: const Color(0xFFE6F7F4),
        destinations: const [
          NavigationDestination(
            icon: Icon(Icons.list_alt_outlined),
            selectedIcon: Icon(Icons.list_alt, color: Color(0xFF008571)),
            label: 'Đơn hôm nay',
          ),
          NavigationDestination(
            icon: Icon(Icons.map_outlined),
            selectedIcon: Icon(Icons.map, color: Color(0xFF008571)),
            label: 'Bản đồ Live ETA',
          ),
        ],
      ),
    );
  }
}
