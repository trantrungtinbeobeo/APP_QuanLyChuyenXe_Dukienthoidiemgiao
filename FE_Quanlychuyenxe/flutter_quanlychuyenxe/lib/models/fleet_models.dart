class RoutePoint {
  const RoutePoint({
    required this.lat,
    required this.lng,
    this.roadName,
    this.isMajorRoad = false,
    this.liveTrafficLevel,
  });

  final double lat;
  final double lng;
  final String? roadName;
  final bool isMajorRoad;
  final String? liveTrafficLevel;

  factory RoutePoint.fromJson(Map<String, dynamic> json) => RoutePoint(
        lat: _toDouble(json['lat']),
        lng: _toDouble(json['lng']),
        roadName: json['roadName']?.toString(),
        isMajorRoad: json['isMajorRoad'] == true,
        liveTrafficLevel: json['liveTrafficLevel']?.toString(),
      );
}

class RouteTrafficSegment {
  const RouteTrafficSegment({
    required this.fromIndex,
    required this.toIndex,
    required this.trafficLevel,
    this.congestionZoneName,
    this.roadName,
    this.isMajorRoad = false,
  });

  final int fromIndex;
  final int toIndex;
  final String trafficLevel; // GREEN | ORANGE | RED
  final String? congestionZoneName;
  final String? roadName;
  final bool isMajorRoad;

  factory RouteTrafficSegment.fromJson(Map<String, dynamic> json) =>
      RouteTrafficSegment(
        fromIndex: _toInt(json['fromIndex']),
        toIndex: _toInt(json['toIndex']),
        trafficLevel: (json['trafficLevel'] ?? 'GREEN').toString().toUpperCase(),
        congestionZoneName: json['congestionZoneName']?.toString(),
        roadName: json['roadName']?.toString(),
        isMajorRoad: json['isMajorRoad'] == true,
      );
}

class ComputedRoute {
  const ComputedRoute({
    required this.polyline,
    required this.totalDistanceMeters,
    required this.baseDurationSeconds,
    required this.effectiveDurationSeconds,
    required this.delaySeconds,
    required this.provider,
    required this.trafficSegments,
  });

  final List<RoutePoint> polyline;
  final double totalDistanceMeters;
  final int baseDurationSeconds;
  final int effectiveDurationSeconds;
  final int delaySeconds;
  final String provider;
  final List<RouteTrafficSegment> trafficSegments;

  factory ComputedRoute.fromJson(Map<String, dynamic> json) {
    final pts = (json['polyline'] as List? ?? [])
        .whereType<Map<String, dynamic>>()
        .map(RoutePoint.fromJson)
        .toList();
    final segs = (json['trafficSegments'] as List? ?? [])
        .whereType<Map<String, dynamic>>()
        .map(RouteTrafficSegment.fromJson)
        .toList();

    return ComputedRoute(
      polyline: pts,
      totalDistanceMeters: _toDouble(json['totalDistanceMeters']),
      baseDurationSeconds: _toInt(json['baseDurationSeconds']),
      effectiveDurationSeconds: _toInt(json['effectiveDurationSeconds']),
      delaySeconds: _toInt(json['delaySeconds']),
      provider: (json['provider'] ?? 'TomTom Traffic').toString(),
      trafficSegments: segs,
    );
  }
}

class DriverOrderItem {
  const DriverOrderItem({
    required this.id,
    required this.orderCode,
    this.tripId,
    this.stopSequence,
    this.districtName,
    required this.customerName,
    required this.customerPhone,
    required this.deliveryAddress,
    required this.deliveryLat,
    required this.deliveryLng,
    required this.cargoDescription,
    required this.cargoWeightKg,
    required this.status,
    this.estimatedArrivalAtStopUtc,
    this.deliveredAt,
    this.createdAt,
  });

  final int id;
  final String orderCode;
  final int? tripId;
  final int? stopSequence;
  final String? districtName;
  final String customerName;
  final String customerPhone;
  final String deliveryAddress;
  final double deliveryLat;
  final double deliveryLng;
  final String cargoDescription;
  final double cargoWeightKg;
  final String status; // Assigned | Pending | InTransit | Delivered | Failed
  final DateTime? estimatedArrivalAtStopUtc;
  final DateTime? deliveredAt;
  final DateTime? createdAt;

  bool get isDelivered => status == 'Delivered';
  bool get isInTransit => status == 'InTransit';

  String get vietnameseStatus {
    if (isDelivered) return 'Đã giao';
    if (isInTransit) return 'Đang giao';
    return 'Chưa giao';
  }

  factory DriverOrderItem.fromJson(Map<String, dynamic> json) => DriverOrderItem(
        id: _toInt(json['id']),
        orderCode: (json['orderCode'] ?? '').toString(),
        tripId: json['tripId'] == null ? null : _toInt(json['tripId']),
        stopSequence:
            json['stopSequence'] == null ? null : _toInt(json['stopSequence']),
        districtName: json['districtName']?.toString(),
        customerName: (json['customerName'] ?? '').toString(),
        customerPhone: (json['customerPhone'] ?? '').toString(),
        deliveryAddress: (json['deliveryAddress'] ?? '').toString(),
        deliveryLat: _toDouble(json['deliveryLat']),
        deliveryLng: _toDouble(json['deliveryLng']),
        cargoDescription: (json['cargoDescription'] ?? '').toString(),
        cargoWeightKg: _toDouble(json['cargoWeightKg']),
        status: (json['status'] ?? 'Assigned').toString(),
        estimatedArrivalAtStopUtc: _toDate(json['estimatedArrivalAtStopUtc']),
        deliveredAt: _toDate(json['deliveredAt']),
        createdAt: _toDate(json['createdAt']),
      );
}

class FleetMemberSnapshot {
  const FleetMemberSnapshot({
    required this.driverId,
    required this.driverName,
    required this.driverPhone,
    this.vehicleId,
    required this.vehiclePlate,
    required this.vehicleType,
    this.activeTripId,
    this.activeTripCode,
    required this.state,
    required this.currentLat,
    required this.currentLng,
    required this.currentSpeedKmh,
    this.destinationBranchName,
    required this.pendingOrderCount,
    this.estimatedArrivalUtc,
    required this.estimatedRemainingMinutes,
    this.trafficAdvisoryMessage,
    required this.orders,
  });

  final int driverId;
  final String driverName;
  final String driverPhone;
  final int? vehicleId;
  final String vehiclePlate;
  final String vehicleType;
  final int? activeTripId;
  final String? activeTripCode;
  final String state; // IDLE_AT_DEPOT | READY_AT_DEPOT | IN_TRANSIT
  final double currentLat;
  final double currentLng;
  final double currentSpeedKmh;
  final String? destinationBranchName;
  final int pendingOrderCount;
  final DateTime? estimatedArrivalUtc;
  final int estimatedRemainingMinutes;
  final String? trafficAdvisoryMessage;
  final List<DriverOrderItem> orders;

  bool get isInTransit => state == 'IN_TRANSIT';

  factory FleetMemberSnapshot.fromJson(Map<String, dynamic> json) {
    final rawOrders = (json['orders'] as List? ?? [])
        .whereType<Map<String, dynamic>>()
        .map(DriverOrderItem.fromJson)
        .toList();

    return FleetMemberSnapshot(
      driverId: _toInt(json['driverId']),
      driverName: (json['driverName'] ?? '').toString(),
      driverPhone: (json['driverPhone'] ?? '').toString(),
      vehicleId: json['vehicleId'] == null ? null : _toInt(json['vehicleId']),
      vehiclePlate: (json['vehiclePlate'] ?? '').toString(),
      vehicleType: (json['vehicleType'] ?? '').toString(),
      activeTripId:
          json['activeTripId'] == null ? null : _toInt(json['activeTripId']),
      activeTripCode: json['activeTripCode']?.toString(),
      state: (json['state'] ?? 'IDLE_AT_DEPOT').toString(),
      currentLat: _toDouble(json['currentLat']),
      currentLng: _toDouble(json['currentLng']),
      currentSpeedKmh: _toDouble(json['currentSpeedKmh']),
      destinationBranchName: json['destinationBranchName']?.toString(),
      pendingOrderCount: _toInt(json['pendingOrderCount']),
      estimatedArrivalUtc: _toDate(json['estimatedArrivalUtc']),
      estimatedRemainingMinutes: _toInt(json['estimatedRemainingMinutes']),
      trafficAdvisoryMessage: json['trafficAdvisoryMessage']?.toString(),
      orders: rawOrders,
    );
  }
}

class FleetBoardSnapshot {
  const FleetBoardSnapshot({
    required this.depotLat,
    required this.depotLng,
    required this.depotAddress,
    required this.isPeakHour,
    required this.isJamAheadActive,
    required this.fleet,
  });

  final double depotLat;
  final double depotLng;
  final String depotAddress;
  final bool isPeakHour;
  final bool isJamAheadActive;
  final List<FleetMemberSnapshot> fleet;

  FleetMemberSnapshot? findByDriverId(int driverId) {
    for (final m in fleet) {
      if (m.driverId == driverId) return m;
    }
    return null;
  }

  factory FleetBoardSnapshot.fromJson(Map<String, dynamic> json) {
    final list = (json['fleet'] as List? ?? [])
        .whereType<Map<String, dynamic>>()
        .map(FleetMemberSnapshot.fromJson)
        .toList();

    return FleetBoardSnapshot(
      depotLat: _toDouble(json['depotLat'], fallback: 10.8018),
      depotLng: _toDouble(json['depotLng'], fallback: 106.7147),
      depotAddress: (json['depotAddress'] ?? 'Kho Nguyên Liệu Cà Phê').toString(),
      isPeakHour: json['isPeakHour'] == true,
      isJamAheadActive: json['isJamAheadActive'] == true,
      fleet: list,
    );
  }
}

class LiveTrackingUpdate {
  const LiveTrackingUpdate({
    required this.tripId,
    required this.tripCode,
    required this.tripStatus,
    required this.driverName,
    required this.vehiclePlate,
    required this.lat,
    required this.lng,
    required this.rawSpeedKmh,
    required this.smoothedSpeedKmh,
    required this.timestampUtc,
    required this.totalDistanceMeters,
    required this.remainingDistanceMeters,
    required this.remainingDistanceKm,
    required this.completionPercent,
    required this.broadcastEtaUtc,
    required this.estimatedRemainingMinutes,
    required this.delayMinutes,
    this.trafficAdvisoryMessage,
    required this.trafficLevel,
    required this.isPeakHour,
    required this.wasRerouted,
    this.updatedRoute,
    this.nextStopName,
  });

  final int tripId;
  final String tripCode;
  final String tripStatus;
  final String driverName;
  final String vehiclePlate;
  final double lat;
  final double lng;
  final double rawSpeedKmh;
  final double smoothedSpeedKmh;
  final DateTime timestampUtc;
  final double totalDistanceMeters;
  final double remainingDistanceMeters;
  final double remainingDistanceKm;
  final double completionPercent;
  final DateTime broadcastEtaUtc;
  final int estimatedRemainingMinutes;
  final int delayMinutes;
  final String? trafficAdvisoryMessage;
  final String trafficLevel; // GREEN | ORANGE | RED
  final bool isPeakHour;
  final bool wasRerouted;
  final ComputedRoute? updatedRoute;
  final String? nextStopName;

  factory LiveTrackingUpdate.fromJson(Map<String, dynamic> json) {
    final nextStop = json['nextStop'] as Map<String, dynamic>?;
    final updatedRouteJson = json['updatedRoute'] as Map<String, dynamic>?;

    return LiveTrackingUpdate(
      tripId: _toInt(json['tripId']),
      tripCode: (json['tripCode'] ?? '').toString(),
      tripStatus: (json['tripStatus'] ?? '').toString(),
      driverName: (json['driverName'] ?? '').toString(),
      vehiclePlate: (json['vehiclePlate'] ?? '').toString(),
      lat: _toDouble(json['lat']),
      lng: _toDouble(json['lng']),
      rawSpeedKmh: _toDouble(json['rawSpeedKmh']),
      smoothedSpeedKmh: _toDouble(json['smoothedSpeedKmh']),
      timestampUtc: _toDate(json['timestampUtc']) ?? DateTime.now().toUtc(),
      totalDistanceMeters: _toDouble(json['totalDistanceMeters']),
      remainingDistanceMeters: _toDouble(json['remainingDistanceMeters']),
      remainingDistanceKm: _toDouble(json['remainingDistanceKm']),
      completionPercent: _toDouble(json['completionPercent']),
      broadcastEtaUtc: _toDate(json['broadcastEtaUtc']) ?? DateTime.now().toUtc(),
      estimatedRemainingMinutes: _toInt(json['estimatedRemainingMinutes']),
      delayMinutes: _toInt(json['delayMinutes']),
      trafficAdvisoryMessage: json['trafficAdvisoryMessage']?.toString(),
      trafficLevel: (json['trafficLevel'] ?? 'GREEN').toString().toUpperCase(),
      isPeakHour: json['isPeakHour'] == true,
      wasRerouted: json['wasRerouted'] == true,
      updatedRoute: updatedRouteJson != null
          ? ComputedRoute.fromJson(updatedRouteJson)
          : null,
      nextStopName: nextStop?['customerName']?.toString(),
    );
  }
}

class PreviewRouteResult {
  const PreviewRouteResult({
    required this.driverId,
    required this.driverName,
    required this.vehiclePlate,
    required this.destinationLabel,
    required this.destinationLat,
    required this.destinationLng,
    required this.distanceKm,
    required this.estimatedDurationMinutes,
    required this.trafficDelayMinutes,
    required this.estimatedArrivalUtc,
    required this.provider,
    required this.route,
  });

  final int driverId;
  final String driverName;
  final String vehiclePlate;
  final String destinationLabel;
  final double destinationLat;
  final double destinationLng;
  final double distanceKm;
  final int estimatedDurationMinutes;
  final int trafficDelayMinutes;
  final DateTime estimatedArrivalUtc;
  final String provider;
  final ComputedRoute route;

  factory PreviewRouteResult.fromJson(Map<String, dynamic> json) =>
      PreviewRouteResult(
        driverId: _toInt(json['driverId']),
        driverName: (json['driverName'] ?? '').toString(),
        vehiclePlate: (json['vehiclePlate'] ?? '').toString(),
        destinationLabel: (json['destinationLabel'] ?? '').toString(),
        destinationLat: _toDouble(json['destinationLat']),
        destinationLng: _toDouble(json['destinationLng']),
        distanceKm: _toDouble(json['distanceKm']),
        estimatedDurationMinutes: _toInt(json['estimatedDurationMinutes']),
        trafficDelayMinutes: _toInt(json['trafficDelayMinutes']),
        estimatedArrivalUtc:
            _toDate(json['estimatedArrivalUtc']) ?? DateTime.now().toUtc(),
        provider: (json['provider'] ?? '').toString(),
        route: ComputedRoute.fromJson(
          (json['route'] as Map<String, dynamic>?) ?? const {},
        ),
      );
}

class AddressSearchResult {
  const AddressSearchResult({
    required this.lat,
    required this.lng,
    required this.displayName,
    required this.provider,
  });

  final double lat;
  final double lng;
  final String displayName;
  final String provider;

  factory AddressSearchResult.fromJson(Map<String, dynamic> json) =>
      AddressSearchResult(
        lat: _toDouble(json['lat']),
        lng: _toDouble(json['lng']),
        displayName: (json['displayName'] ?? '').toString(),
        provider: (json['provider'] ?? '').toString(),
      );
}

class OcrPushResult {
  const OcrPushResult({
    required this.orderId,
    required this.orderCode,
    required this.vehiclePlate,
    required this.assignedDriverName,
    required this.branchName,
    required this.customerName,
    required this.deliveryAddress,
    required this.customerPhone,
    required this.cargoDescription,
    required this.cargoWeightKg,
    required this.recordedDateVn,
    required this.scannedAtVn,
    required this.parsedSummary,
    required this.message,
  });

  final int orderId;
  final String orderCode;
  final String vehiclePlate;
  final String assignedDriverName;
  final String branchName;
  final String customerName;
  final String deliveryAddress;
  final String customerPhone;
  final String cargoDescription;
  final double cargoWeightKg;
  final String recordedDateVn;
  final String scannedAtVn;
  final String parsedSummary;
  final String message;

  factory OcrPushResult.fromJson(Map<String, dynamic> json, String msg) {
    final driverName =
        (json['driverName'] ?? json['assignedDriverName'] ?? '').toString();
    final timeVn =
        (json['recordedTimeVn'] ?? json['scannedAtVn'] ?? '').toString();
    final dateVn = (json['recordedDateVn'] ?? '').toString();

    return OcrPushResult(
      orderId: _toInt(json['orderId']),
      orderCode: (json['orderCode'] ?? '').toString(),
      vehiclePlate: (json['vehiclePlate'] ?? json['tripCode'] ?? '').toString(),
      assignedDriverName: driverName.isNotEmpty ? driverName : 'Tài xế kho',
      branchName: (json['branchName'] ?? '').toString(),
      customerName: (json['customerName'] ?? '').toString(),
      deliveryAddress: (json['deliveryAddress'] ?? '').toString(),
      customerPhone: (json['customerPhone'] ?? '').toString(),
      cargoDescription: (json['cargoDescription'] ?? '').toString(),
      cargoWeightKg: _toDouble(json['cargoWeightKg']),
      recordedDateVn: dateVn,
      scannedAtVn: timeVn.isNotEmpty ? timeVn : formatVnHourMinuteSecond(DateTime.now()),
      parsedSummary: (json['parsedSummary'] ?? '').toString(),
      message: msg,
    );
  }
}

double _toDouble(dynamic value, {double fallback = 0.0}) {
  if (value is num) return value.toDouble();
  return double.tryParse('${value ?? ''}') ?? fallback;
}

int _toInt(dynamic value, {int fallback = 0}) {
  if (value is int) return value;
  if (value is num) return value.toInt();
  return int.tryParse('${value ?? ''}') ?? fallback;
}

DateTime? _toDate(dynamic value) {
  if (value == null) return null;
  return DateTime.tryParse(value.toString());
}

String formatVnHourMinute(DateTime? utcDate) {
  if (utcDate == null) return '--:--';
  final vn = utcDate.toUtc().add(const Duration(hours: 7));
  final hh = vn.hour.toString().padLeft(2, '0');
  final mm = vn.minute.toString().padLeft(2, '0');
  return '$hh:$mm';
}

String formatVnHourMinuteSecond(DateTime? utcDate) {
  if (utcDate == null) return '--:--:--';
  final vn = utcDate.toUtc().add(const Duration(hours: 7));
  final hh = vn.hour.toString().padLeft(2, '0');
  final mm = vn.minute.toString().padLeft(2, '0');
  final ss = vn.second.toString().padLeft(2, '0');
  return '$hh:$mm:$ss';
}

String formatRemainingMeters(double meters) {
  final m = meters < 0 ? 0.0 : meters;
  if (m < 1000) return '${m.round()} m';
  return '${(m / 1000).toStringAsFixed(2)} km';
}
