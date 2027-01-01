class AuthSession {
  const AuthSession({
    required this.username,
    required this.displayName,
    required this.role,
    this.driverId,
    this.vehiclePlate,
    this.allowedModules = const [],
  });

  final String username;
  final String displayName;
  final String role; // "Driver" | "WarehouseManager"
  final int? driverId;
  final String? vehiclePlate;
  final List<String> allowedModules;

  bool get isWarehouseManager => role == 'WarehouseManager';
  bool get isDriver => role == 'Driver';

  factory AuthSession.fromJson(Map<String, dynamic> json) {
    final rawModules = json['allowedModules'];
    final modules = rawModules is List
        ? rawModules.map((e) => e.toString()).toList()
        : <String>[];

    return AuthSession(
      username: (json['username'] ?? '').toString(),
      displayName: (json['displayName'] ?? '').toString(),
      role: (json['role'] ?? '').toString(),
      driverId: json['driverId'] is int
          ? json['driverId'] as int
          : int.tryParse('${json['driverId'] ?? ''}'),
      vehiclePlate: json['vehiclePlate']?.toString(),
      allowedModules: modules,
    );
  }
}
