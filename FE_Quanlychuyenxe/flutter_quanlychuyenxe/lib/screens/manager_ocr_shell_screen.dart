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
import '../widgets/laptop_camera_scanner.dart';
import 'login_screen.dart';

/// Màn hình Quét Hóa Đơn / Nhãn Thùng Hàng dành cho Quản lý kho:
/// - Dùng chung 100% logic & Bộ khung Chi tiết Hóa đơn cho CẢ Camera Điện thoại (Google ML Kit) lẫn Camera Laptop (Webcam Web OCR/QR).
/// - Hỗ trợ chế độ Quét Tự Động (Auto-Scan), tự lọc bỏ các dòng không liên quan và bắt buộc có CẢ Quận giao + Tên Tài xế hợp lệ.
class ManagerOcrShellScreen extends StatefulWidget {
  const ManagerOcrShellScreen({super.key, required this.session});

  final AuthSession session;

  @override
  State<ManagerOcrShellScreen> createState() => _ManagerOcrShellScreenState();
}

class _ManagerOcrShellScreenState extends State<ManagerOcrShellScreen> {
  final ImagePicker _picker = ImagePicker();

  // Văn bản gốc từ Camera (điện thoại hoặc laptop)
  final TextEditingController _rawTextCtrl = TextEditingController();

  // Các ô dữ liệu trong Bộ khung Chi tiết Hóa đơn (tự tổng hợp sau khi lọc dòng rác)
  final TextEditingController _companyCtrl = TextEditingController();
  final TextEditingController _addressCtrl = TextEditingController();
  final TextEditingController _phoneCtrl = TextEditingController();
  final TextEditingController _cargoCtrl = TextEditingController();
  final TextEditingController _weightCtrl = TextEditingController(text: '180');

  bool _isScanning = false;
  bool _isSubmitting = false;
  bool _autoScanEnabled = true;
  bool _webCameraOpen = false;
  String _activeCameraMode =
      supportsLaptopWebCamera ? 'laptop' : 'phone'; // 'laptop' | 'phone'
  bool _isApplyingProgrammaticUpdate = false;

  String? _capturedImagePath;
  String? _detectedSourceType;
  String? _selectedBranchCode;
  int? _selectedDriverId;

  OcrOrderValidationResult? _validation;
  List<FleetMemberSnapshot> _drivers = [];
  final List<OcrPushResult> _recentPushes = [];

  bool get _supportsMobileMlKit =>
      !kIsWeb &&
      (defaultTargetPlatform == TargetPlatform.android ||
          defaultTargetPlatform == TargetPlatform.iOS);

  static const _quickTestScenarios = [
    (
      label: '✅ Hóa đơn + dòng rác',
      source: 'Mẫu test hóa đơn đầy đủ',
      text: 'Công ty TNHH Cà Phê Phin Việt - Chi nhánh Quận 9\n'
          'Địa chỉ: 188 Lê Văn Việt, P. Hiệp Phú, Quận 9, TP.HCM\n'
          'SĐT: 0903100009\n'
          'Tài xế: Nguyễn Văn Hùng (51C-456.78)\n'
          '20kg hạt Arabica rang mộc\n'
          '10kg Robusta Honey, 10 thùng sữa tươi thanh trùng\n'
          'WIFI: CafeFree2027\n'
          'Tổng tiền: 0đ - VAT 8%\n'
          'Cảm ơn quý khách hẹn gặp lại!'
    ),
    (
      label: '✅ Giấy dán thùng Q.1',
      source: 'Mẫu test nhãn giấy viết tay',
      text: 'Quán Cà Phê Phin Việt Q1\n'
          'Đ/c: 88 Lê Lợi, Bến Nghé, Quận 1\n'
          'Tài xế Tuấn - 25kg hạt Espresso Blend, 12 thùng sữa yến mạch\n'
          'Thu ngân: Lan Anh'
    ),
    (
      label: '❌ Thiếu tài xế',
      source: 'Mẫu test thiếu tài xế',
      text: 'Giao Chi nhánh Quận 12\n'
          '20kg hạt Robusta, 8 thùng syrup đào'
    ),
    (
      label: '❌ QR / Rác linh tinh',
      source: 'Mẫu test ảnh không liên quan',
      text: 'https://shopee.vn/khuyen-mai-soc\n'
          'Nước tinh khiết Aquafina 500ml - HSD 2027'
    ),
  ];

  @override
  void initState() {
    super.initState();
    _rawTextCtrl.addListener(_onManualFieldChanged);
    _companyCtrl.addListener(_onManualFieldChanged);
    _addressCtrl.addListener(_onManualFieldChanged);
    _phoneCtrl.addListener(_onManualFieldChanged);
    _cargoCtrl.addListener(_onManualFieldChanged);
    _loadDrivers();
  }

  @override
  void dispose() {
    _rawTextCtrl.dispose();
    _companyCtrl.dispose();
    _addressCtrl.dispose();
    _phoneCtrl.dispose();
    _cargoCtrl.dispose();
    _weightCtrl.dispose();
    super.dispose();
  }

  Future<void> _loadDrivers() async {
    try {
      final snap = await FleetApiService.getFleetSnapshot();
      if (mounted) {
        setState(() => _drivers = snap.fleet);
        if (_rawTextCtrl.text.trim().isNotEmpty) {
          _revalidateLive();
        }
      }
    } catch (_) {
      // Bộ kiểm duyệt vẫn có sẵn 4 tài xế mặc định của kho khi mạng chậm
    }
  }

  void _onManualFieldChanged() {
    if (_isApplyingProgrammaticUpdate) return;
    _revalidateLive();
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
      manualCompanyName: _companyCtrl.text.trim(),
      manualDeliveryAddress: _addressCtrl.text.trim(),
      manualPhone: _phoneCtrl.text.trim(),
      manualCargoNote: _cargoCtrl.text.trim(),
    );

    setState(() => _validation = result);
  }

  /// Hàm xử lý tập trung dùng chung cho CẢ Camera Điện thoại, Camera Laptop, Ảnh có sẵn và Mẫu test!
  void _applyScannedText(
    String extracted,
    String sourceType, {
    String? imagePath,
    bool isAutoScan = false,
  }) {
    final cleaned = extracted.trim();
    if (cleaned.isEmpty) {
      if (isAutoScan) return;
      setState(() {
        _capturedImagePath = imagePath;
        _detectedSourceType = null;
        _validation = const OcrOrderValidationResult(
          isValid: false,
          isBlockedNonOrder: true,
          reason:
              'Không đọc được chữ hoặc mã QR nào trong ảnh — không phải hóa đơn giao hàng. Hãy đưa phiếu lại gần hơn!',
        );
      });
      _showSnack('❌ Không phát hiện chữ/QR hóa đơn trong ảnh!', isError: true);
      return;
    }

    final check = OcrOrderValidator.analyze(
      rawText: cleaned,
      drivers: _drivers,
    );

    // Ở chế độ tự động quét liên tục trên Camera Laptop: nếu khung hình mờ chưa ra thông tin đơn thì tiếp tục quét ngầm
    if (isAutoScan && !check.isValid && !check.isBlockedNonOrder && check.matchedSignals.isEmpty) {
      return;
    }

    final matchedDriverInList = check.detectedDriverId != null &&
        _drivers.any((d) => d.driverId == check.detectedDriverId);

    _isApplyingProgrammaticUpdate = true;
    try {
      _rawTextCtrl.text = cleaned;

      final inv = check.invoice;
      if (inv != null && !check.isBlockedNonOrder) {
        _companyCtrl.text = inv.companyName;
        _addressCtrl.text = inv.deliveryAddress;
        _phoneCtrl.text = inv.customerPhone;
        _cargoCtrl.text = inv.cargoSummary;
        _weightCtrl.text = inv.totalWeightKg
            .toStringAsFixed(inv.totalWeightKg % 1 == 0 ? 0 : 1);
      } else if (check.isBlockedNonOrder) {
        _companyCtrl.clear();
        _addressCtrl.clear();
        _phoneCtrl.clear();
        _cargoCtrl.clear();
      }
    } finally {
      _isApplyingProgrammaticUpdate = false;
    }

    setState(() {
      _capturedImagePath = imagePath;
      _detectedSourceType = sourceType;
      _validation = check;
      if (check.isBlockedNonOrder) {
        _selectedBranchCode = null;
        _selectedDriverId = null;
      } else {
        _selectedBranchCode = check.detectedBranchCode;
        _selectedDriverId = matchedDriverInList ? check.detectedDriverId : null;
      }
      // Nếu Camera Web tự động quét trúng hóa đơn hợp lệ -> khóa gọn khung kết quả ngay!
      if (isAutoScan && check.isValid && _webCameraOpen) {
        _webCameraOpen = false;
      }
    });

    if (check.isValid) {
      final filteredNote = check.ignoredLines.isNotEmpty
          ? ' (đã lọc bỏ ${check.ignoredLines.length} dòng không liên quan)'
          : '';
      _showSnack('✅ Đã tổng hợp Hóa đơn từ $sourceType$filteredNote!');
    } else if (!isAutoScan || check.isBlockedNonOrder) {
      _showSnack('🚫 Từ chối: ${check.reason}', isError: true);
    }
  }

  // ================= QUÉT CAMERA ĐIỆN THOẠI (GOOGLE ML KIT) =================
  Future<void> _scanWithPhoneMlKit(
    ImageSource source, {
    CameraDevice preferredCameraDevice = CameraDevice.rear,
  }) async {
    setState(() => _isScanning = true);
    try {
      final picked = await _picker.pickImage(
        source: source,
        preferredCameraDevice: preferredCameraDevice,
        imageQuality: 85,
        maxWidth: 1600,
      );
      if (picked == null) return;

      final inputImage = InputImage.fromFilePath(picked.path);
      String extracted = '';
      String sourceType = 'OCR Văn bản (Camera Điện thoại)';

      final barcodeScanner = BarcodeScanner();
      try {
        final barcodes = await barcodeScanner.processImage(inputImage);
        for (final bc in barcodes) {
          final val = bc.rawValue?.trim() ?? '';
          if (val.isNotEmpty) {
            extracted = val;
            sourceType = 'Mã QR (Camera Điện thoại)';
            break;
          }
        }
      } finally {
        await barcodeScanner.close();
      }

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
              .join('\n');
        } finally {
          await textRecognizer.close();
        }
      }

      if (!mounted) return;
      _applyScannedText(extracted, sourceType, imagePath: picked.path);
    } catch (e) {
      _showSnack('Lỗi quét ML Kit: $e', isError: true);
    } finally {
      if (mounted) setState(() => _isScanning = false);
    }
  }

  // ================= QUÉT ẢNH TỪ FILE TRÊN LAPTOP (FLUTTER WEB) =================
  Future<void> _scanImageOnLaptop() async {
    setState(() => _isScanning = true);
    try {
      final picked = await _picker.pickImage(source: ImageSource.gallery);
      if (picked == null) return;
      final bytes = await picked.readAsBytes();
      final result = await scanLaptopImageBytes(bytes);
      if (!mounted) return;
      if (result == null) {
        _showSnack('Không đọc được ảnh vừa chọn trên Laptop.', isWarn: true);
        return;
      }
      _applyScannedText(result.text, result.sourceType);
    } catch (e) {
      _showSnack('Lỗi nhận diện ảnh trên Laptop: $e', isError: true);
    } finally {
      if (mounted) setState(() => _isScanning = false);
    }
  }

  void _clearCurrentScan() {
    _isApplyingProgrammaticUpdate = true;
    try {
      _rawTextCtrl.clear();
      _companyCtrl.clear();
      _addressCtrl.clear();
      _phoneCtrl.clear();
      _cargoCtrl.clear();
      _weightCtrl.text = '180';
    } finally {
      _isApplyingProgrammaticUpdate = false;
    }

    setState(() {
      _capturedImagePath = null;
      _detectedSourceType = null;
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
      manualCompanyName: _companyCtrl.text.trim(),
      manualDeliveryAddress: _addressCtrl.text.trim(),
      manualPhone: _phoneCtrl.text.trim(),
      manualCargoNote: _cargoCtrl.text.trim(),
    );

    setState(() => _validation = check);
    if (!check.isValid || check.invoice == null) {
      _showSnack('🚫 Không thể xác nhận: ${check.reason}', isError: true);
      return;
    }

    final inv = check.invoice!;
    setState(() => _isSubmitting = true);
    try {
      final weight =
          double.tryParse(_weightCtrl.text.trim().replaceAll(',', '.')) ??
              inv.totalWeightKg;

      final res = await FleetApiService.pushOcrScannedOrder(
        rawText: raw,
        driverId: _selectedDriverId ?? inv.driverId,
        branchCode: _selectedBranchCode ?? inv.branchCode,
        customerName:
            _companyCtrl.text.trim().isNotEmpty ? _companyCtrl.text.trim() : inv.companyName,
        deliveryAddress:
            _addressCtrl.text.trim().isNotEmpty ? _addressCtrl.text.trim() : inv.deliveryAddress,
        customerPhone:
            _phoneCtrl.text.trim().isNotEmpty ? _phoneCtrl.text.trim() : inv.customerPhone,
        cargoDescription:
            _cargoCtrl.text.trim().isNotEmpty ? _cargoCtrl.text.trim() : inv.cargoSummary,
        cargoWeightKg: weight,
        scannedBy: widget.session.displayName,
      );

      if (!mounted) return;
      _clearCurrentScan();
      setState(() {
        _recentPushes.insert(0, res);
      });
      _showSnack('🎉 ${res.message}');

      // Nếu đang bật tự động quét trên Web -> mở sẵn Camera cho thùng tiếp theo
      if (_autoScanEnabled && supportsLaptopWebCamera) {
        setState(() => _webCameraOpen = true);
      }
    } catch (e) {
      _showSnack('Backend từ chối hóa đơn: $e', isError: true);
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
    final ignoredLines = _validation?.ignoredLines ?? const <String>[];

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
            Text(
              supportsLaptopWebCamera
                  ? 'Quản lý Kho • Camera Laptop & Bộ khung Hóa đơn OCR'
                  : 'Quản lý Kho • Camera Điện thoại & Bộ khung Hóa đơn OCR',
              style: const TextStyle(fontSize: 11.5, color: Colors.white70),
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
        padding: const EdgeInsets.all(14),
        children: [
          // 1. KHỐI CAMERA QUÉT TỰ ĐỘNG (ÁP DỤNG ĐỒNG BỘ CHO CẢ CAMERA ĐIỆN THOẠI & CAMERA LAPTOP)
          Container(
            padding: const EdgeInsets.all(15),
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
                Row(
                  children: [
                    const Expanded(
                      child: Text(
                        '📷 Quét Hóa đơn / Nhãn thùng hàng (Tự động)',
                        style: TextStyle(
                          color: Colors.white,
                          fontSize: 15.5,
                          fontWeight: FontWeight.w800,
                        ),
                      ),
                    ),
                    FilterChip(
                      label: Text(
                        _autoScanEnabled ? 'Tự động: BẬT' : 'Tự động: Tắt',
                        style: TextStyle(
                          fontSize: 11,
                          fontWeight: FontWeight.w800,
                          color: _autoScanEnabled
                              ? const Color(0xFF0B2434)
                              : Colors.white,
                        ),
                      ),
                      selected: _autoScanEnabled,
                      selectedColor: const Color(0xFF2DD4BF),
                      backgroundColor: Colors.white12,
                      side: const BorderSide(color: Colors.white38),
                      visualDensity: VisualDensity.compact,
                      onSelected: (v) => setState(() => _autoScanEnabled = v),
                    ),
                  ],
                ),
                const SizedBox(height: 4),
                const Text(
                  'Tự động đọc OCR / QR từ Camera Điện thoại hoặc Webcam Laptop → lọc bỏ dòng rác → tổng hợp vào Bộ khung Hóa đơn (bắt buộc có đủ Quận giao + Tên tài xế).',
                  style: TextStyle(color: Colors.white70, fontSize: 12),
                ),
                const SizedBox(height: 12),

                // Bộ 2 nút chuyển đổi qua lại: 💻 Camera Laptop <-> 📱 Camera Điện thoại + 🖼️ Ảnh
                Row(
                  children: [
                    Expanded(
                      child: FilledButton.icon(
                        onPressed: _isScanning
                            ? null
                            : () {
                                if (supportsLaptopWebCamera) {
                                  setState(() {
                                    if (_webCameraOpen &&
                                        _activeCameraMode == 'laptop') {
                                      _webCameraOpen = false;
                                    } else {
                                      _activeCameraMode = 'laptop';
                                      _webCameraOpen = true;
                                    }
                                  });
                                } else if (_supportsMobileMlKit) {
                                  setState(() => _activeCameraMode = 'laptop');
                                  _scanWithPhoneMlKit(
                                    ImageSource.camera,
                                    preferredCameraDevice: CameraDevice.front,
                                  );
                                }
                              },
                        style: FilledButton.styleFrom(
                          backgroundColor:
                              (_webCameraOpen && _activeCameraMode == 'laptop')
                                  ? const Color(0xFFEF4444)
                                  : _activeCameraMode == 'laptop'
                                      ? const Color(0xFF00C4A7)
                                      : const Color(0xFF1E3A4C),
                          foregroundColor:
                              (_webCameraOpen && _activeCameraMode == 'laptop')
                                  ? Colors.white
                                  : _activeCameraMode == 'laptop'
                                      ? const Color(0xFF0B2434)
                                      : Colors.white,
                          padding: const EdgeInsets.symmetric(
                            horizontal: 8,
                            vertical: 11,
                          ),
                        ),
                        icon: Icon(
                          (_webCameraOpen && _activeCameraMode == 'laptop')
                              ? Icons.videocam_off_rounded
                              : Icons.laptop_mac_rounded,
                          size: 17,
                        ),
                        label: Text(
                          (_webCameraOpen && _activeCameraMode == 'laptop')
                              ? 'Tắt Cam Laptop'
                              : 'Cam Laptop',
                          style: const TextStyle(
                            fontWeight: FontWeight.w800,
                            fontSize: 12.5,
                          ),
                          overflow: TextOverflow.ellipsis,
                        ),
                      ),
                    ),
                    const SizedBox(width: 8),
                    Expanded(
                      child: FilledButton.icon(
                        onPressed: _isScanning
                            ? null
                            : () {
                                if (_supportsMobileMlKit) {
                                  setState(() => _activeCameraMode = 'phone');
                                  _scanWithPhoneMlKit(
                                    ImageSource.camera,
                                    preferredCameraDevice: CameraDevice.rear,
                                  );
                                } else if (supportsLaptopWebCamera) {
                                  setState(() {
                                    if (_webCameraOpen &&
                                        _activeCameraMode == 'phone') {
                                      _webCameraOpen = false;
                                    } else {
                                      _activeCameraMode = 'phone';
                                      _webCameraOpen = true;
                                    }
                                  });
                                }
                              },
                        style: FilledButton.styleFrom(
                          backgroundColor:
                              (_webCameraOpen && _activeCameraMode == 'phone')
                                  ? const Color(0xFFEF4444)
                                  : _activeCameraMode == 'phone'
                                      ? const Color(0xFF00C4A7)
                                      : const Color(0xFF1E3A4C),
                          foregroundColor:
                              (_webCameraOpen && _activeCameraMode == 'phone')
                                  ? Colors.white
                                  : _activeCameraMode == 'phone'
                                      ? const Color(0xFF0B2434)
                                      : Colors.white,
                          padding: const EdgeInsets.symmetric(
                            horizontal: 8,
                            vertical: 11,
                          ),
                        ),
                        icon: Icon(
                          (_webCameraOpen && _activeCameraMode == 'phone')
                              ? Icons.videocam_off_rounded
                              : Icons.phone_android_rounded,
                          size: 17,
                        ),
                        label: Text(
                          (_webCameraOpen && _activeCameraMode == 'phone')
                              ? 'Tắt Cam ĐT'
                              : 'Cam Điện thoại',
                          style: const TextStyle(
                            fontWeight: FontWeight.w800,
                            fontSize: 12.5,
                          ),
                          overflow: TextOverflow.ellipsis,
                        ),
                      ),
                    ),
                    const SizedBox(width: 8),
                    OutlinedButton(
                      onPressed: _isScanning
                          ? null
                          : () {
                              if (supportsLaptopWebCamera) {
                                _scanImageOnLaptop();
                              } else if (_supportsMobileMlKit) {
                                _scanWithPhoneMlKit(ImageSource.gallery);
                              }
                            },
                      style: OutlinedButton.styleFrom(
                        foregroundColor: Colors.white,
                        side: const BorderSide(color: Colors.white54),
                        padding: const EdgeInsets.symmetric(
                          horizontal: 11,
                          vertical: 11,
                        ),
                        minimumSize: Size.zero,
                      ),
                      child: const Icon(Icons.photo_library_outlined, size: 19),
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

                // Khung Camera trực tiếp trên Web (tự chuyển đổi mượt giữa Camera Laptop ↔ Camera Điện thoại / Camera sau)
                if (supportsLaptopWebCamera && _webCameraOpen) ...[
                  const SizedBox(height: 12),
                  LaptopCameraScannerView(
                    autoScan: _autoScanEnabled,
                    cameraMode: _activeCameraMode,
                    onScanResult: (text, src, {required bool isAuto}) {
                      _applyScannedText(text, src, isAutoScan: isAuto);
                    },
                    onError: (msg) => _showSnack(msg, isWarn: true),
                    onClose: () => setState(() => _webCameraOpen = false),
                  ),
                ],

                // Hàng chip mẫu test nhanh nhiều trường hợp (kiểm chứng lọc rác, thiếu tài xế, rác)
                const SizedBox(height: 12),
                const Text(
                  '🧪 Trường hợp test nhanh (kiểm chứng lọc rác & bắt buộc Quận + Tài xế):',
                  style: TextStyle(
                    color: Colors.white70,
                    fontSize: 11.5,
                    fontWeight: FontWeight.w600,
                  ),
                ),
                const SizedBox(height: 6),
                Wrap(
                  spacing: 6,
                  runSpacing: 6,
                  children: [
                    for (final sc in _quickTestScenarios)
                      ActionChip(
                        label: Text(
                          sc.label,
                          style: const TextStyle(
                            fontSize: 11,
                            fontWeight: FontWeight.w700,
                            color: Color(0xFF0F172A),
                          ),
                        ),
                        backgroundColor: Colors.white.withValues(alpha: 0.92),
                        visualDensity: VisualDensity.compact,
                        onPressed: () => _applyScannedText(sc.text, sc.source),
                      ),
                  ],
                ),
              ],
            ),
          ),

          const SizedBox(height: 14),

          // 2. BỘ KHUNG CHI TIẾT HÓA ĐƠN GIAO HÀNG (STRUCTURED INVOICE FRAME)
          Container(
            decoration: BoxDecoration(
              color: Colors.white,
              borderRadius: BorderRadius.circular(16),
              border: Border.all(
                color: _validation == null
                    ? const Color(0xFFCBD5E1)
                    : _validation!.isValid
                        ? const Color(0xFF10B981)
                        : const Color(0xFFEF4444),
                width: _validation == null ? 1 : 1.6,
              ),
              boxShadow: const [
                BoxShadow(
                  color: Color(0x0E0F172A),
                  blurRadius: 12,
                  offset: Offset(0, 4),
                ),
              ],
            ),
            clipBehavior: Clip.antiAlias,
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                // Đầu phiếu Hóa đơn
                Container(
                  width: double.infinity,
                  padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 11),
                  color: _validation == null
                      ? const Color(0xFFF8FAFC)
                      : _validation!.isValid
                          ? const Color(0xFFECFDF5)
                          : const Color(0xFFFEF2F2),
                  child: Row(
                    children: [
                      Icon(
                        Icons.receipt_long_rounded,
                        size: 20,
                        color: _validation == null
                            ? const Color(0xFF0F172A)
                            : _validation!.isValid
                                ? const Color(0xFF059669)
                                : const Color(0xFFDC2626),
                      ),
                      const SizedBox(width: 8),
                      Expanded(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            const Text(
                              'CHI TIẾT HÓA ĐƠN GIAO NGUYÊN LIỆU',
                              style: TextStyle(
                                fontWeight: FontWeight.w900,
                                fontSize: 13.5,
                                color: Color(0xFF0F172A),
                              ),
                            ),
                            Text(
                              _validation?.invoice?.orderCodeHint != null
                                  ? 'Mã phiếu: ${_validation!.invoice!.orderCodeHint} • ${_detectedSourceType ?? ""}'
                                  : _detectedSourceType != null
                                      ? 'Nguồn: $_detectedSourceType'
                                      : 'Quét Camera hoặc chọn ảnh để tự điền khung hóa đơn',
                              style: const TextStyle(
                                fontSize: 11.5,
                                color: Color(0xFF64748B),
                              ),
                            ),
                          ],
                        ),
                      ),
                      Container(
                        padding: const EdgeInsets.symmetric(
                          horizontal: 9,
                          vertical: 4,
                        ),
                        decoration: BoxDecoration(
                          color: _validation == null
                              ? const Color(0xFFE2E8F0)
                              : _validation!.isValid
                                  ? const Color(0xFF059669)
                                  : const Color(0xFFDC2626),
                          borderRadius: BorderRadius.circular(999),
                        ),
                        child: Text(
                          _validation == null
                              ? 'CHỜ QUÉT'
                              : _validation!.isValid
                                  ? 'HỢP LỆ'
                                  : 'TỪ CHỐI',
                          style: TextStyle(
                            color: _validation == null
                                ? const Color(0xFF475569)
                                : Colors.white,
                            fontSize: 10.5,
                            fontWeight: FontWeight.w800,
                          ),
                        ),
                      ),
                    ],
                  ),
                ),

                Padding(
                  padding: const EdgeInsets.all(14),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      if (_capturedImagePath != null && !kIsWeb) ...[
                        ClipRRect(
                          borderRadius: BorderRadius.circular(10),
                          child: Image.file(
                            File(_capturedImagePath!),
                            height: 130,
                            width: double.infinity,
                            fit: BoxFit.cover,
                          ),
                        ),
                        const SizedBox(height: 10),
                      ],

                      if (_validation != null) ...[
                        _buildValidationBanner(_validation!),
                        const SizedBox(height: 12),
                      ],

                      // Ô 1: Tên Công ty / Quán cà phê nhận hàng
                      TextField(
                        controller: _companyCtrl,
                        decoration: InputDecoration(
                          labelText: 'Tên Công ty / Quán cà phê nhận *',
                          prefixIcon: const Icon(Icons.storefront_outlined, size: 19),
                          border: OutlineInputBorder(
                            borderRadius: BorderRadius.circular(10),
                          ),
                          isDense: true,
                        ),
                      ),
                      const SizedBox(height: 10),

                      // Ô 2 & 3: Quận giao hàng + Tài xế phụ trách (BẮT BUỘC ĐỦ CẢ 2!)
                      Row(
                        children: [
                          Expanded(
                            child: DropdownButtonFormField<String?>(
                              key: ValueKey<String?>(_selectedBranchCode),
                              initialValue: _selectedBranchCode,
                              isExpanded: true,
                              decoration: InputDecoration(
                                labelText: 'Quận giao *',
                                prefixIcon: const Icon(Icons.location_city_outlined, size: 18),
                                border: OutlineInputBorder(
                                  borderRadius: BorderRadius.circular(10),
                                ),
                                isDense: true,
                              ),
                              items: const [
                                DropdownMenuItem<String?>(
                                  value: null,
                                  child: Text('Chưa nhận diện'),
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
                          const SizedBox(width: 8),
                          Expanded(
                            child: DropdownButtonFormField<int?>(
                              key: ValueKey<int?>(_selectedDriverId),
                              initialValue: _selectedDriverId,
                              isExpanded: true,
                              decoration: InputDecoration(
                                labelText: 'Tài xế giao *',
                                prefixIcon: const Icon(Icons.badge_outlined, size: 18),
                                border: OutlineInputBorder(
                                  borderRadius: BorderRadius.circular(10),
                                ),
                                isDense: true,
                              ),
                              items: [
                                const DropdownMenuItem<int?>(
                                  value: null,
                                  child: Text('Chưa có tài xế'),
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
                        ],
                      ),
                      const SizedBox(height: 10),

                      // Ô 4: Địa chỉ giao hàng chi tiết
                      TextField(
                        controller: _addressCtrl,
                        decoration: InputDecoration(
                          labelText: 'Địa chỉ giao hàng chi tiết',
                          prefixIcon: const Icon(Icons.location_on_outlined, size: 19),
                          border: OutlineInputBorder(
                            borderRadius: BorderRadius.circular(10),
                          ),
                          isDense: true,
                        ),
                      ),
                      const SizedBox(height: 10),

                      // Ô 5 & 6: SĐT liên hệ + Tổng khối lượng
                      Row(
                        children: [
                          Expanded(
                            flex: 2,
                            child: TextField(
                              controller: _phoneCtrl,
                              keyboardType: TextInputType.phone,
                              decoration: InputDecoration(
                                labelText: 'SĐT liên hệ',
                                prefixIcon: const Icon(Icons.phone_outlined, size: 18),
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
                                labelText: 'Tổng Kg',
                                border: OutlineInputBorder(
                                  borderRadius: BorderRadius.circular(10),
                                ),
                                isDense: true,
                              ),
                            ),
                          ),
                        ],
                      ),
                      const SizedBox(height: 10),

                      // Ô 7: Danh sách nguyên liệu cà phê đã lọc sạch dòng rác
                      TextField(
                        controller: _cargoCtrl,
                        maxLines: 2,
                        decoration: InputDecoration(
                          labelText: 'Nguyên liệu giao (đã lọc sạch dòng không liên quan)',
                          prefixIcon: const Icon(Icons.coffee_outlined, size: 19),
                          border: OutlineInputBorder(
                            borderRadius: BorderRadius.circular(10),
                          ),
                          isDense: true,
                        ),
                      ),

                      // Khối hiển thị các dòng không liên quan đã tự động loại bỏ khỏi Hóa đơn
                      if (ignoredLines.isNotEmpty) ...[
                        const SizedBox(height: 10),
                        Container(
                          width: double.infinity,
                          padding: const EdgeInsets.all(10),
                          decoration: BoxDecoration(
                            color: const Color(0xFFF8FAFC),
                            borderRadius: BorderRadius.circular(10),
                            border: Border.all(color: const Color(0xFFE2E8F0)),
                          ),
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Text(
                                '🧹 Đã tự động lọc bỏ ${ignoredLines.length} dòng không liên quan:',
                                style: const TextStyle(
                                  fontSize: 11.5,
                                  fontWeight: FontWeight.w700,
                                  color: Color(0xFF475569),
                                ),
                              ),
                              const SizedBox(height: 5),
                              Wrap(
                                spacing: 6,
                                runSpacing: 5,
                                children: ignoredLines
                                    .map(
                                      (line) => Container(
                                        padding: const EdgeInsets.symmetric(
                                          horizontal: 8,
                                          vertical: 3,
                                        ),
                                        decoration: BoxDecoration(
                                          color: const Color(0xFFE2E8F0),
                                          borderRadius: BorderRadius.circular(999),
                                        ),
                                        child: Text(
                                          line,
                                          style: const TextStyle(
                                            fontSize: 11,
                                            color: Color(0xFF64748B),
                                            decoration: TextDecoration.lineThrough,
                                          ),
                                        ),
                                      ),
                                    )
                                    .toList(),
                              ),
                            ],
                          ),
                        ),
                      ],

                      // Văn bản gốc quét được từ Camera (bọc trong Material riêng để không bị lỗi ListTile DecoratedBox!)
                      const SizedBox(height: 6),
                      Material(
                        color: Colors.transparent,
                        child: ExpansionTile(
                          tilePadding: EdgeInsets.zero,
                          dense: true,
                          title: const Text(
                            'Xem / nhập tay văn bản gốc từ Camera OCR / QR',
                            style: TextStyle(
                              fontSize: 12,
                              fontWeight: FontWeight.w600,
                              color: Color(0xFF475569),
                            ),
                          ),
                          children: [
                            TextField(
                              controller: _rawTextCtrl,
                              maxLines: 4,
                              decoration: InputDecoration(
                                hintText:
                                    'Dán hoặc gõ văn bản nhãn hóa đơn nhiều dòng để kiểm thử...',
                                border: OutlineInputBorder(
                                  borderRadius: BorderRadius.circular(10),
                                ),
                                isDense: true,
                              ),
                            ),
                            const SizedBox(height: 8),
                          ],
                        ),
                      ),

                      const SizedBox(height: 8),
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
                                ? 'Đang lưu Hóa đơn lên PostgreSQL...'
                                : canSubmit
                                    ? 'Xác nhận lưu Hóa đơn vào Lịch biểu hôm nay'
                                    : 'Cần đủ Quận giao & Tên tài xế hợp lệ',
                            style: const TextStyle(fontWeight: FontWeight.w800),
                          ),
                        ),
                      ),
                    ],
                  ),
                ),
              ],
            ),
          ),

          const SizedBox(height: 16),

          // 3. LỊCH SỬ HÓA ĐƠN VỪA QUÉT TRONG CA
          Text(
            'Hóa đơn vừa lưu trong ca (${_recentPushes.length})',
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
                'Chưa có hóa đơn nào được xác nhận trong ca này. Khi xác nhận thành công, hóa đơn sẽ xuất hiện ngay trên Lịch biểu Web & App Tài xế.',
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
                    if (item.customerName.isNotEmpty) ...[
                      const SizedBox(height: 3),
                      Text(
                        '🏢 ${item.customerName}${item.deliveryAddress.isNotEmpty ? " — ${item.deliveryAddress}" : ""}',
                        style: const TextStyle(
                          fontSize: 12,
                          color: Color(0xFF475569),
                          fontWeight: FontWeight.w600,
                        ),
                      ),
                    ],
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
          const SizedBox(height: 4),
          Align(
            alignment: Alignment.centerRight,
            child: TextButton.icon(
              onPressed: _clearCurrentScan,
              style: TextButton.styleFrom(
                foregroundColor: isOk
                    ? const Color(0xFF047857)
                    : const Color(0xFFB91C1C),
                padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 2),
                minimumSize: Size.zero,
                tapTargetSize: MaterialTapTargetSize.shrinkWrap,
              ),
              icon: const Icon(Icons.cleaning_services_outlined, size: 15),
              label: Text(
                isOk ? 'Làm mới khung' : 'Xóa & Quét lại',
                style: const TextStyle(fontSize: 12, fontWeight: FontWeight.w700),
              ),
            ),
          ),
        ],
      ),
    );
  }
}
