import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../core/auth/auth_provider.dart';
import '../../core/providers/vendor_order_provider.dart';
import '../../core/theme.dart';
import '../../core/utils/debouncer.dart';
import 'expirations_screen.dart';
import 'order_detail_screen.dart';
import 'order_group_utils.dart';
import 'placed_order_range.dart';
import '../../shared/widgets/vendor_operations_lock.dart';

/// Orders list — grouped by base order ID (Vendor Web parity).
class OrdersScreen extends StatefulWidget {
  final String? initialStatusFilter;

  const OrdersScreen({super.key, this.initialStatusFilter});

  @override
  State<OrdersScreen> createState() => _OrdersScreenState();
}

class _OrdersScreenState extends State<OrdersScreen> {
  final _searchController = TextEditingController();
  final Debouncer _searchDebouncer = Debouncer(duration: catalogSearchDebounce);
  String _searchQuery = '';
  late String _statusFilter;
  PlacedOrderRange _placed = const PlacedOrderRange();

  static const _statusFilters = <(String id, String label)>[
    ('all', 'All'),
    ('awaiting_vendor_acceptance', 'Awaiting'),
    ('confirmed', 'Confirmed'),
    ('in_transit', 'In Transit'),
    ('active', 'Active'),
    ('returned', 'Returned'),
    ('cancelled', 'Cancelled'),
    ('dispatch_failed', 'Dispatch Failed'),
    ('bought_out', 'Bought Out'),
  ];

  @override
  void initState() {
    super.initState();
    _statusFilter = widget.initialStatusFilter ?? 'all';
    WidgetsBinding.instance.addPostFrameCallback((_) => _load());
  }

  @override
  void didUpdateWidget(covariant OrdersScreen oldWidget) {
    super.didUpdateWidget(oldWidget);
    final next = widget.initialStatusFilter;
    if (next != null && next != oldWidget.initialStatusFilter) {
      setState(() => _statusFilter = next);
      _load();
    }
  }

  @override
  void dispose() {
    _searchDebouncer.dispose();
    _searchController.dispose();
    super.dispose();
  }

  Future<void> _load({bool silent = false}) async {
    final vendorId = Provider.of<AuthProvider>(context, listen: false).vendorId;
    if (vendorId == null || vendorId.isEmpty) return;
    await Provider.of<VendorOrderProvider>(context, listen: false).fetchOrders(
      vendorId,
      silent: silent,
      search: _searchQuery,
      status: _statusFilter,
      placedFrom: _placed.fromUtcIso,
      placedTo: _placed.toUtcIso,
      applyPlacedRange: true,
      reset: true,
    );
  }

  void _maybeLoadMore(ScrollNotification notification) {
    if (notification.metrics.pixels < notification.metrics.maxScrollExtent - 480) {
      return;
    }
    final vendorId = Provider.of<AuthProvider>(context, listen: false).vendorId;
    if (vendorId == null || vendorId.isEmpty) return;
    Provider.of<VendorOrderProvider>(context, listen: false).fetchOrders(
      vendorId,
      search: _searchQuery,
      status: _statusFilter,
      placedFrom: _placed.fromUtcIso,
      placedTo: _placed.toUtcIso,
      applyPlacedRange: true,
      reset: false,
    );
  }

  String _labelFor(String id) =>
      _statusFilters.firstWhere((e) => e.$1 == id, orElse: () => (id, id)).$2;

  Future<void> _openStatusFilterSheet(Map<String, int> counts) async {
    var draft = _statusFilter;
    var draftRange = _placed;
    final options = _statusFilters
        .where((f) => f.$1 != 'bought_out' || (counts[f.$1] ?? 0) > 0)
        .toList();

    final applied = await showModalBottomSheet<bool>(
      context: context,
      isScrollControlled: true,
      backgroundColor: Colors.transparent,
      builder: (ctx) {
        return StatefulBuilder(
          builder: (ctx, setSheetState) {
            final maxH = MediaQuery.of(ctx).size.height * 0.78;
            final bottomInset = MediaQuery.of(ctx).viewInsets.bottom;
            final sheetColors = ctx.appColors;
            return SafeArea(
              child: Align(
                alignment: Alignment.bottomCenter,
                child: Container(
                  constraints: BoxConstraints(maxHeight: maxH),
                  decoration: BoxDecoration(
                    color: AppTheme.bg(ctx),
                    borderRadius: const BorderRadius.vertical(top: Radius.circular(24)),
                    border: Border(top: BorderSide(color: ctx.appColors.border)),
                  ),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.stretch,
                    children: [
                      const SizedBox(height: 10),
                      Center(
                        child: Container(
                          width: 36,
                          height: 4,
                          decoration: BoxDecoration(
                            color: sheetColors.border,
                            borderRadius: BorderRadius.circular(999),
                          ),
                        ),
                      ),
                      Padding(
                        padding: const EdgeInsets.fromLTRB(20, 16, 8, 12),
                        child: Row(
                          children: [
                            Expanded(
                              child: Text(
                                'Filter orders',
                                style: TextStyle(
                                  color: sheetColors.textPrimary,
                                  fontSize: 22,
                                  fontWeight: FontWeight.w700,
                                ),
                              ),
                            ),
                            TextButton(
                              onPressed: () => setSheetState(() {
                                draft = 'all';
                                draftRange = const PlacedOrderRange();
                              }),
                              child: Text(
                                'Clear',
                                style: TextStyle(
                                  color: sheetColors.textMuted,
                                  fontWeight: FontWeight.w600,
                                ),
                              ),
                            ),
                            IconButton(
                              onPressed: () => Navigator.pop(ctx, false),
                              icon: Icon(Icons.close_rounded, color: sheetColors.textMuted),
                            ),
                          ],
                        ),
                      ),
                      Divider(height: 1, color: sheetColors.border),
                      Expanded(
                        child: SingleChildScrollView(
                          padding: const EdgeInsets.fromLTRB(16, 16, 16, 8),
                          child: Column(
                            children: [
                              PlacedOrderRangeSection(
                                value: draftRange,
                                onChanged: (next) => setSheetState(() => draftRange = next),
                              ),
                              const SizedBox(height: 12),
                              Container(
                            decoration: BoxDecoration(
                              color: sheetColors.surface,
                              borderRadius: BorderRadius.circular(16),
                              border: Border.all(
                                color: sheetColors.border.withValues(alpha: 0.7),
                              ),
                            ),
                            clipBehavior: Clip.antiAlias,
                            child: Column(
                              crossAxisAlignment: CrossAxisAlignment.stretch,
                              children: [
                                for (var i = 0; i < options.length; i++) ...[
                                  if (i > 0)
                                    Divider(height: 1, color: sheetColors.border),
                                  _OrdersStatusFilterRow(
                                    label: options[i].$2,
                                    count: counts[options[i].$1] ?? 0,
                                    selected: draft == options[i].$1,
                                    onTap: () =>
                                        setSheetState(() => draft = options[i].$1),
                                  ),
                                ],
                              ],
                            ),
                          ),
                            ],
                          ),
                        ),
                      ),
                      Padding(
                        padding: EdgeInsets.fromLTRB(16, 12, 16, 12 + bottomInset),
                        child: Row(
                          children: [
                            Expanded(
                              child: OutlinedButton(
                                onPressed: () => Navigator.pop(ctx, false),
                                child: const Text('Cancel'),
                              ),
                            ),
                            const SizedBox(width: 12),
                            Expanded(
                              flex: 2,
                              child: ElevatedButton(
                                onPressed: () => Navigator.pop(ctx, true),
                                child: Text(
                                  draftRange.isActive
                                      ? 'Show matching orders'
                                      : draft == 'all'
                                          ? 'Show all orders'
                                          : 'Show ${_labelFor(draft)}',
                                ),
                              ),
                            ),
                          ],
                        ),
                      ),
                    ],
                  ),
                ),
              ),
            );
          },
        );
      },
    );

    if (applied == true && mounted) {
      setState(() {
        _statusFilter = draft;
        _placed = draftRange;
      });
      _load();
    }
  }

  void _openDetail(String orderId) {
    Navigator.of(context).push(
      MaterialPageRoute(
        builder: (_) => OrderDetailScreen(orderId: orderId),
      ),
    );
  }

  Widget _buildScrollHeader({
    required int groupCount,
    required int itemCount,
    required Map<String, int> counts,
    required bool refreshing,
  }) {
    final colors = context.appColors;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        _OrdersSummaryHeader(
          groupCount: groupCount,
          itemCount: itemCount,
          onRefresh: () => _load(),
          refreshing: refreshing,
        ),
        Padding(
          padding: const EdgeInsets.fromLTRB(16, 0, 16, 0),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Row(
                children: [
                  Expanded(
                    child: TextField(
                      controller: _searchController,
                      style: TextStyle(color: colors.textPrimary, fontSize: 14),
                      onChanged: (v) {
                        setState(() => _searchQuery = v);
                        _searchDebouncer.run(_load);
                      },
                      decoration: InputDecoration(
                        hintText: 'Search orders',
                        hintStyle: TextStyle(
                          color: colors.textMuted,
                          fontSize: 13,
                        ),
                        prefixIcon: const Icon(Icons.search_rounded, color: AppTheme.accent, size: 20),
                        prefixIconConstraints: const BoxConstraints(minWidth: 44, maxWidth: 44),
                        isDense: true,
                        filled: true,
                        fillColor: AppTheme.card(context),
                        contentPadding: const EdgeInsets.symmetric(horizontal: 8, vertical: 13),
                        border: OutlineInputBorder(
                          borderRadius: BorderRadius.circular(14),
                          borderSide: BorderSide.none,
                        ),
                        enabledBorder: OutlineInputBorder(
                          borderRadius: BorderRadius.circular(14),
                          borderSide: BorderSide(color: colors.border.withValues(alpha: 0.7)),
                        ),
                        focusedBorder: OutlineInputBorder(
                          borderRadius: BorderRadius.circular(14),
                          borderSide: const BorderSide(color: AppTheme.accent, width: 1.2),
                        ),
                      ),
                    ),
                  ),
                  const SizedBox(width: 8),
                  _OrdersFilterButton(
                    active: _statusFilter != 'all' || _placed.isActive,
                    onTap: () => _openStatusFilterSheet(counts),
                  ),
                ],
              ),
              const SizedBox(height: 8),
              Align(
                alignment: Alignment.centerLeft,
                child: _OrdersToolbarButton(
                  icon: Icons.timer_outlined,
                  label: 'Expirations',
                  onTap: () {
                    Navigator.of(context).push(
                      MaterialPageRoute(builder: (_) => const ExpirationsScreen()),
                    );
                  },
                ),
              ),
            ],
          ),
        ),
        if (_statusFilter != 'all' || _placed.isActive)
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 10, 16, 0),
            child: Align(
              alignment: Alignment.centerLeft,
              child: Wrap(
                spacing: 8,
                runSpacing: 8,
                children: [
                  if (_placed.isActive)
                    _OrdersActiveFilterChip(
                      label: _placed.chipLabel,
                      onClear: () {
                        setState(() => _placed = const PlacedOrderRange());
                        _load();
                      },
                    ),
                  if (_statusFilter != 'all')
                    _OrdersActiveFilterChip(
                      label: '${_labelFor(_statusFilter)} (${counts[_statusFilter] ?? 0})',
                      onClear: () {
                        setState(() => _statusFilter = 'all');
                        _load();
                      },
                    ),
                ],
              ),
            ),
          ),
        Padding(
          padding: const EdgeInsets.fromLTRB(16, 10, 16, 0),
          child: Text.rich(
            TextSpan(
              style: TextStyle(color: colors.textMuted, fontSize: 12, height: 1.35),
              children: const [
                TextSpan(text: 'Status note: '),
                TextSpan(text: 'Cancelled', style: TextStyle(fontWeight: FontWeight.w700)),
                TextSpan(text: ' means the order was cancelled (the reason is shown next to the status). '),
                TextSpan(text: 'Dispatch failed', style: TextStyle(fontWeight: FontWeight.w700)),
                TextSpan(text: ' means reassignment could not find an eligible vendor.'),
              ],
            ),
          ),
        ),
        const SizedBox(height: 8),
      ],
    );
  }

  @override
  Widget build(BuildContext context) {
    final provider = Provider.of<VendorOrderProvider>(context);
    final counts = {
      for (final (id, _) in _statusFilters) id: provider.orderStatusCounts[id] ?? 0,
    };
    if ((counts['all'] ?? 0) == 0 && provider.orderTotalCount > 0) {
      counts['all'] = provider.orderTotalCount;
    }
    final groups = buildOrderGroups(provider.orders);
    final totalItems = provider.orderTotalCount > 0
        ? provider.orderTotalCount
        : provider.orders.length;

    return VendorOperationsLock(
      child: RefreshIndicator(
      color: AppTheme.accent,
      onRefresh: () => _load(),
      child: NotificationListener<ScrollNotification>(
        onNotification: (notification) {
          _maybeLoadMore(notification);
          return false;
        },
        child: CustomScrollView(
        physics: const AlwaysScrollableScrollPhysics(),
        slivers: [
          SliverToBoxAdapter(
            child: _buildScrollHeader(
              groupCount: groups.length,
              itemCount: totalItems,
              counts: counts,
              refreshing: provider.ordersLoading,
            ),
          ),
          if (provider.ordersLoading && provider.orders.isEmpty)
            SliverPadding(
              padding: const EdgeInsets.fromLTRB(16, 0, 16, 96),
              sliver: SliverList(
                delegate: SliverChildBuilderDelegate(
                  (context, index) => Padding(
                    padding: const EdgeInsets.only(bottom: 12),
                    child: _OrderGroupSkeleton(),
                  ),
                  childCount: 3,
                ),
              ),
            )
          else if (groups.isEmpty)
            SliverFillRemaining(
              hasScrollBody: false,
              child: Builder(
                builder: (context) {
                  final colors = context.appColors;
                  return Column(
                    mainAxisAlignment: MainAxisAlignment.center,
                    children: [
                      Icon(Icons.shopping_bag_outlined,
                          size: 56, color: colors.textMuted.withValues(alpha: 0.45)),
                      const SizedBox(height: 12),
                      Text(
                        _searchQuery.isNotEmpty || _statusFilter != 'all'
                            ? 'No orders match your filters.'
                            : 'No orders found.',
                        textAlign: TextAlign.center,
                        style: TextStyle(
                          color: colors.textSecondary,
                          fontWeight: FontWeight.w600,
                        ),
                      ),
                    ],
                  );
                },
              ),
            )
          else
            SliverPadding(
              padding: const EdgeInsets.fromLTRB(16, 4, 16, 96),
              sliver: SliverList.separated(
                itemCount: groups.length,
                separatorBuilder: (context, index) => const SizedBox(height: 12),
                itemBuilder: (context, index) {
                  return _OrderGroupCard(
                    group: groups[index],
                    onOpenItem: _openDetail,
                  );
                },
              ),
            ),
        ],
      ),
      ),
    ),
    );
  }
}

class _OrdersSummaryHeader extends StatelessWidget {
  final int groupCount;
  final int itemCount;
  final VoidCallback onRefresh;
  final bool refreshing;

  const _OrdersSummaryHeader({
    required this.groupCount,
    required this.itemCount,
    required this.onRefresh,
    required this.refreshing,
  });

  @override
  Widget build(BuildContext context) {
    final colors = context.appColors;
    return Container(
      margin: const EdgeInsets.fromLTRB(16, 8, 16, 12),
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        gradient: LinearGradient(
          begin: Alignment.topLeft,
          end: Alignment.bottomRight,
          colors: [
            colors.primarySoft,
            colors.surface,
            colors.surfaceElevated.withValues(alpha: 0.65),
          ],
        ),
        borderRadius: BorderRadius.circular(16),
        border: Border.all(color: colors.accent.withValues(alpha: 0.2)),
      ),
      child: Row(
        children: [
          Container(
            width: 44,
            height: 44,
            decoration: BoxDecoration(
              color: AppTheme.accent.withValues(alpha: 0.16),
              borderRadius: BorderRadius.circular(12),
            ),
            child: const Icon(Icons.shopping_bag_outlined, color: AppTheme.accent),
          ),
          const SizedBox(width: 12),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  groupCount == 0
                      ? 'No orders yet'
                      : '$groupCount ${groupCount == 1 ? 'order' : 'orders'} · $itemCount ${itemCount == 1 ? 'item' : 'items'}',
                  style: TextStyle(
                    color: colors.textPrimary,
                    fontWeight: FontWeight.w800,
                    fontSize: 14,
                  ),
                ),
                Text(
                  'Grouped by order ID. Tap an item to update status.',
                  style: TextStyle(
                    color: colors.textSecondary,
                    fontSize: 11,
                    height: 1.35,
                  ),
                ),
              ],
            ),
          ),
          IconButton(
            onPressed: refreshing ? null : onRefresh,
            icon: refreshing
                ? const SizedBox(
                    width: 20,
                    height: 20,
                    child: CircularProgressIndicator(strokeWidth: 2),
                  )
                : const Icon(Icons.refresh_rounded, color: AppTheme.accent),
          ),
        ],
      ),
    );
  }
}

class _OrderGroupCard extends StatelessWidget {
  final OrderGroup group;
  final ValueChanged<String> onOpenItem;

  const _OrderGroupCard({required this.group, required this.onOpenItem});

  @override
  Widget build(BuildContext context) {
    final colors = context.appColors;
    return Container(
      decoration: BoxDecoration(
        color: AppTheme.card(context),
        borderRadius: BorderRadius.circular(16),
        border: Border.all(color: colors.border.withValues(alpha: 0.65)),
        boxShadow: [
          BoxShadow(
            color: Colors.black.withValues(alpha: context.isDarkMode ? 0.18 : 0.04),
            blurRadius: 10,
            offset: const Offset(0, 2),
          ),
        ],
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          OrderGroupCardHeader(group: group),
          Divider(height: 1, color: colors.border.withValues(alpha: 0.45)),
          Padding(
            padding: const EdgeInsets.fromLTRB(10, 10, 10, 12),
            child: Column(
              children: [
                for (var i = 0; i < group.items.length; i++) ...[
                  if (i > 0) const SizedBox(height: 10),
                  OrderGroupListItem(
                    order: group.items[i],
                    showDeposit: group.items.length > 1,
                    onTap: () => onOpenItem(group.items[i].orderId),
                  ),
                ],
              ],
            ),
          ),
        ],
      ),
    );
  }
}

class _OrderGroupSkeleton extends StatelessWidget {
  @override
  Widget build(BuildContext context) {
    final colors = context.appColors;
    return Container(
      height: 160,
      decoration: BoxDecoration(
        color: AppTheme.card(context),
        borderRadius: BorderRadius.circular(16),
        border: Border.all(color: colors.border.withValues(alpha: 0.5)),
      ),
    );
  }
}

class _OrdersToolbarButton extends StatelessWidget {
  final IconData icon;
  final String label;
  final VoidCallback onTap;

  const _OrdersToolbarButton({
    required this.icon,
    required this.label,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    final colors = context.appColors;

    return Material(
      color: AppTheme.card(context),
      borderRadius: BorderRadius.circular(12),
      child: InkWell(
        onTap: onTap,
        borderRadius: BorderRadius.circular(12),
        child: Container(
          height: 42,
          padding: const EdgeInsets.symmetric(horizontal: 12),
          decoration: BoxDecoration(
            borderRadius: BorderRadius.circular(12),
            border: Border.all(color: colors.border.withValues(alpha: 0.7)),
          ),
          child: Row(
            mainAxisSize: MainAxisSize.min,
            mainAxisAlignment: MainAxisAlignment.center,
            children: [
              Icon(icon, size: 17, color: colors.textSecondary),
              const SizedBox(width: 6),
              Text(
                label,
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: TextStyle(
                  color: colors.textPrimary,
                  fontSize: 12,
                  fontWeight: FontWeight.w700,
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _OrdersFilterButton extends StatelessWidget {
  final bool active;
  final VoidCallback onTap;

  const _OrdersFilterButton({required this.active, required this.onTap});

  @override
  Widget build(BuildContext context) {
    final colors = context.appColors;
    return Material(
      color: active ? AppTheme.accent : AppTheme.card(context),
      borderRadius: BorderRadius.circular(14),
      child: InkWell(
        onTap: onTap,
        borderRadius: BorderRadius.circular(14),
        child: Container(
          width: 48,
          height: 48,
          decoration: BoxDecoration(
            borderRadius: BorderRadius.circular(14),
            border: Border.all(color: active ? AppTheme.accent : colors.border.withValues(alpha: 0.7)),
          ),
          child: Stack(
            alignment: Alignment.center,
            children: [
              Icon(Icons.tune_rounded, size: 20, color: active ? Colors.white : colors.textSecondary),
              if (active)
                Positioned(
                  top: 8,
                  right: 8,
                  child: Container(
                    width: 7,
                    height: 7,
                    decoration: BoxDecoration(color: colors.textPrimary, shape: BoxShape.circle),
                  ),
                ),
            ],
          ),
        ),
      ),
    );
  }
}

class _OrdersActiveFilterChip extends StatelessWidget {
  final String label;
  final VoidCallback onClear;

  const _OrdersActiveFilterChip({required this.label, required this.onClear});

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.only(left: 12, right: 4),
      decoration: BoxDecoration(
        color: const Color(0xFF6C63FF).withValues(alpha: 0.18),
        borderRadius: BorderRadius.circular(999),
        border: Border.all(color: const Color(0xFF6C63FF).withValues(alpha: 0.45)),
      ),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          Text(
            label,
            style: TextStyle(color: context.appColors.textPrimary, fontSize: 13, fontWeight: FontWeight.w600),
          ),
          IconButton(
            onPressed: onClear,
            icon: Icon(Icons.close, size: 16, color: context.appColors.textSecondary),
            padding: EdgeInsets.zero,
            constraints: const BoxConstraints(minWidth: 28, minHeight: 28),
            visualDensity: VisualDensity.compact,
          ),
        ],
      ),
    );
  }
}

class _OrdersStatusFilterRow extends StatelessWidget {
  final String label;
  final int count;
  final bool selected;
  final VoidCallback onTap;

  const _OrdersStatusFilterRow({
    required this.label,
    required this.count,
    required this.selected,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    final colors = context.appColors;
    return Material(
      color: selected ? AppTheme.accent.withValues(alpha: 0.12) : Colors.transparent,
      child: InkWell(
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 14),
          child: Row(
            children: [
              Expanded(
                child: Text(
                  label,
                  style: TextStyle(
                    color: selected ? AppTheme.accent : colors.textPrimary,
                    fontSize: 14,
                    fontWeight: selected ? FontWeight.w700 : FontWeight.w500,
                  ),
                ),
              ),
              Text(
                '$count',
                style: TextStyle(
                  color: selected ? AppTheme.accent : colors.textMuted,
                  fontSize: 13,
                  fontWeight: FontWeight.w600,
                ),
              ),
              const SizedBox(width: 8),
              Icon(
                selected ? Icons.radio_button_checked : Icons.radio_button_off,
                color: selected ? AppTheme.accent : colors.textMuted,
                size: 22,
              ),
            ],
          ),
        ),
      ),
    );
  }
}
