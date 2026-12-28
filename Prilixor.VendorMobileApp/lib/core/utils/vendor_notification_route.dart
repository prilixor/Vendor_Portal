import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../features/inventory/inventory_screen.dart';
import '../../features/onboarding/onboarding_screen.dart';
import '../../features/orders/order_detail_screen.dart';
import '../../features/orders/order_requests_screen.dart';
import '../../features/orders/orders_screen.dart';
import '../../features/products/products_screen.dart';
import '../../features/support/support_chat_screen.dart';
import '../api/api_client.dart';
import '../auth/auth_provider.dart';
import '../models/vendor_notification_model.dart';
import 'paged_json.dart';
import 'vendor_notification_utils.dart';

/// Mobile destinations aligned with Vendor Web [getVendorRoute].
enum VendorNotificationDestination {
  orderRequests,
  orders,
  orderDetail,
  products,
  inventory,
  onboardingProfile,
  onboardingDocuments,
  onboardingBank,
  supportChat,
}

class VendorNotificationRoute {
  final VendorNotificationDestination destination;
  final String? orderId;
  final String? supportTicketNumber;

  const VendorNotificationRoute({
    required this.destination,
    this.orderId,
    this.supportTicketNumber,
  });
}

/// Extracts `TK-...` from notification bodies like `Ticket TK-20260811-0933: hello`.
String? extractSupportTicketNumber(String? message) {
  if (message == null || message.isEmpty) return null;
  final match = RegExp(
    r'\b(TK-[A-Z0-9-]+)\b',
    caseSensitive: false,
  ).firstMatch(message);
  return match?.group(1)?.toUpperCase();
}

/// Mirrors `seller-sparkle-ui/src/app/helpers/vendorNav.ts` → `getVendorRoute`.
VendorNotificationRoute? resolveVendorNotificationRoute({
  required String? notificationType,
  required String? title,
  String? orderIdFromMessage,
  String? supportTicketNumber,
}) {
  final type = notificationType?.trim().toLowerCase() ?? '';
  final t = title?.trim().toLowerCase() ?? '';

  if (type == 'support_chat_reply' ||
      type.contains('support_chat') ||
      type == 'support_reply') {
    return VendorNotificationRoute(
      destination: VendorNotificationDestination.supportChat,
      supportTicketNumber: supportTicketNumber,
    );
  }

  if (type == 'equipment_emergency') {
    return _ordersRoute(orderIdFromMessage);
  }

  if (type == 'dispatch_offer' ||
      type == 'new_order' ||
      type.contains('order_request')) {
    return const VendorNotificationRoute(
      destination: VendorNotificationDestination.orderRequests,
    );
  }

  if (type == 'order_confirmed' ||
      type == 'order_status_updated' ||
      type == 'order_photos_requested' ||
      type.startsWith('order_')) {
    return _ordersRoute(orderIdFromMessage);
  }

  if (type.startsWith('listing_') || type.contains('product')) {
    return const VendorNotificationRoute(
      destination: VendorNotificationDestination.products,
    );
  }

  if (type.startsWith('stock_') ||
      type == 'low_stock' ||
      type == 'out_of_stock') {
    return const VendorNotificationRoute(
      destination: VendorNotificationDestination.inventory,
    );
  }

  if (type.startsWith('document_')) {
    return const VendorNotificationRoute(
      destination: VendorNotificationDestination.onboardingDocuments,
    );
  }

  if (type.startsWith('bank_')) {
    return const VendorNotificationRoute(
      destination: VendorNotificationDestination.onboardingBank,
    );
  }

  if (type == 'vendor_extension_requested' ||
      type == 'vendor_buyout_requested') {
    return _ordersRoute(orderIdFromMessage);
  }

  if (type.startsWith('vendor_')) {
    return const VendorNotificationRoute(
      destination: VendorNotificationDestination.onboardingProfile,
    );
  }

  if (t.contains('blinksmed support') ||
      t.contains('support replied') ||
      t.contains('support reply')) {
    return VendorNotificationRoute(
      destination: VendorNotificationDestination.supportChat,
      supportTicketNumber: supportTicketNumber,
    );
  }

  if (t.contains('order request') || t.contains('dispatch offer')) {
    return const VendorNotificationRoute(
      destination: VendorNotificationDestination.orderRequests,
    );
  }

  if (t.contains('order') || t.contains('rental')) {
    return _ordersRoute(orderIdFromMessage);
  }

  if (t.contains('listing') || t.contains('product')) {
    return const VendorNotificationRoute(
      destination: VendorNotificationDestination.products,
    );
  }

  if (t.contains('stock') || t.contains('inventory')) {
    return const VendorNotificationRoute(
      destination: VendorNotificationDestination.inventory,
    );
  }

  if (t.contains('document') ||
      t.contains('docs') ||
      t.contains('verification') ||
      t.contains('approved')) {
    return const VendorNotificationRoute(
      destination: VendorNotificationDestination.onboardingDocuments,
    );
  }

  if (t.contains('bank')) {
    return const VendorNotificationRoute(
      destination: VendorNotificationDestination.onboardingBank,
    );
  }

  if (t.contains('profile')) {
    return const VendorNotificationRoute(
      destination: VendorNotificationDestination.onboardingProfile,
    );
  }

  return null;
}

VendorNotificationRoute? resolveVendorNotificationRouteFor(VendorNotification n) {
  return resolveVendorNotificationRoute(
    notificationType: n.notificationType,
    title: n.title,
    orderIdFromMessage: (n.relatedOrderId != null && n.relatedOrderId!.isNotEmpty)
        ? n.relatedOrderId
        : extractOrderIdFromMessage('${n.title} ${n.message}'),
    supportTicketNumber: extractSupportTicketNumber(n.message),
  );
}

VendorNotificationRoute _ordersRoute(String? orderIdFromMessage) {
  if (orderIdFromMessage != null && orderIdFromMessage.isNotEmpty) {
    return VendorNotificationRoute(
      destination: VendorNotificationDestination.orderDetail,
      orderId: orderIdFromMessage,
    );
  }
  return const VendorNotificationRoute(
    destination: VendorNotificationDestination.orders,
  );
}

void navigateVendorNotificationRoute(
  BuildContext context,
  VendorNotificationRoute route,
) {
  switch (route.destination) {
    case VendorNotificationDestination.orderRequests:
      Navigator.of(context).push(
        MaterialPageRoute(builder: (_) => const _OrderRequestsHost()),
      );
      return;
    case VendorNotificationDestination.orders:
      Navigator.of(context).push(
        MaterialPageRoute(builder: (_) => const _OrdersHost()),
      );
      return;
    case VendorNotificationDestination.orderDetail:
      final orderId = route.orderId;
      if (orderId == null || orderId.isEmpty) return;
      Navigator.of(context).push(
        MaterialPageRoute(
          builder: (_) => OrderDetailScreen(orderId: orderId),
        ),
      );
      return;
    case VendorNotificationDestination.products:
      Navigator.of(context).push(
        MaterialPageRoute(builder: (_) => const ProductsScreen()),
      );
      return;
    case VendorNotificationDestination.inventory:
      Navigator.of(context).push(
        MaterialPageRoute(builder: (_) => const InventoryScreen()),
      );
      return;
    case VendorNotificationDestination.onboardingProfile:
      Navigator.of(context).push(
        MaterialPageRoute(
          builder: (_) => const OnboardingScreen(initialTab: 0),
        ),
      );
      return;
    case VendorNotificationDestination.onboardingDocuments:
      Navigator.of(context).push(
        MaterialPageRoute(
          builder: (_) => const OnboardingScreen(initialTab: 1),
        ),
      );
      return;
    case VendorNotificationDestination.onboardingBank:
      Navigator.of(context).push(
        MaterialPageRoute(
          builder: (_) => const OnboardingScreen(initialTab: 2),
        ),
      );
      return;
    case VendorNotificationDestination.supportChat:
      Navigator.of(context).push(
        MaterialPageRoute(
          builder: (_) => SupportChatScreen(
            openTicketsInitially: true,
            initialTicketNumber: route.supportTicketNumber,
          ),
        ),
      );
      return;
  }
}

Future<void> navigateForVendorNotification(
  BuildContext context,
  VendorNotification n,
) async {
  var route = resolveVendorNotificationRouteFor(n);
  if (route == null) return;
  final missingOrderId = route.orderId == null || route.orderId!.isEmpty;
  if (missingOrderId &&
      route.destination == VendorNotificationDestination.orders) {
    final orderNumber = extractOrderNumberFromText('${n.title} ${n.message}');
    final resolved = orderNumber == null
        ? null
        : await _lookupVendorOrderId(context, orderNumber);
    if (resolved != null) {
      route = VendorNotificationRoute(
        destination: VendorNotificationDestination.orderDetail,
        orderId: resolved,
      );
    }
  }
  if (!context.mounted) return;
  navigateVendorNotificationRoute(context, route);
}

Future<String?> _lookupVendorOrderId(
  BuildContext context,
  String orderNumber,
) async {
  final vendorId = Provider.of<AuthProvider>(context, listen: false).vendorId;
  if (vendorId == null || vendorId.isEmpty) return null;
  try {
    final response = await ApiClient().dio.get(
      '/vendors/$vendorId/orders/summaries',
      queryParameters: {
        'search': orderNumber,
        'page': 1,
        'pageSize': 8,
      },
    );
    if (response.statusCode != 200) return null;
    final body = asJsonMap(response.data);
    final rows = asJsonList(body?['items'] ?? response.data);
    for (final row in rows.whereType<Map>()) {
      final map = Map<String, dynamic>.from(row);
      final number = map['orderNumber']?.toString() ?? '';
      if (number.toUpperCase() == orderNumber.toUpperCase() ||
          number.toUpperCase().startsWith(orderNumber.toUpperCase())) {
        final id = (map['id'] ?? map['orderId'])?.toString();
        if (id != null && id.isNotEmpty) return id;
      }
    }
  } catch (_) {
    return null;
  }
  return null;
}

class _OrderRequestsHost extends StatelessWidget {
  const _OrderRequestsHost();

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Order Requests')),
      body: const OrderRequestsScreen(),
    );
  }
}

class _OrdersHost extends StatelessWidget {
  const _OrdersHost();

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Orders')),
      body: const OrdersScreen(),
    );
  }
}
