import 'dart:typed_data';

import 'package:cross_file/cross_file.dart';
import 'package:dio/dio.dart';
import 'package:file_picker/file_picker.dart';
import 'package:flutter/foundation.dart' show kIsWeb;

/// Web has no filesystem path. [PlatformFile.path] is null there.
String? safePlatformFilePath(PlatformFile file) => kIsWeb ? null : file.path;

Future<int> platformFileByteLength(PlatformFile file) async {
  return file.lengthSync() ?? await file.length();
}

Future<List<int>?> readPlatformFileBytes(PlatformFile file) async {
  try {
    final bytes = await file.readAsBytes();
    if (bytes.isEmpty) return null;
    return bytes;
  } catch (_) {
    return null;
  }
}

DioMediaType? mediaTypeForFileName(String fileName) {
  final lower = fileName.trim().toLowerCase();
  if (lower.endsWith('.png')) return DioMediaType('image', 'png');
  if (lower.endsWith('.jpg') || lower.endsWith('.jpeg')) {
    return DioMediaType('image', 'jpeg');
  }
  if (lower.endsWith('.webp')) return DioMediaType('image', 'webp');
  if (lower.endsWith('.pdf')) return DioMediaType('application', 'pdf');
  return MultipartFile.lookupMediaType(fileName);
}

Future<MultipartFile?> multipartFromPickedFile({
  required String fileName,
  String? path,
  List<int>? bytes,
}) async {
  final contentType = mediaTypeForFileName(fileName);
  if (bytes != null && bytes.isNotEmpty) {
    return MultipartFile.fromBytes(
      bytes,
      filename: fileName,
      contentType: contentType,
    );
  }
  if (!kIsWeb && path != null && path.isNotEmpty) {
    return MultipartFile.fromFile(
      path,
      filename: fileName,
      contentType: contentType,
    );
  }
  return null;
}

/// In-memory pick used by the Flutter web prescription chooser.
base class BytesPlatformFile extends PlatformFile {
  BytesPlatformFile({
    required this.name,
    required this.bytes,
  });

  @override
  final String name;
  final Uint8List bytes;

  @override
  Uri get uri => Uri();

  @override
  XFile get xFile => XFile.fromData(bytes, name: name);

  @override
  int? lengthSync() => bytes.length;

  @override
  Future<int> length() async => bytes.length;

  @override
  Future<Uint8List> readAsBytes() async => bytes;

  @override
  Stream<Uint8List> readAsByteStream() async* {
    yield bytes;
  }
}
