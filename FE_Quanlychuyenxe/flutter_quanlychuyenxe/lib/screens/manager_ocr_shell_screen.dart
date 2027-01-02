import 'dart:io';
import 'package:flutter/foundation.dart';
import 'package:google_mlkit_barcode_scanning/google_mlkit_barcode_scanning.dart';
import 'package:google_mlkit_text_recognition/google_mlkit_text_recognition.dart';
import 'package:image_picker/image_picker.dart';
import 'package:material_ui/material_ui.dart';
import '../models/auth_session.dart';
import '../models/fleet_models.dart';
import '../services/fleet_api_service.dart';
import '../utils/ocr_order_validator.dart';
import 'login_screen.dart';

/// Màn hình dành riêng cho Quản lý kho khi đăng nhập trên điện thoại Flutter:
/// Chỉ mở đúng chức năng Quét nhãn giấy OCR / mã QR bằng Google ML Kit -> kiểm duyệt đúng nhãn đơn hàng
/// -> đẩy thẳng vào PostgreSQL và đồng bộ realtime lên Lịch biểu hôm nay trên Web & App Tài xế.
class ManagerOcrShellScreen extends StatefulWidget {
  const ManagerOcrShellScreen({super.key, required this.session});

  final AuthSession session;

  @override
  State<ManagerOcrShellScreen> createState() => _ManagerOcrShellScreenState();
}

class _ManagerOcrShellScreenState extends State<ManagerOcrShellScreen> {
  final ImagePicker _picker = ImagePicker();
  final TextEditingController _rawTextCtrl = TextEditingController();
  final TextEditingController _cargoCtrl = TextEditingController();
  final TextEditingController _weightCtrl = TextEditingController(text: '180');

  bool _isScanning = false;
  bool _isSubmitting = false;
  String? _capturedImagePath;
  String? _detectedSourceType; // "Mã QR / Barcode" | "OCR Văn bản"
  String? _selectedBranchCode; // null = tự nhận từ văn bản OCR, hoặc Q9 / Q1 / Q12
  int? _selectedDriverId; // null = tự nhận theo tên tài xế trong văn bản OCR

  OcrOrderValidationResult? _validation;
  List<FleetMemberSnapshot> _drivers = [];
  final List<OcrPushResult> _recentPushes = [];

  bool get _supportsMlKit =>
      !kIsWeb &&
      (defaultTargetPlatform == TargetPlatform.android ||
          defaultTargetPlatform == TargetPlatform.iOS);

  @override
  void initState() {
    super.initState();
    _rawTextCtrl.addListener(_revalidateLive);
    _cargoCtrl.addListener(_revalidateLive);
    _loadDrivers();
  }

  @override
  void dispose() {
    _rawTextCtrl.removeListener(_revalidateLive);
    _cargoCtrl.removeListener(_revalidateLive);
    _rawTextCtrl.dispose();
    _cargoCtrl.dispose();
    _weightCtrl.dispose();
    super.dispose();
  }

  Future<void> _loadDrivers() async {
    try {
      final snap = await FleetApiService.getFleetSnapshot();
      if (mounted) {
        setState(() => _drivers = snap.fleet);
        _revalidateLive();
      }
    } catch (_) {
      // Validator & Backend đều tự đối chiếu theo 4 tài xế mặc định khi mạng chậm
    }
  }

  void _revalidateLive() {
    if (!mounted) return;
    final raw = _rawTextCtrl.text.trim();
    if (raw.isEmpty) {
      if (_validation != null) setState(() => _validation = null);
      return;
    }

    final result = OcrOrderValidator.analyze(
      rawText: raw,
      drivers: _drivers,
      manualDriverId: _selectedDriverId,
      manualBranchCode: _selectedBranchCode,
      manualCargoNote: _cargoCtrl.text.trim(),
    );

    setState(() => _validation = result);
  }

  Future<void> _scanWithMlKit(ImageSource source) async {
    if (!_supportsMlKit) {
      _showSnack(
        'Google ML Kit Camera chỉ chạy trên điện thoại Android/iOS. Bạn vẫn có thể nhập nhãn đơn hợp lệ vào ô bên dưới!',
        isWarn: true,
      );
      return;
    }

    setState(() => _isScanning = true);
    try {
      final picked = await _picker.pickImage(
        source: source,
        imageQuality: 85,
        maxWidth: 1600,
      );
      if (picked == null) return;

      final inputImage = InputImage.fromFilePath(picked.path);

      // 1. Ưu tiên đọc mã QR / Barcode nếu nhãn thùng hàng có dán mã QR
      String extracted = '';
      String sourceType = 'OCR Văn bản';

      final barcodeScanner = BarcodeScanner();
      try {
        final barcodes = await barcodeScanner.processImage(inputImage);
        for (final bc in barcodes) {
          final val = bc.rawValue?.trim() ?? '';
          if (val.isNotEmpty) {
            extracted = val;
            sourceType = 'Mã QR / Barcode';
            break;
          }
        }
      } finally {
        await barcodeScanner.close();
      }

      // 2. Nếu không có QR -> dùng Google ML Kit Text Recognition đọc chữ in / chữ viết tay trên mảnh giấy dán thùng
      if (extracted.isEmpty) {
        final textRecognizer = TextRecognizer(
          script: TextRecognitionScript.latin,
        );
        try {
          final recognized = await textRecognizer.processImage(inputImage);
          extracted = recognized.text
              .split('\n')
              .map((line) => line.trim())
              .where((line) => line.isNotEmpty)
              .join(' - ');
        } finally {
          await textRecognizer.close();
        }
      }

      if (!mounted) return;

      if (extracted.isEmpty) {
        setState(() {
          _capturedImagePath = picked.path;
          _detectedSourceType = null;
          _rawTextCtrl.clear();
          _selectedBranchCode = null;
          _selectedDriverId = null;
          _validation = const OcrOrderValidationResult(
            isValid: false,
            isBlockedNonOrder: true,
            reason:
                'Không đọc được chữ hoặc mã QR nào trong ảnh — không phải nhãn đơn hàng. Hãy chụp lại rõ nét mảnh giấy dán thùng!',
          );
        });
        _showSnack('❌ Không phát hiện chữ/QR đơn hàng trong ảnh vừa chụp!', isError: true);
        return;
      }

      // 3. Kiểm duyệt chặt xem nội dung vừa quét có thực sự liên quan đến đơn hàng giao nguyên liệu cà phê không!
      final check = OcrOrderValidator.analyze(
        rawText: extracted,
        drivers: _drivers,
      );

      final matchedDriverExistsInDropdown = check.detectedDriverId != null &&
          _drivers.any((d) => d.driverId == check.detectedDriverId);

      setState(() {
        _capturedImagePath = picked.path;
        _detectedSourceType = sourceType;
        _rawTextCtrl.text = extracted;
        _validation = check;

        if (check.isBlockedNonOrder) {
          _selectedBranchCode = null;
          _selectedDriverId = null;
        } else {
          _selectedBranchCode = check.detectedBranchCode;
          _selectedDriverId =
              matchedDriverExistsInDropdown ? check.detectedDriverId : null;
          if (check.detectedWeightKg != null && check.detectedWeightKg! > 0) {
            _weightCtrl.text = check.detectedWeightKg!
                .toStringAsFixed(check.detectedWeightKg! % 1 == 0 ? 0 : 1);
          }
          if (check.detectedCargoFromJson != null &&
              check.detectedCargoFromJson!.isNotEmpty) {
            _cargoCtrl.text = check.detectedCargoFromJson!;
          }
        }
      });

      if (check.isValid) {
        _showSnack('✅ Đã xác thực nhãn đơn hàng ($sourceType)! Bấm Xác nhận để đẩy vào Lịch biểu.');
      } else {
        _showSnack('🚫 Từ chối: ${check.reason}', isError: true);
      }
    } catch (e) {
      _showSnack('Lỗi quét ML Kit: $e', isError: true);
    } finally {
      if (mounted) setState(() => _isScanning = false);
    }
  }

  void _clearCurrentScan() {
    setState(() {
      _capturedImagePath = null;
      _detectedSourceType = null;
      _rawTextCtrl.clear();
      _cargoCtrl.clear();
      _selectedBranchCode = null;
      _selectedDriverId = null;
      _validation = null;
    });
  }

  Future<void> _pushOrderToDatabase() async {
    final raw = _rawTextCtrl.text.trim();
    final check = OcrOrderValidator.analyze(
      rawText: raw,
      drivers: _drivers,
      manualDriverId: _selectedDriverId,
      manualBranchCode: _selectedBranchCode,
      manualCargoNote: _cargoCtrl.text.trim(),
    );

    setState(() => _validation = check);
    if (!check.isValid) {
      _showSnack('🚫 Không thể xác nhận: ${check.reason}', isError: true);
      return;
    }

    setState(() => _isSubmitting = true);
    try {
      final weight = double.tryParse(_weightCtrl.text.trim().replaceAll(',', '.'));
      final res = await FleetApiService.pushOcrScannedOrder(
        rawText: raw,
        driverId: _selectedDriverId ?? check.detectedDriverId,
        branchCode: _selectedBranchCode ?? check.detectedBranchCode,
        cargoDescription:
            _cargoCtrl.text.trim().isEmpty ? null : _cargoCtrl.text.trim(),
        cargoWeightKg: weight,
        scannedBy: widget.session.displayName,
      );

      if (!mounted) return;
      setState(() {
        _recentPushes.insert(0, res);
        _rawTextCtrl.clear();
        _cargoCtrl.clear();
        _capturedImagePath = null;
        _detectedSourceType = null;
        _selectedBranchCode = null;
        _selectedDriverId = null;
        _validation = null;
      });
      _showSnack('🎉 ${res.message}');
    } catch (e) {
      _showSnack('Backend từ chối đơn: $e', isError: true);
    } finally {
      if (mounted) setState(() => _isSubmitting = false);
    }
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
                  : const Color(0xFF00796B),
          duration: const Duration(seconds: 4),
        ),
      );
  }

  @override
  Widget build(BuildContext context) {
    final canSubmit = !_isSubmitting && (_validation?.isValid == true);

    return Scaffold(
      backgroundColor: const Color(0xFFF1F5F9),
      appBar: AppBar(
        title: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              widget.session.displayName,
              style: const TextStyle(fontSize: 16, fontWeight: FontWeight.w700),
            ),
            const Text(
              'Quản lý Kho • Quét nhãn đơn (ML Kit OCR / QR)',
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
      body: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          // 1. Khối nút mở Camera / Thư viện quét ML Kit
          Container(
            padding: const EdgeInsets.all(16),
            decoration: BoxDecoration(
              gradient: const LinearGradient(
                colors: [Color(0xFF0B2434), Color(0xFF00695C)],
                begin: Alignment.topLeft,
                end: Alignment.bottomRight,
              ),
              borderRadius: BorderRadius.circular(16),
            ),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                const Text(
                  '📷 Quét nhãn thùng nguyên liệu cà phê',
                  style: TextStyle(
                    color: Colors.white,
                    fontSize: 16,
                    fontWeight: FontWeight.w800,
                  ),
                ),
                const SizedBox(height: 4),
                const Text(
                  'Hệ thống tự kiểm duyệt nhãn hợp lệ (gồm Chi nhánh Q.9/Q.1/Q.12 + Tài xế hoặc nguyên liệu) và tự động từ chối ảnh/QR không liên quan đến đơn hàng.',
                  style: TextStyle(color: Colors.white70, fontSize: 12.5),
                ),
                const SizedBox(height: 14),
                Row(
                  children: [
                    Expanded(
                      child: FilledButton.icon(
                        onPressed: _isScanning
                            ? null
                            : () => _scanWithMlKit(ImageSource.camera),
                        style: FilledButton.styleFrom(
                          backgroundColor: const Color(0xFF00C4A7),
                          foregroundColor: const Color(0xFF0B2434),
                          padding: const EdgeInsets.symmetric(vertical: 12),
                        ),
                        icon: const Icon(Icons.camera_alt_rounded, size: 19),
                        label: const Text(
                          'Mở Camera quét',
                          style: TextStyle(fontWeight: FontWeight.w800),
                        ),
                      ),
                    ),
                    const SizedBox(width: 10),
                    OutlinedButton.icon(
                      onPressed: _isScanning
                          ? null
                          : () => _scanWithMlKit(ImageSource.gallery),
                      style: OutlinedButton.styleFrom(
                        foregroundColor: Colors.white,
                        side: const BorderSide(color: Colors.white54),
                        padding: const EdgeInsets.symmetric(
                          horizontal: 14,
                          vertical: 12,
                        ),
                      ),
                      icon: const Icon(Icons.photo_library_outlined, size: 18),
                      label: const Text('Ảnh sẵn'),
                    ),
                  ],
                ),
                if (_isScanning) ...[
                  const SizedBox(height: 10),
                  const LinearProgressIndicator(
                    color: Color(0xFF2DD4BF),
                    backgroundColor: Colors.white24,
                  ),
                ],
              ],
            ),
          ),

          const SizedBox(height: 14),

          // 2. Ảnh vừa chụp, Khung kiểm duyệt hợp lệ & Form xác nhận đẩy vào PostgreSQL
          Container(
            padding: const EdgeInsets.all(14),
            decoration: BoxDecoration(
              color: Colors.white,
              borderRadius: BorderRadius.circular(14),
              border: Border.all(
                color: _validation == null
                    ? const Color(0xFFE2E8F0)
                    : _validation!.isValid
                        ? const Color(0xFF6EE7B7)
                        : const Color(0xFFFCA5A5),
                width: _validation == null ? 1 : 1.5,
              ),
            ),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Row(
                  children: [
                    const Expanded(
                      child: Text(
                        'Kết quả nhận diện & Kiểm duyệt đơn',
                        style: TextStyle(
                          fontWeight: FontWeight.w800,
                          fontSize: 14.5,
                        ),
                      ),
                    ),
                    if (_detectedSourceType != null) ...[
                      const SizedBox(width: 8),
                      Container(
                        padding: const EdgeInsets.symmetric(
                          horizontal: 8,
                          vertical: 3,
                        ),
                        decoration: BoxDecoration(
                          color: _validation?.isValid == true
                              ? const Color(0xFFE6F7F4)
                              : const Color(0xFFFEF2F2),
                          borderRadius: BorderRadius.circular(999),
                        ),
                        child: Text(
                          _detectedSourceType!,
                          style: TextStyle(
                            color: _validation?.isValid == true
                                ? const Color(0xFF00796B)
                                : const Color(0xFFB91C1C),
                            fontSize: 11,
                            fontWeight: FontWeight.w700,
                          ),
                        ),
                      ),
                    ],
                  ],
                ),

                if (_capturedImagePath != null && !kIsWeb) ...[
                  const SizedBox(height: 10),
                  ClipRRect(
                    borderRadius: BorderRadius.circular(10),
                    child: Image.file(
                      File(_capturedImagePath!),
                      height: 140,
                      width: double.infinity,
                      fit: BoxFit.cover,
                    ),
                  ),
                ],

                // Khung báo kết quả kiểm duyệt hợp lệ / từ chối ảnh linh tinh
                if (_validation != null) ...[
                  const SizedBox(height: 10),
                  _buildValidationBanner(_validation!),
                ],

                const SizedBox(height: 10),
                TextField(
                  controller: _rawTextCtrl,
                  maxLines: 3,
                  decoration: InputDecoration(
                    labelText: 'Nội dung quét từ nhãn giấy / QR *',
                    hintText:
                        'VD: Tài xế Hùng - Quận 9 - 30kg hạt Arabica, 10 thùng sữa tươi',
                    border: OutlineInputBorder(
                      borderRadius: BorderRadius.circular(10),
                    ),
                    isDense: true,
                  ),
                ),
                const SizedBox(height: 10),
                Row(
                  children: [
                    Expanded(
                      child: DropdownButtonFormField<int?>(
                        key: ValueKey<int?>(_selectedDriverId),
                        initialValue: _selectedDriverId,
                        isExpanded: true,
                        decoration: InputDecoration(
                          labelText: 'Tài xế (tự nhận)',
                          border: OutlineInputBorder(
                            borderRadius: BorderRadius.circular(10),
                          ),
                          isDense: true,
                        ),
                        items: [
                          const DropdownMenuItem<int?>(
                            value: null,
                            child: Text('Tự nhận theo nhãn'),
                          ),
                          ..._drivers.map(
                            (d) => DropdownMenuItem<int?>(
                              value: d.driverId,
                              child: Text(
                                d.driverName,
                                overflow: TextOverflow.ellipsis,
                              ),
                            ),
                          ),
                        ],
                        onChanged: (v) {
                          setState(() => _selectedDriverId = v);
                          _revalidateLive();
                        },
                      ),
                    ),
                    const SizedBox(width: 8),
                    Expanded(
                      child: DropdownButtonFormField<String?>(
                        key: ValueKey<String?>(_selectedBranchCode),
                        initialValue: _selectedBranchCode,
                        isExpanded: true,
                        decoration: InputDecoration(
                          labelText: 'Chi nhánh (tự nhận)',
                          border: OutlineInputBorder(
                            borderRadius: BorderRadius.circular(10),
                          ),
                          isDense: true,
                        ),
                        items: const [
                          DropdownMenuItem<String?>(
                            value: null,
                            child: Text('Tự nhận theo nhãn'),
                          ),
                          DropdownMenuItem<String?>(
                            value: 'Q9',
                            child: Text('Quận 9'),
                          ),
                          DropdownMenuItem<String?>(
                            value: 'Q1',
                            child: Text('Quận 1'),
                          ),
                          DropdownMenuItem<String?>(
                            value: 'Q12',
                            child: Text('Quận 12'),
                          ),
                        ],
                        onChanged: (v) {
                          setState(() => _selectedBranchCode = v);
                          _revalidateLive();
                        },
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 10),
                Row(
                  children: [
                    Expanded(
                      flex: 2,
                      child: TextField(
                        controller: _cargoCtrl,
                        decoration: InputDecoration(
                          labelText: 'Ghi chú nguyên liệu (tùy chọn)',
                          border: OutlineInputBorder(
                            borderRadius: BorderRadius.circular(10),
                          ),
                          isDense: true,
                        ),
                      ),
                    ),
                    const SizedBox(width: 8),
                    Expanded(
                      child: TextField(
                        controller: _weightCtrl,
                        keyboardType: const TextInputType.numberWithOptions(
                          decimal: true,
                        ),
                        decoration: InputDecoration(
                          labelText: 'Kg',
                          border: OutlineInputBorder(
                            borderRadius: BorderRadius.circular(10),
                          ),
                          isDense: true,
                        ),
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 12),
                SizedBox(
                  width: double.infinity,
                  child: FilledButton.icon(
                    onPressed: canSubmit ? _pushOrderToDatabase : null,
                    style: FilledButton.styleFrom(
                      backgroundColor: const Color(0xFF00A88F),
                      disabledBackgroundColor: const Color(0xFFCBD5E1),
                      foregroundColor: Colors.white,
                      padding: const EdgeInsets.symmetric(vertical: 13),
                      shape: RoundedRectangleBorder(
                        borderRadius: BorderRadius.circular(11),
                      ),
                    ),
                    icon: _isSubmitting
                        ? const SizedBox(
                            width: 16,
                            height: 16,
                            child: CircularProgressIndicator(
                              strokeWidth: 2,
                              color: Colors.white,
                            ),
                          )
                        : Icon(
                            canSubmit
                                ? Icons.cloud_upload_outlined
                                : Icons.block_rounded,
                            size: 19,
                          ),
                    label: Text(
                      _isSubmitting
                          ? 'Đang đẩy đơn lên hệ thống...'
                          : canSubmit
                              ? 'Xác nhận đẩy đơn vào Lịch biểu hôm nay'
                              : 'Cần quét đúng nhãn đơn hàng để xác nhận',
                      style: const TextStyle(fontWeight: FontWeight.w800),
                    ),
                  ),
                ),
              ],
            ),
          ),

          const SizedBox(height: 16),

          // 3. Lịch sử các đơn vừa quét trong ca
          Text(
            'Đơn vừa quét trong ca (${_recentPushes.length})',
            style: const TextStyle(
              fontWeight: FontWeight.w800,
              fontSize: 15,
              color: Color(0xFF0F172A),
            ),
          ),
          const SizedBox(height: 8),
          if (_recentPushes.isEmpty)
            Container(
              padding: const EdgeInsets.all(16),
              decoration: BoxDecoration(
                color: Colors.white,
                borderRadius: BorderRadius.circular(12),
                border: Border.all(color: const Color(0xFFE2E8F0)),
              ),
              child: const Text(
                'Chưa có đơn nào được quét trong phiên này. Sau khi xác nhận, đơn sẽ hiện tức thì trên Lịch biểu Web và App Tài xế.',
                style: TextStyle(fontSize: 12.5, color: Color(0xFF64748B)),
              ),
            )
          else
            ..._recentPushes.map(
              (item) => Container(
                margin: const EdgeInsets.only(bottom: 8),
                padding: const EdgeInsets.all(12),
                decoration: BoxDecoration(
                  color: Colors.white,
                  borderRadius: BorderRadius.circular(12),
                  border: Border.all(color: const Color(0xFFA7F3D0)),
                ),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Row(
                      children: [
                        Text(
                          item.orderCode,
                          style: const TextStyle(
                            fontWeight: FontWeight.w800,
                            color: Color(0xFF00796B),
                          ),
                        ),
                        const SizedBox(width: 8),
                        Expanded(
                          child: Text(
                            '→ ${item.assignedDriverName}${item.vehiclePlate.isNotEmpty ? " (${item.vehiclePlate})" : ""} • ${item.branchName}',
                            style: const TextStyle(
                              fontWeight: FontWeight.w700,
                              fontSize: 13,
                            ),
                            overflow: TextOverflow.ellipsis,
                          ),
                        ),
                        Text(
                          item.recordedDateVn.isNotEmpty
                              ? '${item.scannedAtVn} • ${item.recordedDateVn}'
                              : item.scannedAtVn,
                          style: const TextStyle(
                            fontSize: 11,
                            color: Color(0xFF64748B),
                          ),
                        ),
                      ],
                    ),
                    const SizedBox(height: 4),
                    Text(
                      '☕ ${item.cargoDescription} (${item.cargoWeightKg.toStringAsFixed(0)} kg)',
                      style: const TextStyle(
                        fontSize: 12.5,
                        color: Color(0xFF334155),
                      ),
                    ),
                  ],
                ),
              ),
            ),
        ],
      ),
    );
  }

  Widget _buildValidationBanner(OcrOrderValidationResult check) {
    final isOk = check.isValid;
    return Container(
      width: double.infinity,
      padding: const EdgeInsets.all(11),
      decoration: BoxDecoration(
        color: isOk ? const Color(0xFFECFDF5) : const Color(0xFFFEF2F2),
        borderRadius: BorderRadius.circular(11),
        border: Border.all(
          color: isOk ? const Color(0xFF6EE7B7) : const Color(0xFFFCA5A5),
        ),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Icon(
                isOk ? Icons.verified_rounded : Icons.gpp_bad_rounded,
                size: 19,
                color: isOk ? const Color(0xFF059669) : const Color(0xFFDC2626),
              ),
              const SizedBox(width: 8),
              Expanded(
                child: Text(
                  check.reason,
                  style: TextStyle(
                    fontSize: 12.5,
                    fontWeight: FontWeight.w700,
                    color: isOk
                        ? const Color(0xFF065F46)
                        : const Color(0xFF991B1B),
                  ),
                ),
              ),
            ],
          ),
          if (check.matchedSignals.isNotEmpty) ...[
            const SizedBox(height: 6),
            Wrap(
              spacing: 6,
              runSpacing: 4,
              children: check.matchedSignals
                  .map(
                    (sig) => Container(
                      padding: const EdgeInsets.symmetric(
                        horizontal: 8,
                        vertical: 2,
                      ),
                      decoration: BoxDecoration(
                        color: isOk
                            ? const Color(0xFFD1FAE5)
                            : const Color(0xFFFEE2E2),
                        borderRadius: BorderRadius.circular(999),
                      ),
                      child: Text(
                        '✓ $sig',
                        style: TextStyle(
                          fontSize: 11,
                          fontWeight: FontWeight.w700,
                          color: isOk
                              ? const Color(0xFF047857)
                              : const Color(0xFFB91C1C),
                        ),
                      ),
                    ),
                  )
                  .toList(),
            ),
          ],
          if (!isOk) ...[
            const SizedBox(height: 6),
            Align(
              alignment: Alignment.centerRight,
              child: TextButton.icon(
                onPressed: _clearCurrentScan,
                style: TextButton.styleFrom(
                  foregroundColor: const Color(0xFFB91C1C),
                  padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 2),
                  minimumSize: Size.zero,
                  tapTargetSize: MaterialTapTargetSize.shrinkWrap,
                ),
                icon: const Icon(Icons.cleaning_services_outlined, size: 15),
                label: const Text(
                  'Xóa & Quét lại',
                  style: TextStyle(fontSize: 12, fontWeight: FontWeight.w700),
                ),
              ),
            ),
          ],
        ],
      ),
    );
  }
}
