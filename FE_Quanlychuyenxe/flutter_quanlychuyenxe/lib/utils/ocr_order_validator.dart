import 'dart:convert';
import '../models/fleet_models.dart';

/// Kết quả kiểm duyệt tính hợp lệ của văn bản / mã QR quét bằng Google ML Kit.
/// Giúp chặn tuyệt đối ảnh/QR không liên quan (link web, Wi-Fi, VietQR, mã vạch siêu thị, văn bản linh tinh).
class OcrOrderValidationResult {
  const OcrOrderValidationResult({
    required this.isValid,
    required this.isBlockedNonOrder,
    required this.reason,
    this.detectedBranchCode,
    this.detectedDriverId,
    this.detectedDriverName,
    this.detectedWeightKg,
    this.detectedCargoFromJson,
    this.matchedSignals = const [],
  });

  final bool isValid;
  final bool isBlockedNonOrder;
  final String reason;
  final String? detectedBranchCode;
  final int? detectedDriverId;
  final String? detectedDriverName;
  final double? detectedWeightKg;
  final String? detectedCargoFromJson;
  final List<String> matchedSignals;
}

class OcrOrderValidator {
  OcrOrderValidator._();

  static OcrOrderValidationResult analyze({
    required String rawText,
    required List<FleetMemberSnapshot> drivers,
    int? manualDriverId,
    String? manualBranchCode,
    String? manualCargoNote,
  }) {
    final trimmed = rawText.trim();
    if (trimmed.length < 3) {
      return const OcrOrderValidationResult(
        isValid: false,
        isBlockedNonOrder: false,
        reason: 'Chưa có nội dung nhãn đơn hàng (hãy quét mảnh giấy hoặc mã QR trên thùng nguyên liệu).',
      );
    }

    final norm = _removeVietnameseDiacritics(trimmed).toLowerCase();

    // 1. Chặn tuyệt đối các mã QR / mã vạch / đường dẫn KHÔNG phải nhãn đơn hàng
    final blocked = _detectBlockedNonOrderReason(trimmed, norm);
    if (blocked != null) {
      return OcrOrderValidationResult(
        isValid: false,
        isBlockedNonOrder: true,
        reason: blocked,
      );
    }

    // 2. Hỗ trợ QR JSON chuẩn của đơn hàng ({"driver":"Hung","branch":"Q9","cargo":"..."})
    String? jsonDriver;
    String? jsonBranch;
    String? jsonCargo;
    double? jsonWeight;
    var hasValidOrderJson = false;

    if (trimmed.startsWith('{') && trimmed.endsWith('}')) {
      try {
        final decoded = jsonDecode(trimmed);
        if (decoded is Map) {
          jsonDriver = decoded['driver']?.toString();
          jsonBranch = decoded['branch']?.toString();
          jsonCargo = decoded['cargo']?.toString();
          final rawW = decoded['weightKg'];
          if (rawW is num) {
            jsonWeight = rawW.toDouble();
          } else if (rawW != null) {
            jsonWeight = double.tryParse(rawW.toString());
          }
          hasValidOrderJson = (jsonBranch != null && jsonBranch.trim().isNotEmpty) ||
              (jsonDriver != null && jsonDriver.trim().isNotEmpty) ||
              (jsonCargo != null && jsonCargo.trim().isNotEmpty);
        }
      } catch (_) {
        // Không phải JSON -> tiếp tục phân tích như nhãn OCR văn bản
      }
    }

    // 3. Đối chiếu Chi nhánh giao hàng (Q9 / Q1 / Q12)
    final branchInText = _detectBranchCode(jsonBranch ?? norm);
    final effectiveBranch =
        (manualBranchCode != null && {'Q9', 'Q1', 'Q12'}.contains(manualBranchCode))
            ? manualBranchCode
            : branchInText;

    // 4. Đối chiếu Tài xế / Biển số xe trong hệ thống
    final driverMatch = _matchDriverInText(
      _removeVietnameseDiacritics(jsonDriver ?? trimmed).toLowerCase(),
      drivers,
    );
    int? effectiveDriverId = manualDriverId ?? driverMatch?.driverId;
    String? effectiveDriverName = driverMatch?.driverName;
    if (effectiveDriverId != null && effectiveDriverName == null) {
      for (final d in drivers) {
        if (d.driverId == effectiveDriverId) {
          effectiveDriverName = d.driverName;
          break;
        }
      }
    }

    // 5. Đối chiếu Mã đơn (ORD-...) & Từ khóa nguyên liệu cà phê / giao nhận
    final hasOrderCode =
        RegExp(r'\bORD-[A-Z0-9-]+\b', caseSensitive: false).hasMatch(trimmed);
    final combinedForKeyword = _removeVietnameseDiacritics(
      '$trimmed ${jsonCargo ?? ""} ${manualCargoNote ?? ""}',
    ).toLowerCase();
    final hasOrderKeyword = _hasCoffeeOrDeliveryKeyword(combinedForKeyword);

    // 6. Trích xuất khối lượng (VD: 30kg)
    final weightMatch =
        RegExp(r'(\d+(?:[.,]\d+)?)\s*kg\b', caseSensitive: false).firstMatch(trimmed);
    final parsedWeight = jsonWeight ??
        (weightMatch != null
            ? double.tryParse(weightMatch.group(1)!.replaceAll(',', '.'))
            : null);

    // Tổng hợp tín hiệu nhận diện được từ ảnh/văn bản
    final signals = <String>[];
    if (branchInText != null) signals.add('Chi nhánh ${_branchDisplayName(branchInText)}');
    if (driverMatch != null) signals.add('Tài xế ${driverMatch.driverName}');
    if (hasOrderCode) signals.add('Mã đơn hàng');
    if (hasOrderKeyword) signals.add('Nguyên liệu / Giao hàng');
    if (hasValidOrderJson) signals.add('QR đơn hàng chuẩn');

    if (effectiveBranch == null) {
      return OcrOrderValidationResult(
        isValid: false,
        isBlockedNonOrder: false,
        reason:
            'KHÔNG phải nhãn đơn hàng hợp lệ: chưa nhận diện được chi nhánh giao (Quận 9, Quận 1 hoặc Quận 12).',
        detectedDriverId: driverMatch?.driverId,
        detectedDriverName: driverMatch?.driverName,
        detectedWeightKg: parsedWeight,
        matchedSignals: signals,
      );
    }

    if (signals.length < 2) {
      return OcrOrderValidationResult(
        isValid: false,
        isBlockedNonOrder: false,
        reason:
            'Nội dung quét không đủ thông tin đơn giao nguyên liệu cà phê (cần có Chi nhánh Q.9/Q.1/Q.12 kèm Tên tài xế hoặc Nguyên liệu/Mã đơn).',
        detectedBranchCode: branchInText,
        detectedDriverId: driverMatch?.driverId,
        detectedDriverName: driverMatch?.driverName,
        detectedWeightKg: parsedWeight,
        matchedSignals: signals,
      );
    }

    if (effectiveDriverId == null) {
      return OcrOrderValidationResult(
        isValid: false,
        isBlockedNonOrder: false,
        reason:
            'Đã nhận diện đơn giao ${_branchDisplayName(effectiveBranch)}, nhưng chưa thấy tên tài xế — hãy chọn Tài xế ở ô bên dưới hoặc chụp rõ tên tài xế!',
        detectedBranchCode: effectiveBranch,
        detectedWeightKg: parsedWeight,
        detectedCargoFromJson: jsonCargo,
        matchedSignals: signals,
      );
    }

    return OcrOrderValidationResult(
      isValid: true,
      isBlockedNonOrder: false,
      reason:
          'Nhãn đơn hàng hợp lệ: ${effectiveDriverName ?? "Tài xế #$effectiveDriverId"} → ${_branchDisplayName(effectiveBranch)}',
      detectedBranchCode: effectiveBranch,
      detectedDriverId: effectiveDriverId,
      detectedDriverName: effectiveDriverName,
      detectedWeightKg: parsedWeight,
      detectedCargoFromJson: jsonCargo,
      matchedSignals: signals,
    );
  }

  static String? _detectBlockedNonOrderReason(String raw, String normLower) {
    if (RegExp(r'^(https?://|www\.)', caseSensitive: false).hasMatch(raw) ||
        RegExp(
          r'\b(https?://|www\.|facebook\.com|fb\.com|zalo\.me|tiktok\.com|youtube\.com|youtu\.be|shopee\.vn)\b',
        ).hasMatch(normLower)) {
      return 'Đây là đường dẫn Web / mạng xã hội — KHÔNG phải nhãn đơn hàng giao nguyên liệu!';
    }

    if (RegExp(
      r'^(WIFI:|BEGIN:VCARD|MECARD:|MATMSG:|MAILTO:|SMSTO:|TEL:|GEO:)',
      caseSensitive: false,
    ).hasMatch(raw)) {
      return 'Đây là mã QR Wi-Fi / Danh bạ / Liên hệ — KHÔNG phải đơn hàng giao nguyên liệu!';
    }

    if (RegExp(r'^000201\d{10,}').hasMatch(raw)) {
      return 'Đây là mã QR chuyển khoản ngân hàng (VietQR) — KHÔNG phải đơn hàng giao nguyên liệu!';
    }

    if (RegExp(r'^[\d\s\-]{6,22}$').hasMatch(raw)) {
      return 'Đây chỉ là mã vạch sản phẩm siêu thị / dãy số — KHÔNG phải nhãn đơn hàng giao nguyên liệu!';
    }

    return null;
  }

  static String? _detectBranchCode(String text) {
    final norm = _removeVietnameseDiacritics(text).toLowerCase();
    if (RegExp(r'\b(q\.?\s*12|quan\s*12|nguyen anh thu|hiep thanh)\b').hasMatch(norm)) {
      return 'Q12';
    }
    if (RegExp(r'\b(q\.?\s*9|quan\s*9|le van viet|hiep phu|thu duc)\b').hasMatch(norm)) {
      return 'Q9';
    }
    if (RegExp(r'\b(q\.?\s*1|quan\s*1|le loi|ben nghe)\b').hasMatch(norm)) {
      return 'Q1';
    }
    return null;
  }

  static ({int driverId, String driverName})? _matchDriverInText(
    String normLower,
    List<FleetMemberSnapshot> drivers,
  ) {
    if (normLower.isEmpty) return null;

    // 1. Khớp theo danh sách tài xế thực tế từ PostgreSQL (tên đầy đủ / tên gọi / biển số)
    final compactText = normLower.replaceAll(RegExp(r'[\s\-\.]'), '');
    for (final d in drivers) {
      final normFull = _removeVietnameseDiacritics(d.driverName).toLowerCase();
      final parts = normFull.split(RegExp(r'\s+')).where((p) => p.isNotEmpty).toList();
      final lastName = parts.isNotEmpty ? parts.last : normFull;
      if (normLower.contains(normFull) ||
          RegExp('\\b${RegExp.escape(lastName)}\\b').hasMatch(normLower)) {
        return (driverId: d.driverId, driverName: d.driverName);
      }
      final plateCompact = d.vehiclePlate.toLowerCase().replaceAll(RegExp(r'[\s\-\.]'), '');
      if (plateCompact.length >= 6 && compactText.contains(plateCompact)) {
        return (driverId: d.driverId, driverName: d.driverName);
      }
    }

    // 2. Dự phòng khi chưa tải kịp danh sách tài xế: khớp 4 tài xế mặc định của kho
    const fallbackDrivers = [
      (id: 1, name: 'Nguyễn Văn Hùng', key: 'hung', plate: '51c45678'),
      (id: 2, name: 'Trần Minh Tuấn', key: 'tuan', plate: '51d88912'),
      (id: 3, name: 'Lê Hoàng Nam', key: 'nam', plate: '51c70234'),
      (id: 4, name: 'Phạm Quốc Bảo', key: 'bao', plate: '51d55568'),
    ];
    for (final f in fallbackDrivers) {
      if (RegExp('\\b${f.key}\\b').hasMatch(normLower) ||
          compactText.contains(f.plate)) {
        return (driverId: f.id, driverName: f.name);
      }
    }

    // 3. Khớp "xe 1..4" hoặc "driver1..4"
    final idxMatch = RegExp(r'\b(?:xe|driver|tai\s*xe)\s*([1-4])\b').firstMatch(normLower);
    if (idxMatch != null) {
      final oneBased = int.tryParse(idxMatch.group(1)!);
      if (oneBased != null && oneBased >= 1 && oneBased <= 4) {
        if (oneBased - 1 < drivers.length) {
          final d = drivers[oneBased - 1];
          return (driverId: d.driverId, driverName: d.driverName);
        }
        final f = fallbackDrivers[oneBased - 1];
        return (driverId: f.id, driverName: f.name);
      }
    }

    return null;
  }

  static bool _hasCoffeeOrDeliveryKeyword(String normLower) {
    if (normLower.isEmpty) return false;
    return RegExp(
      r'\b(ca\s*phe|cafe|coffee|arabica|robusta|espresso|phin|sua\s*tuoi|sua\s*dac|sua\s*yen\s*mach|sua|syrup|siro|tra\s*o\s*long|o\s*long|matcha|tran\s*chau|bot|ly\s*giay|ly\s*nhua|ong\s*hut|nap\s*cau|nguyen\s*lieu|thung|don\s*hang|giao\s*hang|giao|chi\s*nhanh|tai\s*xe|kho|quan\s*ca\s*phe|tiem\s*cafe|ord-[a-z0-9-]+)\b|\d+(?:[.,]\d+)?\s*kg\b',
    ).hasMatch(normLower);
  }

  static String _branchDisplayName(String code) {
    switch (code) {
      case 'Q9':
        return 'Quận 9';
      case 'Q1':
        return 'Quận 1';
      case 'Q12':
        return 'Quận 12';
      default:
        return code;
    }
  }

  static String _removeVietnameseDiacritics(String input) {
    const withDiacritics =
        'àáạảãâầấậẩẫăằắặẳẵèéẹẻẽêềếệểễìíịỉĩòóọỏõôồốộổỗơờớợởỡùúụủũưừứựửữỳýỵỷỹđ'
        'ÀÁẠẢÃÂẦẤẬẨẪĂẰẮẶẲẴÈÉẸẺẼÊỀẾỆỂỄÌÍỊỈĨÒÓỌỎÕÔỒỐỘỔỖƠỜỚỢỞỠÙÚỤỦŨƯỪỨỰỬỮỲÝỴỶỸĐ';
    const withoutDiacritics =
        'aaaaaaaaaaaaaaaaaeeeeeeeeeeeiiiiiooooooooooooooooouuuuuuuuuuuyyyyyd'
        'AAAAAAAAAAAAAAAAAEEEEEEEEEEEIIIIIOOOOOOOOOOOOOOOOOUUUUUUUUUUUYYYYYD';

    final buf = StringBuffer();
    for (var i = 0; i < input.length; i++) {
      final ch = input[i];
      final idx = withDiacritics.indexOf(ch);
      buf.write(idx >= 0 ? withoutDiacritics[idx] : ch);
    }
    return buf.toString();
  }
}
