import 'package:flutter/material.dart';

import '../../core/utils/media_url.dart';

class ProfilePhotoAvatar extends StatelessWidget {
  final String? photoUrl;
  final String fallbackText;
  final double size;
  final VoidCallback? onTap;

  const ProfilePhotoAvatar({
    super.key,
    required this.photoUrl,
    required this.fallbackText,
    this.size = 100,
    this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    final resolved = resolveMediaUrl(photoUrl);
    final letter = fallbackText.trim().isNotEmpty ? fallbackText.trim()[0].toUpperCase() : '?';
    final avatar = Container(
      width: size,
      height: size,
      decoration: BoxDecoration(
        color: const Color(0xFF6C63FF).withValues(alpha: 0.2),
        shape: BoxShape.circle,
        border: Border.all(color: const Color(0xFF6C63FF), width: 2),
      ),
      clipBehavior: Clip.antiAlias,
      child: resolved == null
          ? Center(
              child: Text(
                letter,
                style: TextStyle(
                  color: const Color(0xFF6C63FF),
                  fontSize: size * 0.4,
                  fontWeight: FontWeight.bold,
                ),
              ),
            )
          : Image.network(
              resolved,
              fit: BoxFit.cover,
              width: size,
              height: size,
              errorBuilder: (context, error, stackTrace) => Center(
                child: Text(
                  letter,
                  style: TextStyle(
                    color: const Color(0xFF6C63FF),
                    fontSize: size * 0.4,
                    fontWeight: FontWeight.bold,
                  ),
                ),
              ),
            ),
    );

    if (onTap == null) return avatar;
    return GestureDetector(onTap: onTap, child: avatar);
  }
}
