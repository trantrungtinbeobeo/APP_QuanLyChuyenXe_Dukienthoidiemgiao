import 'dart:async';
import 'package:signalr_netcore/signalr_client.dart';
import '../config/api_config.dart';
import '../models/fleet_models.dart';

/// Quản lý kết nối SignalR realtime (/hubs/tracking) cho App Flutter Tài xế.
/// Tự động kết nối lại khi đổi mạng 3G/4G/Wi-Fi và hỗ trợ đẩy GPS hai chiều đồng bộ trực tiếp với Web Quản lý kho.
class TrackingSignalRService {
  HubConnection? _connection;
  int? _joinedTripId;

  final void Function(bool connected)? onConnectionChanged;
  final void Function(LiveTrackingUpdate update)? onLiveTrackingUpdate;
  final void Function()? onOrdersOrScheduleChanged;

  TrackingSignalRService({
    this.onConnectionChanged,
    this.onLiveTrackingUpdate,
    this.onOrdersOrScheduleChanged,
  });

  bool get isConnected => _connection?.state == HubConnectionState.Connected;

  Future<void> connect({int? tripId}) async {
    await disconnect();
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

    conn.onreconnecting(({error}) => onConnectionChanged?.call(false));
    conn.onreconnected(({connectionId}) async {
      onConnectionChanged?.call(true);
      if (_joinedTripId != null) {
        await joinTripGroup(_joinedTripId!);
      }
    });
    conn.onclose(({error}) => onConnectionChanged?.call(false));

    _connection = conn;

    try {
      await conn.start();
      onConnectionChanged?.call(true);
      if (_joinedTripId != null) {
        await joinTripGroup(_joinedTripId!);
      }
    } catch (_) {
      onConnectionChanged?.call(false);
    }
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

  Future<bool> sendGpsUpdate({
    required int tripId,
    required double lat,
    required double lng,
    required double currentSpeedKmh,
    double accuracyM = 8.0,
  }) async {
    if (!isConnected) return false;
    try {
      await _connection!.invoke('SendGpsUpdate', args: <Object>[
        {
          'tripId': tripId,
          'lat': lat,
          'lng': lng,
          'currentSpeed': currentSpeedKmh,
          'accuracyM': accuracyM,
          'timestamp': DateTime.now().toUtc().toIso8601String(),
        }
      ]);
      return true;
    } catch (_) {
      return false;
    }
  }

  Future<void> disconnect() async {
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
}
