import '../api/api_client.dart';

/// S3/CDN signed links break if any query parameter is added after signing.
bool isPresignedStorageUrl(String url) {
  final lower = url.toLowerCase();
  if (lower.contains('x-amz-signature=') ||
      lower.contains('x-amz-algorithm=') ||
      lower.contains('x-amz-credential=')) {
    return true;
  }
  try {
    final uri = Uri.parse(url);
    final host = uri.host.toLowerCase();
    if (host.isEmpty) return false;
    return host.endsWith('.amazonaws.com') ||
        host.contains('.s3.') ||
        host.endsWith('.cloudfront.net');
  } catch (_) {
    return lower.contains('amazonaws.com') || lower.contains('.s3.');
  }
}

/// Locked upload folders cannot be opened by a bare `<img>` / browser GET.
String withUploadAccessToken(String url) {
  final lower = url.toLowerCase();
  final sensitive = lower.contains('/documents/') ||
      lower.contains('/support/') ||
      lower.contains('/prescriptions/') ||
      lower.contains('/product-documents/') ||
      lower.contains('/order-images/');
  if (!sensitive) return url;
  if (url.startsWith('blob:') || url.startsWith('data:')) return url;
  if (isPresignedStorageUrl(url)) return url;
  final token = ApiClient().cachedAccessToken;
  if (token == null || token.trim().isEmpty) return url;
  try {
    final uri = Uri.parse(url);
    final params = Map<String, String>.from(uri.queryParameters);
    params['access_token'] = token;
    return uri.replace(queryParameters: params).toString();
  } catch (_) {
    final join = url.contains('?') ? '&' : '?';
    return '$url${join}access_token=${Uri.encodeQueryComponent(token)}';
  }
}

/// Resolves catalog/media URLs for Mobile.
///
/// Relative `/api/...` paths are rewritten to the absolute API base
/// ([AppUrls.apiBaseUrl] / `https://api.blinksmed.com/api` in production).
String? resolveMediaUrl(String? raw) {
  if (raw == null) return null;
  final url = raw.trim();
  if (url.isEmpty || url.toLowerCase() == 'null') return null;

  if (url.startsWith('http://') || url.startsWith('https://') || url.startsWith('blob:') || url.startsWith('data:')) {
    return withUploadAccessToken(url);
  }

  final apiBase = ApiClient().baseUrl; // production: https://api.blinksmed.com/api
  final origin = apiBase.replaceFirst(RegExp(r'/api/?$', caseSensitive: false), '');

  if (url.startsWith('/api/') || url == '/api') {
    return withUploadAccessToken('$origin$url');
  }
  if (url.startsWith('/')) {
    return withUploadAccessToken('$origin$url');
  }
  return withUploadAccessToken('$apiBase/${url.replaceFirst(RegExp(r'^/+'), '')}');
}

/// Rental tier icons — keep S3 presigned URLs intact; rewrite only same-API relative paths.
String? resolveRentalIconUrl(String? raw) {
  if (raw == null) return null;
  final url = raw.trim();
  if (url.isEmpty || url.toLowerCase() == 'null') return null;
  if (url.startsWith('data:')) return url;

  if (url.startsWith('http://') || url.startsWith('https://')) {
    try {
      final uri = Uri.parse(url);
      final apiBase = ApiClient().baseUrl.replaceFirst(RegExp(r'/api/?$'), '');
      final apiUri = Uri.parse(apiBase.startsWith('http') ? apiBase : 'https://$apiBase');
      // External hosts (S3 presigned, CDN) must not be rewritten.
      if (uri.host != apiUri.host || uri.port != apiUri.port) {
        return url;
      }
    } catch (_) {
      return url;
    }
    return url;
  }

  return resolveMediaUrl(url);
}

List<String> parseMediaUrlList(dynamic raw) {
  if (raw is! List) return const [];
  final out = <String>[];
  for (final u in raw) {
    final resolved = resolveMediaUrl(u?.toString());
    if (resolved != null) out.add(resolved);
  }
  return out;
}

/// Thumbnail for a gallery slot. Original stays the zoom/source of truth.
String? galleryPreviewUrl({
  required int index,
  required List<String> originals,
  List<String> thumbnails = const [],
  String? placeholder,
}) {
  if (index >= 0 && index < thumbnails.length) {
    final t = thumbnails[index].trim();
    final original = index < originals.length ? originals[index] : '';
    if (t.isNotEmpty && t != original) return resolveMediaUrl(t) ?? t;
  }
  if (index == 0) {
    final p = placeholder?.trim() ?? '';
    if (p.isNotEmpty && (originals.isEmpty || p != originals.first)) {
      return resolveMediaUrl(p) ?? p;
    }
  }
  return null;
}

/// Same look as web: original PNG/JPG first so trophy/crown transparency is kept.
String? resolveRentalIconUrlFromPlan({
  String? iconUrl,
  String? iconThumbnailUrl,
}) {
  return resolveRentalIconUrl(iconUrl) ?? resolveRentalIconUrl(iconThumbnailUrl);
}

/// Prefer thumbnail, then listing/product primary, then first gallery URL.
/// Mirrors web `resolveItemImageUrl`.
String? originalUrlFromThumb(String url) {
  final match = RegExp(r'_thumb(\.[a-z0-9]+)(?:[?#].*)?$', caseSensitive: false).firstMatch(url);
  if (match == null) return null;
  return url.replaceFirst(RegExp(r'_thumb(?=\.[a-z0-9]+)', caseSensitive: false), '');
}

String? resolveItemImageUrl({
  String? listingPrimaryImageUrl,
  String? primaryImageUrl,
  String? primaryThumbnailUrl,
  String? thumbnailUrl,
  List<String>? imageUrls,
  Map<String, dynamic>? json,
}) {
  String? pick(dynamic value) {
    if (value == null) return null;
    final s = value.toString().trim();
    if (s.isEmpty || s.toLowerCase() == 'null') return null;
    return s;
  }

  final fromThumb = pick(primaryThumbnailUrl) ??
      pick(thumbnailUrl) ??
      (json == null
          ? null
          : pick(
              json['primaryThumbnailUrl'] ??
                  json['PrimaryThumbnailUrl'] ??
                  json['thumbnailUrl'] ??
                  json['ThumbnailUrl'],
            ));
  if (fromThumb != null) return resolveMediaUrl(fromThumb);

  final fromListing = pick(listingPrimaryImageUrl) ??
      (json == null
          ? null
          : pick(json['listingPrimaryImageUrl'] ?? json['ListingPrimaryImageUrl']));
  if (fromListing != null) return resolveMediaUrl(fromListing);

  final fromPrimary = pick(primaryImageUrl) ??
      (json == null ? null : pick(json['primaryImageUrl'] ?? json['PrimaryImageUrl']));
  if (fromPrimary != null) return resolveMediaUrl(fromPrimary);

  if (imageUrls != null) {
    for (final u in imageUrls) {
      final resolved = resolveMediaUrl(u);
      if (resolved != null) return resolved;
    }
  }
  if (json != null) {
    final gallery = json['imageUrls'] ?? json['ImageUrls'];
    if (gallery is List) {
      for (final u in gallery) {
        final resolved = resolveMediaUrl(u?.toString());
        if (resolved != null) return resolved;
      }
    }
  }
  return null;
}
