import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:provider/provider.dart';

import 'package:prilixor_mobile/core/auth/auth_provider.dart';
import 'package:prilixor_mobile/core/models/profile_model.dart';
import 'package:prilixor_mobile/core/providers/profile_provider.dart';
import 'package:prilixor_mobile/core/theme.dart';
import 'package:prilixor_mobile/features/profile/edit_profile_screen.dart';
import 'package:prilixor_mobile/features/profile/profile_screen.dart';
import 'package:prilixor_mobile/shared/widgets/profile_photo_avatar.dart';

class _FakeAuth extends AuthProvider {
  @override
  bool get isAuthenticated => true;
}

ProfileModel _profile(String? photo) => ProfileModel(
  id: 'c1',
  name: 'Test Customer',
  email: 'customer@example.test',
  phoneNumber: '9876543210',
  joinDate: '2026-01-01',
  profilePhotoUrl: photo,
);

class _FakeProfile extends ProfileProvider {
  _FakeProfile(String? photo, {this.busy = false, this.fail = false})
    : _current = _profile(photo);

  ProfileModel _current;
  final bool busy;
  final bool fail;
  int removes = 0;

  @override
  ProfileModel? get profile => _current;
  @override
  bool get isLoading => busy;
  @override
  String? get errorMessage => fail ? 'Photo service unavailable.' : null;
  @override
  Future<void> fetchProfile() async {}
  @override
  Future<bool> removeProfilePhoto() async {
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
        ChangeNotifierProvider<ProfileProvider>.value(value: profile),
      ],
      child: MaterialApp(
        theme: dark ? AppTheme.darkTheme : AppTheme.lightTheme,
        home: screen,
      ),
    ),
  );
  await tester.pump();
  await tester.pump(const Duration(milliseconds: 100));
}

const _photo = 'https://example.test/a.png';

void main() {
  const screens = <String, Widget>{
    'Profile': ProfileScreen(),
    'Edit profile': EditProfileScreen(),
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
        expect(
          find.descendant(
            of: find.byType(ProfilePhotoAvatar),
            matching: find.byIcon(Icons.camera_alt_outlined),
          ),
          findsOneWidget,
        );
        expect(
          find.descendant(
            of: find.byType(ProfilePhotoAvatar),
            matching: find.byIcon(Icons.delete_outline),
          ),
          findsOneWidget,
        );
      });
    }

    testWidgets('${entry.key} shows only the camera icon when empty', (
      tester,
    ) async {
      await _pump(tester, entry.value, _FakeProfile(null));
      expect(find.byTooltip('Upload photo'), findsOneWidget);
      expect(find.byTooltip('Remove photo'), findsNothing);
      expect(find.text('Upload photo'), findsNothing);
    });

    testWidgets('${entry.key} camera opens the photo picker', (tester) async {
      await _pump(tester, entry.value, _FakeProfile(_photo));
      await tester.tap(find.byTooltip('Change photo'));
      await tester.pumpAndSettle();
      expect(find.text('Add photo'), findsOneWidget);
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

  testWidgets('photo actions hide while a photo is saving', (tester) async {
    await _pump(
      tester,
      const ProfileScreen(),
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
    expect(find.byTooltip('Change photo'), findsOneWidget);
    expect(find.byTooltip('Remove photo'), findsOneWidget);
  });
}
