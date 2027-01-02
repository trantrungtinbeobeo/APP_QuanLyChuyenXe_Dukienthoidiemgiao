import 'package:material_ui/material_ui.dart';
import '../models/fleet_models.dart';

class DriverOrdersTab extends StatelessWidget {
  const DriverOrdersTab({
    super.key,
    required this.member,
    required this.liveUpdate,
    required this.isLoading,
    required this.signalRConnected,
    required this.onRefresh,
    required this.onOpenMap,
    required this.onTapOrder,
    required this.onMarkDelivered,
  });

  final FleetMemberSnapshot? member;
  final LiveTrackingUpdate? liveUpdate;
  final bool isLoading;
  final bool signalRConnected;
  final Future<void> Function() onRefresh;
  final VoidCallback onOpenMap;
  final void Function(DriverOrderItem order) onTapOrder;
  final Future<void> Function(int orderId) onMarkDelivered;

  Future<void> _confirmDelivered(BuildContext context, DriverOrderItem order) async {
    final ok = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: const Text('Xác nhận giao xong đơn?'),
        content: Text(
          'Xác nhận đã giao nguyên liệu cho "${order.customerName}" (${order.orderCode})?\nTrạng thái sẽ đồng bộ tức thì lên Lịch biểu Web Quản lý kho.',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(ctx).pop(false),
            child: const Text('Chưa'),
          ),
          FilledButton(
            onPressed: () => Navigator.of(ctx).pop(true),
            style: FilledButton.styleFrom(backgroundColor: const Color(0xFF008571)),
            child: const Text('Xác nhận đã giao'),
          ),
        ],
      ),
    );
    if (ok == true) {
      await onMarkDelivered(order.id);
    }
  }

  @override
  Widget build(BuildContext context) {
    final orders = member?.orders ?? const <DriverOrderItem>[];
    final isRunning = member?.isInTransit == true;
    final deliveredCount = orders.where((o) => o.isDelivered).length;
    final inTransitCount = isRunning
        ? orders.where((o) => !o.isDelivered).length
        : 0;
    final pendingCount = isRunning
        ? 0
        : orders.where((o) => !o.isDelivered).length;

    return RefreshIndicator(
      color: const Color(0xFF00A88F),
      onRefresh: onRefresh,
      child: ListView(
        padding: const EdgeInsets.fromLTRB(16, 14, 16, 24),
        children: [
          // Header KPI nhanh của tài xế trong ngày
          Container(
            padding: const EdgeInsets.all(14),
            decoration: BoxDecoration(
              gradient: const LinearGradient(
                colors: [Color(0xFF0B2434), Color(0xFF00695C)],
                begin: Alignment.topLeft,
                end: Alignment.bottomRight,
              ),
              borderRadius: BorderRadius.circular(16),
              boxShadow: const [
                BoxShadow(
                  color: Color(0x22000000),
                  blurRadius: 12,
                  offset: Offset(0, 4),
                ),
              ],
            ),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Row(
                  children: [
                    Container(
                      padding: const EdgeInsets.symmetric(
                        horizontal: 10,
                        vertical: 4,
                      ),
                      decoration: BoxDecoration(
                        color: signalRConnected
                            ? const Color(0x3310B981)
                            : const Color(0x33F59E0B),
                        borderRadius: BorderRadius.circular(999),
                        border: Border.all(
                          color: signalRConnected
                              ? const Color(0xFF34D399)
                              : const Color(0xFFFBBF24),
                        ),
                      ),
                      child: Row(
                        mainAxisSize: MainAxisSize.min,
                        children: [
                          Icon(
                            Icons.circle,
                            size: 8,
                            color: signalRConnected
                                ? const Color(0xFF34D399)
                                : const Color(0xFFFBBF24),
                          ),
                          const SizedBox(width: 6),
                          Text(
                            signalRConnected ? 'Đồng bộ trực tiếp' : 'Đang kết nối lại...',
                            style: const TextStyle(
                              color: Colors.white,
                              fontSize: 11.5,
                              fontWeight: FontWeight.w700,
                            ),
                          ),
                        ],
                      ),
                    ),
                    const Spacer(),
                    Text(
                      member?.vehiclePlate ?? '--',
                      style: const TextStyle(
                        color: Colors.white70,
                        fontSize: 12.5,
                        fontWeight: FontWeight.w600,
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 12),
                Row(
                  children: [
                    _kpiBox('Tổng đơn', '${orders.length}', Colors.white),
                    const SizedBox(width: 8),
                    _kpiBox('Chưa giao', '$pendingCount', const Color(0xFFFDE68A)),
                    const SizedBox(width: 8),
                    _kpiBox('Đang giao', '$inTransitCount', const Color(0xFF93C5FD)),
                    const SizedBox(width: 8),
                    _kpiBox('Đã giao', '$deliveredCount', const Color(0xFF6EE7B7)),
                  ],
                ),
                const SizedBox(height: 12),
                SizedBox(
                  width: double.infinity,
                  child: FilledButton.icon(
                    onPressed: onOpenMap,
                    style: FilledButton.styleFrom(
                      backgroundColor: const Color(0xFF00B89C),
                      foregroundColor: Colors.white,
                      padding: const EdgeInsets.symmetric(vertical: 11),
                      shape: RoundedRectangleBorder(
                        borderRadius: BorderRadius.circular(11),
                      ),
                    ),
                    icon: const Icon(Icons.navigation_rounded, size: 18),
                    label: Text(
                      isRunning
                          ? 'Mở bản đồ hành trình đang giao'
                          : 'Mở bản đồ & Bắt đầu giao hàng',
                      style: const TextStyle(fontWeight: FontWeight.w700),
                    ),
                  ),
                ),
              ],
            ),
          ),

          const SizedBox(height: 16),
          Row(
            children: [
              const Expanded(
                child: Text(
                  'Danh sách đơn nguyên liệu hôm nay',
                  style: TextStyle(
                    fontSize: 15.5,
                    fontWeight: FontWeight.w800,
                    color: Color(0xFF0F172A),
                  ),
                ),
              ),
              if (isLoading)
                const SizedBox(
                  width: 16,
                  height: 16,
                  child: CircularProgressIndicator(strokeWidth: 2),
                ),
            ],
          ),
          const SizedBox(height: 10),

          if (orders.isEmpty)
            Container(
              padding: const EdgeInsets.all(24),
              decoration: BoxDecoration(
                color: Colors.white,
                borderRadius: BorderRadius.circular(14),
                border: Border.all(color: const Color(0xFFE2E8F0)),
              ),
              child: const Column(
                children: [
                  Icon(
                    Icons.inventory_2_outlined,
                    size: 46,
                    color: Color(0xFF94A3B8),
                  ),
                  SizedBox(height: 10),
                  Text(
                    'Chưa có đơn hàng nào hôm nay',
                    style: TextStyle(
                      fontWeight: FontWeight.w700,
                      fontSize: 15,
                      color: Color(0xFF334155),
                    ),
                  ),
                  SizedBox(height: 4),
                  Text(
                    'Khi Quản lý kho quét nhãn đơn hàng (OCR / QR), đơn sẽ tự động xuất hiện ngay tại đây.',
                    textAlign: TextAlign.center,
                    style: TextStyle(fontSize: 13, color: Color(0xFF64748B)),
                  ),
                ],
              ),
            )
          else
            ...orders.asMap().entries.map((entry) {
              final idx = entry.key;
              final order = entry.value;
              final effectiveStatus = order.isDelivered
                  ? 'Đã giao'
                  : (isRunning ? 'Đang giao' : 'Chưa giao');

              final Color statusBg;
              final Color statusFg;
              if (order.isDelivered) {
                statusBg = const Color(0xFFDCFCE7);
                statusFg = const Color(0xFF166534);
              } else if (isRunning) {
                statusBg = const Color(0xFFDBEAFE);
                statusFg = const Color(0xFF1D4ED8);
              } else {
                statusBg = const Color(0xFFFEF3C7);
                statusFg = const Color(0xFFB45309);
              }

              // Khớp Live ETA trực tiếp với bản đồ khi đang giao!
              DateTime? etaUtc;
              if (isRunning && !order.isDelivered) {
                etaUtc = liveUpdate?.broadcastEtaUtc ??
                    order.estimatedArrivalAtStopUtc ??
                    member?.estimatedArrivalUtc;
              }

              return InkWell(
                onTap: () => onTapOrder(order),
                borderRadius: BorderRadius.circular(14),
                child: Container(
                  margin: const EdgeInsets.only(bottom: 10),
                  padding: const EdgeInsets.all(14),
                  decoration: BoxDecoration(
                    color: Colors.white,
                    borderRadius: BorderRadius.circular(14),
                    border: Border.all(
                      color: isRunning && !order.isDelivered
                          ? const Color(0xFF99F6E4)
                          : const Color(0xFFE2E8F0),
                    ),
                    boxShadow: const [
                      BoxShadow(
                        color: Color(0x0A0F172A),
                        blurRadius: 8,
                        offset: Offset(0, 2),
                      ),
                    ],
                  ),
                  child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Row(
                      children: [
                        CircleAvatar(
                          radius: 14,
                          backgroundColor: order.isDelivered
                              ? const Color(0xFF10B981)
                              : const Color(0xFF00A88F),
                          foregroundColor: Colors.white,
                          child: Text(
                            order.isDelivered
                                ? '✓'
                                : '${order.stopSequence ?? (idx + 1)}',
                            style: const TextStyle(
                              fontSize: 12,
                              fontWeight: FontWeight.w800,
                            ),
                          ),
                        ),
                        const SizedBox(width: 10),
                        Expanded(
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Text(
                                order.customerName,
                                style: const TextStyle(
                                  fontWeight: FontWeight.w800,
                                  fontSize: 14.5,
                                  color: Color(0xFF0F172A),
                                ),
                              ),
                              Text(
                                '${order.orderCode} • ${order.districtName ?? "TP.HCM"} • ${order.cargoWeightKg.toStringAsFixed(0)} kg',
                                style: const TextStyle(
                                  fontSize: 12,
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
                            color: statusBg,
                            borderRadius: BorderRadius.circular(999),
                          ),
                          child: Text(
                            effectiveStatus,
                            style: TextStyle(
                              color: statusFg,
                              fontSize: 11.5,
                              fontWeight: FontWeight.w700,
                            ),
                          ),
                        ),
                      ],
                    ),
                    const SizedBox(height: 10),
                    Row(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        const Icon(
                          Icons.location_on_outlined,
                          size: 16,
                          color: Color(0xFF64748B),
                        ),
                        const SizedBox(width: 6),
                        Expanded(
                          child: Text(
                            order.deliveryAddress,
                            style: const TextStyle(
                              fontSize: 12.5,
                              color: Color(0xFF334155),
                            ),
                          ),
                        ),
                      ],
                    ),
                    const SizedBox(height: 6),
                    Container(
                      width: double.infinity,
                      padding: const EdgeInsets.symmetric(
                        horizontal: 10,
                        vertical: 7,
                      ),
                      decoration: BoxDecoration(
                        color: const Color(0xFFF8FAFC),
                        borderRadius: BorderRadius.circular(9),
                      ),
                      child: Text(
                        '☕ ${order.cargoDescription}',
                        style: const TextStyle(
                          fontSize: 12.5,
                          fontWeight: FontWeight.w600,
                          color: Color(0xFF0F172A),
                        ),
                      ),
                    ),
                    const SizedBox(height: 10),
                    Row(
                      children: [
                        if (order.isDelivered)
                          Expanded(
                            child: Text(
                              'Giao xong lúc ${formatVnHourMinute(order.deliveredAt)}',
                              style: const TextStyle(
                                color: Color(0xFF15803D),
                                fontSize: 12.5,
                                fontWeight: FontWeight.w700,
                              ),
                            ),
                          )
                        else if (isRunning && etaUtc != null)
                          Expanded(
                            child: Text(
                              'Dự kiến đến: ${formatVnHourMinute(etaUtc)} (còn ${liveUpdate?.estimatedRemainingMinutes ?? member?.estimatedRemainingMinutes ?? 0}p${liveUpdate != null ? " • ${formatRemainingMeters(liveUpdate!.remainingDistanceMeters)}" : ""})',
                              style: const TextStyle(
                                color: Color(0xFF008270),
                                fontSize: 12.5,
                                fontWeight: FontWeight.w800,
                              ),
                            ),
                          )
                        else
                          const Expanded(
                            child: Text(
                              'Chờ xuất phát từ Kho',
                              style: TextStyle(
                                color: Color(0xFF64748B),
                                fontSize: 12,
                                fontWeight: FontWeight.w600,
                              ),
                            ),
                          ),
                        const SizedBox(width: 8),
                        if (!order.isDelivered && isRunning)
                          FilledButton.tonalIcon(
                            onPressed: () => _confirmDelivered(context, order),
                            style: FilledButton.styleFrom(
                              backgroundColor: const Color(0xFFE6F7F4),
                              foregroundColor: const Color(0xFF00796B),
                              padding: const EdgeInsets.symmetric(
                                horizontal: 12,
                                vertical: 6,
                              ),
                              minimumSize: Size.zero,
                              tapTargetSize: MaterialTapTargetSize.shrinkWrap,
                            ),
                            icon: const Icon(Icons.check_circle_outline, size: 16),
                            label: const Text(
                              'Đã giao xong',
                              style: TextStyle(
                                fontSize: 12,
                                fontWeight: FontWeight.w700,
                              ),
                            ),
                          ),
                      ],
                    ),
                  ],
                ),
              ),
              );
            }),
        ],
      ),
    );
  }

  Widget _kpiBox(String label, String value, Color valueColor) {
    return Expanded(
      child: Container(
        padding: const EdgeInsets.symmetric(vertical: 8, horizontal: 6),
        decoration: BoxDecoration(
          color: const Color(0x1EFFFFFF),
          borderRadius: BorderRadius.circular(10),
        ),
        child: Column(
          children: [
            Text(
              value,
              style: TextStyle(
                color: valueColor,
                fontSize: 18,
                fontWeight: FontWeight.w800,
              ),
            ),
            const SizedBox(height: 2),
            Text(
              label,
              style: const TextStyle(
                color: Colors.white70,
                fontSize: 11,
                fontWeight: FontWeight.w600,
              ),
            ),
          ],
        ),
      ),
    );
  }
}
