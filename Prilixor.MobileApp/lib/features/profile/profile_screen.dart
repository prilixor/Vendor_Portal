import 'package:flutter/material.dart';
import 'package:provider/provider.dart';
import '../../core/providers/profile_provider.dart';
import '../../core/auth/auth_provider.dart';
import '../../core/theme.dart';
import '../../core/utils/customer_photo_picker.dart';
import '../../core/utils/indian_mobile_phone.dart';
import '../../core/utils/platform_file_payload.dart';
import '../../shared/utils/require_auth.dart';
import '../../shared/widgets/brand_page_loader.dart';
import '../../shared/widgets/guest_sign_in_prompt.dart';
import '../../shared/widgets/profile_photo_avatar.dart';
import '../auth/login_screen.dart';
import 'addresses_screen.dart';
import '../chat/chat_sessions_screen.dart';
import '../orders/expirations_screen.dart';
import 'delete_account_screen.dart';
import 'edit_profile_screen.dart';
import 'notification_preferences_screen.dart';
import 'support_screen.dart';
import 'update_password_screen.dart';

class ProfileScreen extends StatefulWidget {
  const ProfileScreen({super.key});

  @override
  State<ProfileScreen> createState() => _ProfileScreenState();
}

class _ProfileScreenState extends State<ProfileScreen> {
  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) {
      final auth = Provider.of<AuthProvider>(context, listen: false);
      if (auth.isAuthenticated) {
        Provider.of<ProfileProvider>(context, listen: false).fetchProfile();
      }
    });
  }

  Future<void> _requireAuth(VoidCallback action) async {
    final ok = await ensureAuthenticated(context);
    if (!ok || !mounted) return;
    action();
  }

  Future<void> _openEditProfile() async {
    await _requireAuth(() async {
      await Navigator.push(
        context,
        MaterialPageRoute(builder: (_) => const EditProfileScreen()),
      );
      if (!mounted) return;
      await Provider.of<ProfileProvider>(context, listen: false).fetchProfile();
    });
  }

  Future<void> _changePhoto() async {
    await _requireAuth(() async {
      final source = await showCustomerPhotoSourceSheet(context);
      if (source == null || !mounted) return;
      final file = await pickCustomerPhotoFile(source: source);
      if (file == null || !mounted) return;
      final size = await platformFileByteLength(file);
      if (!mounted) return;
      if (size > 5 * 1024 * 1024) {
        ScaffoldMessenger.of(context).showSnackBar(
          const SnackBar(content: Text('Photo must be at most 5 MB.')),
        );
        return;
      }
      final path = safePlatformFilePath(file);
      final bytes = await readPlatformFileBytes(file);
      if (!mounted) return;
      if ((bytes == null || bytes.isEmpty) && (path == null || path.isEmpty)) {
        ScaffoldMessenger.of(context).showSnackBar(
          const SnackBar(
            content: Text('Could not read that photo. Try another image.'),
          ),
        );
        return;
      }
      final provider = Provider.of<ProfileProvider>(context, listen: false);
      final ok = await provider.uploadProfilePhoto(
        fileName: file.name,
        path: path,
        bytes: bytes,
      );
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            ok
                ? 'Profile photo updated.'
                : (provider.errorMessage ?? 'Failed to upload photo.'),
          ),
          backgroundColor: ok ? Colors.green : Colors.redAccent,
        ),
      );
    });
  }

  Future<void> _removePhoto() async {
    await _requireAuth(() async {
      final confirmed = await confirmRemoveProfilePhoto(context);
      if (!confirmed || !mounted) return;
      final provider = Provider.of<ProfileProvider>(context, listen: false);
      final ok = await provider.removeProfilePhoto();
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            ok
                ? 'Profile photo removed.'
                : (provider.errorMessage ?? 'Failed to remove photo.'),
          ),
          backgroundColor: ok ? Colors.green : Colors.redAccent,
        ),
      );
    });
  }

  Future<void> _signInAgain() async {
    final profile = Provider.of<ProfileProvider>(context, listen: false);
    profile.clearProfile();
    await Provider.of<AuthProvider>(context, listen: false).logout();
    if (!mounted) return;
    Navigator.of(context).pushAndRemoveUntil(
      MaterialPageRoute(builder: (_) => const LoginScreen()),
      (_) => false,
    );
  }

  @override
  Widget build(BuildContext context) {
    final profileProvider = Provider.of<ProfileProvider>(context);
    final authProvider = Provider.of<AuthProvider>(context);
    final colors = context.appColors;

    if (!authProvider.isAuthenticated) {
      return Scaffold(
        backgroundColor: colors.background,
        appBar: AppBar(
          title: Text(
            'My Profile',
            style: TextStyle(
              color: colors.textPrimary,
              fontWeight: FontWeight.bold,
            ),
          ),
          backgroundColor: colors.background,
          elevation: 0,
        ),
        body: GuestSignInPrompt.guest(
          title: 'Sign in to manage your account',
          message:
              'Addresses, messages, expirations, and settings are available after you sign in.',
          icon: Icons.person_outline,
        ),
      );
    }

    return Scaffold(
      backgroundColor: colors.background,
      appBar: AppBar(
        title: Text(
          'My Profile',
          style: TextStyle(
            color: colors.textPrimary,
            fontWeight: FontWeight.bold,
          ),
        ),
        backgroundColor: colors.background,
        elevation: 0,
        actions: [
          IconButton(
            icon: Icon(Icons.edit_outlined, color: colors.textPrimary),
            tooltip: 'Edit profile',
            onPressed: profileProvider.profile == null
                ? null
                : _openEditProfile,
          ),
        ],
      ),
      body: profileProvider.isLoading && profileProvider.profile == null
          ? const BrandPageLoader()
          : profileProvider.profile == null
          ? Scaffold(
              backgroundColor: colors.background,
              appBar: AppBar(
                title: Text(
                  'My Profile',
                  style: TextStyle(
                    color: colors.textPrimary,
                    fontWeight: FontWeight.bold,
                  ),
                ),
                backgroundColor: colors.background,
                elevation: 0,
              ),
              body:
                  profileProvider.errorMessage == 'auth_required' ||
                      profileProvider.errorMessage == 'session_expired'
                  ? GuestSignInPrompt.sessionExpired(
                      onSignInAgain: _signInAgain,
                    )
                  : GuestSignInPrompt.loadError(
                      title: 'Could not load profile',
                      message:
                          profileProvider.errorMessage ??
                          'Something went wrong while loading your account. Please try again.',
                      onRetry: () => profileProvider.fetchProfile(),
                      onSignInAgain: _signInAgain,
                    ),
            )
          : RefreshIndicator(
              onRefresh: () => profileProvider.fetchProfile(),
              color: const Color(0xFF6C63FF),
              backgroundColor: const Color(0xFF1E293B),
              child: SingleChildScrollView(
                physics: const AlwaysScrollableScrollPhysics(),
                padding: const EdgeInsets.fromLTRB(24, 8, 24, 168),
                child: Column(
                  children: [
                    ProfilePhotoAvatar(
                      photoUrl: profileProvider.profile!.profilePhotoUrl,
                      fallbackText: profileProvider.profile!.name,
                      size: 72,
                      onTap: profileProvider.isLoading ? null : _changePhoto,
                      onRemove: profileProvider.isLoading ? null : _removePhoto,
                    ),
                    const SizedBox(height: 8),
                    Text(
                      profileProvider.profile!.name,
                      style: TextStyle(
                        color: colors.textPrimary,
                        fontSize: 24,
                        fontWeight: FontWeight.bold,
                      ),
                    ),
                    const SizedBox(height: 4),
                    Text(
                      profileProvider.profile!.email,
                      style: TextStyle(
                        color: colors.textSecondary,
                        fontSize: 16,
                      ),
                    ),
                    if (profileProvider.profile!.phoneNumber.isNotEmpty) ...[
                      const SizedBox(height: 4),
                      Text(
                        IndianMobilePhone.formatDisplay(
                          profileProvider.profile!.phoneNumber,
                        ),
                        style: TextStyle(color: colors.textMuted, fontSize: 14),
                      ),
                    ],
                    const SizedBox(height: 12),
                    // Material (not DecoratedBox) so ListTile ink/splash paint correctly.
                    Material(
                      color: colors.surface,
                      borderRadius: BorderRadius.circular(16),
                      clipBehavior: Clip.antiAlias,
                      child: Column(
                        children: [
                          _buildMenuItem(
                            context,
                            icon: Icons.person_outline,
                            title: 'Edit Profile',
                            onTap: _openEditProfile,
                          ),
                          Divider(color: colors.border, height: 1),
                          _buildMenuItem(
                            context,
                            icon: Icons.location_on_outlined,
                            title: 'Delivery Addresses',
                            onTap: () => Navigator.push(
                              context,
                              MaterialPageRoute(
                                builder: (_) => const AddressesScreen(),
                              ),
                            ),
                          ),
                          Divider(color: colors.border, height: 1),
                          _buildMenuItem(
                            context,
                            icon: Icons.event_busy_outlined,
                            title: 'Rental expirations',
                            onTap: () => Navigator.push(
                              context,
                              MaterialPageRoute(
                                builder: (_) => const ExpirationsScreen(),
                              ),
                            ),
                          ),
                          Divider(color: colors.border, height: 1),
                          _buildMenuItem(
                            context,
                            icon: Icons.chat_bubble_outline,
                            title: 'Messages',
                            onTap: () => Navigator.push(
                              context,
                              MaterialPageRoute(
                                builder: (_) => const ChatSessionsScreen(),
                              ),
                            ),
                          ),
                          Divider(color: colors.border, height: 1),
                          _buildMenuItem(
                            context,
                            icon: Icons.support_agent,
                            title: 'Support',
                            onTap: () => Navigator.push(
                              context,
                              MaterialPageRoute(
                                builder: (_) => const SupportScreen(),
                              ),
                            ),
                          ),
                          Divider(color: colors.border, height: 1),
                          _buildMenuItem(
                            context,
                            icon: Icons.notifications_active_outlined,
                            title: 'Notification preferences',
                            onTap: () => Navigator.push(
                              context,
                              MaterialPageRoute(
                                builder: (_) =>
                                    const NotificationPreferencesScreen(),
                              ),
                            ),
                          ),
                          Divider(color: colors.border, height: 1),
                          _buildMenuItem(
                            context,
                            icon: Icons.shield_outlined,
                            title: 'Privacy & Security',
                            onTap: () => Navigator.push(
                              context,
                              MaterialPageRoute(
                                builder: (_) => const UpdatePasswordScreen(),
                              ),
                            ),
                          ),
                          Divider(color: colors.border, height: 1),
                          _buildMenuItem(
                            context,
                            icon: Icons.delete_outline,
                            title: 'Delete account',
                            onTap: () => Navigator.push(
                              context,
                              MaterialPageRoute(
                                builder: (_) => const DeleteAccountScreen(),
                              ),
                            ),
                          ),
                        ],
                      ),
                    ),
                    const SizedBox(height: 8),
                    SizedBox(
                      width: double.infinity,
                      height: 48,
                      child: OutlinedButton.icon(
                        style: OutlinedButton.styleFrom(
                          foregroundColor: Colors.redAccent,
                          side: const BorderSide(color: Colors.redAccent),
                          shape: RoundedRectangleBorder(
                            borderRadius: BorderRadius.circular(12),
                          ),
                        ),
                        icon: const Icon(Icons.logout),
                        label: const Text(
                          'Log Out',
                          style: TextStyle(
                            fontSize: 16,
                            fontWeight: FontWeight.bold,
                          ),
                        ),
                        onPressed: () async {
                          final profile = Provider.of<ProfileProvider>(
                            context,
                            listen: false,
                          );
                          profile.clearProfile();
                          await authProvider.logout();
                          if (context.mounted) {
                            Navigator.of(context).pushAndRemoveUntil(
                              MaterialPageRoute(
                                builder: (_) => const LoginScreen(),
                              ),
                              (route) => false,
                            );
                          }
                        },
                      ),
                    ),
                  ],
                ),
              ),
            ),
    );
  }

  Widget _buildMenuItem(
    BuildContext context, {
    required IconData icon,
    required String title,
    required VoidCallback onTap,
  }) {
    final colors = context.appColors;
    return ListTile(
      dense: true,
      visualDensity: VisualDensity.compact,
      leading: Icon(icon, color: const Color(0xFF6C63FF)),
      title: Text(
        title,
        style: TextStyle(color: colors.textPrimary, fontSize: 16),
      ),
      trailing: Icon(Icons.chevron_right, color: colors.textMuted),
      onTap: onTap,
    );
  }
}
