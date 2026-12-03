import 'package:flutter_test/flutter_test.dart';
import 'package:prilixor_mobile/shared/utils/hosted_payment_result.dart';

void main() {
  test('reads the same payment result the website uses', () {
    expect(
      hostedPaymentOutcomeFromUrl('https://blinksmed.com/customer/orders?payment=success'),
      HostedPaymentOutcome.success,
    );
    expect(
      hostedPaymentOutcomeFromUrl('http://localhost:5173/customer/orders?payment=failed'),
      HostedPaymentOutcome.failed,
    );
    expect(
      hostedPaymentOutcomeFromUrl('https://pgbiz.ablepay.co.in/v2/payment?order_id=BM1'),
      isNull,
    );
  });
}
