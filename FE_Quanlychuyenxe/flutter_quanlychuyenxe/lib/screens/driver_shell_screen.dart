import 'package:flutter/material.dart';
import '../models/auth_session.dart';
import 'login_screen.dart';

/// Khung điều hướng dành riêng cho 4 tài khoản Tài xế:
/// Tab 1: Danh sách đơn ngày hôm đó
/// Tab 2: Bản đồ Live ETA (sẽ gắn flutter_map + SignalR ở bước tiếp theo)
class DriverShellScreen extends StatefulWidget {
  const DriverShellScreen({super.key, required this.session});

  final AuthSession session;

  @override
  State<DriverShellScreen> createState() => _DriverShellScreenState();
}

class _DriverShellScreenState extends State<DriverShellScreen> {
  int _selectedIndex = 0;

  void _logout() {
    Navigator.of(context).pushReplacement(
      MaterialPageRoute<void>(builder: (_) => const LoginScreen()),
    );
  }

  @override
  Widget build(BuildContext context) {
    final s = widget.session;

    return Scaffold(
      appBar: AppBar(
        title: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              s.displayName,
              style: const TextStyle(fontSize: 16, fontWeight: FontWeight.w700),
            ),
            Text(
              'Tài xế • ${s.vehiclePlate ?? "Xe tải kho"}',
              style: const TextStyle(fontSize: 12, color: Colors.white70),
            ),
          ],
        ),
        backgroundColor: const Color(0xFF008571),
        foregroundColor: Colors.white,
        actions: [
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
          _buildPlaceholderTab(
            icon: Icons.inventory_2_outlined,
            title: 'Danh sách đơn hôm nay (${s.displayName})',
            subtitle:
                'Bước tiếp theo sẽ tải trực tiếp danh sách đơn nguyên liệu cà phê từ PostgreSQL + đồng bộ SignalR khi Quản lý kho quét OCR.',
          ),
          _buildPlaceholderTab(
            icon: Icons.map_outlined,
            title: 'Bản đồ Live ETA & Mock GPS',
            subtitle:
                'Bước tiếp theo sẽ tích hợp flutter_map (Esri/OSM) + SignalR /hubs/tracking + EMA & Deadband 60s giống hệt bản đồ Web.',
          ),
        ],
      ),
      bottomNavigationBar: NavigationBar(
        selectedIndex: _selectedIndex,
        onDestinationSelected: (idx) => setState(() => _selectedIndex = idx),
        destinations: const [
          NavigationDestination(
            icon: Icon(Icons.list_alt_outlined),
            selectedIcon: Icon(Icons.list_alt),
            label: 'Đơn hôm nay',
          ),
          NavigationDestination(
            icon: Icon(Icons.map_outlined),
            selectedIcon: Icon(Icons.map),
            label: 'Bản đồ Live ETA',
          ),
        ],
      ),
    );
  }

  Widget _buildPlaceholderTab({
    required IconData icon,
    required String title,
    required String subtitle,
  }) {
    return Center(
      child: Padding(
        padding: const EdgeInsets.all(24),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Icon(icon, size: 64, color: const Color(0xFF00A88F)),
            const SizedBox(height: 14),
            Text(
              title,
              textAlign: TextAlign.center,
              style: const TextStyle(fontSize: 18, fontWeight: FontWeight.w800),
            ),
            const SizedBox(height: 8),
            Text(
              subtitle,
              textAlign: TextAlign.center,
              style: const TextStyle(fontSize: 13.5, color: Color(0xFF64748B)),
            ),
          ],
        ),
      ),
    );
  }
}
