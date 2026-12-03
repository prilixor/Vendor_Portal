/// Result of a hosted payment page (AblePay). The website reads the same
/// `payment` query after the gateway sends the browser back.
enum HostedPaymentOutcome { success, failed, closed }

HostedPaymentOutcome? hostedPaymentOutcomeFromUrl(String url) {
  final uri = Uri.tryParse(url);
  if (uri == null) return null;
  switch (uri.queryParameters['payment']?.toLowerCase()) {
    case 'success':
      return HostedPaymentOutcome.success;
    case 'failed':
      return HostedPaymentOutcome.failed;
    default:
      return null;
  }
}
