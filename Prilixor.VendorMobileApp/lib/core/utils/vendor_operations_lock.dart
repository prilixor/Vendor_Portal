import '../models/vendor_onboarding_model.dart';

const requiredVendorDocumentTypes = [
  'GST Certificate',
  'PAN Card',
  'Trade License',
  'Address Proof',
  'Cancelled Cheque',
];

/// Mirrors Vendor Web `computeVendorVerificationSnapshot().operationsBlocked`.
bool vendorOperationsBlocked({
  required String? accountStatus,
  required List<VendorDocument> documents,
  required List<VendorBankAccount> bankAccounts,
}) {
  final status = (accountStatus ?? '').trim().toLowerCase();
  if (status == 'pending' ||
      status == 'rejected' ||
      status == 'suspended' ||
      status == 'banned') {
    return true;
  }

  final uploaded = documents.map((d) => d.documentType).toSet();
  final missing = requiredVendorDocumentTypes.where((type) => !uploaded.contains(type));
  if (missing.isNotEmpty) return true;

  final rejectedDoc = documents.any(
    (d) => d.verificationStatus.toLowerCase() == 'rejected',
  );
  final rejectedBank = bankAccounts.any(
    (b) => b.verificationStatus.toLowerCase() == 'rejected',
  );
  return rejectedDoc || rejectedBank;
}
