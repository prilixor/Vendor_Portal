import 'dart:async';
import 'dart:js_interop';
import 'dart:typed_data';

import 'package:file_picker/file_picker.dart';
import 'package:web/web.dart';

import 'platform_file_payload.dart';

/// Browser file chooser that stays mounted until the user picks or cancels.
///
/// The stock web picker removes the input immediately and treats window focus
/// as cancel, which drops the file in Chrome device mode.
Future<PlatformFile?> pickPrescriptionFileOnWeb() {
  final completer = Completer<PlatformFile?>();
  final input = HTMLInputElement()
    ..type = 'file'
    ..accept = '.jpg,.jpeg,.png,.webp,.pdf,image/jpeg,image/png,image/webp,application/pdf'
    ..style.display = 'none';
  document.body?.append(input);

  void finish(PlatformFile? file) {
    input.remove();
    if (!completer.isCompleted) completer.complete(file);
  }

  input.addEventListener(
    'change',
    ((Event _) {
      final file = input.files?.item(0);
      if (file == null) {
        finish(null);
        return;
      }
      final reader = FileReader();
      reader.addEventListener(
        'loadend',
        ((Event _) {
          final buffer = (reader.result as JSArrayBuffer?)?.toDart;
          final bytes = buffer?.asUint8List();
          if (bytes == null || bytes.isEmpty) {
            finish(null);
            return;
          }
          finish(BytesPlatformFile(name: file.name, bytes: Uint8List.fromList(bytes)));
        }).toJS,
      );
      reader.addEventListener(
        'error',
        ((Event _) {
          finish(null);
        }).toJS,
      );
      reader.readAsArrayBuffer(file);
    }).toJS,
  );

  input.addEventListener(
    'cancel',
    ((Event _) {
      finish(null);
    }).toJS,
  );

  input.click();
  return completer.future;
}