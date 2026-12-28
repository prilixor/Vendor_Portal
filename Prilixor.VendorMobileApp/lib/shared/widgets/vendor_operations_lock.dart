import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../core/providers/vendor_onboarding_provider.dart';
import '../../core/providers/vendor_profile_provider.dart';
import '../../core/theme.dart';
import '../../core/utils/vendor_operations_lock.dart';
import '../../features/onboarding/onboarding_screen.dart';

class VendorOperationsLock extends StatelessWidget {
  final Widget child;

  const VendorOperationsLock({super.key, required this.child});

  @override
  Widget build(BuildContext context) {
    final profile = Provider.of<VendorProfileProvider>(context);
    final onboarding = Provider.of<VendorOnboardingProvider>(context);
    final blocked = vendorOperationsBlocked(
      accountStatus: profile.status?.accountStatus,
      documents: onboarding.documents,
      bankAccounts: onboarding.bankAccounts,
    );
    if (!blocked) return child;

    final colors = context.appColors;
    return Scaffold(
      backgroundColor: colors.background,
      appBar: AppBar(
        title: const Text('Locked until verification'),
        backgroundColor: colors.background,
      ),
      body: Padding(
        padding: const EdgeInsets.all(24),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              'Products, inventory, and orders stay locked until all five KYC documents are uploaded and none are rejected.',
              style: TextStyle(color: colors.textPrimary, fontSize: 16, height: 1.4),
            ),
            const SizedBox(height: 20),
            FilledButton(
              onPressed: () {
                Navigator.of(context).push(
                  MaterialPageRoute(
                    builder: (_) => const OnboardingScreen(initialTab: 1),
                  ),
                );
              },
              child: const Text('Open onboarding'),
            ),
          ],
        ),
      ),
    );
  }
}
