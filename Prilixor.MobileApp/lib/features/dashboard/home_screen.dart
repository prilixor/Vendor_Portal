import 'package:flutter/material.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:provider/provider.dart';
import '../../core/auth/auth_provider.dart';
import '../../core/theme.dart';
import '../../core/utils/debouncer.dart';
import '../../core/providers/address_provider.dart';
import '../../core/providers/product_provider.dart';
import '../../core/providers/favorite_provider.dart';
import '../../core/models/product_model.dart';
import '../../core/models/category_model.dart';
import '../../shared/utils/require_auth.dart';
import '../../shared/widgets/brand_page_loader.dart';
import '../../shared/widgets/browse_product_card.dart';
import '../product/product_detail_screen.dart';
import '../profile/addresses_screen.dart';

class HomeScreen extends StatefulWidget {
  const HomeScreen({super.key});

  @override
  State<HomeScreen> createState() => _HomeScreenState();
}

class _HomeScreenState extends State<HomeScreen> {
  final TextEditingController _searchController = TextEditingController();
  final FocusNode _searchFocus = FocusNode();
  bool _searchOpen = false;
  final FlutterSecureStorage _storage = const FlutterSecureStorage();
  static const _locationPromptKey = 'locationPromptDismissed';

  final Debouncer _catalogSearchDebouncer = Debouncer(
    duration: catalogSearchDebounce,
  );

  String? _selectedCategoryName;
  bool _showFavoritesOnly = false;

  /// Mirrors React browseMode: equipment | chemicals
  String _browseMode = 'equipment';

  /// all | low_stock | out_of_stock — inventory on active listings (matches web Stock filter).
  String _stockFilter = 'all';
  bool _locationPromptChecked = false;

  /// "Later" only snoozes for this app session — not forever across logins.
  bool _locationPromptSnoozed = false;
  bool _addressesLoaded = false;

  @override
  void initState() {
    super.initState();
    _searchController.addListener(_scheduleDebouncedSearch);
    WidgetsBinding.instance.addPostFrameCallback((_) {
      final productProvider = Provider.of<ProductProvider>(
        context,
        listen: false,
      );
      productProvider.fetchCategories();
      productProvider.fetchProducts();
      final auth = Provider.of<AuthProvider>(context, listen: false);
      if (auth.isAuthenticated) {
        Provider.of<FavoriteProvider>(context, listen: false).fetchFavorites();
      }
      _maybeShowLocationPrompt();
    });
  }

  @override
  void dispose() {
    _catalogSearchDebouncer.dispose();
    _searchController.removeListener(_scheduleDebouncedSearch);
    _searchController.dispose();
    _searchFocus.dispose();
    super.dispose();
  }

  void _toggleSearch() {
    final open = !_searchOpen;
    setState(() => _searchOpen = open);
    if (open) {
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (mounted) _searchFocus.requestFocus();
      });
    } else {
      _searchFocus.unfocus();
    }
  }

  void _scheduleDebouncedSearch() {
    _catalogSearchDebouncer.run(_onSearch);
  }

  void _submitSearchNow() {
    _catalogSearchDebouncer.cancel();
    _onSearch();
    if (_searchOpen) {
      setState(() => _searchOpen = false);
      _searchFocus.unfocus();
    }
  }

  bool _hasGeoAddress(AddressProvider addressProvider) =>
      addressProvider.addresses.any(
        (a) =>
            a.latitude != null &&
            a.longitude != null &&
            !(a.latitude == 0 && a.longitude == 0),
      );

  Future<void> _maybeShowLocationPrompt() async {
    if (_locationPromptChecked || !mounted) return;
    _locationPromptChecked = true;
    final auth = Provider.of<AuthProvider>(context, listen: false);
    if (!auth.isAuthenticated) return;

    final addressProvider = Provider.of<AddressProvider>(
      context,
      listen: false,
    );
    await addressProvider.fetchAddresses();
    if (!mounted) return;
    setState(() => _addressesLoaded = true);

    final hasGeo = _hasGeoAddress(addressProvider);
    if (hasGeo) {
      // Clear any legacy permanent dismiss once they have a pin.
      await _storage.delete(key: _locationPromptKey);
      return;
    }

    // Legacy: old builds stored permanent dismiss — clear so login can re-prompt.
    await _storage.delete(key: _locationPromptKey);

    if (_locationPromptSnoozed) return;

    await showDialog<void>(
      context: context,
      builder: (ctx) {
        final colors = ctx.appColors;
        return AlertDialog(
          backgroundColor: colors.surface,
          title: Text(
            'Set location first',
            style: TextStyle(color: colors.textPrimary),
          ),
          content: Text(
            'Add your address with map location to see nearest available products first and get correct delivery charges.',
            style: TextStyle(color: colors.textSecondary),
          ),
          actions: [
            TextButton(
              onPressed: () {
                // Session snooze only — soft banner stays; re-login shows dialog again.
                setState(() => _locationPromptSnoozed = true);
                Navigator.pop(ctx);
              },
              child: Text(
                'Later',
                style: TextStyle(color: colors.textSecondary),
              ),
            ),
            TextButton(
              onPressed: () {
                setState(() => _locationPromptSnoozed = true);
                Navigator.pop(ctx);
                if (!mounted) return;
                Navigator.push(
                  context,
                  MaterialPageRoute(
                    builder: (_) => const AddressesScreen(openAddOnLoad: true),
                  ),
                ).then((_) {
                  if (!mounted) return;
                  Provider.of<AddressProvider>(
                    context,
                    listen: false,
                  ).fetchAddresses();
                });
              },
              child: const Text(
                'Set address now',
                style: TextStyle(
                  color: Color(0xFF6C63FF),
                  fontWeight: FontWeight.bold,
                ),
              ),
            ),
          ],
        );
      },
    );
  }

  Widget _locationBanner(AddressProvider addressProvider) {
    if (!_addressesLoaded || _hasGeoAddress(addressProvider)) {
      return const SizedBox.shrink();
    }
    final colors = context.appColors;
    final isDark = context.isDarkMode;
    return Material(
      color: isDark ? const Color(0xFF1E293B) : colors.primarySoft,
      borderRadius: BorderRadius.circular(12),
      child: InkWell(
        borderRadius: BorderRadius.circular(12),
        onTap: () {
          Navigator.push(
            context,
            MaterialPageRoute(
              builder: (_) => const AddressesScreen(openAddOnLoad: true),
            ),
          ).then((_) {
            if (!mounted) return;
            Provider.of<AddressProvider>(
              context,
              listen: false,
            ).fetchAddresses();
          });
        },
        child: Container(
          width: double.infinity,
          padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 12),
          decoration: BoxDecoration(
            borderRadius: BorderRadius.circular(12),
            border: Border.all(
              color: isDark
                  ? const Color(0xFF6C63FF).withValues(alpha: 0.45)
                  : const Color(0xFF6C63FF).withValues(alpha: 0.35),
            ),
          ),
          child: Row(
            children: [
              const Icon(
                Icons.add_location_alt_outlined,
                color: Color(0xFF6C63FF),
                size: 22,
              ),
              const SizedBox(width: 12),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      'Add delivery address',
                      style: TextStyle(
                        color: colors.textPrimary,
                        fontWeight: FontWeight.w700,
                        fontSize: 13,
                      ),
                    ),
                    const SizedBox(height: 2),
                    Text(
                      'Needed for checkout and delivery charges.',
                      style: TextStyle(
                        color: colors.textSecondary,
                        fontSize: 12,
                      ),
                    ),
                  ],
                ),
              ),
              Icon(Icons.chevron_right, color: colors.textMuted),
            ],
          ),
        ),
      ),
    );
  }

  void _onSearch() {
    final q = _searchController.text.trim();
    Provider.of<ProductProvider>(
      context,
      listen: false,
    ).fetchProducts(search: q.isEmpty ? null : q);
  }

  static bool _isActiveListing(ProductModel p) {
    final ls = p.listingStatus.trim().toLowerCase();
    return ls == 'active' || ls == 'approved';
  }

  List<ProductModel> _catalogBeforeCategory(
    List<ProductModel> all,
    FavoriteProvider favorites,
  ) {
    var result = all.where(_isActiveListing).toList();
    if (_browseMode == 'equipment') {
      result = result.where((p) => p.baseUnit == null).toList();
    } else {
      result = result.where((p) => p.baseUnit != null).toList();
    }
    if (_stockFilter != 'all') {
      result = result
          .where(
            (p) => p.availabilityStatus.trim().toLowerCase() == _stockFilter,
          )
          .toList();
    }
    if (_showFavoritesOnly) {
      result = result.where((p) => favorites.isFavorite(p.id)).toList();
    }
    return result;
  }

  Map<String, int> _categoryCounts(List<ProductModel> catalog) {
    final counts = <String, int>{};
    for (final p in catalog) {
      final name = p.categoryName.trim();
      if (name.isEmpty) continue;
      counts[name] = (counts[name] ?? 0) + 1;
    }
    return counts;
  }

  void _setBrowseMode(String mode) {
    if (_browseMode == mode) return;
    setState(() {
      _browseMode = mode;
      // Clear category if it doesn't belong to the new tab.
      if (_selectedCategoryName != null) {
        final cats = Provider.of<ProductProvider>(
          context,
          listen: false,
        ).categories;
        final stillValid = cats.any(
          (c) =>
              c.categoryName == _selectedCategoryName &&
              (mode == 'chemicals' ? c.isChemical : !c.isChemical),
        );
        if (!stillValid) {
          _selectedCategoryName = null;
        }
      }
    });
    _onSearch();
  }

  @override
  Widget build(BuildContext context) {
    final productProvider = Provider.of<ProductProvider>(context);
    final favoriteProvider = Provider.of<FavoriteProvider>(context);
    final addressProvider = Provider.of<AddressProvider>(context);
    final auth = Provider.of<AuthProvider>(context);

    var products = _catalogBeforeCategory(
      productProvider.products,
      favoriteProvider,
    );
    if (_selectedCategoryName != null) {
      products = products
          .where((p) => p.categoryName == _selectedCategoryName)
          .toList();
    }

    final catalogBeforeCategory = _catalogBeforeCategory(
      productProvider.products,
      favoriteProvider,
    );

    final modeCategories =
        productProvider.categories
            .where(
              (c) => _browseMode == 'chemicals' ? c.isChemical : !c.isChemical,
            )
            .toList()
          ..sort(
            (a, b) => a.categoryName.toLowerCase().compareTo(
              b.categoryName.toLowerCase(),
            ),
          );
    const stockPills = <Map<String, String>>[
      {'id': 'all', 'label': 'All stock'},
      {'id': 'low_stock', 'label': 'Low stock'},
      {'id': 'out_of_stock', 'label': 'Out of stock'},
    ];

    final colors = context.appColors;

    return Scaffold(
      backgroundColor: colors.background,
      body: SafeArea(
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(16, 8, 16, 8),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  Row(
                    children: [
                      Expanded(
                        child: Container(
                          padding: const EdgeInsets.all(3),
                          decoration: BoxDecoration(
                            color: colors.surface,
                            borderRadius: BorderRadius.circular(10),
                          ),
                          child: Row(
                            children: [
                              Expanded(
                                child: _browseModeChip(
                                  'equipment',
                                  'Equipment',
                                ),
                              ),
                              Expanded(
                                child: _browseModeChip(
                                  'chemicals',
                                  'Chemicals',
                                ),
                              ),
                            ],
                          ),
                        ),
                      ),
                      const SizedBox(width: 8),
                      _catalogIconButton(
                        tooltip: _searchOpen ? 'Close search' : 'Search',
                        icon: _searchOpen ? Icons.close : Icons.search,
                        highlighted:
                            _searchOpen ||
                            _searchController.text.trim().isNotEmpty,
                        colors: colors,
                        onTap: _toggleSearch,
                      ),
                      const SizedBox(width: 6),
                      _searchFilterButton(modeCategories, colors),
                    ],
                  ),
                  if (_searchOpen) ...[
                    const SizedBox(height: 8),
                    TextField(
                      controller: _searchController,
                      focusNode: _searchFocus,
                      onSubmitted: (_) => _submitSearchNow(),
                      textInputAction: TextInputAction.search,
                      style: TextStyle(color: colors.textPrimary, fontSize: 15),
                      decoration: InputDecoration(
                        isDense: true,
                        hintText: _browseMode == 'chemicals'
                            ? 'Search chemicals...'
                            : 'Search equipment...',
                        hintStyle: TextStyle(color: colors.textMuted),
                        prefixIcon: Icon(
                          Icons.search,
                          color: colors.textSecondary,
                          size: 22,
                        ),
                        prefixIconConstraints: const BoxConstraints(
                          minWidth: 40,
                          minHeight: 40,
                        ),
                        filled: true,
                        fillColor: colors.surface,
                        border: OutlineInputBorder(
                          borderRadius: BorderRadius.circular(12),
                          borderSide: BorderSide.none,
                        ),
                        contentPadding: const EdgeInsets.symmetric(
                          vertical: 10,
                        ),
                      ),
                    ),
                  ],
                  if (auth.isAuthenticated &&
                      _addressesLoaded &&
                      !_hasGeoAddress(addressProvider)) ...[
                    const SizedBox(height: 8),
                    _locationBanner(addressProvider),
                  ],
                ],
              ),
            ),

            Expanded(
              child: productProvider.isLoading
                  ? const BrandPageLoader()
                  : productProvider.errorMessage != null
                  ? Center(
                      child: Text(
                        productProvider.errorMessage!,
                        style: const TextStyle(color: Colors.redAccent),
                      ),
                    )
                  : LayoutBuilder(
                      builder: (context, constraints) {
                        final width = constraints.maxWidth;
                        final columns = width >= 1200
                            ? 4
                            : width >= 900
                                ? 3
                                : 2;
                        final cardWidth = width.isFinite
                            ? (width - 32 - (columns - 1) * 12) / columns
                            : 160.0;
                        return CustomScrollView(
                          slivers: [
                            SliverToBoxAdapter(
                              child: Padding(
                                padding: const EdgeInsets.fromLTRB(
                                  16,
                                  0,
                                  16,
                                  4,
                                ),
                                child: Text(
                                  _productCountLabel(
                                    catalogBeforeCategory.length,
                                    products.length,
                                  ),
                                  style: const TextStyle(
                                    color: Color(0xFF94A3B8),
                                    fontSize: 13,
                                  ),
                                ),
                              ),
                            ),
                            if (_hasActiveFilters)
                              SliverToBoxAdapter(
                                child: SizedBox(
                                  height: 36,
                                  child: ListView(
                                    scrollDirection: Axis.horizontal,
                                    padding: const EdgeInsets.fromLTRB(
                                      16,
                                      0,
                                      16,
                                      0,
                                    ),
                                    children: [
                                      if (_selectedCategoryName != null)
                                        Padding(
                                          padding: const EdgeInsets.only(
                                            right: 8,
                                          ),
                                          child: _ActiveFilterChip(
                                            label: _selectedCategoryName!,
                                            onClear: () {
                                              setState(
                                                () => _selectedCategoryName =
                                                    null,
                                              );
                                            },
                                          ),
                                        ),
                                      if (_stockFilter != 'all')
                                        Padding(
                                          padding: const EdgeInsets.only(
                                            right: 8,
                                          ),
                                          child: _ActiveFilterChip(
                                            label: stockPills.firstWhere(
                                              (p) => p['id'] == _stockFilter,
                                            )['label']!,
                                            onClear: () => setState(
                                              () => _stockFilter = 'all',
                                            ),
                                          ),
                                        ),
                                      if (_showFavoritesOnly)
                                        Padding(
                                          padding: const EdgeInsets.only(
                                            right: 8,
                                          ),
                                          child: _ActiveFilterChip(
                                            label: 'Favorites',
                                            onClear: () => setState(
                                              () => _showFavoritesOnly = false,
                                            ),
                                          ),
                                        ),
                                      TextButton(
                                        onPressed: _clearAllFilters,
                                        style: TextButton.styleFrom(
                                          foregroundColor: colors.textSecondary,
                                          padding: const EdgeInsets.symmetric(
                                            horizontal: 8,
                                          ),
                                          minimumSize: Size.zero,
                                          tapTargetSize:
                                              MaterialTapTargetSize.shrinkWrap,
                                        ),
                                        child: const Text(
                                          'Clear all',
                                          style: TextStyle(fontSize: 13),
                                        ),
                                      ),
                                    ],
                                  ),
                                ),
                              ),
                            if (products.isEmpty)
                              SliverFillRemaining(
                                hasScrollBody: false,
                                child: Center(
                                  child: Text(
                                    'No listings match your filters.',
                                    style: TextStyle(
                                      color: colors.textSecondary,
                                    ),
                                  ),
                                ),
                              )
                            else
                              SliverPadding(
                                padding: const EdgeInsets.fromLTRB(
                                  16,
                                  8,
                                  16,
                                  148,
                                ),
                                sliver: SliverList(
                                  delegate: SliverChildBuilderDelegate((
                                    context,
                                    index,
                                  ) {
                                    final start = index * columns;
                                    final rowProducts = products
                                        .skip(start)
                                        .take(columns)
                                        .toList();
                                    final rowCount =
                                        (products.length / columns).ceil();
                                    return BrowseProductRow(
                                      products: rowProducts,
                                      columns: columns,
                                      cardWidth: cardWidth,
                                      bottomGap: index == rowCount - 1 ? 0 : 14,
                                      onTap: (product) {
                                        Navigator.push(
                                          context,
                                          MaterialPageRoute(
                                            builder: (_) => ProductDetailScreen(
                                              listingId: product.id,
                                              previewImageUrl:
                                                  product.primaryImageUrl,
                                            ),
                                          ),
                                        );
                                      },
                                    );
                                  }, childCount: (products.length / columns).ceil()),
                                ),
                              ),
                          ],
                        );
                      },
                    ),
            ),
          ],
        ),
      ),
    );
  }

  bool get _hasActiveFilters =>
      _selectedCategoryName != null ||
      _stockFilter != 'all' ||
      _showFavoritesOnly;

  int get _activeFilterCount {
    var n = 0;
    if (_selectedCategoryName != null) n++;
    if (_stockFilter != 'all') n++;
    if (_showFavoritesOnly) n++;
    return n;
  }

  void _clearAllFilters() {
    setState(() {
      _selectedCategoryName = null;
      _stockFilter = 'all';
      _showFavoritesOnly = false;
    });
  }

  String _productCountLabel(int catalogTotal, int visibleTotal) {
    final noun = visibleTotal == 1 ? 'product' : 'products';
    final modeLabel = _browseMode == 'chemicals'
        ? ' for purchase'
        : ' for rent';
    if (_selectedCategoryName != null && visibleTotal != catalogTotal) {
      return '$visibleTotal $noun$modeLabel in $_selectedCategoryName';
    }
    return '$visibleTotal $noun$modeLabel';
  }

  Future<void> _openFiltersSheet(List<CategoryModel> categories) async {
    var draftCategory = _selectedCategoryName;
    var draftStock = _stockFilter;
    var draftFavorites = _showFavoritesOnly;
    final categorySearchController = TextEditingController();

    const stockOptions = <Map<String, String>>[
      {'id': 'all', 'label': 'All stock'},
      {'id': 'low_stock', 'label': 'Low stock'},
      {'id': 'out_of_stock', 'label': 'Out of stock'},
    ];

    int draftCount() {
      var n = 0;
      if (draftCategory != null) n++;
      if (draftStock != 'all') n++;
      if (draftFavorites) n++;
      return n;
    }

    List<CategoryModel> filteredCategories() {
      final q = categorySearchController.text.trim().toLowerCase();
      if (q.isEmpty) return categories;
      return categories
          .where((c) => c.categoryName.toLowerCase().contains(q))
          .toList();
    }

    final applied = await showModalBottomSheet<bool>(
      context: context,
      isScrollControlled: true,
      backgroundColor: Colors.transparent,
      builder: (ctx) {
        return StatefulBuilder(
          builder: (ctx, setSheetState) {
            final colors = ctx.appColors;
            final isDark = ctx.isDarkMode;
            final maxH = MediaQuery.of(ctx).size.height * 0.82;
            final bottomInset = MediaQuery.of(ctx).viewInsets.bottom;
            final count = draftCount();
            final productProvider = Provider.of<ProductProvider>(
              ctx,
              listen: false,
            );
            final favoriteProvider = Provider.of<FavoriteProvider>(
              ctx,
              listen: false,
            );
            // Counts reflect draft stock and draft favorites filters.
            List<ProductModel> draftCatalogSnapshot(
              List<ProductModel> all,
              FavoriteProvider favorites,
            ) {
              var result = all.where(_isActiveListing).toList();
              if (_browseMode == 'equipment') {
                result = result.where((p) => p.baseUnit == null).toList();
              } else {
                result = result.where((p) => p.baseUnit != null).toList();
              }
              if (draftStock != 'all') {
                result = result
                    .where(
                      (p) =>
                          p.availabilityStatus.trim().toLowerCase() ==
                          draftStock,
                    )
                    .toList();
              }
              if (draftFavorites) {
                result = result
                    .where((p) => favorites.isFavorite(p.id))
                    .toList();
              }
              return result;
            }

            final catalogSnapshot = draftCatalogSnapshot(
              productProvider.products,
              favoriteProvider,
            );
            final categoryCountsSnapshot = _categoryCounts(catalogSnapshot);
            final allCategoriesCount = catalogSnapshot.length;

            int? countForCategory(String name) {
              final n = categoryCountsSnapshot[name];
              if (n == null || n <= 0) return null;
              return n;
            }

            return SafeArea(
              top: false,
              left: false,
              right: false,
              child: Align(
                alignment: Alignment.bottomCenter,
                child: Container(
                  width: double.infinity,
                  constraints: BoxConstraints(maxHeight: maxH),
                  decoration: BoxDecoration(
                    color: colors.surface,
                    borderRadius: const BorderRadius.vertical(
                      top: Radius.circular(24),
                    ),
                    border: Border(top: BorderSide(color: colors.border)),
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
                            color: colors.border,
                            borderRadius: BorderRadius.circular(999),
                          ),
                        ),
                      ),
                      Padding(
                        padding: const EdgeInsets.fromLTRB(16, 10, 4, 0),
                        child: Row(
                          children: [
                            Expanded(
                              child: Text(
                                'Filters',
                                style: TextStyle(
                                  color: colors.textPrimary,
                                  fontSize: 18,
                                  fontWeight: FontWeight.w700,
                                  letterSpacing: -0.3,
                                ),
                              ),
                            ),
                            TextButton(
                              onPressed: () {
                                setSheetState(() {
                                  draftCategory = null;
                                  draftStock = 'all';
                                  draftFavorites = false;
                                  categorySearchController.clear();
                                });
                              },
                              child: Text(
                                'Clear all',
                                style: TextStyle(
                                  color: colors.textMuted,
                                  fontWeight: FontWeight.w600,
                                ),
                              ),
                            ),
                            IconButton(
                              onPressed: () => Navigator.pop(ctx, false),
                              icon: Icon(
                                Icons.close_rounded,
                                color: colors.textMuted,
                              ),
                              tooltip: 'Close',
                            ),
                          ],
                        ),
                      ),
                      Divider(height: 1, color: colors.border),
                      Expanded(
                        child: SingleChildScrollView(
                          padding: const EdgeInsets.fromLTRB(12, 12, 12, 8),
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.stretch,
                            children: [
                              _FilterSectionCard(
                                title: 'STOCK',
                                child: Padding(
                                  padding: const EdgeInsets.fromLTRB(
                                    12,
                                    0,
                                    12,
                                    10,
                                  ),
                                  child: Wrap(
                                    spacing: 8,
                                    runSpacing: 8,
                                    children: stockOptions.map((opt) {
                                      final selected = draftStock == opt['id'];
                                      return _StockFilterChip(
                                        label: opt['label']!,
                                        selected: selected,
                                        onTap: () => setSheetState(
                                          () => draftStock = opt['id']!,
                                        ),
                                      );
                                    }).toList(),
                                  ),
                                ),
                              ),
                              const SizedBox(height: 10),
                              _FilterSectionCard(
                                title: 'SAVED',
                                child: _FavoritesFilterRow(
                                  value: draftFavorites,
                                  onChanged: (v) {
                                    if (v &&
                                        !Provider.of<AuthProvider>(
                                          context,
                                          listen: false,
                                        ).isAuthenticated) {
                                      ensureAuthenticated(
                                        context,
                                        message:
                                            'Please log in to see your saved items.',
                                      );
                                      return;
                                    }
                                    setSheetState(() => draftFavorites = v);
                                  },
                                ),
                              ),
                              const SizedBox(height: 10),
                              _FilterSectionCard(
                                title: 'CATEGORY',
                                trailing: '${categories.length} categories',
                                child: Column(
                                  children: [
                                    if (categories.length >= 8)
                                      Padding(
                                        padding: const EdgeInsets.fromLTRB(
                                          12,
                                          0,
                                          12,
                                          6,
                                        ),
                                        child: TextField(
                                          controller: categorySearchController,
                                          onChanged: (_) =>
                                              setSheetState(() {}),
                                          style: TextStyle(
                                            color: colors.textPrimary,
                                            fontSize: 14,
                                          ),
                                          decoration: InputDecoration(
                                            hintText: 'Search categories…',
                                            hintStyle: TextStyle(
                                              color: isDark
                                                  ? const Color(0xFF94A3B8)
                                                  : colors.textMuted,
                                              fontSize: 13,
                                            ),
                                            prefixIcon: Icon(
                                              Icons.search_rounded,
                                              color: isDark
                                                  ? const Color(0xFF94A3B8)
                                                  : colors.textMuted,
                                              size: 18,
                                            ),
                                            filled: true,
                                            fillColor: isDark
                                                ? const Color(
                                                    0xFF334155,
                                                  ).withValues(alpha: 0.45)
                                                : const Color(0xFFF1F5F9),
                                            isDense: true,
                                            contentPadding:
                                                const EdgeInsets.symmetric(
                                                  horizontal: 12,
                                                  vertical: 10,
                                                ),
                                            border: OutlineInputBorder(
                                              borderRadius:
                                                  BorderRadius.circular(10),
                                              borderSide: BorderSide(
                                                color: isDark
                                                    ? const Color(
                                                        0xFF475569,
                                                      ).withValues(alpha: 0.5)
                                                    : colors.border,
                                              ),
                                            ),
                                            enabledBorder: OutlineInputBorder(
                                              borderRadius:
                                                  BorderRadius.circular(10),
                                              borderSide: BorderSide(
                                                color: isDark
                                                    ? const Color(
                                                        0xFF475569,
                                                      ).withValues(alpha: 0.5)
                                                    : colors.border,
                                              ),
                                            ),
                                            focusedBorder: OutlineInputBorder(
                                              borderRadius:
                                                  BorderRadius.circular(10),
                                              borderSide: const BorderSide(
                                                color: Color(0xFF6C63FF),
                                                width: 1.2,
                                              ),
                                            ),
                                          ),
                                        ),
                                      ),
                                    ConstrainedBox(
                                      constraints: const BoxConstraints(
                                        maxHeight: 280,
                                      ),
                                      child: ListView(
                                        shrinkWrap: true,
                                        children: [
                                          if (categorySearchController.text
                                              .trim()
                                              .isEmpty)
                                            _FilterSelectRow(
                                              label: 'All categories',
                                              count: allCategoriesCount,
                                              selected: draftCategory == null,
                                              onTap: () => setSheetState(
                                                () => draftCategory = null,
                                              ),
                                            ),
                                          ...filteredCategories().map((c) {
                                            return _FilterSelectRow(
                                              label: c.categoryName,
                                              count: countForCategory(
                                                c.categoryName,
                                              ),
                                              selected:
                                                  draftCategory ==
                                                  c.categoryName,
                                              onTap: () => setSheetState(
                                                () => draftCategory =
                                                    c.categoryName,
                                              ),
                                              showDivider: true,
                                            );
                                          }),
                                          if (filteredCategories().isEmpty)
                                            Padding(
                                              padding: const EdgeInsets.all(20),
                                              child: Text(
                                                'No categories match',
                                                textAlign: TextAlign.center,
                                                style: TextStyle(
                                                  color: colors.textMuted,
                                                  fontSize: 13,
                                                ),
                                              ),
                                            ),
                                        ],
                                      ),
                                    ),
                                  ],
                                ),
                              ),
                            ],
                          ),
                        ),
                      ),
                      Container(
                        padding: EdgeInsets.fromLTRB(
                          12,
                          10,
                          12,
                          10 + bottomInset,
                        ),
                        decoration: BoxDecoration(
                          color: colors.background,
                          border: Border(top: BorderSide(color: colors.border)),
                        ),
                        child: Row(
                          children: [
                            Expanded(
                              child: OutlinedButton(
                                onPressed: () => Navigator.pop(ctx, false),
                                style: OutlinedButton.styleFrom(
                                  foregroundColor: colors.textSecondary,
                                  side: BorderSide(color: colors.border),
                                  minimumSize: const Size.fromHeight(48),
                                  shape: RoundedRectangleBorder(
                                    borderRadius: BorderRadius.circular(14),
                                  ),
                                ),
                                child: const Text(
                                  'Cancel',
                                  style: TextStyle(fontWeight: FontWeight.w600),
                                ),
                              ),
                            ),
                            const SizedBox(width: 12),
                            Expanded(
                              flex: 2,
                              child: ElevatedButton(
                                onPressed: () => Navigator.pop(ctx, true),
                                style: ElevatedButton.styleFrom(
                                  backgroundColor: colors.accent,
                                  foregroundColor: Colors.white,
                                  elevation: 0,
                                  minimumSize: const Size.fromHeight(48),
                                  shape: RoundedRectangleBorder(
                                    borderRadius: BorderRadius.circular(14),
                                  ),
                                ),
                                child: Text(
                                  count > 0
                                      ? 'Show results ($count)'
                                      : 'Show results',
                                  style: const TextStyle(
                                    fontWeight: FontWeight.w700,
                                    fontSize: 15,
                                  ),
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

    categorySearchController.dispose();

    if (applied == true && mounted) {
      setState(() {
        _selectedCategoryName = draftCategory;
        _stockFilter = draftStock;
        _showFavoritesOnly = draftFavorites;
      });
    }
  }

  Widget _catalogIconButton({
    required String tooltip,
    required IconData icon,
    required bool highlighted,
    required AppPalette colors,
    required VoidCallback onTap,
    Widget? badge,
  }) {
    return Tooltip(
      message: tooltip,
      child: Material(
        color: colors.surface,
        borderRadius: BorderRadius.circular(10),
        clipBehavior: Clip.antiAlias,
        child: InkWell(
          onTap: onTap,
          child: SizedBox(
            width: 40,
            height: 40,
            child: Stack(
              alignment: Alignment.center,
              children: [
                Icon(
                  icon,
                  size: 22,
                  color: highlighted
                      ? const Color(0xFF6C63FF)
                      : colors.textSecondary,
                ),
                if (badge != null) badge,
              ],
            ),
          ),
        ),
      ),
    );
  }

  Widget _searchFilterButton(
    List<CategoryModel> modeCategories,
    AppPalette colors,
  ) {
    return _catalogIconButton(
      tooltip: 'Filters',
      icon: Icons.tune_rounded,
      highlighted: _hasActiveFilters,
      colors: colors,
      onTap: () => _openFiltersSheet(modeCategories),
      badge: _activeFilterCount > 0
          ? Positioned(
              top: 4,
              right: 4,
              child: Container(
                width: 14,
                height: 14,
                alignment: Alignment.center,
                decoration: const BoxDecoration(
                  color: Color(0xFF6C63FF),
                  shape: BoxShape.circle,
                ),
                child: Text(
                  '$_activeFilterCount',
                  style: const TextStyle(
                    color: Colors.white,
                    fontSize: 9,
                    fontWeight: FontWeight.bold,
                    height: 1,
                  ),
                ),
              ),
            )
          : null,
    );
  }

  Widget _browseModeChip(String mode, String label) {
    final colors = context.appColors;
    final selected = _browseMode == mode;
    return GestureDetector(
      onTap: () => _setBrowseMode(mode),
      child: Container(
        padding: const EdgeInsets.symmetric(vertical: 7),
        decoration: BoxDecoration(
          color: selected ? const Color(0xFF6C63FF) : Colors.transparent,
          borderRadius: BorderRadius.circular(10),
        ),
        alignment: Alignment.center,
        child: Text(
          label,
          style: TextStyle(
            color: selected ? Colors.white : colors.textSecondary,
            fontWeight: FontWeight.w600,
            fontSize: 13,
          ),
        ),
      ),
    );
  }
}

class _ActiveFilterChip extends StatelessWidget {
  final String label;
  final VoidCallback onClear;

  const _ActiveFilterChip({required this.label, required this.onClear});

  @override
  Widget build(BuildContext context) {
    final colors = context.appColors;
    return Container(
      padding: const EdgeInsets.only(left: 12, right: 4),
      decoration: BoxDecoration(
        color: colors.accent.withValues(alpha: 0.18),
        borderRadius: BorderRadius.circular(999),
        border: Border.all(color: colors.accent.withValues(alpha: 0.45)),
      ),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          Text(
            label,
            style: TextStyle(
              color: colors.textPrimary,
              fontSize: 13,
              fontWeight: FontWeight.w600,
            ),
          ),
          IconButton(
            onPressed: onClear,
            icon: Icon(Icons.close, size: 16, color: colors.textSecondary),
            padding: EdgeInsets.zero,
            constraints: const BoxConstraints(minWidth: 28, minHeight: 28),
            visualDensity: VisualDensity.compact,
          ),
        ],
      ),
    );
  }
}

class _FilterSectionCard extends StatelessWidget {
  final String title;
  final Widget child;
  final String? trailing;

  const _FilterSectionCard({
    required this.title,
    required this.child,
    this.trailing,
  });

  @override
  Widget build(BuildContext context) {
    final colors = context.appColors;
    return Container(
      decoration: BoxDecoration(
        color: colors.surfaceElevated,
        borderRadius: BorderRadius.circular(16),
        border: Border.all(color: colors.border.withValues(alpha: 0.7)),
      ),
      clipBehavior: Clip.antiAlias,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(12, 10, 12, 6),
            child: Row(
              children: [
                Expanded(
                  child: Text(
                    title,
                    style: TextStyle(
                      color: colors.textMuted,
                      fontSize: 11,
                      fontWeight: FontWeight.w700,
                      letterSpacing: 0.6,
                    ),
                  ),
                ),
                if (trailing != null)
                  Text(
                    trailing!,
                    style: TextStyle(
                      color: colors.textMuted,
                      fontSize: 11,
                      fontWeight: FontWeight.w600,
                    ),
                  ),
              ],
            ),
          ),
          child,
        ],
      ),
    );
  }
}

class _FilterSelectRow extends StatelessWidget {
  final String label;
  final bool selected;
  final VoidCallback onTap;
  final bool showDivider;
  final int? count;

  const _FilterSelectRow({
    required this.label,
    required this.selected,
    required this.onTap,
    this.showDivider = false,
    this.count,
  });

  @override
  Widget build(BuildContext context) {
    final colors = context.appColors;
    return Column(
      children: [
        if (showDivider) Divider(height: 1, color: colors.border),
        Material(
          color: selected
              ? colors.accent.withValues(alpha: 0.12)
              : Colors.transparent,
          child: InkWell(
            onTap: onTap,
            child: Padding(
              padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 11),
              child: Row(
                children: [
                  Expanded(
                    child: Text(
                      label,
                      style: TextStyle(
                        color: selected
                            ? colors.textPrimary
                            : colors.textSecondary,
                        fontSize: 14,
                        fontWeight: selected
                            ? FontWeight.w600
                            : FontWeight.w500,
                      ),
                    ),
                  ),
                  if (count != null)
                    Container(
                      margin: const EdgeInsets.only(right: 10),
                      padding: const EdgeInsets.symmetric(
                        horizontal: 7,
                        vertical: 2,
                      ),
                      decoration: BoxDecoration(
                        color: selected
                            ? const Color(0xFF6C63FF).withValues(alpha: 0.25)
                            : colors.border,
                        borderRadius: BorderRadius.circular(999),
                      ),
                      child: Text(
                        '$count',
                        style: TextStyle(
                          color: selected
                              ? colors.textPrimary
                              : colors.textMuted,
                          fontSize: 11,
                          fontWeight: FontWeight.w600,
                        ),
                      ),
                    ),
                  if (selected)
                    const Icon(
                      Icons.check_circle_rounded,
                      color: Color(0xFF6C63FF),
                      size: 20,
                    ),
                ],
              ),
            ),
          ),
        ),
      ],
    );
  }
}

class _StockFilterChip extends StatelessWidget {
  final String label;
  final bool selected;
  final VoidCallback onTap;

  const _StockFilterChip({
    required this.label,
    required this.selected,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    final colors = context.appColors;
    return Material(
      color: selected ? colors.surface : Colors.transparent,
      borderRadius: BorderRadius.circular(10),
      child: InkWell(
        onTap: onTap,
        borderRadius: BorderRadius.circular(10),
        child: Container(
          padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
          decoration: BoxDecoration(
            borderRadius: BorderRadius.circular(10),
            border: Border.all(
              color: selected ? const Color(0xFF6C63FF) : colors.border,
            ),
            boxShadow: selected
                ? [
                    BoxShadow(
                      color: Colors.black.withValues(alpha: 0.08),
                      blurRadius: 4,
                      offset: const Offset(0, 1),
                    ),
                  ]
                : null,
          ),
          child: Text(
            label,
            style: TextStyle(
              color: selected ? colors.textPrimary : colors.textSecondary,
              fontSize: 13,
              fontWeight: selected ? FontWeight.w700 : FontWeight.w500,
            ),
          ),
        ),
      ),
    );
  }
}

class _FavoritesFilterRow extends StatelessWidget {
  final bool value;
  final ValueChanged<bool> onChanged;

  const _FavoritesFilterRow({required this.value, required this.onChanged});

  @override
  Widget build(BuildContext context) {
    final colors = context.appColors;
    final isDark = context.isDarkMode;

    return Material(
      color: Colors.transparent,
      child: InkWell(
        onTap: () => onChanged(!value),
        child: Padding(
          padding: const EdgeInsets.fromLTRB(12, 8, 12, 10),
          child: Row(
            children: [
              Container(
                width: 32,
                height: 32,
                decoration: BoxDecoration(
                  color: value
                      ? const Color(
                          0xFFEF4444,
                        ).withValues(alpha: isDark ? 0.2 : 0.12)
                      : (isDark
                            ? const Color(0xFF334155).withValues(alpha: 0.5)
                            : const Color(0xFFF1F5F9)),
                  borderRadius: BorderRadius.circular(12),
                  border: Border.all(
                    color: value
                        ? const Color(
                            0xFFEF4444,
                          ).withValues(alpha: isDark ? 0.35 : 0.2)
                        : (isDark
                              ? const Color(0xFF475569).withValues(alpha: 0.4)
                              : const Color(0xFFE2E8F0)),
                  ),
                ),
                child: Icon(
                  value
                      ? Icons.favorite_rounded
                      : Icons.favorite_border_rounded,
                  color: value
                      ? const Color(0xFFEF4444)
                      : (isDark ? const Color(0xFF94A3B8) : colors.textMuted),
                  size: 20,
                ),
              ),
              const SizedBox(width: 12),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      'Favorites only',
                      style: TextStyle(
                        color: colors.textPrimary,
                        fontSize: 14,
                        fontWeight: FontWeight.w600,
                      ),
                    ),
                    const SizedBox(height: 2),
                    Text(
                      'Show items you have saved',
                      style: TextStyle(color: colors.textMuted, fontSize: 12),
                    ),
                  ],
                ),
              ),
              Switch(
                value: value,
                onChanged: onChanged,
                activeTrackColor: const Color(0xFF6C63FF),
                activeThumbColor: Colors.white,
                inactiveThumbColor: Colors.white,
                inactiveTrackColor: isDark
                    ? const Color(0xFF475569)
                    : const Color(0xFFCBD5E1),
                trackOutlineColor: WidgetStateProperty.resolveWith<Color?>(
                  (_) => Colors.transparent,
                ),
                trackOutlineWidth: WidgetStateProperty.all(0),
                materialTapTargetSize: MaterialTapTargetSize.shrinkWrap,
              ),
            ],
          ),
        ),
      ),
    );
  }
}
