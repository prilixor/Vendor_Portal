import 'package:flutter/material.dart';

import '../../core/theme.dart';
import '../../core/utils/media_url.dart';

class VendorProfilePhoto extends StatelessWidget {
  final String? photoUrl;
  final double size;
  final VoidCallback? onTap;
  final VoidCallback? onRemove;

  const VendorProfilePhoto({
    super.key,
    required this.photoUrl,
    this.size = 88,
    this.onTap,
    this.onRemove,
  });

  @override
  Widget build(BuildContext context) {
    final resolved = resolveMediaUrl(photoUrl);
    final hasPhoto = (photoUrl ?? '').trim().isNotEmpty;
    final photo = Container(
      width: size,
      height: size,
      decoration: BoxDecoration(
        color: const Color(0xFF6C63FF).withValues(alpha: 0.15),
        shape: BoxShape.circle,
      ),
      clipBehavior: Clip.antiAlias,
      child: resolved == null
          ? Icon(
              Icons.storefront_rounded,
              size: size * 0.5,
              color: const Color(0xFF6C63FF),
            )
          : Image.network(
              resolved,
              fit: BoxFit.cover,
              width: size,
              height: size,
              errorBuilder: (context, error, stackTrace) => Icon(
                Icons.storefront_rounded,
                size: size * 0.5,
                color: const Color(0xFF6C63FF),
              ),
            ),
    );

    final avatar = onTap == null
        ? photo
        : GestureDetector(onTap: onTap, child: photo);

    if (onTap == null && onRemove == null) return avatar;

    return SizedBox(
      width: size,
      height: size,
      child: Stack(
        clipBehavior: Clip.none,
        children: [
          avatar,
          if (onTap != null)
            Positioned(
              right: -2,
              bottom: -2,
              child: _PhotoBadge(
                tooltip: hasPhoto ? 'Change photo' : 'Upload photo',
                icon: Icons.camera_alt_outlined,
                iconColor: const Color(0xFF6C63FF),
                onTap: onTap!,
              ),
            ),
          if (hasPhoto && onRemove != null)
            Positioned(
              left: -2,
              bottom: -2,
              child: _PhotoBadge(
                tooltip: 'Remove photo',
                icon: Icons.delete_outline,
                iconColor: context.appColors.danger,
                onTap: onRemove!,
              ),
            ),
        ],
      ),
    );
  }
}

class _PhotoBadge extends StatelessWidget {
  final String tooltip;
  final IconData icon;
  final Color iconColor;
  final VoidCallback onTap;

  const _PhotoBadge({
    required this.tooltip,
    required this.icon,
    required this.iconColor,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    return Tooltip(
      message: tooltip,
      child: Material(
        color: context.appColors.surface,
        shape: const CircleBorder(),
        child: InkWell(
          customBorder: const CircleBorder(),
          onTap: onTap,
          child: Container(
            width: 28,
            height: 28,
            decoration: BoxDecoration(
              shape: BoxShape.circle,
              border: Border.all(color: context.appColors.border),
            ),
            child: Icon(icon, size: 16, color: iconColor),
          ),
        ),
      ),
    );
  }
}

Future<bool> confirmRemoveProfilePhoto(BuildContext context) async {
  final confirmed = await showDialog<bool>(
    context: context,
    builder: (ctx) => AlertDialog(
      backgroundColor: context.appColors.surface,
      title: Text(
        'Remove profile photo?',
        style: TextStyle(color: context.appColors.textPrimary),
      ),
      content: Text(
        'Your profile photo will be removed.',
        style: TextStyle(color: context.appColors.textSecondary),
      ),
      actions: [
        TextButton(
          onPressed: () => Navigator.pop(ctx, false),
          child: const Text('Cancel'),
        ),
        TextButton(
          onPressed: () => Navigator.pop(ctx, true),
          style: TextButton.styleFrom(
            foregroundColor: context.appColors.danger,
          ),
          child: const Text('Remove'),
        ),
      ],
    ),
  );
  return confirmed == true;
}
