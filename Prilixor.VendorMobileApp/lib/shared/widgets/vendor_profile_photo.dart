import 'package:flutter/material.dart';

import '../../core/theme.dart';
import '../../core/utils/media_url.dart';

class VendorProfilePhoto extends StatelessWidget {
  final String? photoUrl;
  final double size;
  final VoidCallback? onTap;

  const VendorProfilePhoto({
    super.key,
    required this.photoUrl,
    this.size = 88,
    this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    final resolved = resolveMediaUrl(photoUrl);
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

    if (onTap == null) return photo;
    return GestureDetector(
      onTap: onTap,
      child: Stack(
        alignment: Alignment.bottomRight,
        children: [
          photo,
          Container(
            width: 28,
            height: 28,
            decoration: BoxDecoration(
              color: context.appColors.surface,
              shape: BoxShape.circle,
              border: Border.all(color: context.appColors.border),
            ),
            child: const Icon(Icons.camera_alt_outlined, size: 16, color: Color(0xFF6C63FF)),
          ),
        ],
      ),
    );
  }
}
