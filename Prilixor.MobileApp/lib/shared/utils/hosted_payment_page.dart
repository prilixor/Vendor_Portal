import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:url_launcher/url_launcher.dart';
import 'package:webview_flutter/webview_flutter.dart';

import '../../core/theme.dart';
import 'hosted_payment_result.dart';

/// Opens the same hosted payment page the customer website uses.
///
/// On a phone, the page stays inside the app until the gateway sends the
/// browser back with `payment=success` or `payment=failed`. Closing the page
/// early is [HostedPaymentOutcome.closed]. On Flutter web, the current tab
/// leaves for the payment page and this future does not complete.
Future<HostedPaymentOutcome> openHostedPaymentPage(BuildContext context, String url) async {
  final uri = Uri.tryParse(url.trim());
  if (uri == null || !(uri.isScheme('https') || uri.isScheme('http'))) {
    return HostedPaymentOutcome.closed;
  }

  if (kIsWeb) {
    final opened = await launchUrl(uri, webOnlyWindowName: '_self');
    if (!opened) return HostedPaymentOutcome.closed;
    await Future<void>.delayed(const Duration(days: 1));
    return HostedPaymentOutcome.closed;
  }

  if (!context.mounted) return HostedPaymentOutcome.closed;
  final result = await Navigator.of(context).push<HostedPaymentOutcome>(
    MaterialPageRoute(builder: (_) => HostedPaymentPage(initialUrl: uri)),
  );
  return result ?? HostedPaymentOutcome.closed;
}

class HostedPaymentPage extends StatefulWidget {
  const HostedPaymentPage({super.key, required this.initialUrl});

  final Uri initialUrl;

  @override
  State<HostedPaymentPage> createState() => _HostedPaymentPageState();
}

class _HostedPaymentPageState extends State<HostedPaymentPage> {
  late final WebViewController _controller;
  var _loading = true;
  var _finished = false;

  @override
  void initState() {
    super.initState();
    _controller = WebViewController();
    _prepare();
  }

  Future<void> _prepare() async {
    await _controller.setJavaScriptMode(JavaScriptMode.unrestricted);
    await _controller.setNavigationDelegate(
      NavigationDelegate(
        onPageStarted: (url) {
          if (mounted) setState(() => _loading = true);
          _completeIfResult(url);
        },
        onPageFinished: (url) {
          if (mounted) setState(() => _loading = false);
          _completeIfResult(url);
        },
        onUrlChange: (change) => _completeIfResult(change.url ?? ''),
        onNavigationRequest: (request) {
          final outcome = hostedPaymentOutcomeFromUrl(request.url);
          if (outcome != null) {
            _finish(outcome);
            return NavigationDecision.prevent;
          }
          return NavigationDecision.navigate;
        },
        onWebResourceError: (error) {
          if (error.isForMainFrame != true || !mounted) return;
          ScaffoldMessenger.of(context).showSnackBar(
            const SnackBar(
              content: Text('The payment page could not be opened. Close this and try again.'),
            ),
          );
        },
      ),
    );
    if (defaultTargetPlatform == TargetPlatform.android) {
      // Bank pages often refuse the default WebView marker in the user agent.
      await _controller.setUserAgent(
        'Mozilla/5.0 (Linux; Android 13; Mobile) AppleWebKit/537.36 '
        '(KHTML, like Gecko) Chrome/120.0.0.0 Mobile Safari/537.36',
      );
    }
    if (!mounted) return;
    await _controller.loadRequest(widget.initialUrl);
  }

  void _completeIfResult(String url) {
    final outcome = hostedPaymentOutcomeFromUrl(url);
    if (outcome != null) _finish(outcome);
  }

  void _finish(HostedPaymentOutcome outcome) {
    if (_finished || !mounted) return;
    _finished = true;
    Navigator.of(context).pop(outcome);
  }

  @override
  Widget build(BuildContext context) {
    final colors = context.appColors;
    return PopScope(
      canPop: false,
      onPopInvokedWithResult: (didPop, _) {
        if (!didPop) _finish(HostedPaymentOutcome.closed);
      },
      child: Scaffold(
        backgroundColor: colors.background,
        appBar: AppBar(
          title: Text('Payment', style: TextStyle(color: colors.textPrimary)),
          backgroundColor: colors.surface,
          elevation: 0,
          iconTheme: IconThemeData(color: colors.textPrimary),
          leading: IconButton(
            icon: const Icon(Icons.close),
            onPressed: () => _finish(HostedPaymentOutcome.closed),
          ),
        ),
        body: Column(
          children: [
            if (_loading) const LinearProgressIndicator(minHeight: 2),
            Expanded(child: WebViewWidget(controller: _controller)),
          ],
        ),
      ),
    );
  }
}
