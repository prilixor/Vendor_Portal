// ignore_for_file: avoid_web_libraries_in_flutter, deprecated_member_use
import 'dart:html' as html;

void clearPaymentQuery() {
  final uri = Uri.parse(html.window.location.href);
  if (!uri.queryParameters.containsKey('payment')) return;
  final params = Map<String, String>.from(uri.queryParameters)..remove('payment');
  html.window.history.replaceState(null, '', uri.replace(queryParameters: params).toString());
}
