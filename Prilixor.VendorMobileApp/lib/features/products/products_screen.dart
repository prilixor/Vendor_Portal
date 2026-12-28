import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../core/auth/auth_provider.dart';
import '../../core/models/vendor_catalog_model.dart';
import '../../core/providers/vendor_catalog_provider.dart';
import '../../core/providers/vendor_profile_provider.dart';
import '../../core/theme.dart';
import '../../core/utils/debouncer.dart';
import '../../shared/widgets/brand_page_loader.dart';
import '../../shared/widgets/listing_thumb.dart';
import '../../shared/widgets/vendor_operations_lock.dart';
import '../../core/providers/vendor_onboarding_provider.dart';
import '../../core/utils/vendor_operations_lock.dart';
import 'listing_type_picker_screen.dart';
import 'product_detail_screen.dart';

/// Vendor product listings — Equipment/Chemical tabs, status + search filters (web parity).
class ProductsScreen extends StatefulWidget {
  final String? initialStatusFilter;
  final bool? initialChemicalTab;

  const ProductsScreen({
    super.key,
    this.initialStatusFilter,
    this.initialChemicalTab,
  });

  @override
  State<ProductsScreen> createState() => _ProductsScreenState();
}

class _ProductsScreenState extends State<ProductsScreen>
    with SingleTickerProviderStateMixin {
  late final TabController _tabController;
  final _searchController = TextEditingController();
  final Debouncer _searchDebouncer = Debouncer(duration: catalogSearchDebounce);
  String _searchQuery = '';
  late String _statusFilter;
  bool _favoritesOnly = false;

  static const _statusFilters = <(String id, String label)>[
    ('all', 'All'),
    ('active', 'Active'),
    ('inactive', 'Inactive'),
    ('draft', 'Draft'),
  ];

  @override
  void initState() {
    super.initState();
    _statusFilter = widget.initialStatusFilter ?? 'all';
    _tabController = TabController(
      length: 2,
      vsync: this,
      initialIndex: widget.initialChemicalTab == true ? 1 : 0,
    );
    _tabController.addListener(() {
      if (_tabController.indexIsChanging) return;
      _load();
    });
    WidgetsBinding.instance.addPostFrameCallback((_) => _load());
  }

  @override
  void dispose() {
    _tabController.dispose();
    _searchDebouncer.dispose();
    _searchController.dispose();
    super.dispose();
  }

  Future<void> _load({bool silent = false}) async {
    final vendorId =
        Provider.of<AuthProvider>(context, listen: false).vendorId;
    if (vendorId == null || vendorId.isEmpty) return;
    await Provider.of<VendorCatalogProvider>(context, listen: false)
        .fetchListingSummaries(
      vendorId,
      silent: silent,
      search: _searchQuery,
      status: _statusFilter,
      isChemical: _tabController.index == 1,
      reset: true,
    );
  }

  void _maybeLoadMore() {
    final vendorId =
        Provider.of<AuthProvider>(context, listen: false).vendorId;
    if (vendorId == null || vendorId.isEmpty) return;
    Provider.of<VendorCatalogProvider>(context, listen: false)
        .fetchListingSummaries(
      vendorId,
      search: _searchQuery,
      status: _statusFilter,
      isChemical: _tabController.index == 1,
      reset: false,
    );
  }

  List<VendorListingRow> _filtered(List<VendorListingRow> rows) {
    if (!_favoritesOnly) return rows;
    return rows.where((row) => row.listing.favoriteCount > 0).toList();
  }

  Future<void> _openStatusFilter(Map<String, int> counts) async {
    var draft = _statusFilter;
    await showModalBottomSheet<void>(
      context: context,
      backgroundColor: AppTheme.card(context),
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(20)),
      ),
      builder: (ctx) {
        return StatefulBuilder(
          builder: (context, setSheetState) {
            return SafeArea(
              child: Padding(
                padding: const EdgeInsets.fromLTRB(20, 12, 20, 20),
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    Center(
                      child: Container(
                        width: 40,
                        height: 4,
                        decoration: BoxDecoration(
                          color: context.appColors.border,
                          borderRadius: BorderRadius.circular(99),
                        ),
                      ),
                    ),
                    const SizedBox(height: 16),
                    Text(
                      'Listing status',
                      style: TextStyle(
                        color: context.appColors.textPrimary,
                        fontSize: 18,
                        fontWeight: FontWeight.bold,
                      ),
                    ),
                    const SizedBox(height: 12),
                    ..._statusFilters.map((entry) {
                      final selected = draft == entry.$1;
                      return Container(
                        margin: const EdgeInsets.only(bottom: 6),
                        decoration: BoxDecoration(
                          color: selected ? AppTheme.accent.withValues(alpha: 0.1) : Colors.transparent,
                          borderRadius: BorderRadius.circular(10),
                        ),
                        child: ListTile(
                          shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(10)),
                          contentPadding: const EdgeInsets.symmetric(horizontal: 12),
                          title: Text(entry.$2, style: TextStyle(color: context.appColors.textPrimary, fontWeight: selected ? FontWeight.w600 : FontWeight.normal)),
                          trailing: Text(
                            '${counts[entry.$1] ?? 0}',
                            style: TextStyle(color: context.appColors.textMuted),
                          ),
                          leading: Icon(
                            selected ? Icons.radio_button_checked : Icons.radio_button_off,
                            color: selected ? AppTheme.accent : context.appColors.textMuted,
                          ),
                          onTap: () => setSheetState(() => draft = entry.$1),
                        ),
                      );
                    }),
                    const SizedBox(height: 12),
                    ElevatedButton(
                      onPressed: () {
                        setState(() => _statusFilter = draft);
                        Navigator.pop(ctx);
                        _load();
                      },
                      style: ElevatedButton.styleFrom(
                        backgroundColor: AppTheme.accent,
                        padding: const EdgeInsets.symmetric(vertical: 14),
                      ),
                      child: const Text('Apply', style: TextStyle(color: Colors.white, fontWeight: FontWeight.bold)),
                    ),
                  ],
                ),
              ),
            );
          },
        );
      },
    );
  }

  String _statusLabel(ListingUiStatus status) {
    switch (status) {
      case ListingUiStatus.active:
        return 'Active';
      case ListingUiStatus.inactive:
        return 'Inactive';
      case ListingUiStatus.draft:
        return 'Draft';
    }
  }

  Future<void> _openCreateListing() async {
    final pending =
        Provider.of<VendorProfileProvider>(context, listen: false).isPending;
    if (pending) {
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content: Text('Available once your account is approved.'),
        ),
      );
      return;
    }
    final isChemicalTab = _tabController.index == 1;
    final result = await Navigator.of(context).push<String>(
      MaterialPageRoute(
        builder: (_) => ListingTypePickerScreen(
          suggestedChemical: isChemicalTab,
        ),
      ),
    );
    if (!mounted) return;
    await _load();
    if (result != null && mounted) {
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Listing saved')),
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    final provider = Provider.of<VendorCatalogProvider>(context);
    final profile = Provider.of<VendorProfileProvider>(context);
    final onboarding = Provider.of<VendorOnboardingProvider>(context);
    final pending = vendorOperationsBlocked(
      accountStatus: profile.status?.accountStatus,
      documents: onboarding.documents,
      bankAccounts: onboarding.bankAccounts,
    );
    final isChemicalTab = _tabController.index == 1;
    final filtered = _filtered(provider.listingRows);
    final catalogTotal =
        isChemicalTab ? provider.chemicalCount : provider.equipmentCount;
    final counts = {
      'all': catalogTotal,
      'active': provider.activeCount,
      'inactive': provider.inactiveCount,
      'draft': provider.draftCount,
    };
    final statusLabel =
        _statusFilters.firstWhere((e) => e.$1 == _statusFilter).$2;

    return VendorOperationsLock(
      child: Scaffold(
      appBar: AppBar(
        title: const Text('Products'),
        actions: [
          IconButton(
            onPressed: pending ? null : _openCreateListing,
            tooltip: pending
                ? 'Available once your account is approved'
                : 'New listing',
            icon: const Icon(Icons.add),
          ),
        ],
        bottom: TabBar(
          controller: _tabController,
          onTap: (_) => setState(() {}),
          tabs: [
            Tab(
              text: 'Equipment (${provider.equipmentCount})',
            ),
            Tab(
              text: 'Chemicals (${provider.chemicalCount})',
            ),
          ],
        ),
      ),
      floatingActionButton: FloatingActionButton.extended(
        onPressed: pending ? null : _openCreateListing,
        backgroundColor: const Color(0xFF6C63FF),
        icon: const Icon(Icons.add),
        label: const Text('New listing'),
      ),
      body: RefreshIndicator(
        color: const Color(0xFF6C63FF),
        onRefresh: () => _load(),
        child: Column(
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(16, 12, 16, 8),
              child: TextField(
                controller: _searchController,
                style: TextStyle(color: context.appColors.textPrimary),
                decoration: InputDecoration(
                  hintText: 'Search title or category…',
                  hintStyle: TextStyle(color: context.appColors.textMuted),
                  prefixIcon: Icon(Icons.search, color: context.appColors.textMuted),
                  filled: true,
                  fillColor: context.appColors.surface,
                  border: OutlineInputBorder(
                    borderRadius: BorderRadius.circular(12),
                    borderSide: BorderSide.none,
                  ),
                  contentPadding: const EdgeInsets.symmetric(vertical: 0),
                ),
                onChanged: (v) {
                  setState(() => _searchQuery = v);
                  _searchDebouncer.run(_load);
                },
              ),
            ),
            Padding(
              padding: const EdgeInsets.symmetric(horizontal: 16),
              child: Row(
                children: [
                  Expanded(
                    child: OutlinedButton.icon(
                      onPressed: () => _openStatusFilter(counts),
                      icon: Icon(Icons.filter_list, size: 18, color: context.appColors.textSecondary),
                      label: Text('Status: $statusLabel (${counts[_statusFilter] ?? 0})'),
                      style: OutlinedButton.styleFrom(
                        foregroundColor: context.appColors.textSecondary,
                        side: BorderSide(color: context.appColors.border),
                      ),
                    ),
                  ),
                  const SizedBox(width: 8),
                  FilterChip(
                    label: const Text('Favorites'),
                    selected: _favoritesOnly,
                    onSelected: (v) => setState(() => _favoritesOnly = v),
                    selectedColor: const Color(0xFF6C63FF).withValues(alpha: 0.35),
                    checkmarkColor: _favoritesOnly ? Colors.white : context.appColors.textSecondary,
                    labelStyle: TextStyle(
                      color: _favoritesOnly ? Colors.white : context.appColors.textSecondary,
                    ),
                  ),
                ],
              ),
            ),
            const SizedBox(height: 8),
            Expanded(
              child: provider.loading && provider.listingRows.isEmpty
                  ? const BrandPageLoader()
                  : provider.error != null && provider.listingRows.isEmpty
                      ? ListView(
                          physics: const AlwaysScrollableScrollPhysics(),
                          children: [
                            const SizedBox(height: 80),
                            Padding(
                              padding: const EdgeInsets.all(24),
                              child: Text(
                                provider.error!,
                                textAlign: TextAlign.center,
                                style: const TextStyle(color: Colors.redAccent),
                              ),
                            ),
                          ],
                        )
                      : filtered.isEmpty
                          ? ListView(
                              physics: const AlwaysScrollableScrollPhysics(),
                              children: [
                                const SizedBox(height: 80),
                                Icon(Icons.inventory_2_outlined,
                                    size: 48, color: context.appColors.textMuted),
                                const SizedBox(height: 12),
                                Text(
                                  'No listings match your filters.',
                                  textAlign: TextAlign.center,
                                  style: TextStyle(color: context.appColors.textMuted),
                                ),
                              ],
                            )
                          : NotificationListener<ScrollNotification>(
                              onNotification: (notification) {
                                if (notification.metrics.pixels >=
                                    notification.metrics.maxScrollExtent - 400) {
                                  _maybeLoadMore();
                                }
                                return false;
                              },
                              child: ListView.separated(
                              physics: const AlwaysScrollableScrollPhysics(),
                              padding: const EdgeInsets.fromLTRB(16, 0, 16, 24),
                              itemCount: filtered.length,
                              separatorBuilder: (context, index) =>
                                  const SizedBox(height: 10),
                              itemBuilder: (context, index) {
                                final row = filtered[index];
                                return _ProductCard(
                                  row: row,
                                  statusLabel: _statusLabel(row.status),
                                  onTap: () {
                                    Navigator.of(context).push(
                                      MaterialPageRoute(
                                        builder: (_) =>
                                            ProductDetailScreen(listingId: row.listing.id),
                                      ),
                                    );
                                  },
                                );
                              },
                            ),
                            ),
            ),
          ],
        ),
      ),
    ),
    );
  }
}

class _ProductCard extends StatelessWidget {
  final VendorListingRow row;
  final String statusLabel;
  final VoidCallback onTap;

  const _ProductCard({
    required this.row,
    required this.statusLabel,
    required this.onTap,
  });

  Color _statusBg(ListingUiStatus status, BuildContext context) {
    switch (status) {
      case ListingUiStatus.active:
        return context.appColors.successSoft;
      case ListingUiStatus.inactive:
        return context.appColors.warningSoft;
      case ListingUiStatus.draft:
        return context.appColors.surfaceElevated;
    }
  }

  Color _statusFg(ListingUiStatus status, BuildContext context) {
    switch (status) {
      case ListingUiStatus.active:
        return context.appColors.success;
      case ListingUiStatus.inactive:
        return context.appColors.warning;
      case ListingUiStatus.draft:
        return context.appColors.textSecondary;
    }
  }

  @override
  Widget build(BuildContext context) {
    final listing = row.listing;
    final colors = context.appColors;
    final title = row.productName.trim().isNotEmpty
        ? row.productName
        : listing.listingTitle;
    final customerPriceLine = row.isChemical
        ? '${_chemicalPrice(row, vendor: false)}${listing.hasCustomVendorPricing ? ' · your payout is set' : ''}'
        : '₹${listing.dailyRent.toStringAsFixed(0)}/day'
            '${listing.hasCustomVendorPricing ? ' · your payout ₹${listing.vendorDailyRent.toStringAsFixed(0)}/day' : ''}'
            ' · Qty ${row.quantity}';
    final vendorPriceLine = row.isChemical
        ? '${_chemicalPrice(row, vendor: true)} · Qty ${row.quantity}'
        : '₹${_inrAmount(listing.vendorDailyRent)}/day · Qty ${row.quantity}';
    final priceLine = showCustomerPricing ? customerPriceLine : vendorPriceLine;

    return Material(
      color: colors.surface,
      borderRadius: BorderRadius.circular(14),
      child: InkWell(
        borderRadius: BorderRadius.circular(14),
        onTap: onTap,
        child: Container(
          padding: const EdgeInsets.all(12),
          decoration: BoxDecoration(
            borderRadius: BorderRadius.circular(14),
            border: Border.all(color: colors.border.withValues(alpha: 0.7)),
            boxShadow: [
              BoxShadow(
                color: Colors.black.withValues(alpha: context.isDarkMode ? 0.12 : 0.04),
                blurRadius: 8,
                offset: const Offset(0, 2),
              ),
            ],
          ),
          child: Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              ListingThumb(
                url: row.primaryImageUrl,
                size: 56,
                semanticsLabel: '$title photo',
              ),
              const SizedBox(width: 12),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Row(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Expanded(
                          child: Text(
                            title,
                            maxLines: 2,
                            overflow: TextOverflow.ellipsis,
                            style: TextStyle(
                              color: colors.textPrimary,
                              fontWeight: FontWeight.w800,
                              fontSize: 15,
                              height: 1.25,
                              letterSpacing: -0.1,
                            ),
                          ),
                        ),
                        const SizedBox(width: 8),
                        Container(
                          padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 4),
                          decoration: BoxDecoration(
                            color: _statusBg(row.status, context),
                            borderRadius: BorderRadius.circular(999),
                            border: Border.all(
                              color: _statusFg(row.status, context).withValues(alpha: 0.25),
                            ),
                          ),
                          child: Text(
                            statusLabel,
                            style: TextStyle(
                              color: _statusFg(row.status, context),
                              fontSize: 10.5,
                              fontWeight: FontWeight.w800,
                            ),
                          ),
                        ),
                      ],
                    ),
                    const SizedBox(height: 4),
                    Text(
                      row.categoryName,
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: TextStyle(
                        color: colors.textMuted,
                        fontSize: 12,
                        fontWeight: FontWeight.w500,
                      ),
                    ),
                    const SizedBox(height: 6),
                    Text(
                      priceLine,
                      style: const TextStyle(
                        color: AppTheme.accent,
                        fontWeight: FontWeight.w700,
                        fontSize: 13,
                      ),
                    ),
                    if (listing.favoriteCount > 0) ...[
                      const SizedBox(height: 6),
                      Row(
                        children: [
                          Icon(
                            Icons.favorite_rounded,
                            size: 13,
                            color: colors.accent.withValues(alpha: 0.85),
                          ),
                          const SizedBox(width: 4),
                          Text(
                            '${listing.favoriteCount} favorites',
                            style: TextStyle(
                              color: colors.textSecondary,
                              fontSize: 11.5,
                              fontWeight: FontWeight.w600,
                            ),
                          ),
                        ],
                      ),
                    ],
                  ],
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }

  String _chemicalPrice(VendorListingRow row, {required bool vendor}) {
    final min = vendor ? row.payoutPriceMin : row.buyPriceMin;
    final max = vendor ? row.payoutPriceMax : row.buyPriceMax;
    if (min != null && max != null && min != max) {
      final range = vendor
          ? '₹${_inrAmount(min)}–${_inrAmount(max)}'
          : '₹${min.toStringAsFixed(0)}–${max.toStringAsFixed(0)}';
      return vendor ? range : '$range · Qty ${row.quantity}';
    }
    if (min != null) {
      final amount = vendor ? '₹${_inrAmount(min)}' : '₹${min.toStringAsFixed(0)}';
      return vendor ? amount : '$amount · Qty ${row.quantity}';
    }
    return vendor ? '—' : 'Qty ${row.quantity}';
  }
}

String _inrAmount(num value) {
  if ((value - value.roundToDouble()).abs() < 0.001) {
    return value.round().toString();
  }
  var text = value.toStringAsFixed(2);
  text = text.replaceFirst(RegExp(r'0+$'), '');
  text = text.replaceFirst(RegExp(r'\.$'), '');
  return text;
}
