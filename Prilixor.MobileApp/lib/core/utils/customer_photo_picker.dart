import 'package:file_picker/file_picker.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:image_cropper/image_cropper.dart';
import 'package:image_picker/image_picker.dart';

import '../theme.dart';
import 'pick_prescription_web_stub.dart'
    if (dart.library.js_interop) 'pick_prescription_web.dart'
    if (dart.library.html) 'pick_prescription_web.dart';

enum CustomerPhotoPickSource { camera, gallery }

enum CustomerPrescriptionPickSource { camera, gallery, file }

/// Camera + gallery chooser (mobile). Web falls back to gallery/files only.
Future<CustomerPhotoPickSource?> showCustomerPhotoSourceSheet(BuildContext context) async {
  if (kIsWeb) {
    return CustomerPhotoPickSource.gallery;
  }

  final colors = context.appColors;
  return showModalBottomSheet<CustomerPhotoPickSource>(
    context: context,
    backgroundColor: colors.surface,
    shape: const RoundedRectangleBorder(
      borderRadius: BorderRadius.vertical(top: Radius.circular(20)),
    ),
    builder: (ctx) {
      return SafeArea(
        child: Padding(
          padding: const EdgeInsets.fromLTRB(16, 8, 16, 16),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Center(
                child: Container(
                  width: 40,
                  height: 4,
                  margin: const EdgeInsets.only(bottom: 14),
                  decoration: BoxDecoration(
                    color: colors.border,
                    borderRadius: BorderRadius.circular(999),
                  ),
                ),
              ),
              Text(
                'Add photo',
                style: TextStyle(
                  color: colors.textPrimary,
                  fontSize: 17,
                  fontWeight: FontWeight.w800,
                ),
              ),
              const SizedBox(height: 4),
              Text(
                'Take a new photo or choose from your gallery.',
                style: TextStyle(
                  color: colors.textMuted,
                  fontSize: 12,
                  height: 1.35,
                ),
              ),
              const SizedBox(height: 16),
              _PhotoSourceTile(
                icon: Icons.photo_camera_outlined,
                title: 'Take photo',
                subtitle: 'Open the camera, then crop the photo',
                onTap: () => Navigator.pop(ctx, CustomerPhotoPickSource.camera),
              ),
              const SizedBox(height: 8),
              _PhotoSourceTile(
                icon: Icons.photo_library_outlined,
                title: 'Choose from gallery',
                subtitle: 'Select an existing photo',
                onTap: () => Navigator.pop(ctx, CustomerPhotoPickSource.gallery),
              ),
            ],
          ),
        ),
      );
    },
  );
}

class _PhotoSourceTile extends StatelessWidget {
  final IconData icon;
  final String title;
  final String subtitle;
  final VoidCallback onTap;

  const _PhotoSourceTile({
    required this.icon,
    required this.title,
    required this.subtitle,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    final colors = context.appColors;
    return Material(
      color: colors.surfaceElevated.withValues(alpha: context.isDarkMode ? 0.55 : 1),
      borderRadius: BorderRadius.circular(14),
      child: InkWell(
        onTap: onTap,
        borderRadius: BorderRadius.circular(14),
        child: Container(
          padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 12),
          decoration: BoxDecoration(
            borderRadius: BorderRadius.circular(14),
            border: Border.all(color: colors.border.withValues(alpha: 0.75)),
          ),
          child: Row(
            children: [
              Container(
                width: 42,
                height: 42,
                decoration: BoxDecoration(
                  color: AppTheme.accent.withValues(alpha: 0.12),
                  borderRadius: BorderRadius.circular(12),
                ),
                child: Icon(icon, color: AppTheme.accent, size: 22),
              ),
              const SizedBox(width: 12),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      title,
                      style: TextStyle(
                        color: colors.textPrimary,
                        fontWeight: FontWeight.w700,
                        fontSize: 14,
                      ),
                    ),
                    const SizedBox(height: 2),
                    Text(
                      subtitle,
                      style: TextStyle(
                        color: colors.textMuted,
                        fontSize: 11.5,
                        height: 1.3,
                      ),
                    ),
                  ],
                ),
              ),
              Icon(Icons.chevron_right_rounded, color: colors.textMuted),
            ],
          ),
        ),
      ),
    );
  }
}

/// Camera, gallery, and PDF chooser for a prescription upload.
Future<CustomerPrescriptionPickSource?> showCustomerPrescriptionSourceSheet(
  BuildContext context,
) async {
  if (kIsWeb) {
    return CustomerPrescriptionPickSource.file;
  }

  final colors = context.appColors;
  return showModalBottomSheet<CustomerPrescriptionPickSource>(
    context: context,
    backgroundColor: colors.surface,
    shape: const RoundedRectangleBorder(
      borderRadius: BorderRadius.vertical(top: Radius.circular(20)),
    ),
    builder: (ctx) {
      return SafeArea(
        child: Padding(
          padding: const EdgeInsets.fromLTRB(16, 8, 16, 16),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Center(
                child: Container(
                  width: 40,
                  height: 4,
                  margin: const EdgeInsets.only(bottom: 14),
                  decoration: BoxDecoration(
                    color: colors.border,
                    borderRadius: BorderRadius.circular(999),
                  ),
                ),
              ),
              Text(
                'Add prescription',
                style: TextStyle(
                  color: colors.textPrimary,
                  fontSize: 17,
                  fontWeight: FontWeight.w800,
                ),
              ),
              const SizedBox(height: 4),
              Text(
                'Take a photo, choose from your gallery, or upload a PDF.',
                style: TextStyle(
                  color: colors.textMuted,
                  fontSize: 12,
                  height: 1.35,
                ),
              ),
              const SizedBox(height: 16),
              _PhotoSourceTile(
                icon: Icons.photo_camera_outlined,
                title: 'Take photo',
                subtitle: 'Open the camera, then crop the photo',
                onTap: () => Navigator.pop(ctx, CustomerPrescriptionPickSource.camera),
              ),
              const SizedBox(height: 8),
              _PhotoSourceTile(
                icon: Icons.photo_library_outlined,
                title: 'Choose from gallery',
                subtitle: 'Select an existing prescription photo',
                onTap: () => Navigator.pop(ctx, CustomerPrescriptionPickSource.gallery),
              ),
              const SizedBox(height: 8),
              _PhotoSourceTile(
                icon: Icons.picture_as_pdf_outlined,
                title: 'Choose image or PDF',
                subtitle: 'Pick a file from this phone',
                onTap: () => Navigator.pop(ctx, CustomerPrescriptionPickSource.file),
              ),
            ],
          ),
        ),
      );
    },
  );
}

/// Returns a platform file ready for multipart upload.
///
/// A camera photo opens the crop screen before it is returned. Cancelling
/// the crop drops the photo. Gallery picks are returned as chosen.
Future<PlatformFile?> pickCustomerPhotoFile({
  required CustomerPhotoPickSource source,
}) async {
  if (source == CustomerPhotoPickSource.camera) {
    if (kIsWeb) return null;
    final picker = ImagePicker();
    final photo = await picker.pickImage(
      source: ImageSource.camera,
      imageQuality: 85,
      maxWidth: 2048,
      preferredCameraDevice: CameraDevice.front,
    );
    if (photo == null) return null;
    final cropped = await _cropTakenPhoto(photo.path);
    if (cropped == null) return null;
    return _platformFileFromXFile(
      XFile(
        cropped.path,
        name: 'photo_${DateTime.now().millisecondsSinceEpoch}.jpg',
        mimeType: 'image/jpeg',
      ),
    );
  }

  if (!kIsWeb) {
    final picker = ImagePicker();
    final photo = await picker.pickImage(
      source: ImageSource.gallery,
      imageQuality: 85,
      maxWidth: 2048,
    );
    if (photo == null) return null;
    return _platformFileFromXFile(photo);
  }

  return FilePicker.pickFile(
    type: FileType.custom,
    allowedExtensions: const ['jpg', 'jpeg', 'png', 'webp'],
  );
}

const _cropAspectRatios = <CropAspectRatioPresetData>[
  CropAspectRatioPreset.original,
  CropAspectRatioPreset.square,
  CropAspectRatioPreset.ratio4x3,
  CropAspectRatioPreset.ratio3x2,
  CropAspectRatioPreset.ratio16x9,
];

/// Free crop of a camera photo. `null` means the customer cancelled.
Future<CroppedFile?> _cropTakenPhoto(String sourcePath) {
  return ImageCropper().cropImage(
    sourcePath: sourcePath,
    maxWidth: 2048,
    compressFormat: ImageCompressFormat.jpg,
    compressQuality: 90,
    uiSettings: [
      AndroidUiSettings(
        toolbarTitle: 'Crop photo',
        toolbarColor: AppTheme.accent,
        toolbarWidgetColor: Colors.white,
        activeControlsWidgetColor: AppTheme.accent,
        backgroundColor: AppTheme.bg,
        statusBarLight: false,
        navBarLight: false,
        lockAspectRatio: false,
        initAspectRatio: CropAspectRatioPreset.original,
        cropFrameColor: Colors.white,
        cropGridColor: Colors.white70,
        showCropGrid: true,
        aspectRatioPresets: _cropAspectRatios,
      ),
      IOSUiSettings(
        title: 'Crop photo',
        doneButtonTitle: 'Use photo',
        cancelButtonTitle: 'Cancel',
        aspectRatioLockEnabled: false,
        resetAspectRatioEnabled: true,
        aspectRatioPresets: _cropAspectRatios,
      ),
    ],
  );
}

Future<PlatformFile> _platformFileFromXFile(XFile file) async {
  final name = _resolvedXFileName(file);
  final length = await file.length();
  return XFilePlatformFile(file, name: name, length: length);
}

String _resolvedXFileName(XFile file) {
  final raw = file.name.trim();
  if (raw.isNotEmpty) return raw;
  if (file.path.isNotEmpty) {
    return file.path.split('/').last;
  }
  return 'photo_${DateTime.now().millisecondsSinceEpoch}.jpg';
}

/// Returns a prescription image or PDF ready for upload.
///
/// A camera photo opens the crop screen before it is returned. Cancelling
/// the crop drops the photo. Gallery and file picks are returned as chosen.
Future<PlatformFile?> pickCustomerPrescriptionFile({
  required CustomerPrescriptionPickSource source,
}) async {
  if (source == CustomerPrescriptionPickSource.camera) {
    if (kIsWeb) return null;
    final picker = ImagePicker();
    final photo = await picker.pickImage(
      source: ImageSource.camera,
      imageQuality: 85,
      maxWidth: 2048,
      preferredCameraDevice: CameraDevice.rear,
    );
    if (photo == null) return null;
    final cropped = await _cropTakenPhoto(photo.path);
    if (cropped == null) return null;
    return _platformFileFromXFile(
      XFile(
        cropped.path,
        name: 'prescription_${DateTime.now().millisecondsSinceEpoch}.jpg',
        mimeType: 'image/jpeg',
      ),
    );
  }

  if (source == CustomerPrescriptionPickSource.gallery && !kIsWeb) {
    final picker = ImagePicker();
    final photo = await picker.pickImage(
      source: ImageSource.gallery,
      imageQuality: 85,
      maxWidth: 2048,
    );
    if (photo == null) return null;
    return _platformFileFromXFile(photo);
  }

  if (kIsWeb) {
    return pickPrescriptionFileOnWeb();
  }

  return FilePicker.pickFile(
    type: FileType.custom,
    allowedExtensions: const ['jpg', 'jpeg', 'png', 'webp', 'pdf'],
  );
}

/// Shows the prescription source sheet, then returns the chosen file.
Future<PlatformFile?> pickCustomerPrescription(BuildContext context) async {
  final source = await showCustomerPrescriptionSourceSheet(context);
  if (source == null) return null;
  return pickCustomerPrescriptionFile(source: source);
}

/// Wraps a camera or gallery [XFile] so upload screens can keep using [PlatformFile].
base class XFilePlatformFile extends PlatformFile {
  XFilePlatformFile(
    this._file, {
    required this._name,
    this._length,
  });

  final XFile _file;
  final String _name;
  final int? _length;

  @override
  String get name => _name;

  @override
  Uri get uri {
    final path = _file.path;
    if (path.isEmpty) return Uri();
    if (kIsWeb) return Uri.parse(path);
    return Uri.file(path);
  }

  @override
  XFile get xFile => _file;

  @override
  int? lengthSync() => _length;

  @override
  Future<int> length() async => _length ?? await _file.length();

  @override
  Future<Uint8List> readAsBytes() => _file.readAsBytes();

  @override
  Stream<Uint8List> readAsByteStream() =>
      _file.openRead().map((chunk) => Uint8List.fromList(chunk));
}
