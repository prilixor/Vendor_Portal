import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:provider/provider.dart';

import 'package:prilixor_vendor_mobile/core/api/api_client.dart';
import 'package:prilixor_vendor_mobile/core/auth/auth_provider.dart';
import 'package:prilixor_vendor_mobile/core/models/vendor_profile_model.dart';
import 'package:prilixor_vendor_mobile/core/providers/vendor_profile_provider.dart';
import 'package:prilixor_vendor_mobile/core/providers/vendor_support_provider.dart';
import 'package:prilixor_vendor_mobile/core/theme.dart';
import 'package:prilixor_vendor_mobile/features/profile/profile_screen.dart';
import 'package:prilixor_vendor_mobile/features/profile/settings_screen.dart';

class _FakeApi implements HttpClientAdapter {
  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async => ResponseBody.fromString(
    jsonEncode(<dynamic>[]),
    200,
    headers: {
      Headers.contentTypeHeader: [Headers.jsonContentType],
    },
  );

  @override
  void close({bool force = false}) {}
}

class _FakeAuth extends AuthProvider {
  @override
  String? get vendorId => 'vendor-1';
}

VendorProfile _profile(String? photo) => VendorProfile.fromJson({
  'id': 'p1',
  'vendorId': 'vendor-1',
  'ownerName': 'Test Vendor',
  'businessName': 'Test Store',
  'profilePhotoUrl': photo,
});

class _FakeProfile extends VendorProfileProvider {
  _FakeProfile(String? photo, {this.busy = false, this.fail = false})
    : _current = _profile(photo);

  VendorProfile _current;
  final bool busy;
  final bool fail;
  int removes = 0;

  @override
  VendorProfile? get profile => _current;
  @override
  bool get saving => busy;
  @override
  String? get error => fail ? 'Photo service unavailable.' : null;
  @override
  Future<void> fetchProfile(String vendorId) async {}
  @override
  Future<bool> removeProfilePhoto(String vendorId) async {
    removes++;
    if (fail) return false;
    _current = _profile(null);
    notifyListeners();
    return true;
  }
}

Future<void> _pump(
  WidgetTester tester,
  Widget screen,
  _FakeProfile profile, {
  bool dark = false,
  double width = 390,
}) async {
  tester.view.devicePixelRatio = 1;
  tester.view.physicalSize = Size(width, 900);
  addTearDown(tester.view.reset);
  await tester.pumpWidget(
    MultiProvider(
      providers: [
        ChangeNotifierProvider<AuthProvider>(create: (_) => _FakeAuth()),
        ChangeNotifierProvider<VendorProfileProvider>.value(value: profile),
        ChangeNotifierProvider(create: (_) => VendorSupportProvider()),
      ],
      child: MaterialApp(
        theme: dark ? AppTheme.darkTheme : AppTheme.lightTheme,
        home: Scaffold(body: screen),
      ),
    ),
  );
  await tester.pump(const Duration(milliseconds: 100));
  await tester.pump(const Duration(milliseconds: 100));
}

const _photo = 'https://example.test/a.png';

void main() {
  setUp(() {
    ApiClient().dio
      ..interceptors.clear()
      ..httpClientAdapter = _FakeApi();
  });

  const screens = <String, Widget>{
    'Profile': ProfileScreen(),
    'Settings': SettingsScreen(),
  };

  for (final entry in screens.entries) {
    for (final dark in [false, true]) {
      testWidgets('${entry.key} shows photo icons (dark: $dark)', (
        tester,
      ) async {
        await _pump(tester, entry.value, _FakeProfile(_photo), dark: dark);
        expect(find.byTooltip('Change photo'), findsOneWidget);
        expect(find.byTooltip('Remove photo'), findsOneWidget);
        expect(find.text('Change photo'), findsNothing);
        expect(find.text('Remove photo'), findsNothing);
      });
    }

    testWidgets('${entry.key} shows only the camera icon when empty', (
      tester,
    ) async {
      await _pump(tester, entry.value, _FakeProfile(null));
      expect(find.byTooltip('Upload photo'), findsOneWidget);
      expect(find.byTooltip('Remove photo'), findsNothing);
    });

    testWidgets('${entry.key} camera opens the photo picker', (tester) async {
      await _pump(tester, entry.value, _FakeProfile(_photo));
      await tester.tap(find.byTooltip('Change photo'));
      await tester.pumpAndSettle();
      expect(find.byType(BottomSheet), findsOneWidget);
    });

    testWidgets('${entry.key} cancel keeps the photo', (tester) async {
      final profile = _FakeProfile(_photo);
      await _pump(tester, entry.value, profile);
      await tester.tap(find.byTooltip('Remove photo'));
      await tester.pumpAndSettle();
      expect(find.text('Remove profile photo?'), findsOneWidget);
      await tester.tap(find.text('Cancel'));
      await tester.pumpAndSettle();
      expect(profile.removes, 0);
      expect(find.byTooltip('Remove photo'), findsOneWidget);
    });

    testWidgets('${entry.key} remove clears the photo', (tester) async {
      final profile = _FakeProfile(_photo);
      await _pump(tester, entry.value, profile);
      await tester.tap(find.byTooltip('Remove photo'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Remove'));
      await tester.pump();
      expect(profile.removes, 1);
      expect(find.text('Profile photo removed.'), findsOneWidget);
      expect(find.byTooltip('Remove photo'), findsNothing);
      expect(find.byTooltip('Upload photo'), findsOneWidget);
    });

    testWidgets('${entry.key} failed remove keeps the photo', (tester) async {
      await _pump(tester, entry.value, _FakeProfile(_photo, fail: true));
      await tester.tap(find.byTooltip('Remove photo'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Remove'));
      await tester.pump();
      expect(find.text('Photo service unavailable.'), findsOneWidget);
      expect(find.byTooltip('Remove photo'), findsOneWidget);
    });
  }

  testWidgets('Settings hides photo actions while saving', (tester) async {
    await _pump(
      tester,
      const SettingsScreen(),
      _FakeProfile(_photo, busy: true),
    );
    expect(find.byTooltip('Change photo'), findsNothing);
    expect(find.byTooltip('Remove photo'), findsNothing);
  });

  testWidgets('photo icons fit on a narrow screen', (tester) async {
    await _pump(
      tester,
      const ProfileScreen(),
      _FakeProfile(_photo),
      width: 320,
    );
    expect(tester.takeException(), isNull);
  });
}
