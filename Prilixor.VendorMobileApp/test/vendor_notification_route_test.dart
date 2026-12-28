import 'package:flutter_test/flutter_test.dart';
import 'package:prilixor_vendor_mobile/core/models/vendor_notification_model.dart';
import 'package:prilixor_vendor_mobile/core/utils/vendor_notification_route.dart';

VendorNotification _alert({
  required String type,
  required String title,
  String message = '',
  String? relatedOrderId,
}) {
  return VendorNotification(
    id: 'n1',
    vendorId: 'v1',
    notificationType: type,
    title: title,
    message: message,
    channel: 'in_app',
    status: 'sent',
    relatedOrderId: relatedOrderId,
  );
}

void main() {
  test('dispatch_offer opens Order Requests even when relatedOrderId is set', () {
    final route = resolveVendorNotificationRouteFor(
      _alert(
        type: 'dispatch_offer',
        title: 'New order request CRT-20261223-800877-01',
        message: 'You have a new rent request for "Air Mattress".',
        relatedOrderId: '01a2a2f9-e0b0-7ef0-ba0f-326b9ca774b9',
      ),
    );

    expect(route, isNotNull);
    expect(route!.destination, VendorNotificationDestination.orderRequests);
    expect(route.orderId, isNull);
  });

  test('order request title fallback opens Order Requests', () {
    final route = resolveVendorNotificationRoute(
      notificationType: '',
      title: 'New order request CRT-20261223-800877-01',
      orderIdFromMessage: '01a2a2f9-e0b0-7ef0-ba0f-326b9ca774b9',
    );

    expect(route, isNotNull);
    expect(route!.destination, VendorNotificationDestination.orderRequests);
  });

  test('order_status_updated still opens the related order', () {
    final route = resolveVendorNotificationRouteFor(
      _alert(
        type: 'order_status_updated',
        title: 'CRT-20261223-800877-01 closed',
        relatedOrderId: '01a2a2f9-e0b0-7ef0-ba0f-326b9ca774b9',
      ),
    );

    expect(route, isNotNull);
    expect(route!.destination, VendorNotificationDestination.orderDetail);
    expect(route.orderId, '01a2a2f9-e0b0-7ef0-ba0f-326b9ca774b9');
  });
}
