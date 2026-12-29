import 'package:flutter/foundation.dart' show kIsWeb;
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';
import 'package:razorpay_flutter/razorpay_flutter.dart';
import '../../core/theme.dart';
import '../../core/providers/checkout_provider.dart';
import '../../shared/utils/razorpay_web_checkout.dart';
import '../../core/providers/cart_provider.dart';
import '../../core/providers/order_provider.dart';
import '../../core/providers/address_provider.dart';
import '../../core/models/cart_model.dart';
import '../../core/models/medical_model.dart';
import '../../core/utils/customer_photo_picker.dart';
import '../../core/utils/platform_file_payload.dart';
import '../../shared/utils/require_auth.dart';
import '../../shared/widgets/brand_page_loader.dart';
import '../../shared/widgets/legal_policy_links.dart';
import '../../shared/widgets/required_field_ux.dart';
import '../../shared/widgets/catalog_image.dart';
import '../../shared/widgets/rent_exceeds_buy_dialog.dart';
import '../../shared/widgets/struck_price.dart';
import '../../core/models/order_quote_model.dart';
import '../../core/utils/gst_label.dart';
import '../../core/utils/rental_period.dart';
import '../profile/addresses_screen.dart';
import '../dashboard/customer_dashboard.dart';
import '../../shared/utils/hosted_payment_page.dart';
import '../../shared/utils/hosted_payment_result.dart';
/// Temporary: hide Vendor pickup from checkout UI (keep code for later).
const bool kShowVendorPickupOption = false;

/// Hide Standard / Express. Checkout always places a standard delivery.
const bool kShowDeliverySpeedOptions = false;

class CheckoutScreen extends StatefulWidget {
  const CheckoutScreen({super.key});

  @override
  State<CheckoutScreen> createState() => _CheckoutScreenState();
}

class _CheckoutScreenState extends State<CheckoutScreen> {
  final _addressSectionKey = GlobalKey();
  String? _selectedAddressId;
  String _deliveryOption = 'standard';
  final Map<String, List<PendingPrescriptionFile>> _prescriptionFiles = {};
  bool _authChecked = false;
  bool _acceptedLegal = false;
  bool _acceptedPrescriptionLegal = false;
  final _discountController = TextEditingController();
  String _appliedDiscountCode = '';

  late Razorpay _razorpay;
  bool _isProcessingCheckout = false;
  bool _openingPayment = false;
  String? _activeCheckoutSessionId;

  @override
  void initState() {
    super.initState();
    if (!kIsWeb) {
      _razorpay = Razorpay();
      _razorpay.on(Razorpay.EVENT_PAYMENT_SUCCESS, _handlePaymentSuccess);
      _razorpay.on(Razorpay.EVENT_PAYMENT_ERROR, _handlePaymentError);
      _razorpay.on(Razorpay.EVENT_EXTERNAL_WALLET, _handleExternalWallet);
    }

    WidgetsBinding.instance.addPostFrameCallback((_) async {
      final ok = await ensureAuthenticated(
        context,
        message: 'Sign in to checkout and place your order.',
      );
      if (!mounted) return;
      if (!ok) {
        Navigator.pop(context);
        return;
      }
      setState(() => _authChecked = true);
      final addrProv = Provider.of<AddressProvider>(context, listen: false);
      await addrProv.fetchAddresses();
      if (!mounted) return;
      if (addrProv.addresses.isNotEmpty) {
        final defaultAddr = addrProv.addresses.firstWhere(
          (a) => a.isDefault,
          orElse: () => addrProv.addresses.first,
        );
        setState(() => _selectedAddressId = defaultAddr.id);
      }
      _fetchQuote();
    });
  }

  @override
  void dispose() {
    _discountController.dispose();
    if (!kIsWeb) {
      _razorpay.clear();
    }
    super.dispose();
  }

  void _handlePaymentSuccess(PaymentSuccessResponse response) async {
    final sessionId = _activeCheckoutSessionId;
    if (sessionId == null || !mounted) {
      if (mounted) setState(() => _isProcessingCheckout = false);
      return;
    }

    final provider = Provider.of<CheckoutProvider>(context, listen: false);
    final cart = Provider.of<CartProvider>(context, listen: false);

    final verified = await provider.verifyCheckout(
      checkoutSessionId: sessionId,
      razorpayOrderId: response.orderId ?? '',
      razorpayPaymentId: response.paymentId ?? '',
      razorpaySignature: response.signature ?? '',
    );

    if (!mounted) return;
    setState(() => _isProcessingCheckout = false);

    if (verified) {
      cart.clearCart();
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content: Text('Payment successful! Your order has been submitted.'),
          backgroundColor: Colors.green,
        ),
      );
      Navigator.of(context).popUntil((route) => route.isFirst);
    } else {
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(provider.errorMessage ?? 'Payment verification failed. Please contact support.'),
          backgroundColor: Colors.redAccent,
        ),
      );
    }
  }

  void _handlePaymentError(PaymentFailureResponse response) {
    if (!mounted) return;
    setState(() => _isProcessingCheckout = false);

    if (_activeCheckoutSessionId != null) {
      // The payment window was closed without paying. The order is saved as "Payment pending":
      // the items now belong to that order, so empty the cart (no duplicate on retry) and let the
      // customer pay again from Orders. Unpaid orders expire on their own after a while.
      _activeCheckoutSessionId = null;
      Provider.of<CartProvider>(context, listen: false).clearCart();
      Provider.of<OrderProvider>(context, listen: false).fetchOrders(silent: true);
      Navigator.of(context).popUntil((route) => route.isFirst);
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content: Text('Payment not completed. Your order is saved as Payment pending. Open Orders and tap Pay now to finish it.'),
          backgroundColor: Colors.orangeAccent,
          duration: Duration(seconds: 6),
        ),
      );
      return;
    }

    final message = response.message ?? 'Payment cancelled or failed.';
    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(
        content: Text(message),
        backgroundColor: Colors.orangeAccent,
      ),
    );
  }

  void _finishHostedCheckout(HostedPaymentOutcome outcome) {
    if (!mounted) return;
    setState(() => _isProcessingCheckout = false);
    final message = switch (outcome) {
      HostedPaymentOutcome.success => 'Payment successful. Your order was sent to vendors.',
      HostedPaymentOutcome.failed => 'Payment was not completed. You can pay again from this list.',
      HostedPaymentOutcome.closed =>
        'Payment not completed. Your order is saved as Payment pending. Tap Pay now to finish it.',
    };
    final color = outcome == HostedPaymentOutcome.success ? Colors.green : Colors.orangeAccent;
    CustomerDashboard.openOrdersTab(context);
    WidgetsBinding.instance.addPostFrameCallback((_) {
      final ctx = CustomerDashboard.navigationKey.currentContext;
      if (ctx == null || !ctx.mounted) return;
      ScaffoldMessenger.of(ctx).showSnackBar(
        SnackBar(content: Text(message), backgroundColor: color, duration: const Duration(seconds: 6)),
      );
    });
  }

  void _handleExternalWallet(ExternalWalletResponse response) {
    if (!mounted) return;
    setState(() => _isProcessingCheckout = false);
    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(content: Text('External Wallet: ${response.walletName}')),
    );
  }

  Future<void> _fetchQuote() async {
    final cart = Provider.of<CartProvider>(context, listen: false);
    if (cart.lines.isEmpty) return;
    // Distance quote needs a delivery address — avoid 400 spam when none selected.
    if (_selectedAddressId == null || _selectedAddressId!.isEmpty) {
      return;
    }
    final provider = Provider.of<CheckoutProvider>(context, listen: false);
    await provider.getQuote(
      cart.lines,
      addressId: _selectedAddressId,
      deliveryOption: kShowDeliverySpeedOptions ? _deliveryOption : 'standard',
      discountCode: _appliedDiscountCode,
    );
    if (!mounted) return;
    await _handleBuySuggestions();
  }

  Future<void> _handleBuySuggestions() async {
    final provider = Provider.of<CheckoutProvider>(context, listen: false);
    final cart = Provider.of<CartProvider>(context, listen: false);
    final quote = provider.quote;
    if (quote == null || quote.buySuggestions.isEmpty) return;

    final pending = quote.buySuggestions
        .where(
          (s) => cart.lines.any(
            (l) => l.listingId == s.listingId && l.orderType == 'rent' && l.isBuyEnabled,
          ),
        )
        .toList();
    if (pending.isEmpty) return;

    final first = pending.first;
    CartLineModel? line;
    for (final l in cart.lines) {
      if (l.listingId == first.listingId && l.orderType == 'rent' && l.isBuyEnabled) {
        line = l;
        break;
      }
    }
    final confirmed = await showRentExceedsBuyDialog(
      context,
      itemTitle: first.listingTitle,
      rentalTotal: first.rentAmount,
      buyTotal: first.buyAmount,
      durationLabel: line == null
          ? 'this rental'
          : (line.rentalDurationLabel?.isNotEmpty == true
              ? line.rentalDurationLabel!
              : formatRentalDuration(line.rentalDays, line.rentalPeriodUnit)),
      buyAvailable: true,
      compulsory: true,
    );
    if (!mounted || confirmed != true) return;

    for (final s in quote.buySuggestions) {
      final match = cart.lines.where(
        (l) =>
            l.listingId == s.listingId &&
            l.orderType == 'rent' &&
            l.isBuyEnabled &&
            (l.buyPrice ?? 0) > 0,
      );
      for (final l in match) {
        cart.updateOrderType(l.listingId, 'buy', productVariantId: l.productVariantId);
      }
    }
    if (!mounted) return;
    ScaffoldMessenger.of(context).showSnackBar(
      const SnackBar(content: Text('Order type updated to Buy'), backgroundColor: Colors.green),
    );
    await _fetchQuote();
  }

  bool _lineHasHealth(CartLineModel line) =>
      _prescriptionFiles[line.listingId]?.isNotEmpty ?? false;

  bool get _hasPrescriptionFiles =>
      _prescriptionFiles.values.any((files) => files.isNotEmpty);

  bool get _prescriptionConsentLocked => _hasPrescriptionFiles;

  bool get _prescriptionConsentAgreed =>
      _prescriptionConsentLocked || _acceptedPrescriptionLegal;

  void _removePrescriptionFile(String listingId, int index) {
    setState(() {
      final next = [...(_prescriptionFiles[listingId] ?? const <PendingPrescriptionFile>[])]
        ..removeAt(index);
      _prescriptionFiles[listingId] = next;
      if (!_hasPrescriptionFiles) {
        _acceptedPrescriptionLegal = false;
      }
    });
  }

  Future<void> _pickPrescription(String listingId) async {
    if (!_prescriptionConsentAgreed) {
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Please agree to the Privacy Policy before uploading a prescription.')),
      );
      return;
    }
    final file = await pickCustomerPrescription(context);
    if (file == null || !mounted) return;
    final size = await platformFileByteLength(file);
    if (!mounted) return;
    if (size > 5 * 1024 * 1024) {
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('File must be at most 5 MB.')),
      );
      return;
    }
    final path = safePlatformFilePath(file);
    final bytes = await readPlatformFileBytes(file);
    if (!mounted) return;
    if ((bytes == null || bytes.isEmpty) && (path == null || path.isEmpty)) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Could not read that file. Try another image or PDF.')),
      );
      return;
    }
    setState(() {
      final next = [...(_prescriptionFiles[listingId] ?? const <PendingPrescriptionFile>[])];
      if (next.length >= 3) return;
      next.add(PendingPrescriptionFile(name: file.name, path: path, bytes: bytes));
      _prescriptionFiles[listingId] = next;
    });
  }

  @override
  Widget build(BuildContext context) {
    final provider = Provider.of<CheckoutProvider>(context);
    final cart = Provider.of<CartProvider>(context);
    final addressProvider = Provider.of<AddressProvider>(context);
    final addresses = addressProvider.addresses;
    final quote = provider.quote;
    final needsPrescription = cart.needsPrescription;
    final rxLines = cart.lines.where((l) => l.prescriptionRequired).toList();
    final colors = context.appColors;
    // Same as product detail: bottomSheet ignores the navigation-bar inset.
    final navBarInset = MediaQuery.viewInsetsOf(context).bottom > 0
        ? 0.0
        : MediaQuery.viewPaddingOf(context).bottom;

    return PopScope(
      canPop: !_openingPayment,
      child: Scaffold(
      backgroundColor: colors.background,
      appBar: AppBar(
        automaticallyImplyLeading: !_openingPayment,
        title: Text(_openingPayment ? 'Secure payment' : 'Checkout', style: TextStyle(color: colors.textPrimary)),
        backgroundColor: colors.surface,
        elevation: 0,
        iconTheme: IconThemeData(color: colors.textPrimary),
      ),
      body: !_authChecked
          ? const BrandPageLoader()
          : _openingPayment
          ? _paymentHandoff(colors)
          : cart.lines.isEmpty
          ? Center(child: Text('Cart is empty', style: TextStyle(color: colors.textPrimary)))
          : Column(
              children: [
                Expanded(
                  child: SingleChildScrollView(
              padding: const EdgeInsets.fromLTRB(20, 20, 20, 12),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text('Order Items', style: TextStyle(color: colors.textPrimary, fontSize: 18, fontWeight: FontWeight.bold)),
                  const SizedBox(height: 16),
                  ...cart.lines.map((line) {
                    return Container(
                      margin: const EdgeInsets.only(bottom: 12),
                      padding: const EdgeInsets.all(12),
                      decoration: BoxDecoration(
                        color: colors.surface,
                        borderRadius: BorderRadius.circular(12),
                        border: Border.all(color: colors.border),
                      ),
                      child: Row(
                        children: [
                          ClipRRect(
                            borderRadius: BorderRadius.circular(8),
                            child: SizedBox(
                              width: 50,
                              height: 50,
                              child: CatalogImage(
                                url: line.primaryImageUrl,
                                width: 50,
                                height: 50,
                                fit: BoxFit.cover,
                              ),
                            ),
                          ),
                          const SizedBox(width: 12),
                          Expanded(
                            child: Column(
                              crossAxisAlignment: CrossAxisAlignment.start,
                              children: [
                                Text(
                                  line.title,
                                  style: TextStyle(color: colors.textPrimary, fontSize: 14, fontWeight: FontWeight.bold),
                                  maxLines: 1,
                                  overflow: TextOverflow.ellipsis,
                                ),
                                const SizedBox(height: 4),
                                Text(
                                  'Qty: ${line.quantity} • ${line.orderType == 'buy' ? 'Buy' : line.usesPricingPlan ? (line.rentalDurationLabel ?? '${line.rentalDurationDays ?? line.rentalDays}-Day Plan') : 'Rent ${formatRentalDuration(line.rentalDays, line.rentalPeriodUnit)}'}',
                                  style: TextStyle(color: colors.textSecondary, fontSize: 12),
                                ),
                                if (line.orderType == 'rent' && line.usesPricingPlan) ...[
                                  const SizedBox(height: 2),
                                  Wrap(
                                    crossAxisAlignment: WrapCrossAlignment.center,
                                    spacing: 6,
                                    children: [
                                      Text(
                                        'Starts on delivery',
                                        style: TextStyle(color: colors.textMuted, fontSize: 11),
                                      ),
                                      if (line.rentalNormalPrice != null &&
                                          line.rentalNormalPrice! > (line.rentalFinalPrice ?? 0)) ...[
                                        Text('·', style: TextStyle(color: colors.textMuted.withValues(alpha: 0.5))),
                                        StruckPrice(
                                          '₹${line.rentalNormalPrice!.toStringAsFixed(0)}',
                                          style: const TextStyle(fontSize: 11, fontWeight: FontWeight.w600),
                                        ),
                                        Text(
                                          '₹${(line.rentalFinalPrice ?? 0).toStringAsFixed(0)}',
                                          style: TextStyle(
                                            color: colors.textPrimary,
                                            fontSize: 11,
                                            fontWeight: FontWeight.w700,
                                          ),
                                        ),
                                      ],
                                    ],
                                  ),
                                ],
                              ],
                            ),
                          ),
                          Text(
                            '₹${line.lineTotal.toStringAsFixed(0)}',
                            style: TextStyle(color: colors.accent, fontSize: 14, fontWeight: FontWeight.bold),
                          ),
                        ],
                      ),
                    );
                  }),

                  const SizedBox(height: 24),
                  KeyedSubtree(
                    key: _addressSectionKey,
                    child: RequiredLabel('Delivery Address', required: true, style: TextStyle(color: colors.textPrimary, fontSize: 18, fontWeight: FontWeight.bold)),
                  ),
                  const SizedBox(height: 8),
                  const RequiredFieldsNote(padding: EdgeInsets.only(bottom: 12)),
                  if (addressProvider.isLoading)
                    Center(child: CircularProgressIndicator(color: colors.accent))
                  else if (addresses.isEmpty)
                    Container(
                      width: double.infinity,
                      padding: const EdgeInsets.all(16),
                      decoration: BoxDecoration(
                        color: colors.surface,
                        borderRadius: BorderRadius.circular(12),
                        border: Border.all(
                          color: kFieldErrorColor.withValues(alpha: 0.55),
                        ),
                      ),
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.stretch,
                        children: [
                          Text(
                            'No delivery address yet',
                            style: TextStyle(
                              color: colors.textPrimary,
                              fontWeight: FontWeight.w700,
                              fontSize: 15,
                            ),
                          ),
                          const SizedBox(height: 6),
                          Text(
                            'Add an address with a map pin to continue checkout.',
                            style: TextStyle(color: colors.textSecondary, fontSize: 13),
                          ),
                          const SizedBox(height: 14),
                          SizedBox(
                            width: double.infinity,
                            child: ElevatedButton.icon(
                              onPressed: () async {
                                await Navigator.push(
                                  context,
                                  MaterialPageRoute(
                                    builder: (_) =>
                                        const AddressesScreen(openAddOnLoad: true),
                                  ),
                                );
                                if (!mounted) return;
                                await addressProvider.fetchAddresses();
                                if (!mounted) return;
                                final refreshed = addressProvider.addresses;
                                if (refreshed.isNotEmpty) {
                                  setState(() {
                                    _selectedAddressId = refreshed.first.id;
                                  });
                                  _fetchQuote();
                                }
                              },
                              icon: const Icon(Icons.add_location_alt_outlined,
                                  color: Colors.white, size: 18),
                              label: const Text(
                                'Add Address',
                                style: TextStyle(
                                  color: Colors.white,
                                  fontWeight: FontWeight.w700,
                                ),
                              ),
                              style: ElevatedButton.styleFrom(
                                backgroundColor: const Color(0xFF6C63FF),
                                elevation: 0,
                                minimumSize: const Size.fromHeight(48),
                                shape: RoundedRectangleBorder(
                                  borderRadius: BorderRadius.circular(12),
                                ),
                              ),
                            ),
                          ),
                        ],
                      ),
                    )
                  else
                    Container(
                      decoration: BoxDecoration(
                        color: colors.surface,
                        borderRadius: BorderRadius.circular(12),
                        border: Border.all(
                          color: _selectedAddressId == null ? kFieldErrorColor : colors.border,
                        ),
                      ),
                      child: DropdownButtonHideUnderline(
                        child: DropdownButton<String>(
                          value: _selectedAddressId,
                          isExpanded: true,
                          dropdownColor: colors.surface,
                          padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 8),
                          style: TextStyle(color: colors.textPrimary, fontSize: 15),
                          icon: Icon(Icons.arrow_drop_down, color: colors.textMuted),
                          hint: Text('Select address', style: TextStyle(color: colors.textMuted)),
                          onChanged: (String? newValue) {
                            setState(() => _selectedAddressId = newValue);
                            _fetchQuote();
                          },
                          items: addresses.map<DropdownMenuItem<String>>((addr) {
                            return DropdownMenuItem<String>(
                              value: addr.id,
                              child: Text('${addr.label ?? 'Address'} - ${addr.line1}, ${addr.city}'),
                            );
                          }).toList(),
                        ),
                      ),
                    ),
                  if (_selectedAddressId == null && addresses.isNotEmpty)
                    const FieldErrorText('Delivery address is required'),

                  const SizedBox(height: 24),
                  Text(
                    kShowDeliverySpeedOptions ? 'Delivery option' : 'Delivery',
                    style: TextStyle(color: colors.textPrimary, fontSize: 18, fontWeight: FontWeight.bold),
                  ),
                  const SizedBox(height: 12),
                  if (kShowDeliverySpeedOptions) ...[
                    _deliveryOptionTile(
                      value: 'standard',
                      title: 'Standard (2-3 days)',
                      trailing: 'Included',
                    ),
                    _deliveryOptionTile(
                      value: 'express',
                      title: 'Express (next-day)',
                      trailing: 'Dynamic',
                    ),
                    if (kShowVendorPickupOption)
                      _deliveryOptionTile(
                        value: 'vendor_pickup',
                        title: 'Vendor pickup',
                        trailing: 'Free',
                      ),
                  ] else
                    Container(
                      width: double.infinity,
                      padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 14),
                      decoration: BoxDecoration(
                        color: colors.surface,
                        borderRadius: BorderRadius.circular(12),
                        border: Border.all(color: colors.border),
                      ),
                      child: Text(
                        "We'll deliver to the address you selected. The vendor confirms the delivery time after accepting your request, and your rental starts on delivery.",
                        style: TextStyle(color: colors.textPrimary, fontSize: 14, height: 1.45),
                      ),
                    ),

                  if (needsPrescription) ...[
                    const SizedBox(height: 24),
                    Container(
                      width: double.infinity,
                      decoration: BoxDecoration(
                        color: colors.surface,
                        borderRadius: BorderRadius.circular(16),
                        border: Border.all(color: colors.accent.withValues(alpha: 0.35)),
                      ),
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Container(
                            width: double.infinity,
                            padding: const EdgeInsets.all(16),
                            decoration: BoxDecoration(
                              color: colors.accent.withValues(alpha: 0.12),
                              borderRadius: const BorderRadius.vertical(top: Radius.circular(16)),
                            ),
                            child: Column(
                              crossAxisAlignment: CrossAxisAlignment.start,
                              children: [
                                Row(
                                  crossAxisAlignment: CrossAxisAlignment.start,
                                  children: [
                                    Icon(Icons.description_outlined, color: colors.accent),
                                    SizedBox(width: 10),
                                    Expanded(
                                      child: Column(
                                        crossAxisAlignment: CrossAxisAlignment.start,
                                        children: [
                                          Text(
                                            'Prescription (optional)',
                                            style: TextStyle(color: colors.textPrimary, fontWeight: FontWeight.bold),
                                          ),
                                          const SizedBox(height: 4),
                                          Text(
                                            'Upload a prescription image or PDF. You can skip this.',
                                            style: TextStyle(color: colors.textSecondary, fontSize: 13),
                                          ),
                                        ],
                                      ),
                                    ),
                                  ],
                                ),
                              ],
                            ),
                          ),
                          Padding(
                            padding: const EdgeInsets.fromLTRB(16, 12, 16, 4),
                            child: Column(
                              crossAxisAlignment: CrossAxisAlignment.start,
                              children: [
                                LegalAgreeCheckbox(
                                  screen: 'prescription',
                                  value: _prescriptionConsentAgreed,
                                  onChanged: (value) => setState(() => _acceptedPrescriptionLegal = value),
                                  prefix: 'I consent to the',
                                  enabled: !_prescriptionConsentLocked,
                                ),
                                if (!_prescriptionConsentAgreed) ...[
                                  const SizedBox(height: 6),
                                  Text(
                                    'Agree to the Privacy Policy before a prescription can be uploaded.',
                                    style: TextStyle(color: colors.textSecondary, fontSize: 12, height: 1.35),
                                  ),
                                ],
                              ],
                            ),
                          ),
                          ...rxLines.map((line) {
                            final files = _prescriptionFiles[line.listingId] ?? const <PendingPrescriptionFile>[];
                            return Padding(
                              padding: const EdgeInsets.fromLTRB(16, 12, 16, 12),
                              child: Column(
                                crossAxisAlignment: CrossAxisAlignment.start,
                                children: [
                                  Text(line.title, style: TextStyle(color: colors.textPrimary, fontWeight: FontWeight.w600)),
                                  if (files.isNotEmpty) ...[
                                    const SizedBox(height: 8),
                                    ...files.asMap().entries.map((entry) => Padding(
                                      padding: const EdgeInsets.only(bottom: 6),
                                      child: Container(
                                        padding: const EdgeInsets.fromLTRB(10, 4, 2, 4),
                                        decoration: BoxDecoration(
                                          color: colors.accent.withValues(alpha: 0.08),
                                          borderRadius: BorderRadius.circular(10),
                                          border: Border.all(color: colors.accent.withValues(alpha: 0.28)),
                                        ),
                                        child: Row(
                                          children: [
                                            Icon(Icons.description_outlined, size: 18, color: colors.accent),
                                            const SizedBox(width: 8),
                                            Expanded(
                                              child: Text(
                                                entry.value.name,
                                                style: TextStyle(color: colors.textSecondary, fontSize: 12),
                                                overflow: TextOverflow.ellipsis,
                                              ),
                                            ),
                                            IconButton(
                                              tooltip: 'Remove prescription',
                                              visualDensity: VisualDensity.compact,
                                              onPressed: () => _removePrescriptionFile(line.listingId, entry.key),
                                              icon: Icon(Icons.delete_outline, color: colors.textMuted),
                                            ),
                                          ],
                                        ),
                                      ),
                                    )),
                                  ],
                                  if (files.length < 3)
                                    TextButton(
                                      onPressed: _prescriptionConsentAgreed
                                          ? () => _pickPrescription(line.listingId)
                                          : null,
                                      child: Text(
                                        files.isEmpty ? 'Upload prescription' : 'Add another file',
                                        style: TextStyle(
                                          color: _prescriptionConsentAgreed ? colors.accent : colors.textMuted,
                                          fontWeight: FontWeight.bold,
                                        ),
                                      ),
                                    ),
                                ],
                              ),
                            );
                          }),
                        ],
                      ),
                    ),
                  ],

                  if (provider.failedLines.isNotEmpty) ...[
                    const SizedBox(height: 16),
                    Container(
                      width: double.infinity,
                      padding: const EdgeInsets.all(12),
                      decoration: BoxDecoration(
                        color: Colors.amber.withValues(alpha: 0.1),
                        borderRadius: BorderRadius.circular(12),
                        border: Border.all(color: Colors.amber.withValues(alpha: 0.4)),
                      ),
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          const Text('Some items could not be placed', style: TextStyle(color: Colors.amber, fontWeight: FontWeight.bold)),
                          const SizedBox(height: 8),
                          ...provider.failedLines.map((l) {
                            final message = (l['message'] ?? 'Failed').toString();
                            final suggestions = (l['variantSuggestions'] as List?)
                                    ?.whereType<Map>()
                                    .map((e) => Map<String, dynamic>.from(e))
                                    .toList() ??
                                const <Map<String, dynamic>>[];
                            return Padding(
                              padding: const EdgeInsets.only(bottom: 10),
                              child: Column(
                                crossAxisAlignment: CrossAxisAlignment.start,
                                children: [
                                  Text(
                                    '• $message',
                                    style: const TextStyle(color: Colors.amber, fontSize: 12),
                                  ),
                                  if (suggestions.isNotEmpty) ...[
                                    const SizedBox(height: 6),
                                    Text(
                                      'Available packaging sizes:',
                                      style: TextStyle(color: colors.textMuted, fontSize: 11),
                                    ),
                                    const SizedBox(height: 6),
                                    Wrap(
                                      spacing: 6,
                                      runSpacing: 6,
                                      children: suggestions.map((s) {
                                        final sizeValue = s['sizeValue']?.toString() ?? '';
                                        final sizeUnit = s['sizeUnit']?.toString() ?? '';
                                        final buyPrice = (s['buyPrice'] as num?)?.toDouble() ?? 0;
                                        final qty = (s['availableQuantity'] as num?)?.toInt() ?? 0;
                                        return Container(
                                          padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
                                          decoration: BoxDecoration(
                                            color: colors.surfaceElevated,
                                            borderRadius: BorderRadius.circular(999),
                                            border: Border.all(color: Colors.amber.withValues(alpha: 0.35)),
                                          ),
                                          child: Text(
                                            '$sizeValue $sizeUnit · ₹${buyPrice.toStringAsFixed(0)} · $qty in stock',
                                            style: TextStyle(color: colors.textSecondary, fontSize: 11),
                                          ),
                                        );
                                      }).toList(),
                                    ),
                                    const SizedBox(height: 4),
                                    Text(
                                      'Update packaging size or quantity in your cart, then try again.',
                                      style: TextStyle(color: colors.textMuted, fontSize: 11),
                                    ),
                                  ],
                                ],
                              ),
                            );
                          }),
                        ],
                      ),
                    ),
                  ],

                  const SizedBox(height: 24),
                  Text('Order Summary', style: TextStyle(color: colors.textPrimary, fontSize: 18, fontWeight: FontWeight.bold)),
                  const SizedBox(height: 16),
                  if (provider.isLoading)
                    Center(
                      child: Padding(
                        padding: EdgeInsets.all(20),
                        child: CircularProgressIndicator(color: colors.accent),
                      ),
                    )
                  else if (provider.errorMessage != null)
                    _CheckoutNotice(
                      message: provider.errorMessage!,
                      onChangeAddress: () {
                        final target = _addressSectionKey.currentContext;
                        if (target == null) return;
                        Scrollable.ensureVisible(
                          target,
                          duration: const Duration(milliseconds: 350),
                          curve: Curves.easeOutCubic,
                          alignment: 0.05,
                        );
                      },
                    )
                  else if (quote != null)
                    Container(
                      padding: const EdgeInsets.all(16),
                      decoration: BoxDecoration(
                        color: colors.surface,
                        borderRadius: BorderRadius.circular(16),
                        border: Border.all(color: colors.border),
                      ),
                      child: Column(
                        children: [
                          TextField(
                            controller: _discountController,
                            textCapitalization: TextCapitalization.characters,
                            decoration: InputDecoration(
                              labelText: 'Discount code',
                              hintText: 'Enter code',
                              isDense: true,
                              suffixIcon: TextButton(
                                onPressed: provider.isLoading || _discountController.text.trim().isEmpty
                                    ? null
                                    : () {
                                        final code = _discountController.text.trim().toUpperCase();
                                        _discountController.value = TextEditingValue(
                                          text: code,
                                          selection: TextSelection.collapsed(offset: code.length),
                                        );
                                        setState(() => _appliedDiscountCode = code);
                                        _fetchQuote();
                                      },
                                child: const Text('Apply'),
                              ),
                            ),
                            onChanged: (_) => setState(() {}),
                          ),
                          if (_appliedDiscountCode.isNotEmpty &&
                              (quote.discountMessage?.isNotEmpty ?? false))
                            Padding(
                              padding: const EdgeInsets.only(top: 6),
                              child: Align(
                                alignment: Alignment.centerLeft,
                                child: Text(
                                  quote.discountMessage!,
                                  style: const TextStyle(color: Colors.redAccent, fontSize: 12),
                                ),
                              ),
                            ),
                          if (_appliedDiscountCode.isEmpty &&
                              (quote.publicDiscountLabel?.isNotEmpty ?? false))
                            Align(
                              alignment: Alignment.centerLeft,
                              child: TextButton(
                                onPressed: () {
                                  final code = (quote.publicDiscountCode ?? '').toUpperCase();
                                  _discountController.value = TextEditingValue(
                                    text: code,
                                    selection: TextSelection.collapsed(offset: code.length),
                                  );
                                  setState(() => _appliedDiscountCode = code);
                                  _fetchQuote();
                                },
                                child: Text(quote.publicDiscountLabel!),
                              ),
                            ),
                          if (_appliedDiscountCode.isNotEmpty)
                            Align(
                              alignment: Alignment.centerLeft,
                              child: TextButton(
                                onPressed: () {
                                  _discountController.clear();
                                  setState(() => _appliedDiscountCode = '');
                                  _fetchQuote();
                                },
                                child: Text('Remove $_appliedDiscountCode'),
                              ),
                            ),
                          const SizedBox(height: 12),
                          _buildQuoteRow('Subtotal', quote.subtotalAmount),
                          if (quote.discountAmount > 0) ...[
                            const SizedBox(height: 8),
                            _buildQuoteRow(
                              quote.discountCode == null || quote.discountCode!.isEmpty
                                  ? 'Discount'
                                  : 'Discount (${quote.discountCode})',
                              quote.discountAmount,
                              deduct: true,
                            ),
                          ],
                          if (quote.depositAmount > 0) ...[
                            const SizedBox(height: 8),
                            _buildQuoteRow('Security Deposit', quote.depositAmount),
                          ],
                          if (quote.expressFeeAmount > 0) ...[
                            const SizedBox(height: 8),
                            _buildQuoteRow('Express delivery', quote.expressFeeAmount),
                          ],
                          if (quote.distanceFeeAmount > 0) ...[
                            const SizedBox(height: 8),
                            _buildQuoteRow('Distance delivery fee', quote.distanceFeeAmount),
                          ],
                          if (false && quote.serviceFeeAmount > 0) ...[
                            const SizedBox(height: 8),
                            _buildQuoteRow('Service Fee', quote.serviceFeeAmount),
                          ],
                          ..._gstSummaryRows(quote),
                          Padding(
                            padding: const EdgeInsets.symmetric(vertical: 12),
                            child: Divider(color: colors.border),
                          ),
                          Row(
                            mainAxisAlignment: MainAxisAlignment.spaceBetween,
                            children: [
                              Text('Total Amount', style: TextStyle(color: colors.textPrimary, fontSize: 18, fontWeight: FontWeight.bold)),
                              Text(
                                '₹${quote.totalAmount.toStringAsFixed(0)}',
                                style: TextStyle(color: colors.accent, fontSize: 20, fontWeight: FontWeight.bold),
                              ),
                            ],
                          ),
                        ],
                      ),
                    ),
                  const SizedBox(height: 8),
                ],
              ),
            ),
                ),
                if (quote != null)
                  ConstrainedBox(
                    constraints: BoxConstraints(
                      maxHeight: MediaQuery.sizeOf(context).height * 0.42,
                    ),
                    child: SingleChildScrollView(
                      child: Container(
              padding: EdgeInsets.fromLTRB(20, 12, 20, 12 + navBarInset),
              decoration: BoxDecoration(
                color: colors.surface,
                border: Border(top: BorderSide(color: colors.border)),
              ),
              child: Column(
                mainAxisSize: MainAxisSize.min,
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  LegalAgreeCheckbox(
                    screen: 'checkout',
                    value: _acceptedLegal,
                    onChanged: (value) => setState(() => _acceptedLegal = value),
                    prefix: 'I agree to the',
                  ),
                  if (cart.lines.any((l) => l.prescriptionRequired && _lineHasHealth(l))) ...[
                    const SizedBox(height: 8),
                    LegalAgreeCheckbox(
                      screen: 'prescription',
                      value: _prescriptionConsentAgreed,
                      onChanged: (value) => setState(() => _acceptedPrescriptionLegal = value),
                      prefix: 'I consent to the',
                      enabled: !_prescriptionConsentLocked,
                    ),
                  ],
                  const SizedBox(height: 12),
                  if (quote.ablePayTestMode) ...[
                    _testPaymentNote(
                      const Text.rich(
                        TextSpan(
                          style: TextStyle(fontSize: 12, height: 1.4, color: Color(0xFF451A03)),
                          children: [
                            TextSpan(
                              text: 'Test payment. No real money is charged.\n',
                              style: TextStyle(fontWeight: FontWeight.w700),
                            ),
                            TextSpan(
                              text: 'On the payment page choose Netbanking, then Demo Netbanking, then Success.',
                            ),
                          ],
                        ),
                      ),
                    ),
                    const SizedBox(height: 12),
                  ] else if (quote.razorpayTestMode) ...[
                    _testPaymentNote(
                      const Text.rich(
                        TextSpan(
                          style: TextStyle(fontSize: 12, height: 1.4, color: Color(0xFF451A03)),
                          children: [
                            TextSpan(
                              text: 'Test payment. No real money is charged.\n',
                              style: TextStyle(fontWeight: FontWeight.w700),
                            ),
                            TextSpan(text: 'Use card '),
                            TextSpan(
                              text: '4100 2800 0000 1007',
                              style: TextStyle(fontWeight: FontWeight.w700),
                            ),
                            TextSpan(
                              text: '. Any future expiry, any CVV, and any name. If a bank page opens, choose Success.',
                            ),
                          ],
                        ),
                      ),
                    ),
                    const SizedBox(height: 12),
                  ],
                  SizedBox(
                width: double.infinity,
                height: 56,
                child: ElevatedButton(
                  style: ElevatedButton.styleFrom(
                    backgroundColor: colors.accent,
                    disabledBackgroundColor: colors.border,
                    shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(16)),
                  ),
                  onPressed: provider.isPlacingOrder ||
                          _isProcessingCheckout ||
                          provider.errorMessage != null ||
                          (_appliedDiscountCode.isNotEmpty &&
                              (quote.discountMessage?.isNotEmpty ?? false)) ||
                          !_acceptedLegal ||
                          (cart.lines.any((l) => l.prescriptionRequired && _lineHasHealth(l)) &&
                              !_prescriptionConsentAgreed)
                      ? null
                      : () async {
                          if (_deliveryOption != 'vendor_pickup' &&
                              (_selectedAddressId == null || addresses.isEmpty)) {
                            showRequiredFieldsBlocked(
                              context,
                              message: 'Please fill in the required fields. Select a delivery address.',
                            );
                            return;
                          }
                          setState(() => _isProcessingCheckout = true);

                          final session = await provider.createCheckout(
                            cart.lines,
                            addressId: _selectedAddressId,
                            deliveryOption: kShowDeliverySpeedOptions ? _deliveryOption : 'standard',
                            prescriptionFiles: _prescriptionFiles,
                            acceptedLegal: _acceptedLegal,
                            acceptedPrescriptionLegal: cart.lines.any((l) =>
                                    l.prescriptionRequired && _lineHasHealth(l)) &&
                                _prescriptionConsentAgreed,
                            discountCode: _appliedDiscountCode,
                          );

                          if (!context.mounted) return;
                          if (session == null) {
                            setState(() => _isProcessingCheckout = false);
                            if (provider.errorMessage != null) {
                              ScaffoldMessenger.of(context).showSnackBar(
                                SnackBar(content: Text(provider.errorMessage!), backgroundColor: Colors.redAccent),
                              );
                            }
                            return;
                          }

                          _activeCheckoutSessionId = session.checkoutSessionId;

                          if (provider.prescriptionUploadFailed) {
                            ScaffoldMessenger.of(context).showSnackBar(
                              SnackBar(
                                content: Text(
                                  provider.prescriptionUploadError ??
                                      'Order placed, but the prescription could not be uploaded. You can add it from the order page.',
                                ),
                                backgroundColor: Colors.redAccent,
                              ),
                            );
                          }

                          if (session.opensHostedPayment) {
                            setState(() => _openingPayment = true);
                            Provider.of<CartProvider>(context, listen: false).clearCart();
                            Provider.of<OrderProvider>(context, listen: false).fetchOrders(silent: true);
                            final outcome = await openHostedPaymentPage(context, session.paymentLinkUrl!.trim());
                            if (!context.mounted) return;
                            _finishHostedCheckout(outcome);
                            return;
                          }

                          final razorpayOrderId = (session.razorpayOrderId ?? '').trim();
                          if (razorpayOrderId.isEmpty) {
                            setState(() => _isProcessingCheckout = false);
                            ScaffoldMessenger.of(context).showSnackBar(
                              const SnackBar(
                                content: Text('Payment could not be started. Please try again.'),
                                backgroundColor: Colors.redAccent,
                              ),
                            );
                            return;
                          }

                          final amountPaise = (session.amount * 100).round();
                          if (kIsWeb) {
                            await openRazorpayWeb(
                              key: session.razorpayKeyId,
                              amountPaise: amountPaise,
                              currency: session.currency,
                              orderId: razorpayOrderId,
                              name: 'BlinksMed',
                              description: 'Pay for ${session.orders.length} order(s)',
                              email: '',
                              contact: '',
                              onSuccess: (paymentId, orderId, signature) {
                                _handlePaymentSuccess(PaymentSuccessResponse(
                                  paymentId,
                                  orderId,
                                  signature,
                                  null,
                                ));
                              },
                              onError: (message) {
                                _handlePaymentError(PaymentFailureResponse(0, message, null));
                              },
                            );
                          } else {
                            final options = {
                              'key': session.razorpayKeyId,
                              'amount': amountPaise,
                              'currency': session.currency,
                              'name': 'BlinksMed',
                              'description': 'Pay for ${session.orders.length} order(s)',
                              'order_id': razorpayOrderId,
                              'theme': {'color': AppTheme.razorpayThemeColor},
                            };

                            try {
                              _razorpay.open(options);
                            } catch (e) {
                              // The order already exists as Payment pending: treat like a closed window.
                              _handlePaymentError(PaymentFailureResponse(0, 'Unable to launch Razorpay: $e', null));
                            }
                          }
                        },
                  child: provider.isPlacingOrder || _isProcessingCheckout
                      ? const Text(
                          'Processing payment…',
                          style: TextStyle(fontSize: 16, fontWeight: FontWeight.bold, color: Colors.white),
                        )
                      : Text(
                          'Pay ₹${quote.totalAmount.toStringAsFixed(0)}',
                          style: const TextStyle(fontSize: 16, fontWeight: FontWeight.bold, color: Colors.white),
                        ),
                ),
              ),
              const SizedBox(height: 8),
              Text(
                quote.ablePayTestMode
                    ? 'Secure payment. Orders are sent to vendors after payment succeeds.'
                    : 'Secure payment via Razorpay. Orders are sent to vendors after payment succeeds.',
                textAlign: TextAlign.center,
                style: TextStyle(color: colors.textMuted, fontSize: 12),
              ),
                ],
              ),
            ),
                    ),
                  ),
              ],
            ),
    ),
    );
  }

  Widget _paymentHandoff(dynamic colors) {
    return Center(
      child: Padding(
        padding: const EdgeInsets.symmetric(horizontal: 32),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Container(
              width: 56,
              height: 56,
              decoration: BoxDecoration(
                color: const Color(0xFF6C63FF).withValues(alpha: 0.12),
                shape: BoxShape.circle,
              ),
              child: const Icon(Icons.lock_outline, color: Color(0xFF6C63FF)),
            ),
            const SizedBox(height: 20),
            Text(
              'Secure payment',
              style: TextStyle(color: colors.textPrimary, fontSize: 20, fontWeight: FontWeight.w700),
            ),
            const SizedBox(height: 8),
            Text(
              'Taking you to the payment page. Please keep this window open.',
              textAlign: TextAlign.center,
              style: TextStyle(color: colors.textMuted, fontSize: 15, height: 1.4),
            ),
            const SizedBox(height: 24),
            const SizedBox(
              width: 22,
              height: 22,
              child: CircularProgressIndicator(strokeWidth: 2),
            ),
          ],
        ),
      ),
    );
  }

  Widget _testPaymentNote(Widget child) {
    return Container(
      width: double.infinity,
      padding: const EdgeInsets.all(12),
      decoration: BoxDecoration(
        color: const Color(0xFFFFFBEB),
        borderRadius: BorderRadius.circular(12),
        border: Border.all(color: const Color(0xFFFCD34D)),
      ),
      child: child,
    );
  }

  Widget _deliveryOptionTile({
    required String value,
    required String title,
    required String trailing,
  }) {
    final colors = context.appColors;
    final selected = _deliveryOption == value;
    return GestureDetector(
      onTap: () {
        setState(() => _deliveryOption = value);
        _fetchQuote();
      },
      child: Container(
        margin: const EdgeInsets.only(bottom: 8),
        padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 14),
        decoration: BoxDecoration(
          color: colors.surface,
          borderRadius: BorderRadius.circular(12),
          border: Border.all(color: selected ? const Color(0xFF6C63FF) : colors.border),
        ),
        child: Row(
          children: [
            Icon(
              selected ? Icons.radio_button_checked : Icons.radio_button_off,
              color: selected ? const Color(0xFF6C63FF) : colors.border,
              size: 20,
            ),
            const SizedBox(width: 12),
            Expanded(child: Text(title, style: TextStyle(color: colors.textPrimary, fontWeight: FontWeight.w500))),
            Text(trailing, style: TextStyle(color: colors.textMuted, fontSize: 13)),
          ],
        ),
      ),
    );
  }

  List<Widget> _gstSummaryRows(OrderQuoteModel quote) {
    final summary = buildGstSummary(
      quote.gstAmount,
      [
        for (final line in quote.gstLines)
          GstAmountLine(gstPercent: line.gstPercent, gstAmount: line.gstAmount),
      ],
    );
    if (summary == null) return const [];
    return [
      const SizedBox(height: 8),
      _buildQuoteRow(summary.label, summary.amount),
      for (final line in summary.breakup) ...[
        const SizedBox(height: 4),
        _buildGstBreakupRow(line.label, line.amount),
      ],
    ];
  }

  Widget _buildQuoteRow(String label, double amount, {bool deduct = false}) {
    final colors = context.appColors;
    final amountColor = deduct ? const Color(0xFF047857) : colors.textPrimary;
    return Row(
      mainAxisAlignment: MainAxisAlignment.spaceBetween,
      children: [
        Text(label, style: TextStyle(color: deduct ? amountColor : colors.textSecondary, fontSize: 15)),
        Text(
          '${deduct ? '−' : ''}₹${amount.toStringAsFixed(0)}',
          style: TextStyle(color: amountColor, fontSize: 15, fontWeight: FontWeight.w500),
        ),
      ],
    );
  }

  Widget _buildGstBreakupRow(String label, double amount) {
    final colors = context.appColors;
    return Padding(
      padding: const EdgeInsets.only(left: 12),
      child: Row(
        mainAxisAlignment: MainAxisAlignment.spaceBetween,
        children: [
          Text(label, style: TextStyle(color: colors.textMuted, fontSize: 12)),
          Text('₹${amount.toStringAsFixed(0)}', style: TextStyle(color: colors.textMuted, fontSize: 12)),
        ],
      ),
    );
  }
}

class _CheckoutNotice extends StatelessWidget {
  final String message;
  final VoidCallback onChangeAddress;

  const _CheckoutNotice({
    required this.message,
    required this.onChangeAddress,
  });

  bool get _isServiceArea => message.toLowerCase().contains('service area');

  @override
  Widget build(BuildContext context) {
    final colors = context.appColors;
    final title = _isServiceArea ? 'Outside the delivery area' : 'We need a quick change';
    final body = _isServiceArea
        ? 'This address is not covered by the vendor. Choose another saved address, or remove items that cannot be delivered there.'
        : message;

    return Container(
      width: double.infinity,
      padding: const EdgeInsets.fromLTRB(14, 14, 14, 10),
      decoration: BoxDecoration(
        color: colors.warningSoft,
        borderRadius: BorderRadius.circular(16),
        border: Border.all(color: colors.warningBorder),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Icon(
                _isServiceArea ? Icons.location_off_outlined : Icons.info_outline,
                color: colors.warning,
                size: 22,
              ),
              const SizedBox(width: 10),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      title,
                      style: TextStyle(
                        color: colors.textPrimary,
                        fontSize: 14,
                        fontWeight: FontWeight.w700,
                        height: 1.3,
                      ),
                    ),
                    const SizedBox(height: 4),
                    Text(
                      body,
                      style: TextStyle(
                        color: colors.textSecondary,
                        fontSize: 13,
                        height: 1.4,
                      ),
                    ),
                  ],
                ),
              ),
            ],
          ),
          if (_isServiceArea)
            Padding(
              padding: const EdgeInsets.only(left: 32, top: 8),
              child: TextButton(
                onPressed: onChangeAddress,
                style: TextButton.styleFrom(
                  foregroundColor: colors.warning,
                  padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 4),
                  minimumSize: Size.zero,
                  tapTargetSize: MaterialTapTargetSize.shrinkWrap,
                ),
                child: const Text(
                  'Change address',
                  style: TextStyle(fontWeight: FontWeight.w700, fontSize: 13),
                ),
              ),
            ),
        ],
      ),
    );
  }
}

