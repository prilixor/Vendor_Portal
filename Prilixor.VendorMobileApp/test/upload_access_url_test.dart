import 'package:flutter_test/flutter_test.dart';
import 'package:prilixor_vendor_mobile/core/utils/media_url.dart';

void main() {
  const s3Rx =
      'https://rentalmedicalequipments.s3.eu-north-1.amazonaws.com/uploads/vendors/demo/prescriptions/rx.pdf?X-Amz-Expires=7200&X-Amz-Algorithm=AWS4-HMAC-SHA256&X-Amz-Signature=abc123';

  test('treats signed S3 prescription URLs as already authorized', () {
    expect(isPresignedStorageUrl(s3Rx), isTrue);
    expect(withUploadAccessToken(s3Rx), s3Rx);
    expect(withUploadAccessToken(s3Rx).contains('access_token='), isFalse);
  });

  test('does not treat API upload paths as presigned storage', () {
    expect(
      isPresignedStorageUrl(
        'https://localhost:5001/uploads/vendors/demo/prescriptions/rx.png',
      ),
      isFalse,
    );
    expect(
      isPresignedStorageUrl('/uploads/vendors/demo/prescriptions/rx.png'),
      isFalse,
    );
  });
}
