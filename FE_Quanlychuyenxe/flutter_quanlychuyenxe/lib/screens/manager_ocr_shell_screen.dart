import 'package:flutter/material.dart';
import '../models/auth_session.dart';
import 'login_screen.dart';

/// Màn hình dành riêng cho Quản lý kho khi đăng nhập trên điện thoại Flutter:
/// Chỉ mở đúng chức năng Quét OCR / QR đẩy đơn realtime về PostgreSQL & Web Quản lý kho.
class ManagerOcrShellScreen extends StatelessWidget {
  const ManagerOcrShellScreen({super.key, required this.session});

  final AuthSession session;

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(
        title: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              session.displayName,
              style: const TextStyle(fontSize: 16, fontWeight: FontWeight.w700),
            ),
            const Text(
              'Chế độ Mobile • Chỉ Quét OCR / QR',
              style: TextStyle(fontSize: 12, color: Colors.white70),
            ),
          ],
        ),
        backgroundColor: const Color(0xFF0B2434),
        foregroundColor: Colors.white,
        actions: [
          IconButton(
            onPressed: () {
              Navigator.of(context).pushReplacement(
                MaterialPageRoute<void>(builder: (_) => const LoginScreen()),
              );
            },
            tooltip: 'Đăng xuất',
            icon: const Icon(Icons.logout),
          ),
        ],
      ),
      body: Center(
        child: Padding(
          padding: const EdgeInsets.all(24),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              Container(
                padding: const EdgeInsets.all(20),
                decoration: BoxDecoration(
                  color: const Color(0xFFFFFBEB),
                  shape: BoxShape.circle,
                  border: Border.all(color: const Color(0xFFFCD34D), width: 2),
                ),
                child: const Icon(
                  Icons.document_scanner_outlined,
                  size: 56,
                  color: Color(0xFFB45309),
                ),
              ),
              const SizedBox(height: 16),
              const Text(
                'Sẵn sàng Quét nhãn đơn hàng (Google ML Kit)',
                textAlign: TextAlign.center,
                style: TextStyle(fontSize: 18, fontWeight: FontWeight.w800),
              ),
              const SizedBox(height: 8),
              const Text(
                'Ở bước ML Kit tiếp theo, Quản lý kho mở camera tại đây để quét mã QR hoặc mảnh giấy dán thùng nguyên liệu cà phê → đẩy thẳng vào PostgreSQL và cập nhật realtime lên Lịch biểu Web & App Tài xế.',
                textAlign: TextAlign.center,
                style: TextStyle(fontSize: 13.5, color: Color(0xFF64748B)),
              ),
            ],
          ),
        ),
      ),
    );
  }
}
