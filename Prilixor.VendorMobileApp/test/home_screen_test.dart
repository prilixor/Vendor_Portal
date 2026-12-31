import 'dart:async';
import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:provider/provider.dart';

import 'package:prilixor_vendor_mobile/core/api/api_client.dart';
import 'package:prilixor_vendor_mobile/core/auth/auth_provider.dart';
import 'package:prilixor_vendor_mobile/core/models/vendor_onboarding_model.dart';
import 'package:prilixor_vendor_mobile/core/models/vendor_profile_model.dart';
import 'package:prilixor_vendor_mobile/core/providers/vendor_catalog_provider.dart';
import 'package:prilixor_vendor_mobile/core/providers/vendor_home_provider.dart';
import 'package:prilixor_vendor_mobile/core/providers/vendor_location_provider.dart';
import 'package:prilixor_vendor_mobile/core/providers/vendor_notification_provider.dart';
import 'package:prilixor_vendor_mobile/core/providers/vendor_onboarding_provider.dart';
import 'package:prilixor_vendor_mobile/core/providers/vendor_order_provider.dart';
import 'package:prilixor_vendor_mobile/core/providers/vendor_profile_provider.dart';
import 'package:prilixor_vendor_mobile/core/providers/vendor_service_area_provider.dart';
import 'package:prilixor_vendor_mobile/core/providers/vendor_support_provider.dart';
import 'package:prilixor_vendor_mobile/core/theme.dart';
import 'package:prilixor_vendor_mobile/core/utils/vendor_operations_lock.dart';
import 'package:prilixor_vendor_mobile/features/dashboard/vendor_dashboard.dart';
import 'package:prilixor_vendor_mobile/features/home/home_screen.dart';
import 'package:prilixor_vendor_mobile/features/support/support_chat_screen.dart';
import 'package:prilixor_vendor_mobile/shared/widgets/support_fab.dart';

class _FakeApi implements HttpClientAdapter {
  Map<String, dynamic> summary = _summary();
  bool failSummary = false;
  Completer<void>? hold;
  int summaryCalls = 0;

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    if (options.path.endsWith('/dashboard/summary')) {
      summaryCalls++;
      if (hold != null) await hold!.future;
      if (failSummary) {
        return _json({'message': 'Dashboard is unavailable.'}, 500);
      }
      return _json(summary, 200);
    }
    if (options.path.endsWith('/common/legal-documents')) {
      return _json([
        {'title': 'Terms of Use', 'publicPath': '/terms', 'sortOrder': 1},
        {
          'title': 'Rental & Purchase Policy',
          'publicPath': '/rental',
          'sortOrder': 2,
        },
        {'title': 'Privacy Policy', 'publicPath': '/privacy', 'sortOrder': 3},
      ], 200);
    }
    return _json(<dynamic>[], 200);
  }

  ResponseBody _json(Object body, int status) => ResponseBody.fromString(
    jsonEncode(body),
    status,
    headers: {
      Headers.contentTypeHeader: [Headers.jsonContentType],
    },
  );

  @override
  void close({bool force = false}) {}
}

Map<String, dynamic> _summary({bool empty = false}) => {
  'businessName': 'Shree Ganesh Medical Equipment & Surgicals',
  'isVerified': false,
  'verificationMessage':
      'Complete document and bank verification in Onboarding.',
  'totalListings': empty ? 0 : 28,
  'activeListings': empty ? 0 : 24,
  'inventoryUnits': empty ? 0 : 123381,
  'unreadNotifications': empty ? 0 : 69,
  'pendingRequestsCount': empty ? 0 : 2,
  'confirmedOrdersCount': empty ? 0 : 26,
  'inTransitOrdersCount': empty ? 0 : 4,
  'dueReturnsCount': 0,
  'recentActivity': empty
      ? []
      : [
          {
            'id': 'n1',
            'notificationType': 'order_confirmed',
            'title': 'Order confirmed',
            'message':
                'Order CRT-20261223-800877 for Hospital Bed with side rails was confirmed by the customer.',
            'timestamp': DateTime.now()
                .subtract(const Duration(minutes: 12))
                .toIso8601String(),
            'read': false,
          },
          {
            'id': 'n2',
            'notificationType': 'low_stock',
            'title': 'Low stock',
            'message': 'Oxygen concentrator stock is running low.',
            'timestamp': DateTime.now()
                .subtract(const Duration(hours: 5))
                .toIso8601String(),
            'read': true,
          },
        ],
  'topListings': empty
      ? []
      : [
          {
            'id': 'l1',
            'title': 'Five Function Electric ICU Hospital Bed with Mattress',
            'category': 'Hospital Furniture',
            'dailyRent': 1250,
            'stock': 12000,
          },
          {
            'id': 'l2',
            'title': 'Wheelchair',
            'category': 'Mobility',
            'dailyRent': 150,
            'stock': 1,
          },
          {
            'id': 'l3',
            'title': 'Hand Sanitizer',
            'category': 'Consumables',
            'dailyRent': 0,
            'stock': 40,
          },
        ],
};

class _FakeAuth extends AuthProvider {
  @override
  String? get vendorId => 'vendor-1';
  @override
  bool get isAuthenticated => false;
}

class _FakeProfile extends VendorProfileProvider {
  _FakeProfile(this.accountStatus);
  final String accountStatus;

  @override
  VendorStatus? get status => VendorStatus(
    id: 'vendor-1',
    email: 'qa@example.test',
    isEmailVerified: true,
    accountStatus: accountStatus,
    registrationStage: 'complete',
  );

  @override
  Future<void> fetchStatus(String vendorId, {bool silent = false}) async {}
}

class _FakeOnboarding extends VendorOnboardingProvider {
  _FakeOnboarding({this.withDocs = true});
  final bool withDocs;

  @override
  List<VendorDocument> get documents => !withDocs
      ? const []
      : [
          for (final type in requiredVendorDocumentTypes)
            VendorDocument(
              id: type,
              documentType: type,
              fileUrl: 'doc.pdf',
              verificationStatus: 'approved',
            ),
        ];

  @override
  Future<void> loadAll(String vendorId, {bool silent = false}) async {}
}

class _FakeSupport extends VendorSupportProvider {
  _FakeSupport(this.unread);
  final int unread;

  @override
  int get unreadAdminReplyCount => unread;

  @override
  Future<void> refreshUnreadAdminReplyCount(
    String vendorId, {
    bool allowMessageFallback = true,
  }) async {}
}

class _FakeOrders extends VendorOrderProvider {
  @override
  Future<void> fetchPendingOfferCount(String vendorId) async {}
}

class _FakeAlerts extends VendorNotificationProvider {
  @override
  Future<void> fetchUnreadCount(String vendorId) async {}
}

/// Records pushed destinations and removes them before they are built.
class _RouteRecorder extends NavigatorObserver {
  final List<Widget> pushed = [];

  @override
  void didPush(Route<dynamic> route, Route<dynamic>? previousRoute) {
    if (previousRoute == null || route is! MaterialPageRoute) return;
    pushed.add(route.builder(navigator!.context));
    scheduleMicrotask(() => navigator!.removeRoute(route));
  }
}

late _FakeApi _api;
late _RouteRecorder _routes;
late List<(int, String?)> tabs;

Future<void> _pump(
  WidgetTester tester, {
  Size size = const Size(390, 844),
  bool dark = true,
  double textScale = 1,
  int supportUnread = 0,
  bool pending = false,
  bool shell = false,
}) async {
  tester.view.devicePixelRatio = 1;
  tester.view.physicalSize = size;
  addTearDown(tester.view.reset);
  _routes = _RouteRecorder();
  tabs = [];

  await tester.pumpWidget(
    MultiProvider(
      providers: [
        ChangeNotifierProvider<AuthProvider>(create: (_) => _FakeAuth()),
        ChangeNotifierProvider<VendorProfileProvider>(
          create: (_) => _FakeProfile(pending ? 'pending' : 'active'),
        ),
        ChangeNotifierProvider<VendorOnboardingProvider>(
          create: (_) => _FakeOnboarding(withDocs: !pending),
        ),
        ChangeNotifierProvider<VendorSupportProvider>(
          create: (_) => _FakeSupport(supportUnread),
        ),
        ChangeNotifierProvider<VendorOrderProvider>(
          create: (_) => _FakeOrders(),
        ),
        ChangeNotifierProvider<VendorNotificationProvider>(
          create: (_) => _FakeAlerts(),
        ),
        ChangeNotifierProvider(create: (_) => VendorHomeProvider()),
        ChangeNotifierProvider(create: (_) => VendorCatalogProvider()),
        ChangeNotifierProvider(create: (_) => VendorLocationProvider()),
        ChangeNotifierProvider(create: (_) => VendorServiceAreaProvider()),
      ],
      child: MaterialApp(
        theme: dark ? AppTheme.darkTheme : AppTheme.lightTheme,
        navigatorObservers: [_routes],
        builder: (context, child) => MediaQuery(
          data: MediaQuery.of(
            context,
          ).copyWith(textScaler: TextScaler.linear(textScale)),
          child: child!,
        ),
        home: shell
            ? const VendorDashboard()
            : Scaffold(
                body: HomeScreen(
                  onNavigateTab: (index, {ordersStatusFilter}) =>
                      tabs.add((index, ordersStatusFilter)),
                ),
              ),
      ),
    ),
  );
  await _settle(tester);
}

Future<void> _settle(WidgetTester tester) async {
  for (var i = 0; i < 6; i++) {
    await tester.pump(const Duration(milliseconds: 50));
  }
}

Future<void> _tap(WidgetTester tester, Finder finder) async {
  await tester.ensureVisible(finder);
  await tester.pump();
  await tester.tap(finder);
  await _settle(tester);
}

Rect _cardRect(WidgetTester tester, String text) => tester.getRect(
  find.ancestor(of: find.text(text), matching: find.byType(InkWell)).first,
);

double _fabOpacity(WidgetTester tester) => tester
    .widget<AnimatedOpacity>(
      find.ancestor(
        of: find.byType(SupportFab),
        matching: find.byType(AnimatedOpacity),
      ),
    )
    .opacity;

void main() {
  setUp(() {
    _api = _FakeApi();
    ApiClient().dio
      ..interceptors.clear()
      ..httpClientAdapter = _api;
  });

  for (final width in [320.0, 360.0, 390.0, 430.0]) {
    testWidgets('content has equal side margins at $width', (tester) async {
      await _pump(tester, size: Size(width, 1200));
      final list = tester.widget<ListView>(find.byType(ListView));
      expect(list.padding, const EdgeInsets.fromLTRB(16, 8, 16, 108));

      final left = _cardRect(tester, 'Total listings');
      final right = _cardRect(tester, 'Active listings');
      expect(left.left, 16);
      expect(width - right.right, 16);
      expect(left.width, right.width);
    });
  }

  testWidgets('cards open the matching tabs', (tester) async {
    _api.summary = _summary(empty: true);
    await _pump(tester, size: const Size(390, 1400));
    for (final label in ['Unread alerts', 'Pending requests', 'Confirmed']) {
      await _tap(tester, find.text(label));
    }
    expect(tabs, [(3, null), (1, null), (2, 'confirmed')]);
  });

  testWidgets('floating support button opens unread tickets', (tester) async {
    await _pump(tester, shell: true, supportUnread: 3);
    expect(find.byType(SupportFab), findsOneWidget);

    await _tap(tester, find.byType(FloatingActionButton));
    expect(
      (_routes.pushed.single as SupportChatScreen).openTicketsInitially,
      isTrue,
    );

    final position = tester
        .state<ScrollableState>(find.byType(Scrollable).first)
        .position;
    position.jumpTo(200);
    await _settle(tester);
    expect(_fabOpacity(tester), 0);
    position.jumpTo(100);
    await _settle(tester);
    expect(_fabOpacity(tester), 1);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('support button stays hidden while loading', (tester) async {
    _api.hold = Completer<void>();
    await _pump(tester, shell: true);
    expect(_fabOpacity(tester), 0);
    _api.hold!.complete();
    await _settle(tester);
    expect(_fabOpacity(tester), 1);
    await tester.pumpWidget(const SizedBox());
  });

  testWidgets('pending account keeps Add listing disabled', (tester) async {
    await _pump(tester, pending: true, dark: false);
    final button = tester.widget<ButtonStyleButton>(
      find.ancestor(
        of: find.text('Add listing'),
        matching: find.bySubtype<ButtonStyleButton>(),
      ),
    );
    expect(button.onPressed, isNull);
  });

  testWidgets('load error shows the reason', (tester) async {
    _api.failSummary = true;
    await _pump(tester, size: const Size(390, 3000));
    expect(find.text('Dashboard is unavailable.'), findsOneWidget);
  });

  testWidgets('pull to refresh reloads', (tester) async {
    _api.summary = _summary(empty: true);
    await _pump(tester);
    await tester.fling(find.text('Welcome back'), const Offset(0, 400), 1000);
    await tester.pumpAndSettle();
    expect(_api.summaryCalls, 2);
  });
}
