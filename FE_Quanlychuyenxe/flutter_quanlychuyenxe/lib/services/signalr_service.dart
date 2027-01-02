import 'dart:async';
import 'package:signalr_netcore/signalr_client.dart';
import '../config/api_config.dart';
import '../models/fleet_models.dart';

/// Quản lý kết nối SignalR realtime (/hubs/tracking) cho App Flutter Tài xế.
/// Tự động kết nối lại cả khi khởi tạo lỗi lẫn khi đổi mạng 3G/4G/Wi-Fi.
class TrackingSignalRService {
  HubConnection? _connection;
  Timer? _retryTimer;
  int? _joinedTripId;
  bool _disposed = false;

  final void Function(bool connected)? onConnectionChanged;
  final void Function(LiveTrackingUpdate update)? onLiveTrackingUpdate;
  final void Function()? onOrdersOrScheduleChanged;
  final void Function()? onSimulationStateChanged;

  TrackingSignalRService({
    this.onConnectionChanged,
    this.onLiveTrackingUpdate,
    this.onOrdersOrScheduleChanged,
    this.onSimulationStateChanged,
  });

  bool get isConnected => _connection?.state == HubConnectionState.Connected;

  Future<void> connect({int? tripId}) async {
    _disposed = false;
    await _stopCurrentConnection();
    _joinedTripId = tripId;

    final hubUrl = '${ApiConfig.baseUrl}/hubs/tracking';
    final conn = HubConnectionBuilder()
        .withUrl(hubUrl)
        .withAutomaticReconnect(retryDelays: [0, 2000, 5000, 10000])
        .build();

    conn.on('ReceiveLiveTrackingUpdate', (args) {
      if (args == null || args.isEmpty) return;
      final first = args.first;
      if (first is Map<String, dynamic>) {
        onLiveTrackingUpdate?.call(LiveTrackingUpdate.fromJson(first));
      } else if (first is Map) {
        onLiveTrackingUpdate?.call(
          LiveTrackingUpdate.fromJson(Map<String, dynamic>.from(first)),
        );
      }
    });

    conn.on('ReceiveDriverOrdersUpdated', (_) {
      onOrdersOrScheduleChanged?.call();
    });

    conn.on('ReceiveScheduleUpdated', (_) {
      onOrdersOrScheduleChanged?.call();
    });

    conn.on('ReceiveSimulationStateChanged', (_) {
      onSimulationStateChanged?.call();
    });

    conn.onreconnecting(({error}) => onConnectionChanged?.call(false));
    conn.onreconnected(({connectionId}) async {
      onConnectionChanged?.call(true);
      if (_joinedTripId != null) {
        await joinTripGroup(_joinedTripId!);
      }
    });
    conn.onclose(({error}) {
      onConnectionChanged?.call(false);
      _scheduleRetryIfNeeded();
    });

    _connection = conn;
    await _tryStart(conn);
  }

  Future<void> _tryStart(HubConnection conn) async {
    if (_disposed || _connection != conn) return;
    try {
      await conn.start();
      if (_disposed || _connection != conn) return;
      _retryTimer?.cancel();
      _retryTimer = null;
      onConnectionChanged?.call(true);
      if (_joinedTripId != null) {
        await joinTripGroup(_joinedTripId!);
      }
    } catch (_) {
      onConnectionChanged?.call(false);
      _scheduleRetryIfNeeded();
    }
  }

  void _scheduleRetryIfNeeded() {
    if (_disposed) return;
    _retryTimer?.cancel();
    _retryTimer = Timer(const Duration(seconds: 6), () {
      final conn = _connection;
      if (!_disposed &&
          conn != null &&
          conn.state == HubConnectionState.Disconnected) {
        _tryStart(conn);
      }
    });
  }

  Future<void> joinTripGroup(int tripId) async {
    _joinedTripId = tripId;
    if (!isConnected) return;
    try {
      await _connection!.invoke('JoinTripGroup', args: <Object>[tripId]);
    } catch (_) {
      // ignore transient reconnect issues
    }
  }

  /// Đẩy GPS qua SignalR Hub và đọc ngay kết quả LiveTrackingUpdate trả về từ TrackingHub.SendGpsUpdate
  /// giúp UI & Thông báo Android phản hồi tức thì không bị trễ frame.
  Future<({bool sent, LiveTrackingUpdate? update})> sendGpsUpdate({
    required int tripId,
    required double lat,
    required double lng,
    required double currentSpeedKmh,
    double accuracyM = 8.0,
  }) async {
    if (!isConnected) return (sent: false, update: null);
    try {
      final result = await _connection!.invoke('SendGpsUpdate', args: <Object>[
        {
          'tripId': tripId,
          'lat': lat,
          'lng': lng,
          'currentSpeed': currentSpeedKmh,
          'accuracyM': accuracyM,
          'timestamp': DateTime.now().toUtc().toIso8601String(),
        }
      ]);

      LiveTrackingUpdate? parsedUpdate;
      if (result is Map) {
        final rawData = result['data'];
        if (rawData is Map<String, dynamic>) {
          parsedUpdate = LiveTrackingUpdate.fromJson(rawData);
        } else if (rawData is Map) {
          parsedUpdate = LiveTrackingUpdate.fromJson(
            Map<String, dynamic>.from(rawData),
          );
        }
      }

      return (sent: true, update: parsedUpdate);
    } catch (_) {
      return (sent: false, update: null);
    }
  }

  Future<void> _stopCurrentConnection() async {
    _retryTimer?.cancel();
    _retryTimer = null;
    final old = _connection;
    _connection = null;
    if (old != null) {
      try {
        await old.stop();
      } catch (_) {
        // ignore stop errors
      }
    }
  }

  Future<void> disconnect() async {
    _disposed = true;
    await _stopCurrentConnection();
  }
}
