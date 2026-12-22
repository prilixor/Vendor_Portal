import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../core/auth/auth_provider.dart';
import '../../core/auth/phone_otp_setting.dart';
import '../../core/providers/vendor_profile_provider.dart';
import '../../core/theme.dart';
import '../../core/utils/indian_mobile_phone.dart';
import '../../core/utils/password_validation.dart';
import '../../shared/widgets/brand_page_loader.dart';
import '../../shared/widgets/custom_text_field.dart';
import '../../shared/widgets/indian_mobile_field.dart';
import '../../shared/widgets/phone_otp_dialog.dart';
import '../../shared/widgets/required_field_ux.dart';
import '../../shared/widgets/legal_policy_links.dart';
import '../../shared/widgets/vendor_profile_photo.dart';
import '../../core/utils/vendor_photo_picker.dart';
import 'delete_account_screen.dart';

class SettingsScreen extends StatefulWidget {
  const SettingsScreen({super.key});

  @override
  State<SettingsScreen> createState() => _SettingsScreenState();
}

class _SettingsScreenState extends State<SettingsScreen> {
  final _nameController = TextEditingController();
  final _phoneController = TextEditingController();
  String? _nameError;
  String? _phoneError;
  bool _phoneVerified = false;
  bool _phoneOtpEnabled = true;

  @override
  void initState() {
    super.initState();
    PhoneOtpSetting.isEnabled().then((enabled) {
      if (mounted) setState(() => _phoneOtpEnabled = enabled);
    });
    WidgetsBinding.instance.addPostFrameCallback((_) async {
      final vendorId =
          Provider.of<AuthProvider>(context, listen: false).vendorId;
      if (vendorId == null) return;
      final provider =
          Provider.of<VendorProfileProvider>(context, listen: false);
      await provider.fetchProfile(vendorId);
      if (!mounted) return;
      final profile = provider.profile;
      final auth = Provider.of<AuthProvider>(context, listen: false);
      _nameController.text =
          profile?.ownerName.isNotEmpty == true
              ? profile!.ownerName
              : (auth.displayName ?? '');
      _phoneController.text =
          IndianMobilePhone.normalizeDigits(profile?.supportPhone ?? '');
      _phoneVerified = profile?.isPhoneVerified ?? false;
      setState(() {});
    });
  }

  @override
  void dispose() {
    _nameController.dispose();
    _phoneController.dispose();
    super.dispose();
  }

  Future<void> _verifyPhoneSms() async {
    final normalized = IndianMobilePhone.normalizeDigits(_phoneController.text);
    if (!IndianMobilePhone.isValid(normalized)) return;

    final verified = await PhoneOtpDialog.show(
      context,
      phone: normalized,
      role: 'vendor',
      title: 'Verify support phone',
    );

    if (verified == true && mounted) {
      setState(() => _phoneVerified = true);
      final vendorId =
          Provider.of<AuthProvider>(context, listen: false).vendorId;
      if (vendorId != null) {
        await Provider.of<VendorProfileProvider>(context, listen: false)
            .fetchProfile(vendorId);
      }
    }
  }

  Future<void> _changePhoto() async {
    final vendorId = Provider.of<AuthProvider>(context, listen: false).vendorId;
    if (vendorId == null || vendorId.isEmpty) return;
    final source = await showVendorPhotoSourceSheet(context);
    if (source == null || !mounted) return;
    final files = await pickVendorPhotoFiles(source: source, maxCount: 1);
    if (files.isEmpty || !mounted) return;
    final provider = Provider.of<VendorProfileProvider>(context, listen: false);
    final ok = await provider.uploadProfilePhoto(vendorId: vendorId, file: files.first);
    if (!mounted) return;
    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(content: Text(ok ? 'Profile photo updated.' : (provider.error ?? 'Failed to upload photo.'))),
    );
  }

  Future<void> _removePhoto() async {
    final vendorId = Provider.of<AuthProvider>(context, listen: false).vendorId;
    if (vendorId == null || vendorId.isEmpty) return;
    final provider = Provider.of<VendorProfileProvider>(context, listen: false);
    final ok = await provider.removeProfilePhoto(vendorId);
    if (!mounted) return;
    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(content: Text(ok ? 'Profile photo removed.' : (provider.error ?? 'Failed to remove photo.'))),
    );
  }

  Future<void> _save() async {
    final nameErr = requiredMessage(
      _nameController.text,
      message: 'Full name is required',
    );
    String? nameTooShort;
    if (nameErr == null && _nameController.text.trim().length < 2) {
      nameTooShort = 'Please enter your full name (at least 2 characters).';
    }
    final phoneErr = IndianMobilePhone.requiredError(_phoneController.text);
    setState(() {
      _nameError = nameErr ?? nameTooShort;
      _phoneError = phoneErr;
    });
    if (_nameError != null || _phoneError != null) {
      showRequiredFieldsBlocked(context);
      return;
    }

    final vendorId =
        Provider.of<AuthProvider>(context, listen: false).vendorId;
    if (vendorId == null) return;
    final provider =
        Provider.of<VendorProfileProvider>(context, listen: false);
    final ok = await provider.saveProfile(
      vendorId: vendorId,
      ownerName: _nameController.text,
      supportPhone: IndianMobilePhone.normalizeDigits(_phoneController.text),
    );
    if (!mounted) return;
    final isVerified = _phoneVerified;
    final hasPhone = _phoneController.text.trim().isNotEmpty;
    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(
        content: Text(
          ok
              ? (hasPhone && !isVerified
                  ? 'Profile saved. Verify your phone to receive SMS order alerts.'
                  : 'Profile saved.')
              : (provider.error ?? 'Failed to save'),
        ),
        backgroundColor: ok ? null : Colors.redAccent,
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final provider = Provider.of<VendorProfileProvider>(context);
    final auth = Provider.of<AuthProvider>(context);
    final colors = context.appColors;
    final normalizedPhone =
        IndianMobilePhone.normalizeDigits(_phoneController.text);
    final isValidPhone = IndianMobilePhone.isValid(normalizedPhone);

    return Scaffold(
      appBar: AppBar(title: const Text('Settings')),
      body: provider.loading && provider.profile == null
          ? const BrandPageLoader()
          : ListView(
              padding: const EdgeInsets.all(20),
              children: [
                Text(
                  'Account',
                  style: TextStyle(
                    color: colors.textSecondary,
                    fontWeight: FontWeight.w700,
                    fontSize: 16,
                  ),
                ),
                const SizedBox(height: 8),
                Text(
                  auth.email ?? '',
                  style: TextStyle(color: colors.textMuted, fontSize: 13),
                ),
                const SizedBox(height: 16),
                Center(
                  child: VendorProfilePhoto(
                    photoUrl: provider.profile?.profilePhotoUrl,
                    onTap: provider.saving ? null : _changePhoto,
                  ),
                ),
                const SizedBox(height: 8),
                Row(
                  mainAxisAlignment: MainAxisAlignment.center,
                  children: [
                    TextButton(
                      onPressed: provider.saving ? null : _changePhoto,
                      child: Text(
                        (provider.profile?.profilePhotoUrl ?? '').trim().isEmpty
                            ? 'Upload photo'
                            : 'Change photo',
                      ),
                    ),
                    if ((provider.profile?.profilePhotoUrl ?? '').trim().isNotEmpty)
                      TextButton(
                        onPressed: provider.saving ? null : _removePhoto,
                        child: const Text('Remove photo'),
                      ),
                  ],
                ),
                const SizedBox(height: 12),
                if (provider.profile == null) ...[
                  Container(
                    padding: const EdgeInsets.all(14),
                    decoration: BoxDecoration(
                      color: Colors.amber.withValues(alpha: 0.12),
                      borderRadius: BorderRadius.circular(12),
                      border: Border.all(
                        color: Colors.amber.withValues(alpha: 0.35),
                      ),
                    ),
                    child: Text(
                      provider.error ??
                          'Complete onboarding profile on the web first to update settings here.',
                      style: const TextStyle(color: Colors.amber, height: 1.4),
                    ),
                  ),
                ] else ...[
                  const RequiredFieldsNote(),
                  CustomTextField(
                    label: 'Full name',
                    icon: Icons.person_outline,
                    required: true,
                    errorText: _nameError,
                    controller: _nameController,
                    onChanged: (_) {
                      if (_nameError != null) {
                        setState(() => _nameError = null);
                      }
                    },
                  ),
                  const SizedBox(height: 12),
                  Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Row(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Expanded(
                            child: IndianMobileField(
                              controller: _phoneController,
                              label: 'Support phone',
                              required: true,
                              errorText: _phoneError,
                              onChanged: (_) {
                                setState(() {
                                  _phoneVerified = false;
                                  if (_phoneError != null) {
                                    _phoneError = null;
                                  }
                                });
                              },
                            ),
                          ),
                          if (_phoneOtpEnabled) ...[
                          const SizedBox(width: 8),
                          Padding(
                            padding: const EdgeInsets.only(top: 28),
                            child: SizedBox(
                              height: 52,
                              child: OutlinedButton(
                                onPressed: (!isValidPhone || _phoneVerified)
                                    ? null
                                    : _verifyPhoneSms,
                                style: OutlinedButton.styleFrom(
                                  foregroundColor: _phoneVerified
                                      ? const Color(0xFF10B981)
                                      : colors.accent,
                                  side: BorderSide(
                                    color: _phoneVerified
                                        ? const Color(0xFF10B981)
                                        : colors.accent,
                                  ),
                                  shape: RoundedRectangleBorder(
                                    borderRadius: BorderRadius.circular(12),
                                  ),
                                ),
                                child: Text(
                                  _phoneVerified ? 'Verified' : 'Verify SMS',
                                  style: const TextStyle(
                                    fontWeight: FontWeight.w600,
                                    fontSize: 13,
                                  ),
                                ),
                              ),
                            ),
                          ),
                          ],
                        ],
                      ),
                      if (_phoneError == null)
                        Padding(
                          padding: const EdgeInsets.only(top: 4, left: 4),
                          child: Text(
                            _phoneVerified
                                ? 'Verified - SMS order alerts can be delivered.'
                                : '10-digit Indian mobile starting with 6-9. Verify to enable SMS alerts.',
                            style: TextStyle(
                              color: colors.textMuted,
                              fontSize: 11,
                            ),
                          ),
                        ),
                    ],
                  ),
                  if (provider.profile!.businessName.isNotEmpty) ...[
                    const SizedBox(height: 16),
                    Text(
                      'Business: ',
                      style: TextStyle(color: colors.textMuted, fontSize: 12),
                    ),
                  ],
                  const SizedBox(height: 20),
                  ElevatedButton(
                    onPressed: provider.saving ? null : _save,
                    child: provider.saving
                        ? const SizedBox(
                            width: 20,
                            height: 20,
                            child: CircularProgressIndicator(
                              strokeWidth: 2,
                              color: Colors.white,
                            ),
                          )
                        : const Text('Save profile'),
                  ),
                ],
                const SizedBox(height: 28),
                ListTile(
                  contentPadding: EdgeInsets.zero,
                  leading: Icon(
                    Icons.lock_outline,
                    color: colors.accent,
                  ),
                  title: Text(
                    'Change password',
                    style: TextStyle(color: colors.textPrimary),
                  ),
                  trailing: Icon(
                    Icons.chevron_right,
                    color: colors.textMuted,
                  ),
                  onTap: () {
                    Navigator.of(context).push(
                      MaterialPageRoute(
                        builder: (_) => const UpdatePasswordScreen(),
                      ),
                    );
                  },
                ),
                const SizedBox(height: 8),
                ListTile(
                  contentPadding: EdgeInsets.zero,
                  leading: const Icon(Icons.delete_outline, color: Colors.redAccent),
                  title: const Text(
                    'Delete account',
                    style: TextStyle(color: Colors.redAccent),
                  ),
                  trailing: Icon(Icons.chevron_right, color: colors.textMuted),
                  onTap: () {
                    Navigator.of(context).push(
                      MaterialPageRoute(builder: (_) => const DeleteAccountScreen()),
                    );
                  },
                ),
                const SizedBox(height: 20),
                Text(
                  'Policies',
                  style: TextStyle(
                    color: colors.textSecondary,
                    fontWeight: FontWeight.w700,
                    fontSize: 16,
                  ),
                ),
                const SizedBox(height: 8),
                const VendorSettingsPolicyLinks(),
              ],
            ),
    );
  }
}

class UpdatePasswordScreen extends StatefulWidget {
  const UpdatePasswordScreen({super.key});

  @override
  State<UpdatePasswordScreen> createState() => _UpdatePasswordScreenState();
}

class _UpdatePasswordScreenState extends State<UpdatePasswordScreen> {
  final _current = TextEditingController();
  final _next = TextEditingController();
  final _confirm = TextEditingController();
  String? _currentErr;
  String? _newErr;
  String? _confirmErr;

  @override
  void dispose() {
    _current.dispose();
    _next.dispose();
    _confirm.dispose();
    super.dispose();
  }

  void _syncPasswordPair() {
    setState(() {
      _newErr = PasswordValidation.liveLengthError(
        _next.text,
        message: 'New password must be at least 8 characters.',
      );
      _confirmErr = PasswordValidation.liveConfirmError(
        _next.text,
        _confirm.text,
        message: 'New password and confirm password must match.',
      );
    });
  }

  bool _validate() {
    final currentErr =
        requiredMessage(_current.text, message: 'Current password is required');
    String? newErr =
        requiredMessage(_next.text, message: 'New password is required');
    newErr ??= PasswordValidation.submitLengthError(
      _next.text,
      message: 'New password must be at least 8 characters.',
    );
    final confirmErr = PasswordValidation.submitConfirmError(
      _next.text,
      _confirm.text,
      requiredMessage: 'Confirm password is required',
      mismatchMessage: 'New password and confirm password must match.',
    );
    setState(() {
      _currentErr = currentErr;
      _newErr = newErr;
      _confirmErr = confirmErr;
    });
    return currentErr == null && newErr == null && confirmErr == null;
  }

  Future<void> _submit() async {
    if (!_validate()) {
      showRequiredFieldsBlocked(context);
      return;
    }
    final auth = Provider.of<AuthProvider>(context, listen: false);
    final email = auth.email ?? '';
    if (email.isEmpty) {
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content: Text('Missing account email. Please sign in again.'),
          backgroundColor: Colors.redAccent,
        ),
      );
      return;
    }
    final ok = await auth.changePassword(email, _current.text, _next.text);
    if (!mounted) return;
    if (ok) {
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Password updated successfully.')),
      );
      Navigator.pop(context);
    } else {
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(auth.errorMessage ?? 'Failed to update password'),
          backgroundColor: Colors.redAccent,
        ),
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    final auth = Provider.of<AuthProvider>(context);
    return Scaffold(
      appBar: AppBar(title: const Text('Change password')),
      body: ListView(
        padding: const EdgeInsets.all(20),
        children: [
          const RequiredFieldsNote(),
          CustomTextField(
            label: 'Current password',
            icon: Icons.lock_outline,
            isPassword: true,
            required: true,
            errorText: _currentErr,
            controller: _current,
            onChanged: (_) {
              if (_currentErr != null) setState(() => _currentErr = null);
            },
          ),
          const SizedBox(height: 12),
          CustomTextField(
            label: 'New password',
            icon: Icons.lock_rounded,
            isPassword: true,
            required: true,
            errorText: _newErr,
            controller: _next,
            onChanged: (_) => _syncPasswordPair(),
          ),
          const SizedBox(height: 12),
          CustomTextField(
            label: 'Confirm new password',
            icon: Icons.lock_rounded,
            isPassword: true,
            required: true,
            errorText: _confirmErr,
            controller: _confirm,
            onChanged: (_) => _syncPasswordPair(),
          ),
          const SizedBox(height: 24),
          ElevatedButton(
            onPressed: auth.isLoading ? null : _submit,
            child: auth.isLoading
                ? const SizedBox(
                    width: 20,
                    height: 20,
                    child: CircularProgressIndicator(
                      strokeWidth: 2,
                      color: Colors.white,
                    ),
                  )
                : const Text('Update password'),
          ),
        ],
      ),
    );
  }
}