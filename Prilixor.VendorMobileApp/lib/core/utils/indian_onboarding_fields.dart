/// Shared vendor onboarding field checks used before saving profile or bank details.
class IndianOnboardingFields {
  IndianOnboardingFields._();

  static final RegExp gstinPattern =
      RegExp(r'^[0-9]{2}[A-Z]{5}[0-9]{4}[A-Z][1-9A-Z]Z[0-9A-Z]$');
  static final RegExp postalPattern = RegExp(r'^[1-9][0-9]{5}$');
  static final RegExp ifscPattern = RegExp(r'^[A-Z]{4}0[A-Z0-9]{6}$');
  static final RegExp accountPattern = RegExp(r'^\d{9,18}$');

  static const String invalidGstin = 'Enter a valid 15-character GSTIN.';
  static const String invalidPostal = 'Enter a valid 6-digit PIN code.';
  static const String invalidIfsc = 'Enter a valid 11-character IFSC code.';
  static const String invalidAccount =
      'Enter a valid bank account number with 9 to 18 digits.';

  static String? gstinError(String? value) {
    final gstin = (value ?? '').trim().toUpperCase();
    if (gstin.isEmpty) return null;
    return gstinPattern.hasMatch(gstin) ? null : invalidGstin;
  }

  static String? postalError(String? value) {
    final postal = (value ?? '').trim();
    if (postal.isEmpty) return 'Please enter a postal code.';
    return postalPattern.hasMatch(postal) ? null : invalidPostal;
  }

  static String? ifscError(String? value) {
    final ifsc = (value ?? '').trim().toUpperCase();
    if (ifsc.isEmpty) return 'Please enter the IFSC code.';
    return ifscPattern.hasMatch(ifsc) ? null : invalidIfsc;
  }

  static String? accountError(String? value) {
    final account = (value ?? '').trim();
    if (account.isEmpty) return 'Please enter the account number.';
    return accountPattern.hasMatch(account) ? null : invalidAccount;
  }
}
