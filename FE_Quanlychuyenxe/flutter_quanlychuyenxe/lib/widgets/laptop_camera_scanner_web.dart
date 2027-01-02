import 'dart:async';
import 'dart:convert';
import 'dart:js_interop';
import 'dart:typed_data';
import 'package:material_ui/material_ui.dart';
import 'package:web/web.dart' as web;

@JS('CafeFleetLaptopScanner.startCamera')
external JSPromise<JSString> _jsStartCamera(
  JSString videoId,
  JSString preferredMode,
);

@JS('CafeFleetLaptopScanner.stopCamera')
external void _jsStopCamera();

@JS('CafeFleetLaptopScanner.scanVideoFrame')
external JSPromise<JSString> _jsScanVideoFrame(
  JSString videoId,
  JSString sourceLabel,
);

@JS('CafeFleetLaptopScanner.scanImageDataUrl')
external JSPromise<JSString> _jsScanImageDataUrl(JSString dataUrl);

bool get supportsLaptopWebCamera => true;

Future<({String sourceType, String text})?> scanLaptopImageBytes(
  Uint8List bytes, {
  String mimeType = 'image/jpeg',
}) async {
  final dataUrl = 'data:$mimeType;base64,${base64Encode(bytes)}';
  final rawJson = (await _jsScanImageDataUrl(dataUrl.toJS).toDart).toDart;
  final decoded = jsonDecode(rawJson);
  if (decoded is! Map) return null;
  return (
    sourceType: (decoded['sourceType'] ?? 'Ảnh tải lên').toString(),
    text: (decoded['text'] ?? '').toString(),
  );
}

/// Khung Webcam trực tiếp cho Laptop & Camera Điện thoại trên Web (Edge/Chrome):
/// - Hỗ trợ chuyển đổi mượt giữa Camera Laptop ('laptop') ↔ Camera Điện thoại / Camera sau ('phone').
/// - Tự động cắt vùng khung ngắm + tăng tương phản ảnh xám trước khi đọc tiếng Việt (Tesseract.js vie+eng) & mã QR (jsQR).
class LaptopCameraScannerView extends StatefulWidget {
  const LaptopCameraScannerView({
    super.key,
    required this.autoScan,
    required this.cameraMode,
    required this.onScanResult,
    required this.onError,
    required this.onClose,
  });

  final bool autoScan;
  final String cameraMode; // 'laptop' | 'phone'
  final void Function(String text, String sourceType, {required bool isAuto})
      onScanResult;
  final void Function(String message) onError;
  final VoidCallback onClose;

  @override
  State<LaptopCameraScannerView> createState() =>
      _LaptopCameraScannerViewState();
}

class _LaptopCameraScannerViewState extends State<LaptopCameraScannerView> {
  late final String _videoId;
  web.HTMLVideoElement? _videoEl;
  bool _cameraReady = false;
  bool _scanningFrame = false;
  bool _mirrorPreview = false;
  String _activeCamLabel = '';
  String _lastLiveSnippet = '';
  String _statusText = 'Đang khởi động Camera...';
  Timer? _autoTimer;

  String get _modeLabel =>
      widget.cameraMode == 'phone' ? 'Camera Điện thoại' : 'Camera Laptop';

  @override
  void initState() {
    super.initState();
    _videoId = 'cafefleet_cam_${DateTime.now().microsecondsSinceEpoch}';
  }

  @override
  void didUpdateWidget(covariant LaptopCameraScannerView oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (oldWidget.cameraMode != widget.cameraMode) {
      _bootCamera();
    } else if (oldWidget.autoScan != widget.autoScan) {
      _syncAutoTimer();
    }
  }

  @override
  void dispose() {
    _autoTimer?.cancel();
    try {
      _jsStopCamera();
    } catch (_) {}
    super.dispose();
  }

  void _applyMirrorStyle() {
    _videoEl?.style.transform = _mirrorPreview ? 'scaleX(-1)' : 'none';
  }

  Future<void> _bootCamera() async {
    _autoTimer?.cancel();
    if (mounted) {
      setState(() {
        _cameraReady = false;
        _statusText = 'Đang chuyển sang $_modeLabel...';
      });
    }

    try {
      final camName =
          (await _jsStartCamera(_videoId.toJS, widget.cameraMode.toJS).toDart)
              .toDart;
      if (!mounted) return;
      _applyMirrorStyle();
      setState(() {
        _cameraReady = true;
        _activeCamLabel = camName == 'OK' ? _modeLabel : camName;
        _statusText = widget.autoScan
            ? '🔄 Đang tự động quét ($_modeLabel) — đặt chữ thẳng trong khung xanh'
            : '$_modeLabel sẵn sàng — bấm Quét ngay để đọc hóa đơn';
      });
      _syncAutoTimer();
    } catch (e) {
      if (!mounted) return;
      setState(() => _statusText = 'Không mở được $_modeLabel: $e');
      widget.onError(
        'Không mở được $_modeLabel (hãy bấm Cho phép Camera trên trình duyệt): $e',
      );
    }
  }

  void _syncAutoTimer() {
    _autoTimer?.cancel();
    _autoTimer = null;
    if (_cameraReady && widget.autoScan) {
      _autoTimer = Timer.periodic(
        const Duration(milliseconds: 2200),
        (_) => _scanCurrentFrame(isAuto: true),
      );
    }
  }

  Future<void> _scanCurrentFrame({required bool isAuto}) async {
    if (!_cameraReady || _scanningFrame || !mounted) return;
    setState(() {
      _scanningFrame = true;
      _statusText = isAuto
          ? '🔍 Đang đọc QR / chữ tiếng Việt trong khung xanh...'
          : '📸 Đang tăng nét & đọc hóa đơn...';
    });

    try {
      final rawJson =
          (await _jsScanVideoFrame(_videoId.toJS, _modeLabel.toJS).toDart)
              .toDart;
      if (!mounted) return;
      final decoded = jsonDecode(rawJson);
      if (decoded is Map) {
        final text = (decoded['text'] ?? '').toString().trim();
        final src = (decoded['sourceType'] ?? _modeLabel).toString();
        if (text.isNotEmpty) {
          final oneLine = text.replaceAll(RegExp(r'\s+'), ' ');
          setState(() {
            _lastLiveSnippet = oneLine.length > 72
                ? '${oneLine.substring(0, 72)}...'
                : oneLine;
          });
          widget.onScanResult(text, src, isAuto: isAuto);
        } else if (!isAuto) {
          widget.onError(
            'Chưa đọc được chữ rõ trong khung xanh. Hãy giữ thẳng giấy, đủ sáng và thử bấm Quét ngay!',
          );
        }
      }
    } catch (e) {
      if (!isAuto) {
        widget.onError('Lỗi nhận diện OCR: $e');
      }
    } finally {
      if (mounted) {
        setState(() {
          _scanningFrame = false;
          if (widget.autoScan) {
            _statusText =
                '🔄 Tự động quét ($_modeLabel) — giữ thẳng phiếu trong khung xanh';
          }
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    return Container(
      decoration: BoxDecoration(
        color: const Color(0xFF0B1924),
        borderRadius: BorderRadius.circular(14),
        border: Border.all(color: const Color(0xFF00C4A7), width: 1.5),
      ),
      clipBehavior: Clip.antiAlias,
      child: Column(
        children: [
          SizedBox(
            height: 255,
            width: double.infinity,
            child: Stack(
              fit: StackFit.expand,
              children: [
                HtmlElementView.fromTagName(
                  tagName: 'video',
                  onElementCreated: (Object element) {
                    final video = element as web.HTMLVideoElement;
                    _videoEl = video;
                    video.id = _videoId;
                    video.autoplay = true;
                    video.muted = true;
                    video.playsInline = true;
                    video.style.width = '100%';
                    video.style.height = '100%';
                    video.style.objectFit = 'cover';
                    _applyMirrorStyle();
                    Future<void>.delayed(
                      const Duration(milliseconds: 120),
                      _bootCamera,
                    );
                  },
                ),

                // Khung ngắm vùng cắt OCR trung tâm (78% x 66%)
                IgnorePointer(
                  child: FractionallySizedBox(
                    widthFactor: 0.78,
                    heightFactor: 0.66,
                    child: Container(
                      decoration: BoxDecoration(
                        borderRadius: BorderRadius.circular(12),
                        border: Border.all(
                          color: _scanningFrame
                              ? const Color(0xFFFBBF24)
                              : const Color(0xFF2DD4BF),
                          width: 2.5,
                        ),
                      ),
                    ),
                  ),
                ),

                // Nhãn thiết bị camera đang mở (góc trên trái)
                Positioned(
                  top: 8,
                  left: 8,
                  child: Container(
                    padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 4),
                    decoration: BoxDecoration(
                      color: const Color(0xB80F172A),
                      borderRadius: BorderRadius.circular(999),
                    ),
                    child: Text(
                      _activeCamLabel.isNotEmpty ? '🎥 $_activeCamLabel' : '🎥 $_modeLabel',
                      style: const TextStyle(
                        color: Colors.white,
                        fontSize: 11,
                        fontWeight: FontWeight.w700,
                      ),
                    ),
                  ),
                ),

                // Nút lật gương + tắt camera (góc trên phải)
                Positioned(
                  top: 6,
                  right: 6,
                  child: Row(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      IconButton.filled(
                        onPressed: () {
                          setState(() => _mirrorPreview = !_mirrorPreview);
                          _applyMirrorStyle();
                        },
                        style: IconButton.styleFrom(
                          backgroundColor: _mirrorPreview
                              ? const Color(0xFF00A88F)
                              : const Color(0xB30F172A),
                          foregroundColor: Colors.white,
                        ),
                        tooltip: 'Lật gương khung xem (không ảnh hưởng OCR)',
                        icon: const Icon(Icons.flip, size: 17),
                      ),
                      const SizedBox(width: 4),
                      IconButton.filled(
                        onPressed: widget.onClose,
                        style: IconButton.styleFrom(
                          backgroundColor: const Color(0xB30F172A),
                          foregroundColor: Colors.white,
                        ),
                        tooltip: 'Tắt Camera',
                        icon: const Icon(Icons.close, size: 18),
                      ),
                    ],
                  ),
                ),
              ],
            ),
          ),

          // Dòng xem nhanh chữ Camera vừa đọc được (giúp căn giấy cực dễ!)
          if (_lastLiveSnippet.isNotEmpty)
            Container(
              width: double.infinity,
              padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 5),
              color: const Color(0xFF102A3A),
              child: Text(
                '📝 Camera vừa đọc: "$_lastLiveSnippet"',
                style: const TextStyle(
                  color: Color(0xFF99F6E4),
                  fontSize: 11,
                  fontWeight: FontWeight.w600,
                ),
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
              ),
            ),

          // Thanh trạng thái & nút Quét ngay
          Padding(
            padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
            child: Row(
              children: [
                if (_scanningFrame)
                  const Padding(
                    padding: EdgeInsets.only(right: 8),
                    child: SizedBox(
                      width: 14,
                      height: 14,
                      child: CircularProgressIndicator(
                        strokeWidth: 2,
                        color: Color(0xFF2DD4BF),
                      ),
                    ),
                  ),
                Expanded(
                  child: Text(
                    _statusText,
                    style: const TextStyle(
                      color: Colors.white,
                      fontSize: 12,
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                ),
                const SizedBox(width: 8),
                FilledButton.icon(
                  onPressed: (!_cameraReady || _scanningFrame)
                      ? null
                      : () => _scanCurrentFrame(isAuto: false),
                  style: FilledButton.styleFrom(
                    backgroundColor: const Color(0xFF00C4A7),
                    foregroundColor: const Color(0xFF0B2434),
                    padding: const EdgeInsets.symmetric(
                      horizontal: 12,
                      vertical: 8,
                    ),
                    visualDensity: VisualDensity.compact,
                  ),
                  icon: const Icon(Icons.document_scanner_outlined, size: 16),
                  label: const Text(
                    'Quét ngay',
                    style: TextStyle(fontWeight: FontWeight.w800, fontSize: 12),
                  ),
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }
}
