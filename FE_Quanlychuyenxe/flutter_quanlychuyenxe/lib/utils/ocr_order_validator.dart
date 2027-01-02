import 'dart:convert';
import '../models/fleet_models.dart';

/// Dữ liệu Hóa Đơn Giao Nguyên Liệu đã được tự động tổng hợp từ Camera (Điện thoại / Laptop),
/// đã lọc sạch các dòng rác không liên quan.
class ParsedInvoiceData {
  const ParsedInvoiceData({
    this.orderCodeHint,
    required this.companyName,
    required this.branchCode,
    required this.branchName,
    required this.deliveryAddress,
    required this.customerPhone,
    this.driverId,
    this.driverName,
    this.vehiclePlate,
    required this.cargoItems,
    required this.cargoSummary,
    required this.totalWeightKg,
    required this.ignoredLines,
  });

  final String? orderCodeHint;
  final String companyName;
  final String branchCode;
  final String branchName;
  final String deliveryAddress;
  final String customerPhone;
  final int? driverId;
  final String? driverName;
  final String? vehiclePlate;
  final List<String> cargoItems;
  final String cargoSummary;
  final double totalWeightKg;
  final List<String> ignoredLines;
}

/// Kết quả kiểm duyệt & tổng hợp thông tin hóa đơn sau khi quét OCR / QR.
class OcrOrderValidationResult {
  const OcrOrderValidationResult({
    required this.isValid,
    required this.isBlockedNonOrder,
    required this.reason,
    this.detectedBranchCode,
    this.detectedDriverId,
    this.detectedDriverName,
    this.detectedVehiclePlate,
    this.detectedWeightKg,
    this.detectedCargoFromJson,
    this.matchedSignals = const [],
    this.ignoredLines = const [],
    this.invoice,
  });

  final bool isValid;
  final bool isBlockedNonOrder;
  final String reason;
  final String? detectedBranchCode;
  final int? detectedDriverId;
  final String? detectedDriverName;
  final String? detectedVehiclePlate;
  final double? detectedWeightKg;
  final String? detectedCargoFromJson;
  final List<String> matchedSignals;
  final List<String> ignoredLines;
  final ParsedInvoiceData? invoice;
}

/// Bộ phân tích & kiểm duyệt Hóa đơn dùng chung 100% cho CẢ Camera Điện thoại (ML Kit) lẫn Camera Laptop (Web OCR/QR).
/// Quy tắc cốt lõi:
/// 1. Chặn tuyệt đối mã QR/mã vạch/văn bản không liên quan (URL, Wi-Fi, VietQR, mã vạch siêu thị, rác).
/// 2. KHÔNG dựa vào mỗi Quận — BẮT BUỘC phải có CẢ Quận giao (Q9/Q1/Q12) VÀ Tên Tài xế khớp hệ thống!
/// 3. Tự động lọc bỏ các dòng không liên quan (lời cảm ơn, wifi, tổng tiền, ký tên, dòng rác) và đưa các trường hợp lệ
///    vào Bộ khung Chi tiết Hóa đơn (Tên công ty/quán, Quận giao, Địa chỉ, SĐT, Tài xế, Nguyên liệu, Tổng kg).
class OcrOrderValidator {
  OcrOrderValidator._();

  static const Map<String, ({String name, String title, String address, String phone})>
      _branchDefaults = {
    'Q9': (
      name: 'Quận 9',
      title: 'Quán Cà Phê Phin Việt - Chi nhánh Quận 9',
      address: '188 Lê Văn Việt, P. Hiệp Phú, Quận 9, TP.HCM',
      phone: '0903100009',
    ),
    'Q1': (
      name: 'Quận 1',
      title: 'Quán Cà Phê Phin Việt - Chi nhánh Quận 1',
      address: '88 Lê Lợi, P. Bến Nghé, Quận 1, TP.HCM',
      phone: '0903100001',
    ),
    'Q12': (
      name: 'Quận 12',
      title: 'Quán Cà Phê Phin Việt - Chi nhánh Quận 12',
      address: '245 Nguyễn Ảnh Thủ, P. Hiệp Thành, Quận 12, TP.HCM',
      phone: '0903100012',
    ),
  };

  static OcrOrderValidationResult analyze({
    required String rawText,
    required List<FleetMemberSnapshot> drivers,
    int? manualDriverId,
    String? manualBranchCode,
    String? manualCompanyName,
    String? manualDeliveryAddress,
    String? manualPhone,
    String? manualCargoNote,
  }) {
    final trimmed = rawText.trim();
    if (trimmed.length < 3) {
      return const OcrOrderValidationResult(
        isValid: false,
        isBlockedNonOrder: false,
        reason:
            'Chưa có nội dung hóa đơn (hãy đưa phiếu giao hàng / mã QR vào khung Camera).',
      );
    }

    final normAll = _removeVietnameseDiacritics(trimmed).toLowerCase();

    // 1. Chặn tuyệt đối các mã QR / mã vạch / đường dẫn KHÔNG phải hóa đơn giao hàng
    final blocked = _detectBlockedNonOrderReason(trimmed, normAll);
    if (blocked != null) {
      return OcrOrderValidationResult(
        isValid: false,
        isBlockedNonOrder: true,
        reason: blocked,
      );
    }

    // 2. Hỗ trợ mã QR JSON chuẩn của hóa đơn
    String? jsonDriver;
    String? jsonBranch;
    String? jsonCompany;
    String? jsonAddress;
    String? jsonPhone;
    String? jsonCargo;
    double? jsonWeight;
    var hasValidOrderJson = false;

    if (trimmed.startsWith('{') && trimmed.endsWith('}')) {
      try {
        final decoded = jsonDecode(trimmed);
        if (decoded is Map) {
          jsonDriver = decoded['driver']?.toString();
          jsonBranch = decoded['branch']?.toString();
          jsonCompany = (decoded['company'] ?? decoded['customerName'])?.toString();
          jsonAddress = (decoded['address'] ?? decoded['deliveryAddress'])?.toString();
          jsonPhone = (decoded['phone'] ?? decoded['customerPhone'])?.toString();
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
      } catch (_) {}
    }

    // 3. Tách từng dòng, lọc sạch dòng rác / không liên quan và trích xuất từng trường hóa đơn
    final rawLines = hasValidOrderJson
        ? <String>[]
        : trimmed
            .split(RegExp(r'[\r\n|;]+'))
            .map((l) => l.trim())
            .where((l) => l.isNotEmpty)
            .toList();

    final ignoredLines = <String>[];
    final cargoItems = <String>[];
    String? extractedCompany = jsonCompany?.trim().isNotEmpty == true ? jsonCompany!.trim() : null;
    String? extractedAddress = jsonAddress?.trim().isNotEmpty == true ? jsonAddress!.trim() : null;
    String? extractedPhone = jsonPhone?.trim().isNotEmpty == true ? jsonPhone!.trim() : null;
    String? orderCodeHint;

    final orderCodeMatch =
        RegExp(r'\b(ORD-[A-Z0-9-]+)\b', caseSensitive: false).firstMatch(trimmed);
    if (orderCodeMatch != null) {
      orderCodeHint = orderCodeMatch.group(1)!.toUpperCase();
    }

    for (final line in rawLines) {
      final lineNorm = _removeVietnameseDiacritics(line).toLowerCase();

      // Bỏ ngay dòng rác (cảm ơn, wifi, tổng tiền, ký tên, ký tự nhiễu OCR...)
      if (_isNoiseLine(line, lineNorm)) {
        ignoredLines.add(line);
        continue;
      }

      var lineMatchedAnyField = false;

      // Dòng Tên công ty / Quán cà phê / Khách hàng
      var isCompanyOnlyLine = false;
      if (extractedCompany == null && _isCompanyLine(lineNorm)) {
        final cleaned = _stripPrefix(
          line,
          RegExp(
            r'^(?:ten\s*cty|ten\s*cong\s*ty|cong\s*ty|cty|don\s*vi\s*nhan|don\s*vi|khach\s*hang|nguoi\s*nhan|quan|tiem|chi\s*nhanh)\s*[:\-]\s*',
            caseSensitive: false,
          ),
        );
        if (cleaned.length >= 3) {
          extractedCompany = cleaned;
          lineMatchedAnyField = true;
          isCompanyOnlyLine = !RegExp(
            r'\d+(?:[.,]\d+)?\s*kg\b|\b(thung|bich|goi|hop|bao|arabica|robusta|espresso|sua|syrup|siro|tra|matcha|ly|ong\s*hut|nap\s*cau)\b',
          ).hasMatch(lineNorm);
        }
      }

      // Dòng Địa chỉ giao hàng
      var isAddressOnlyLine = false;
      if (extractedAddress == null && _isAddressLine(lineNorm)) {
        final cleaned = _stripPrefix(
          line,
          RegExp(r'^(?:dia\s*chi\s*giao|dia\s*chi|d/c|dc|noi\s*giao)\s*[:\-]\s*',
              caseSensitive: false),
        );
        if (cleaned.length >= 5) {
          extractedAddress = cleaned;
          lineMatchedAnyField = true;
          isAddressOnlyLine = !RegExp(
            r'\d+(?:[.,]\d+)?\s*kg\b|\b(thung|bich|goi|hop|bao|arabica|robusta|espresso|sua|syrup)\b',
          ).hasMatch(lineNorm);
        }
      }

      // Dòng SĐT khách hàng (0xxxxxxxxx, bỏ qua 1800/1900 hotline)
      final phoneMatch = RegExp(r'(?<!\d)(0[35789]\d{8})(?!\d)').firstMatch(
        line.replaceAll(RegExp(r'[\.\-\s]'), ''),
      );
      if (extractedPhone == null && phoneMatch != null) {
        extractedPhone = phoneMatch.group(1);
        lineMatchedAnyField = true;
      }

      // Dòng chứa Tên tài xế hoặc Chi nhánh / Quận hoặc Mã đơn
      if (_matchDriverInText(line, drivers) != null ||
          _detectBranchCode(lineNorm) != null ||
          RegExp(r'\bORD-[A-Z0-9-]+\b', caseSensitive: false).hasMatch(line)) {
        lineMatchedAnyField = true;
      }

      // Dòng Nguyên liệu cà phê / hàng giao (tránh đưa nhầm dòng Tên công ty hoặc Địa chỉ vào ô Nguyên liệu!)
      if (!isCompanyOnlyLine && !isAddressOnlyLine && _isCargoContentLine(lineNorm)) {
        final cleanedCargo = _extractCargoFragment(line, drivers);
        if (cleanedCargo.isNotEmpty) {
          cargoItems.add(cleanedCargo);
        }
        lineMatchedAnyField = true;
      }

      // Dòng không khớp bất kỳ thông tin hóa đơn nào -> tự động bỏ qua!
      if (!lineMatchedAnyField) {
        ignoredLines.add(line);
      }
    }

    if (jsonCargo != null && jsonCargo.trim().isNotEmpty) {
      cargoItems.add(jsonCargo.trim());
    }

    // 4. Đối chiếu Quận / Chi nhánh (Q9 / Q1 / Q12)
    final branchInText = _detectBranchCode(jsonBranch ?? normAll);
    final effectiveBranch =
        (manualBranchCode != null && _branchDefaults.containsKey(manualBranchCode))
            ? manualBranchCode
            : branchInText;

    // 5. Đối chiếu Tài xế (BẮT BUỘC phải nhận diện chính xác tài xế — không nhầm "năm/Việt Nam" thành Nam hay "bao cà phê" thành Bảo!)
    final driverInText = _matchDriverInText(
      jsonDriver ?? trimmed,
      drivers,
    );

    int? effectiveDriverId = manualDriverId ?? driverInText?.driverId;
    String? effectiveDriverName = driverInText?.driverName;
    String? effectiveVehiclePlate = driverInText?.vehiclePlate;

    if (effectiveDriverId != null) {
      for (final d in drivers) {
        if (d.driverId == effectiveDriverId) {
          effectiveDriverName = d.driverName;
          effectiveVehiclePlate = d.vehiclePlate;
          break;
        }
      }
    }

    // 6. Tính tổng khối lượng (cộng dồn nhiều dòng kg nếu hóa đơn có nhiều món)
    final parsedWeight = jsonWeight ?? _sumWeightsKg(trimmed);

    final combinedForKeyword = _removeVietnameseDiacritics(
      '$trimmed ${jsonCargo ?? ""} ${manualCargoNote ?? ""}',
    ).toLowerCase();
    final hasOrderKeyword = _hasCoffeeOrDeliveryKeyword(combinedForKeyword);

    // Tổng hợp tín hiệu thực sự quét được từ ảnh/QR (không tính dropdown chọn tay khi text rác)
    final signals = <String>[];
    if (branchInText != null) signals.add('Quận giao: ${_branchDisplayName(branchInText)}');
    if (driverInText != null) signals.add('Tài xế: ${driverInText.driverName}');
    if (orderCodeHint != null) signals.add('Mã đơn: $orderCodeHint');
    if (extractedCompany != null) signals.add('Đơn vị: $extractedCompany');
    if (cargoItems.isNotEmpty || hasOrderKeyword) signals.add('Nguyên liệu cà phê');
    if (hasValidOrderJson) signals.add('QR hóa đơn chuẩn');

    // Dựng sẵn bộ khung hóa đơn xem trước nếu có ít nhất chi nhánh
    ParsedInvoiceData? buildPreviewInvoice(String branchCode) {
      final def = _branchDefaults[branchCode]!;
      final cleanCargoSummary = (manualCargoNote != null && manualCargoNote.trim().isNotEmpty)
          ? manualCargoNote.trim()
          : cargoItems.isNotEmpty
              ? cargoItems.join(', ')
              : 'Nguyên liệu cà phê giao chi nhánh ${def.name}';

      return ParsedInvoiceData(
        orderCodeHint: orderCodeHint,
        companyName: (manualCompanyName != null && manualCompanyName.trim().isNotEmpty)
            ? manualCompanyName.trim()
            : (extractedCompany ?? def.title),
        branchCode: branchCode,
        branchName: def.name,
        deliveryAddress:
            (manualDeliveryAddress != null && manualDeliveryAddress.trim().isNotEmpty)
                ? manualDeliveryAddress.trim()
                : (extractedAddress ?? def.address),
        customerPhone: (manualPhone != null && manualPhone.trim().isNotEmpty)
            ? manualPhone.trim()
            : (extractedPhone ?? def.phone),
        driverId: effectiveDriverId,
        driverName: effectiveDriverName,
        vehiclePlate: effectiveVehiclePlate,
        cargoItems: cargoItems,
        cargoSummary: cleanCargoSummary,
        totalWeightKg: parsedWeight ?? 180.0,
        ignoredLines: ignoredLines,
      );
    }

    // ============ QUY TẮC KIỂM DUYỆT NGHIÊM NGẶT ============
    // A. Chưa nhận diện được Quận/Chi nhánh hợp lệ (hoặc text hoàn toàn không có thông tin đơn)
    if (effectiveBranch == null) {
      return OcrOrderValidationResult(
        isValid: false,
        isBlockedNonOrder: false,
        reason:
            'KHÔNG phải hóa đơn giao hàng hợp lệ: chưa nhận diện được Quận/Chi nhánh giao (Quận 9, Quận 1 hoặc Quận 12).',
        detectedDriverId: driverInText?.driverId,
        detectedDriverName: driverInText?.driverName,
        detectedVehiclePlate: driverInText?.vehiclePlate,
        detectedWeightKg: parsedWeight,
        matchedSignals: signals,
        ignoredLines: ignoredLines,
      );
    }

    // B. Text hoàn toàn rác (không có Quận lẫn Tài xế lẫn Nguyên liệu trong text quét -> chặn ngay dù chọn dropdown)
    if (branchInText == null && driverInText == null && !hasValidOrderJson) {
      return OcrOrderValidationResult(
        isValid: false,
        isBlockedNonOrder: true,
        reason:
            'Nội dung quét KHÔNG liên quan đến hóa đơn giao nguyên liệu (không có tên tài xế lẫn quận giao trong ảnh).',
        matchedSignals: signals,
        ignoredLines: ignoredLines,
      );
    }

    // C. BẮT BUỘC: Khi dựa vào Quận giao PHẢI có TÊN TÀI XẾ đi kèm (không duyệt phiếu chỉ có mỗi Quận!)
    if (effectiveDriverId == null) {
      return OcrOrderValidationResult(
        isValid: false,
        isBlockedNonOrder: false,
        reason:
            'Đã phát hiện ${_branchDisplayName(effectiveBranch)}, nhưng THIẾU TÊN TÀI XẾ phụ trách! Hóa đơn phải có cả Quận giao và Tên tài xế.',
        detectedBranchCode: effectiveBranch,
        detectedWeightKg: parsedWeight,
        detectedCargoFromJson: jsonCargo,
        matchedSignals: signals,
        ignoredLines: ignoredLines,
        invoice: buildPreviewInvoice(effectiveBranch),
      );
    }

    // D. Nếu trong text chỉ có mỗi tên Quận (chụp trúng biển đường) mà không có tên Tài xế trong ảnh lẫn nguyên liệu
    if (driverInText == null && !hasOrderKeyword && !hasValidOrderJson) {
      return OcrOrderValidationResult(
        isValid: false,
        isBlockedNonOrder: false,
        reason:
            'Ảnh quét chỉ có tên quận mà thiếu tên tài xế và thông tin hàng hóa — không đủ điều kiện lập hóa đơn!',
        detectedBranchCode: effectiveBranch,
        detectedWeightKg: parsedWeight,
        matchedSignals: signals,
        ignoredLines: ignoredLines,
        invoice: buildPreviewInvoice(effectiveBranch),
      );
    }

    final invoice = buildPreviewInvoice(effectiveBranch)!;

    return OcrOrderValidationResult(
      isValid: true,
      isBlockedNonOrder: false,
      reason:
          'Hóa đơn hợp lệ: ${invoice.companyName} (${invoice.branchName}) • Tài xế ${invoice.driverName ?? "#$effectiveDriverId"}',
      detectedBranchCode: effectiveBranch,
      detectedDriverId: effectiveDriverId,
      detectedDriverName: effectiveDriverName,
      detectedVehiclePlate: effectiveVehiclePlate,
      detectedWeightKg: parsedWeight,
      detectedCargoFromJson: jsonCargo,
      matchedSignals: signals,
      ignoredLines: ignoredLines,
      invoice: invoice,
    );
  }

  static bool _isNoiseLine(String rawLine, String normLower) {
    if (rawLine.length < 2) return true;
    // Dòng chỉ có ký hiệu phân cách, dấu chấm, số thứ tự rời
    if (RegExp(r'^[\s\-=_*#~|./\\:;,!?()\[\]]+$').hasMatch(rawLine)) return true;
    if (RegExp(r'^\d{1,3}$').hasMatch(rawLine)) return true;

    // Lời cảm ơn, chân trang hóa đơn bán lẻ, wifi, mật khẩu, khuyến mãi, ký tên, thu ngân
    if (RegExp(
      r'\b(cam\s*on|hen\s*gap\s*lai|chuc\s*ngon\s*mieng|wifi|pass|mat\s*khau|hotline|cskh|ky\s*ten|thu\s*ngan|tong\s*tien|thanh\s*tien|tien\s*mat|tien\s*thoi|chuyen\s*khoan|vat|thue|khuyen\s*mai|giam\s*gia|voucher|hoa\s*don\s*ban\s*le|phieu\s*tinh\s*tien|gio\s*vao|gio\s*ra|in\s*luc)\b',
    ).hasMatch(normLower)) {
      return true;
    }

    return false;
  }

  static bool _isCompanyLine(String normLower) {
    return RegExp(
      r'\b(cong\s*ty|cty|quan\s*ca\s*phe|tiem\s*ca\s*phe|tiem\s*cafe|quan\s*cafe|phin\s*viet|don\s*vi\s*nhan|khach\s*hang|nguoi\s*nhan|coffee\s*house|highlands|chuoi\s*quan)\b',
    ).hasMatch(normLower);
  }

  static bool _isAddressLine(String normLower) {
    return RegExp(
      r'^(dia\s*chi|d/c|dc|noi\s*giao)\b|\b(duong|phuong|p\.|le\s*van\s*viet|le\s*loi|nguyen\s*anh\s*thu|tp\.?\s*hcm|ho\s*chi\s*minh|so\s+\d+)\b',
    ).hasMatch(normLower);
  }

  static bool _isCargoContentLine(String normLower) {
    return RegExp(
      r'\b(ca\s*phe|arabica|robusta|espresso|hat\s*rang|sua\s*tuoi|sua\s*dac|sua\s*yen\s*mach|sua|syrup|siro|tra\s*o\s*long|o\s*long|matcha|tran\s*chau|bot\s*beo|bot\s*cacao|ly\s*giay|ly\s*nhua|ong\s*hut|nap\s*cau|nguyen\s*lieu|thung|bich|goi|hop|bao)\b|\d+(?:[.,]\d+)?\s*kg\b',
    ).hasMatch(normLower);
  }

  static String _extractCargoFragment(
    String rawLine,
    List<FleetMemberSnapshot> drivers,
  ) {
    // Nếu 1 dòng ghép nhiều phần bằng dấu "-" (VD: "Tài xế Hùng - Quận 9 - 30kg hạt Arabica, 10 thùng sữa")
    // thì chỉ lấy phần nguyên liệu sạch cho ô Nguyên liệu hóa đơn!
    final parts = rawLine.split(RegExp(r'\s+-\s+')).map((e) => e.trim()).toList();
    if (parts.length > 1) {
      final cargoParts = <String>[];
      for (final p in parts) {
        final pNorm = _removeVietnameseDiacritics(p).toLowerCase();
        if (_isCargoContentLine(pNorm) &&
            !_isCompanyLine(pNorm) &&
            _matchDriverInText(p, drivers) == null) {
          cargoParts.add(p);
        }
      }
      if (cargoParts.isNotEmpty) return cargoParts.join(', ');
    }
    return _stripPrefix(
      rawLine,
      RegExp(r'^(?:hang\s*hoa|nguyen\s*lieu|san\s*pham|mo\s*ta|ghi\s*chu)\s*[:\-]\s*',
          caseSensitive: false),
    );
  }

  static String _stripPrefix(String input, RegExp prefix) {
    return input.replaceFirst(prefix, '').trim();
  }

  static double? _sumWeightsKg(String text) {
    final matches =
        RegExp(r'(\d+(?:[.,]\d+)?)\s*kg\b', caseSensitive: false).allMatches(text);
    if (matches.isEmpty) return null;
    var sum = 0.0;
    for (final m in matches) {
      final val = double.tryParse(m.group(1)!.replaceAll(',', '.'));
      if (val != null && val > 0) sum += val;
    }
    return sum > 0 ? sum : null;
  }

  static String? _detectBlockedNonOrderReason(String raw, String normLower) {
    if (RegExp(r'^(https?://|www\.)', caseSensitive: false).hasMatch(raw) ||
        RegExp(
          r'\b(https?://|www\.|facebook\.com|fb\.com|zalo\.me|tiktok\.com|youtube\.com|youtu\.be|shopee\.vn)\b',
        ).hasMatch(normLower)) {
      return 'Đây là đường dẫn Web / mạng xã hội — KHÔNG phải hóa đơn giao nguyên liệu!';
    }

    if (RegExp(
      r'^(WIFI:|BEGIN:VCARD|MECARD:|MATMSG:|MAILTO:|SMSTO:|TEL:|GEO:)',
      caseSensitive: false,
    ).hasMatch(raw)) {
      return 'Đây là mã QR Wi-Fi / Danh bạ / Liên hệ — KHÔNG phải hóa đơn giao nguyên liệu!';
    }

    if (RegExp(r'^000201\d{10,}').hasMatch(raw)) {
      return 'Đây là mã QR chuyển khoản ngân hàng (VietQR) — KHÔNG phải hóa đơn giao nguyên liệu!';
    }

    if (RegExp(r'^[\d\s\-]{6,22}$').hasMatch(raw)) {
      return 'Đây chỉ là mã vạch sản phẩm siêu thị / dãy số — KHÔNG phải hóa đơn giao nguyên liệu!';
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

  /// Khớp Tài xế thông minh theo điểm ưu tiên + loại trừ từ đồng âm tiếng Việt
  /// (tránh lỗi nhận nhầm "năm 2027 / Việt Nam" -> Nam, "5 bao cà phê / bảo quản" -> Bảo, "tuần này" -> Tuấn!).
  static ({int driverId, String driverName, String vehiclePlate})? _matchDriverInText(
    String rawText,
    List<FleetMemberSnapshot> drivers,
  ) {
    final rawLower = rawText.trim().toLowerCase();
    if (rawLower.isEmpty) return null;

    // Loại trừ các cụm từ đồng âm tiếng Việt dễ gây nhận nhầm tên tài xế
    final cleanedRaw = rawLower
        .replaceAll(
          RegExp(
            r'\b(việt\s*nam|miền\s*nam|đông\s*nam|tây\s*nam|phía\s*nam|nam\s*sài\s*gòn|năm\s*\d*|hàng\s*năm|mỗi\s*năm|nằm|thông\s*báo|đảm\s*bảo|bảo\s*quản|bảo\s*hành|báo\s*giá|tuần\s*này|hàng\s*tuần|hùng\s*vương)\b',
          ),
          ' ',
        )
        .replaceAll(
          RegExp(r'\b\d+\s*bao\b|\bbao\s+(?:cà\s*phê|cafe|đường|hạt|đá|bột|ly|nilon)\b'),
          ' ',
        );

    final normLower = _removeVietnameseDiacritics(cleanedRaw).toLowerCase();
    final compactText = normLower.replaceAll(RegExp(r'[\s\-\.]'), '');

    const fallbackList = [
      (id: 1, name: 'Nguyễn Văn Hùng', plate: '51C-456.78'),
      (id: 2, name: 'Trần Minh Tuấn', plate: '51D-889.12'),
      (id: 3, name: 'Lê Hoàng Nam', plate: '51C-702.34'),
      (id: 4, name: 'Phạm Quốc Bảo', plate: '51D-555.68'),
    ];

    final candidates = drivers.isNotEmpty
        ? drivers
            .map((d) => (id: d.driverId, name: d.driverName, plate: d.vehiclePlate))
            .toList()
        : fallbackList;

    // Biến thể lỗi nhận diện chữ viết tay phổ biến của OCR Webcam (chỉ áp dụng khi có ngữ cảnh tài xế!)
    const ocrContextAliases = <String, List<String>>{
      'hung': ['hung', 'hunq', 'huna', 'hunj', 'hùng', 'hủng', 'hừng', 'hưng'],
      'tuan': ['tuan', 'tuân', 'tuấn', 'tuẩn', 'tuán', 'tuần'],
      'nam': ['nam', 'narn'],
      'bao': ['bao', 'bảo', 'báo', 'bào'],
    };

    ({int driverId, String driverName, String vehiclePlate})? bestMatch;
    var bestScore = 0;

    for (var i = 0; i < candidates.length; i++) {
      final c = candidates[i];
      final normFull = _removeVietnameseDiacritics(c.name).toLowerCase();
      final accentedLast =
          c.name.toLowerCase().split(RegExp(r'\s+')).where((p) => p.isNotEmpty).last;
      final normLast = _removeVietnameseDiacritics(accentedLast).toLowerCase();
      final plateCompact = c.plate.toLowerCase().replaceAll(RegExp(r'[\s\-\.]'), '');

      var score = 0;

      // 1. Khớp đầy đủ Họ & Tên hoặc Biển số xe (+100 điểm)
      if (normLower.contains(normFull) ||
          (plateCompact.length >= 6 && compactText.contains(plateCompact))) {
        score = 100;
      }

      // 2. Khớp ngữ cảnh rõ ràng ("đơn cho Hùng", "tài xế Hùng", "anh Hùng", "giao cho Tuấn"...) (+85 điểm)
      final aliases = ocrContextAliases[normLast] ?? [normLast];
      final aliasPattern = aliases.map(RegExp.escape).join('|');
      final contextRegex = RegExp(
        '(?:tai\\s*xe|tx|don\\s*cho|giao\\s*cho|nguoi\\s*giao|shipper|cho\\s*anh|cho\\s*chu|cho|anh|chu)\\s*[:\\-]?\\s*(?:$aliasPattern)(?![a-z0-9])',
      );
      if (score < 85 &&
          (contextRegex.hasMatch(normLower) || contextRegex.hasMatch(cleanedRaw))) {
        score = 85;
      }

      // 3. Khớp chính xác tên có dấu tiếng Việt (VD: "hùng", "tuấn", "bảo") (+65 điểm)
      if (score < 65 &&
          RegExp('(?<![a-zà-ỹ])${RegExp.escape(accentedLast)}(?![a-zà-ỹ])')
              .hasMatch(cleanedRaw)) {
        score = 65;
      }

      // 4. Khớp tên không dấu đã loại trừ từ đồng âm (+45 điểm)
      if (score < 45 &&
          RegExp('\\b${RegExp.escape(normLast)}\\b').hasMatch(normLower)) {
        score = 45;
      }

      // 5. Khớp "xe 1..4" hoặc "driver1..4" (+40 điểm)
      if (score < 40 &&
          RegExp('\\b(?:xe|driver|tai\\s*xe)\\s*${i + 1}\\b').hasMatch(normLower)) {
        score = 40;
      }

      if (score > bestScore) {
        bestScore = score;
        bestMatch = (driverId: c.id, driverName: c.name, vehiclePlate: c.plate);
      }
    }

    return bestMatch;
  }

  static bool _hasCoffeeOrDeliveryKeyword(String normLower) {
    if (normLower.isEmpty) return false;
    return RegExp(
      r'\b(ca\s*phe|cafe|coffee|arabica|robusta|espresso|phin|sua\s*tuoi|sua\s*dac|sua\s*yen\s*mach|sua|syrup|siro|tra\s*o\s*long|o\s*long|matcha|tran\s*chau|bot|ly\s*giay|ly\s*nhua|ong\s*hut|nap\s*cau|nguyen\s*lieu|thung|don\s*hang|hoa\s*don|giao\s*hang|giao|chi\s*nhanh|tai\s*xe|kho|quan\s*ca\s*phe|tiem\s*cafe|ord-[a-z0-9-]+)\b|\d+(?:[.,]\d+)?\s*kg\b',
    ).hasMatch(normLower);
  }

  static String _branchDisplayName(String code) {
    return _branchDefaults[code]?.name ?? code;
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
